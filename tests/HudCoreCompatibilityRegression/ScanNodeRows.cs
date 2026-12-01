using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

// #2066 (S3): the scan tags' placement (SN1 ScanTagLayout) and a scan node's box, tag and barcode motion (SN2
// ScanNodeMotion), both engine-free and linked from Core. The geometry is the mock's (scan.py place_tags, motion_scan.py
// node_items); each row's expected numbers are worked out by hand in its comments, never read back from the code under
// test. Every message starts with its row id so a failure names its row.
internal static class ScanNodeRows
{
    private const float Tol = 0.02f;

    internal static void Run(Action<bool, string> check)
    {
        // Root units per screen pixel and the screen's corner differ per pass, so a gap that ignores the scale or
        // reads the wrong corner fails in at least one of them.
        TagLayout(check, 1f, 0f, 0f);
        TagLayout(check, 0.5f, -480f, -270f);
        TagLayout(check, 2.25f, -960f, -540f);
        TagLayoutAllocatesNothing(check);
        TagLayoutIsSticky(check);
        TagLayoutReturnsToTheFirstSpot(check);
        NodeGrow(check);
        NodeText(check);
        NodeHide(check);
        NodeAppearDuringHide(check);
        NodeReplay(check);
        NodeReplayDuringGrow(check);
        NodeIsPure(check);
        NodeCut(check);
    }

    // ---------------------------------------------------------------- SN1

    // One layout call over px-space items: coordinates are screen pixels from the screen's lower-left corner (y up),
    // converted with px about (ox, oy); the results come back in the same pixels.
    private sealed class Case
    {
        private readonly float _px, _ox, _oy;
        private readonly HudScanTagLayout _layout = new HudScanTagLayout();
        private readonly int _count;
        private readonly int[] _order;

        internal Case(float px, float ox, float oy, int screenW, int screenH, (float X, float Y, float W, float H, bool Has)[] items, int[] order, float tagW = 100f, float tagH = 40f)
        {
            _px = px;
            _ox = ox;
            _oy = oy;
            _count = order.Length;
            _order = order;
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                _layout.Set(i, new Rect(ox + it.X * px, oy + it.Y * px, it.W * px, it.H * px), it.Has, new Vector2(tagW * px, tagH * px));
            }

            _layout.Place(order, _count, new Rect(ox, oy, screenW * px, screenH * px), px);
        }

        internal (float X, float Y) At(int item)
        {
            Vector2 v = _layout.TopLeft(item);
            return ((v.x - _ox) / _px, (v.y - _oy) / _px);
        }

        internal bool Is(int item, float x, float y)
        {
            var (gx, gy) = At(item);
            return Math.Abs(gx - x) <= Tol && Math.Abs(gy - y) <= Tol;
        }

        internal string Got(int item)
        {
            var (gx, gy) = At(item);
            return $"({gx:0.##}, {gy:0.##})";
        }
    }

    private static void TagLayout(Action<bool, string> check, float px, float ox, float oy)
    {
        string at = $" (pixel {px}, corner {ox},{oy})";
        const bool B = true;

        // A lone box gets candidate 1: the tag's left 7 px in from the box's left, its bottom 6 px above the box's top.
        // Box x 800..1000, y 400..500, tag 100x40: left 807, bottom 506, top 546.
        var lone = new Case(px, ox, oy, 1920, 1080, new[] { (800f, 400f, 200f, 100f, B) }, new[] { 0 });
        check(lone.Is(0, 807f, 546f), "SN1 ScanTagLayout: a lone box must get its tag above its top-left corner at (807, 546), got " + lone.Got(0) + at);

        // B's candidate 1 (x 707..807, y 506..546) hits A's tag, so B goes outside-left: right edge 10 px left of the
        // box (x 700), top 2 px below the box's top (500 - 2 = 498): left 590, top 498. Candidate 2 touches nothing:
        // its tag (x 590..690) is far from A's tag (x 807..907) and A's box starts at x 800.
        var left = new Case(px, ox, oy, 1920, 1080, new[] { (800f, 400f, 200f, 100f, B), (700f, 400f, 90f, 100f, B) }, new[] { 0, 1 });
        check(left.Is(0, 807f, 546f) && left.Is(1, 590f, 498f),
            "SN1 ScanTagLayout: a tag blocked above must go outside-left at the box's top edge, 590/498 beside 807/546, got " + left.Got(0) + " and " + left.Got(1) + at);

        // B's box x 912..1012: its candidate 1 text starts at 919, its tick 7 px left of that, so the tag covers x 912..1019,
        // only 5 px clear of A's tag (tick and text x 800..907), inside the 8 px margin, so it fails; outside-left (tag
        // x 795..902) lies on A's box; outside-right's text starts 17 px past the box's right edge (1012 + 17 = 1029),
        // clear of everything: top 498.
        var right = new Case(px, ox, oy, 1920, 1080, new[] { (800f, 400f, 200f, 100f, B), (912f, 400f, 100f, 100f, B) }, new[] { 0, 1 });
        check(right.Is(1, 1029f, 498f),
            "SN1 ScanTagLayout: a tag inside a placed tag's 8 px margin with outside-left on a box must go outside-right at (1029, 498), got " + right.Got(1) + at);

        // B's box x 850..950: candidate 1 (857) hits A's tag, outside-left (x 740..840) and outside-right (x 967..1067)
        // both lie on A's box. All three hit, so candidate 1 rises above A's tag (top 546) plus 8: bottom 554, top 594.
        var raise = new Case(px, ox, oy, 1920, 1080, new[] { (800f, 400f, 200f, 100f, B), (850f, 400f, 100f, 100f, B) }, new[] { 0, 1 });
        check(raise.Is(1, 857f, 594f),
            "SN1 ScanTagLayout: when all three spots hit, candidate 1 must rise above the placed tag plus 8 px to (857, 594), got " + raise.Got(1) + at);

        // Another item's box blocks too, with no tag involved: Q's box (x 810..880, y 506..540) lies where P's
        // candidate 1 would sit, so P goes outside-left (right edge 790, top 498).
        var box = new Case(px, ox, oy, 1920, 1080, new[] { (800f, 400f, 100f, 100f, B), (810f, 506f, 70f, 34f, B) }, new[] { 0, 1 });
        check(box.Is(0, 690f, 498f),
            "SN1 ScanTagLayout: another item's box must block candidate 1, sending the tag outside-left to (690, 498), got " + box.Got(0) + at);

        // Two items on one box: whoever is first in the order takes candidate 1; the other cannot (its tag would sit on
        // the first's) and, with the same box beside it, goes outside-left (right edge 790, top 498).
        var items = new[] { (800f, 400f, 200f, 100f, B), (800f, 400f, 200f, 100f, B) };
        var a = new Case(px, ox, oy, 1920, 1080, items, new[] { 0, 1 });
        var b = new Case(px, ox, oy, 1920, 1080, items, new[] { 1, 0 });
        check(a.Is(0, 807f, 546f) && a.Is(1, 690f, 498f),
            "SN1 ScanTagLayout: first in the order must win candidate 1, got " + a.Got(0) + " and " + a.Got(1) + at);
        check(b.Is(1, 807f, 546f) && b.Is(0, 690f, 498f),
            "SN1 ScanTagLayout: reversing the order must reverse who wins candidate 1, got " + b.Got(0) + " and " + b.Got(1) + at);

        // A pin without a box uses its point and blocks nobody: B's box x 400..600, y 280..380 puts its tag at
        // (407, 426); the pin's point (450, 400) lies inside that tag, which would block B if the point counted as a
        // box. The pin's candidate 1 (457, top 446) hits B's tag, outside-left and outside-right hit B's box, so it
        // rises above B's tag (top 426) plus 8: bottom 434, top 474.
        var pin = new Case(px, ox, oy, 1920, 1080, new[] { (400f, 280f, 200f, 100f, B), (450f, 400f, 0f, 0f, false) }, new[] { 0, 1 });
        check(pin.Is(0, 407f, 426f), "SN1 ScanTagLayout: a pin's point must not block another tag, got " + pin.Got(0) + at);
        check(pin.Is(1, 457f, 474f), "SN1 ScanTagLayout: a pin must place its tag against its point and rise above the placed tag, got " + pin.Got(1) + at);

        // The 4 px clamp on every side, screen 1000x600 and a 100x40 tag. Left: candidate 1 at x -43 -> 4. Right: x 947
        // -> 1000 - 4 - 100 = 896. Top: top 636 -> 600 - 4 = 596. Bottom: top -54 -> 0 + 4 + 40 = 44.
        var clampLeft = new Case(px, ox, oy, 1000, 600, new[] { (-50f, 300f, 100f, 50f, B) }, new[] { 0 });
        var clampRight = new Case(px, ox, oy, 1000, 600, new[] { (940f, 300f, 100f, 50f, B) }, new[] { 0 });
        var clampTop = new Case(px, ox, oy, 1000, 600, new[] { (400f, 540f, 100f, 50f, B) }, new[] { 0 });
        var clampBottom = new Case(px, ox, oy, 1000, 600, new[] { (400f, -200f, 100f, 100f, B) }, new[] { 0 });
        check(clampLeft.Is(0, 11f, 396f), "SN1 ScanTagLayout: a tag past the left edge must put its text 4 px + the 7 px tick lead inside it at (11, 396), got " + clampLeft.Got(0) + at);
        check(Math.Abs(clampLeft.At(0).X - 7f - 4f) <= Tol, "SN1 ScanTagLayout: a tag at the left screen edge must keep its tick (7 px left of the text) 4 px inside the screen, got the tick at x " + (clampLeft.At(0).X - 7f).ToString("0.##") + at);
        check(clampRight.Is(0, 896f, 396f), "SN1 ScanTagLayout: a tag past the right edge must end 4 px inside it at (896, 396), got " + clampRight.Got(0) + at);
        check(clampTop.Is(0, 407f, 596f), "SN1 ScanTagLayout: a tag past the top edge must sit 4 px inside it at (407, 596), got " + clampTop.Got(0) + at);
        check(clampBottom.Is(0, 407f, 44f), "SN1 ScanTagLayout: a tag past the bottom edge must end 4 px inside it at (407, 44), got " + clampBottom.Got(0) + at);
    }

    private static void TagLayoutAllocatesNothing(Action<bool, string> check)
    {
        var layout = new HudScanTagLayout();
        var screen = new Rect(-480f, -270f, 960f, 540f);
        var order = new int[HudScanTagLayout.Capacity];
        for (int i = 0; i < order.Length; i++)
            order[i] = i;

        void Frame(int f)
        {
            for (int i = 0; i < HudScanTagLayout.Capacity; i++)
            {
                float x = -440f + (i % 10) * 85f + (f * 0.7f) % 40f;
                float y = -200f + (i / 10) * 220f + (i % 3) * 30f - (f * 0.3f) % 25f;
                layout.Set(i, new Rect(x, y, 60f, 40f), i < 16, new Vector2(70f, 20f));
            }

            layout.Place(order, order.Length, screen, 0.5f);
        }

        for (int f = 0; f < 20; f++)
            Frame(f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 20; f < 620; f++)
            Frame(f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0, $"SN1 ScanTagLayout: 600 calls with 20 moving items must allocate 0 bytes after warm-up, got {allocated}.");

        // The run placed real tags: every one, its tick (7 px = 3.5 units left of the text) included, lies inside the screen's 2 unit inset.
        bool inside = true;
        for (int i = 0; i < HudScanTagLayout.Capacity; i++)
        {
            Vector2 tl = layout.TopLeft(i);
            inside &= tl.x - 3.5f >= screen.xMin + 2f - Tol && tl.x + 70f <= screen.xMax - 2f + Tol
                && tl.y <= screen.yMax - 2f + Tol && tl.y - 20f >= screen.yMin + 2f - Tol;
        }

        check(inside, "SN1 ScanTagLayout: after the moving run every tag must lie inside the screen's 4 px inset.");
    }

    // A tag keeps the spot it took while it is still clear there (px 1, screen 1920x1080, tag 100x40). A's box is the
    // jittering pair's fixed neighbour (its tag is x 800..907 with the tick, y 506..546); B's box starts at x 914 or 915.
    // At 914 B's candidate 1 is 7 px clear of A's tag, inside the 8 px margin, and outside-left lies on A's box, so B
    // takes outside-right (text at x + 117, top 498); at 915 candidate 1 is exactly 8 px clear and a rule without memory
    // moves B back above its box (text at x + 7, top 546) every other frame.
    private static void TagLayoutIsSticky(Action<bool, string> check)
    {
        var screen = new Rect(0f, 0f, 1920f, 1080f);
        var tag = new Vector2(100f, 40f);
        var sticky = new HudScanTagLayout();
        int[] order = { 0, 1 };
        int moved = 0, nonSticky = 0;

        for (int f = 0; f < 60; f++)
        {
            float jitter = f % 2;
            var aBox = new Rect(800f, 400f + jitter, 200f, 100f);
            var bBox = new Rect(914f + jitter, 400f, 100f, 100f);
            sticky.Set(0, aBox, true, tag);
            sticky.Set(1, bBox, true, tag);
            sticky.Place(order, 2, screen, 1f);

            var fresh = new HudScanTagLayout();
            fresh.Set(0, aBox, true, tag);
            fresh.Set(1, bBox, true, tag);
            fresh.Place(order, 2, screen, 1f);

            Vector2 a = sticky.TopLeft(0), b = sticky.TopLeft(1), fb = fresh.TopLeft(1);
            if (Math.Abs(a.x - 807f) > Tol || Math.Abs(a.y - (546f + jitter)) > Tol
                || Math.Abs(b.x - (914f + jitter + 117f)) > Tol || Math.Abs(b.y - 498f) > Tol)
                moved++;
            if (Math.Abs(fb.x - (b.x)) > Tol || Math.Abs(fb.y - b.y) > Tol)
                nonSticky++;
        }

        check(moved == 0, $"SN1 ScanTagLayout: two tags whose boxes jitter 1 px around the 8 px margin must keep their spots for 60 frames, {moved} frames moved one.");
        check(nonSticky >= 29, $"SN1 ScanTagLayout: the jitter must flip a tag placed without memory every other frame (else the row proves nothing), got {nonSticky} flips.");

        // A box lands on B's outside-right spot (x 1025..1132, y 458..498): the kept spot is blocked, so B is placed
        // again from candidate 1, which is clear at x 915: text at (922, 546). It stays there once the box is gone.
        sticky.Set(0, new Rect(800f, 400f, 200f, 100f), true, tag);
        sticky.Set(1, new Rect(915f, 400f, 100f, 100f), true, tag);
        sticky.Set(2, new Rect(1100f, 440f, 60f, 40f), true, tag);
        sticky.Place(new[] { 0, 1, 2 }, 3, screen, 1f);
        Vector2 left = sticky.TopLeft(1);
        sticky.Place(order, 2, screen, 1f);
        Vector2 after = sticky.TopLeft(1);
        check(Math.Abs(left.x - 922f) <= Tol && Math.Abs(left.y - 546f) <= Tol && Math.Abs(after.x - 922f) <= Tol && Math.Abs(after.y - 546f) <= Tol,
            $"SN1 ScanTagLayout: a kept spot that becomes blocked must be left for the first clear one at (922, 546) and not revisited once clear, got ({left.x:0.##}, {left.y:0.##}) then ({after.x:0.##}, {after.y:0.##}).");

        // Forget drops an item's kept spot: B placed at x 914 keeps outside-right (text at 1031, 498), and at x 915 its
        // memory holds it there (1032, 498) though candidate 1 is clear; after Forget B takes candidate 1 at (922, 546).
        var forget = new HudScanTagLayout();
        forget.Set(0, new Rect(800f, 400f, 200f, 100f), true, tag);
        forget.Set(1, new Rect(914f, 400f, 100f, 100f), true, tag);
        forget.Place(order, 2, screen, 1f);
        forget.Set(1, new Rect(915f, 400f, 100f, 100f), true, tag);
        forget.Place(order, 2, screen, 1f);
        Vector2 remembered = forget.TopLeft(1);
        forget.Forget(1);
        forget.Place(order, 2, screen, 1f);
        Vector2 forgotten = forget.TopLeft(1);
        check(Math.Abs(remembered.x - 1032f) <= Tol && Math.Abs(remembered.y - 498f) <= Tol
            && Math.Abs(forgotten.x - 922f) <= Tol && Math.Abs(forgotten.y - 546f) <= Tol,
            $"SN1 ScanTagLayout: after Forget a tag whose memory held outside-right at (1032, 498) must take the clear spot above its box at (922, 546), got ({remembered.x:0.##}, {remembered.y:0.##}) then ({forgotten.x:0.##}, {forgotten.y:0.##}).");
    }

    // A tag pushed to outside-right by a blocker goes back above its box (px 1, screen 1920x1080, tag 100x40). A's tag
    // is x 800..907, y 506..546; B's box starts at x; C's box (950..990, 520..550) blocks B's candidate 1 while listed,
    // and A's box blocks outside-left, so B takes outside-right (text at x + 117, top 498). With C gone B's candidate 1
    // must be clear of A's tag by 12 px (the 8 px margin + 4 px) to win it back: at x 920 it is 13 clear, at 916 it is 9
    // and at 918 it is 11, so those two stay outside-right.
    private static void TagLayoutReturnsToTheFirstSpot(Action<bool, string> check)
    {
        var screen = new Rect(0f, 0f, 1920f, 1080f);
        var tag = new Vector2(100f, 40f);
        int[] withBlocker = { 0, 1, 2 };
        int[] alone = { 0, 1 };
        var blocker = new Rect(950f, 520f, 40f, 30f);

        var back = new HudScanTagLayout();
        back.Set(0, new Rect(800f, 400f, 200f, 100f), true, tag);
        back.Set(1, new Rect(920f, 400f, 100f, 100f), true, tag);
        back.Set(2, blocker, true, tag);
        back.Place(withBlocker, 3, screen, 1f);
        Vector2 pushed = back.TopLeft(1);
        back.Place(alone, 2, screen, 1f);
        Vector2 returned = back.TopLeft(1);
        check(Math.Abs(pushed.x - 1037f) <= Tol && Math.Abs(pushed.y - 498f) <= Tol
            && Math.Abs(returned.x - 927f) <= Tol && Math.Abs(returned.y - 546f) <= Tol,
            $"SN1 ScanTagLayout: a tag pushed outside-right at (1037, 498) must return above its box at (927, 546) on the first call after the blocker is gone with candidate 1 13 px clear, got ({pushed.x:0.##}, {pushed.y:0.##}) then ({returned.x:0.##}, {returned.y:0.##}).");

        var stays = new HudScanTagLayout();
        stays.Set(0, new Rect(800f, 400f, 200f, 100f), true, tag);
        stays.Set(1, new Rect(916f, 400f, 100f, 100f), true, tag);
        stays.Set(2, blocker, true, tag);
        stays.Place(withBlocker, 3, screen, 1f);
        Vector2 first = stays.TopLeft(1);
        stays.Place(alone, 2, screen, 1f);
        Vector2 nine = stays.TopLeft(1);
        stays.Set(1, new Rect(918f, 400f, 100f, 100f), true, tag);
        stays.Place(alone, 2, screen, 1f);
        Vector2 eleven = stays.TopLeft(1);
        stays.Set(1, new Rect(920f, 400f, 100f, 100f), true, tag);
        stays.Place(alone, 2, screen, 1f);
        Vector2 thirteen = stays.TopLeft(1);
        check(Math.Abs(first.x - 1033f) <= Tol && Math.Abs(first.y - 498f) <= Tol
            && Math.Abs(nine.x - 1033f) <= Tol && Math.Abs(nine.y - 498f) <= Tol
            && Math.Abs(eleven.x - 1035f) <= Tol && Math.Abs(eleven.y - 498f) <= Tol
            && Math.Abs(thirteen.x - 927f) <= Tol && Math.Abs(thirteen.y - 546f) <= Tol,
            $"SN1 ScanTagLayout: a tag pushed outside-right must stay there while candidate 1 is less than 4 px clear beyond the margin (9 and 11 px: (1033, 498) and (1035, 498)) and return once it is 13 px clear (927, 546), got ({first.x:0.##}, {first.y:0.##}), ({nine.x:0.##}, {nine.y:0.##}), ({eleven.x:0.##}, {eleven.y:0.##}), ({thirteen.x:0.##}, {thirteen.y:0.##}).");
    }

    // ---------------------------------------------------------------- SN2

    private const float Start = 2f;

    private static float At(float from, int ms) => from + ms / 1000f;

    private static bool Near(float a, float b, float tol = 1e-3f) => Math.Abs(a - b) <= tol;

    // The out-cubic by hand, so a swapped ease fails here and not only in the code under test.
    private static float OutCubic(float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        float u = 1f - t;
        return 1f - u * u * u;
    }

    private static HudScanNodeMotion Appeared(float at)
    {
        var m = new HudScanNodeMotion();
        m.Appear(at);
        return m;
    }

    private static string Show(HudScanNodeDraw d) =>
        $"[active {d.Active}, scale {d.Scale:0.####}, box {d.BoxAlpha:0.####}, tag {d.TagAlpha:0.####}, text {d.TextPhase} {d.TextStep}, barcode {d.BarcodePhase} {d.BarcodeStep}]";

    private static bool Same(HudScanNodeDraw a, HudScanNodeDraw b) =>
        a.Active == b.Active && a.Scale == b.Scale && a.BoxAlpha == b.BoxAlpha && a.TagAlpha == b.TagAlpha
        && a.TextPhase == b.TextPhase && a.TextStep == b.TextStep && a.BarcodePhase == b.BarcodePhase && a.BarcodeStep == b.BarcodeStep;

    private static void NodeGrow(Action<bool, string> check)
    {
        HudScanNodeMotion m = Appeared(Start);

        HudScanNodeDraw d0 = m.Evaluate(At(Start, 0));
        check(d0.Active && d0.Scale == 0f && d0.BoxAlpha == 0f, "SN2 ScanNodeMotion: at the start the node must be active at scale 0 and opacity 0, got " + Show(d0));

        // Scale: out-cubic over 150 ms (25 ms 0.4213, 50 ms 0.7037, 150 ms 1); box opacity: linear over 50 ms.
        foreach (int ms in new[] { 25, 50, 100, 150, 400 })
        {
            HudScanNodeDraw d = m.Evaluate(At(Start, ms));
            float scale = OutCubic(ms / 150f);
            float alpha = Math.Min(1f, ms / 50f);
            check(d.Active && Near(d.Scale, scale) && Near(d.BoxAlpha, alpha),
                $"SN2 ScanNodeMotion: at +{ms} ms the scale must be {scale:0.####} (out-cubic over 150 ms) and the box opacity {alpha:0.####}, got " + Show(d));
        }
    }

    private static void NodeText(Action<bool, string> check)
    {
        HudScanNodeMotion m = Appeared(Start);

        // (ms, text, text step, barcode, barcode step, tag alpha). The tag and barcode start at +50 ms; the text decodes
        // on steps 0..4 (+50..+299 ms) and is settled from +300; the barcode swaps on steps 0..2 (+50..+199 ms) and is
        // its own from +200.
        var table = new (int Ms, HudScanTextPhase Text, int TextStep, HudScanBarcodePhase Bar, int BarStep, float Tag)[]
        {
            (0, HudScanTextPhase.None, 0, HudScanBarcodePhase.None, 0, 0f),
            (49, HudScanTextPhase.None, 0, HudScanBarcodePhase.None, 0, 0f),
            (50, HudScanTextPhase.Decode, 0, HudScanBarcodePhase.Swap, 0, 1f),
            (100, HudScanTextPhase.Decode, 1, HudScanBarcodePhase.Swap, 1, 1f),
            (149, HudScanTextPhase.Decode, 1, HudScanBarcodePhase.Swap, 1, 1f),
            (150, HudScanTextPhase.Decode, 2, HudScanBarcodePhase.Swap, 2, 1f),
            (199, HudScanTextPhase.Decode, 2, HudScanBarcodePhase.Swap, 2, 1f),
            (200, HudScanTextPhase.Decode, 3, HudScanBarcodePhase.Own, 0, 1f),
            (249, HudScanTextPhase.Decode, 3, HudScanBarcodePhase.Own, 0, 1f),
            (250, HudScanTextPhase.Decode, 4, HudScanBarcodePhase.Own, 0, 1f),
            (299, HudScanTextPhase.Decode, 4, HudScanBarcodePhase.Own, 0, 1f),
            (300, HudScanTextPhase.Settled, 0, HudScanBarcodePhase.Own, 0, 1f),
            (900, HudScanTextPhase.Settled, 0, HudScanBarcodePhase.Own, 0, 1f),
        };

        foreach (var row in table)
        {
            HudScanNodeDraw d = m.Evaluate(At(Start, row.Ms));
            check(d.TextPhase == row.Text && d.TextStep == row.TextStep && d.BarcodePhase == row.Bar && d.BarcodeStep == row.BarStep && Near(d.TagAlpha, row.Tag),
                $"SN2 ScanNodeMotion: at +{row.Ms} ms the text must be {row.Text} {row.TextStep}, the barcode {row.Bar} {row.BarStep} and the tag alpha {row.Tag}, got " + Show(d));
        }
    }

    private static void NodeHide(Action<bool, string> check)
    {
        HudScanNodeMotion m = Appeared(Start);
        float h = At(Start, 400);
        m.Hide(h);

        // Scale: scaleAtHide * (1 - u^3), u = t / 100 ms (40 ms 0.936). Box opacity holds for 50 ms, then falls to 0 at
        // 100 ms (75 ms 0.5). Tag alpha: linear 1 -> 0 over 100 ms (40 ms 0.6, 75 ms 0.25). The text scrambles and the
        // barcode swaps on the 50 ms steps counted from the hide.
        HudScanNodeDraw d0 = m.Evaluate(h);
        check(d0.Active && Near(d0.Scale, 1f) && Near(d0.BoxAlpha, 1f) && Near(d0.TagAlpha, 1f) && d0.TextPhase == HudScanTextPhase.Scramble && d0.TextStep == 0
            && d0.BarcodePhase == HudScanBarcodePhase.Swap, "SN2 ScanNodeMotion: a hide must start from the settled look (scale 1, opacities 1) scrambling step 0, got " + Show(d0));

        HudScanNodeDraw d40 = m.Evaluate(At(h, 40));
        check(d40.Active && Near(d40.Scale, 0.936f) && Near(d40.BoxAlpha, 1f) && Near(d40.TagAlpha, 0.6f) && d40.TextStep == 0,
            "SN2 ScanNodeMotion: at +40 ms of the hide the scale must be 0.936 (ease-in), the box opacity still 1 and the tag alpha 0.6, got " + Show(d40));

        HudScanNodeDraw d75 = m.Evaluate(At(h, 75));
        check(Near(d75.BoxAlpha, 0.5f) && Near(d75.TagAlpha, 0.25f) && d75.TextStep == 1 && d75.BarcodeStep == 1 && d75.Scale > 0.1f && d75.Scale < 0.9f,
            "SN2 ScanNodeMotion: at +75 ms of the hide the box opacity must be 0.5, the tag alpha 0.25 and the step 1, got " + Show(d75));

        HudScanNodeDraw d99 = m.Evaluate(At(h, 99));
        check(d99.Active && d99.Scale > 0f && d99.Scale < 0.06f, "SN2 ScanNodeMotion: the hide must still be active 1 ms before its end, nearly shrunk, got " + Show(d99));

        HudScanNodeDraw d100 = m.Evaluate(h + HudScanNodeMotion.HideSeconds);
        check(!d100.Active && d100.Scale == 0f && d100.BoxAlpha == 0f && d100.TagAlpha == 0f,
            "SN2 ScanNodeMotion: at +100 ms the hide must be over: inactive at scale 0 and opacity 0, got " + Show(d100));

        // A hide that starts mid-grow shrinks from the scale the box had reached.
        HudScanNodeMotion mid = Appeared(Start);
        float hm = At(Start, 75);
        HudScanNodeDraw before = mid.Evaluate(hm);
        mid.Hide(hm);
        HudScanNodeDraw after = mid.Evaluate(hm);
        HudScanNodeDraw later = mid.Evaluate(At(hm, 40));
        check(Near(before.Scale, 0.875f) && Near(after.Scale, before.Scale) && Near(later.Scale, before.Scale * 0.936f),
            $"SN2 ScanNodeMotion: a hide mid-grow must shrink from the scale it had (0.875, then 0.819 at +40 ms), got {Show(after)} then {Show(later)}.");

        // A hide of a node already at rest does nothing, and a grow after a finished hide starts from 0.
        var rest = new HudScanNodeMotion();
        rest.Hide(Start);
        check(!rest.Evaluate(At(Start, 10)).Active, "SN2 ScanNodeMotion: a hide at rest must leave it at rest.");
        HudScanNodeMotion done = Appeared(Start);
        done.Hide(h);
        float again = At(h, 500);
        done.Appear(again);
        HudScanNodeDraw regrown = done.Evaluate(again);
        check(regrown.Active && regrown.Scale == 0f && regrown.BoxAlpha == 0f && regrown.TextPhase == HudScanTextPhase.None,
            "SN2 ScanNodeMotion: an appear after a finished hide must grow from scale 0, got " + Show(regrown));
    }

    private static void NodeAppearDuringHide(Action<bool, string> check)
    {
        HudScanNodeMotion m = Appeared(Start);
        float h = At(Start, 400);
        m.Hide(h);
        float a = At(h, 80);

        // 80 ms into the hide: scale 1 - 0.8^3 = 0.488, box opacity 1 - 2 * 0.3 = 0.4.
        HudScanNodeDraw hidden = m.Evaluate(a);
        m.Appear(a);
        HudScanNodeDraw d = m.Evaluate(a);
        check(Near(hidden.Scale, 0.488f) && Near(hidden.BoxAlpha, 0.4f) && Near(d.Scale, hidden.Scale, 1e-4f) && Near(d.BoxAlpha, hidden.BoxAlpha, 1e-4f) && d.Active,
            $"SN2 ScanNodeMotion: an appear during a hide must continue from the scale (0.488) and opacity (0.4) it reached, got {Show(d)} after {Show(hidden)}.");
        check(d.TextPhase == HudScanTextPhase.None && d.TagAlpha == 0f, "SN2 ScanNodeMotion: an appear during a hide must empty the tag until its +50 ms, got " + Show(d));

        // Frame by frame (16.7 ms): the scale never falls, never moves more than a first grow's frame (0.334), reaches 1
        // by +150 ms, and the opacity is 0.7 at +25 ms and 1 at +50 ms.
        float prev = d.Scale;
        float maxStep = 0f;
        bool monotone = true;
        for (int f = 1; f * 16.7f <= 300f; f++)
        {
            HudScanNodeDraw e = m.Evaluate(a + f * 0.0167f);
            maxStep = Math.Max(maxStep, e.Scale - prev);
            monotone &= e.Scale >= prev - 1e-5f;
            prev = e.Scale;
        }

        check(monotone && maxStep <= 0.34f && Near(prev, 1f), $"SN2 ScanNodeMotion: a grow resumed mid-hide must rise smoothly to 1 (largest frame step {maxStep:0.###}, ended {prev:0.###}).");
        check(Near(m.Evaluate(At(a, 25)).BoxAlpha, 0.7f) && Near(m.Evaluate(At(a, 50)).BoxAlpha, 1f),
            "SN2 ScanNodeMotion: a grow resumed mid-hide must lift the opacity from 0.4 to 1 over 50 ms (0.7 at +25 ms).");

        // The decode restarts with the new grow.
        HudScanNodeDraw t49 = m.Evaluate(At(a, 49));
        HudScanNodeDraw t50 = m.Evaluate(At(a, 50));
        HudScanNodeDraw t250 = m.Evaluate(At(a, 250));
        HudScanNodeDraw t300 = m.Evaluate(At(a, 300));
        check(t49.TextPhase == HudScanTextPhase.None && t50.TextPhase == HudScanTextPhase.Decode && t50.TextStep == 0 && t250.TextStep == 4 && t300.TextPhase == HudScanTextPhase.Settled,
            $"SN2 ScanNodeMotion: the decode must restart with a grow resumed mid-hide, got {Show(t49)} {Show(t50)} {Show(t250)} {Show(t300)}.");
    }

    private static void NodeReplay(Action<bool, string> check)
    {
        HudScanNodeMotion m = Appeared(Start);
        float r = At(Start, 500);
        check(m.Evaluate(r).TextPhase == HudScanTextPhase.Settled, "SN2 ScanNodeMotion: the node must be settled when the replay starts.");
        m.Appear(r);

        // 100 ms shrink exactly like a hide, scrambling, then a grow from 0 at +100 ms with the decode counted from it.
        HudScanNodeDraw d0 = m.Evaluate(r);
        HudScanNodeDraw d40 = m.Evaluate(At(r, 40));
        HudScanNodeDraw d75 = m.Evaluate(At(r, 75));
        HudScanNodeDraw d99 = m.Evaluate(At(r, 99));
        check(d0.Active && Near(d0.Scale, 1f) && d0.TextPhase == HudScanTextPhase.Scramble && d0.BarcodePhase == HudScanBarcodePhase.Swap
            && Near(d40.Scale, 0.936f) && Near(d40.BoxAlpha, 1f) && Near(d75.BoxAlpha, 0.5f) && d99.Active && d99.Scale < 0.06f,
            $"SN2 ScanNodeMotion: a replay must first shrink like a hide, scrambling (+0 {Show(d0)}, +40 {Show(d40)}, +75 {Show(d75)}, +99 {Show(d99)}).");

        HudScanNodeDraw low = m.Evaluate(r + HudScanNodeMotion.HideSeconds);
        check(low.Active && low.Scale == 0f && low.BoxAlpha == 0f && low.TextPhase == HudScanTextPhase.None,
            "SN2 ScanNodeMotion: a replay must stay active and reach scale 0 where the grow starts, got " + Show(low));

        // The grow starts at +100 ms: scale out-cubic over the next 150 ms, the decode counted from the grow.
        float g = r + HudScanNodeMotion.HideSeconds;
        HudScanNodeDraw g75 = m.Evaluate(At(g, 75));
        HudScanNodeDraw g150 = m.Evaluate(At(g, 150));
        check(Near(g75.Scale, 0.875f) && Near(g75.BoxAlpha, 1f) && Near(g150.Scale, 1f), $"SN2 ScanNodeMotion: a replay's grow must start at +100 ms (scale 0.875 at +175 ms, 1 at +250 ms), got {Show(g75)} and {Show(g150)}.");
        check(m.Evaluate(At(g, 49)).TextPhase == HudScanTextPhase.None
            && m.Evaluate(At(g, 50)).TextPhase == HudScanTextPhase.Decode && m.Evaluate(At(g, 50)).TextStep == 0
            && m.Evaluate(At(g, 250)).TextStep == 4 && m.Evaluate(At(g, 300)).TextPhase == HudScanTextPhase.Settled
            && m.Evaluate(At(g, 50)).BarcodePhase == HudScanBarcodePhase.Swap && m.Evaluate(At(g, 200)).BarcodePhase == HudScanBarcodePhase.Own,
            "SN2 ScanNodeMotion: a replay must decode again from 50 ms after its grow starts (Decode 0 at +150 ms, step 4 at +350 ms, Settled at +400 ms).");

        // Frame by frame the scale falls to 0, then rises to 1.
        float prev = 1f;
        bool fall = true, rise = true;
        for (int f = 1; f * 6f <= 100f; f++)
        {
            float s = m.Evaluate(r + f * 0.006f).Scale;
            fall &= s <= prev + 1e-5f;
            prev = s;
        }

        for (int f = 1; f * 6f <= 400f; f++)
        {
            float s = m.Evaluate(At(r, 100) + f * 0.006f).Scale;
            rise &= s >= prev - 1e-5f;
            prev = s;
        }

        check(fall && rise && Near(prev, 1f), "SN2 ScanNodeMotion: a replay's scale must fall to 0 over the shrink and rise to 1 over the grow.");

        // A hide in the middle of the shrink drops the pending grow: the node is gone where the shrink ends.
        HudScanNodeMotion cut = Appeared(Start);
        cut.Appear(r);
        cut.Hide(At(r, 40));
        check(!cut.Evaluate(At(r, 100) + 0.001f).Active && !cut.Evaluate(At(r, 250)).Active && cut.Evaluate(At(r, 99)).Active,
            "SN2 ScanNodeMotion: a hide during a replay's shrink must end the node at the shrink's end instead of regrowing.");

        // An appear during a replay's shrink grows from the scale it had reached (the node is hiding, not showing).
        HudScanNodeMotion twice = Appeared(Start);
        twice.Appear(r);
        HudScanNodeDraw mid = twice.Evaluate(At(r, 60));
        twice.Appear(At(r, 60));
        check(Near(twice.Evaluate(At(r, 60)).Scale, mid.Scale, 1e-4f) && twice.Evaluate(At(r, 60)).Scale < 0.9f,
            "SN2 ScanNodeMotion: an appear in the middle of a replay's shrink must continue from the scale it reached, not replay again.");
    }

    // An appear during each phase of a grow replays: the shrink starts from the scale the box had reached and the grow
    // starts 100 ms later from 0 with the decode counted from it. At +25 ms the scale is 1 - (5/6)^3 = 0.4213, the box
    // opacity 0.5 and the tag not started (alpha 0); at +150 ms (box settled, tag decoding) and at +400 ms (settled) both
    // are 1 and the tag alpha is 1. The shrink scales by 1 - u^3 (0.936 at +40 ms), holds the box opacity to +50 ms and
    // halves it at +75 ms, and fades the tag linearly (0.6 at +40 ms); the grow's own clock then reads None at +40 ms,
    // Decode 0 at +60 ms, Decode 4 at +260 ms and Settled at +310 ms (barcode Swap 0 at +60 ms, Own at +210 ms).
    private static void NodeReplayDuringGrow(Action<bool, string> check)
    {
        foreach (var phase in new[] { (Ms: 25, Scale: 0.4213f, Alpha: 0.5f, Tag: 0f, Name: "while the box still grows and the text has not started"), (Ms: 150, Scale: 1f, Alpha: 1f, Tag: 1f, Name: "while the settled box's tag decodes"), (Ms: 400, Scale: 1f, Alpha: 1f, Tag: 1f, Name: "once settled") })
        {
            string at = $"SN2 ScanNodeMotion: an appear {phase.Name} (+{phase.Ms} ms)";
            HudScanNodeMotion m = Appeared(Start);
            float r = At(Start, phase.Ms);
            m.Appear(r);

            HudScanNodeDraw d0 = m.Evaluate(r);
            HudScanNodeDraw d40 = m.Evaluate(At(r, 40));
            HudScanNodeDraw d75 = m.Evaluate(At(r, 75));
            HudScanNodeDraw d99 = m.Evaluate(At(r, 99));
            check(d0.Active && Near(d0.Scale, phase.Scale) && Near(d0.BoxAlpha, phase.Alpha) && Near(d0.TagAlpha, phase.Tag)
                && d0.TextPhase == HudScanTextPhase.Scramble && d0.TextStep == 0 && d0.BarcodePhase == HudScanBarcodePhase.Swap
                && Near(d40.Scale, phase.Scale * 0.936f) && Near(d40.BoxAlpha, phase.Alpha) && Near(d40.TagAlpha, phase.Tag * 0.6f)
                && Near(d75.BoxAlpha, phase.Alpha * 0.5f) && Near(d75.TagAlpha, phase.Tag * 0.25f) && d75.TextStep == 1
                && d99.Active && d99.Scale < phase.Scale * 0.03f,
                $"{at} must shrink for 100 ms from scale {phase.Scale}, box opacity {phase.Alpha} and tag alpha {phase.Tag}, scrambling (+0 {Show(d0)}, +40 {Show(d40)}, +75 {Show(d75)}, +99 {Show(d99)}).");

            float g = At(r, 100);
            HudScanNodeDraw low = m.Evaluate(g);
            HudScanNodeDraw g75 = m.Evaluate(At(g, 75));
            HudScanNodeDraw g150 = m.Evaluate(At(g, 150));
            check(low.Active && low.Scale == 0f && low.BoxAlpha == 0f && low.TextPhase == HudScanTextPhase.None && low.TagAlpha == 0f
                && Near(g75.Scale, 0.875f) && Near(g75.BoxAlpha, 1f) && Near(g150.Scale, 1f),
                $"{at} must then grow from scale 0 (0.875 at +75 ms of the grow, 1 at +150 ms), got {Show(low)}, {Show(g75)} and {Show(g150)}.");

            HudScanNodeDraw t40 = m.Evaluate(At(g, 40));
            HudScanNodeDraw t60 = m.Evaluate(At(g, 60));
            HudScanNodeDraw t260 = m.Evaluate(At(g, 260));
            HudScanNodeDraw t310 = m.Evaluate(At(g, 310));
            HudScanNodeDraw b210 = m.Evaluate(At(g, 210));
            check(t40.TextPhase == HudScanTextPhase.None && t60.TextPhase == HudScanTextPhase.Decode && t60.TextStep == 0 && t60.BarcodePhase == HudScanBarcodePhase.Swap && t60.BarcodeStep == 0
                && t260.TextPhase == HudScanTextPhase.Decode && t260.TextStep == 4 && t310.TextPhase == HudScanTextPhase.Settled && b210.BarcodePhase == HudScanBarcodePhase.Own,
                $"{at} must restart the decode with the grow (None at +40 ms, Decode 0 at +60 ms, Decode 4 at +260 ms, Settled at +310 ms), got {Show(t40)} {Show(t60)} {Show(t260)} {Show(t310)}.");
        }
    }

    private static void NodeIsPure(Action<bool, string> check)
    {
        // One Evaluate at +400 ms equals the frame-stepped evaluations that led there, for a plain grow and for a
        // replay and hide sequence recorded at the same times.
        HudScanNodeMotion stepped = Appeared(Start);
        for (int f = 1; f * 0.0167f < 0.4f; f++)
            stepped.Evaluate(Start + f * 0.0167f);
        HudScanNodeDraw s = stepped.Evaluate(At(Start, 400));
        HudScanNodeDraw o = Appeared(Start).Evaluate(At(Start, 400));
        check(Same(s, o) && s.TextPhase == HudScanTextPhase.Settled && s.Scale == 1f,
            $"SN2 ScanNodeMotion: one Evaluate at +400 ms must equal frame-stepped evaluation, got {Show(o)} against {Show(s)}.");

        HudScanNodeMotion a = Appeared(Start);
        HudScanNodeMotion b = Appeared(Start);
        a.Appear(At(Start, 300));
        b.Appear(At(Start, 300));
        a.Hide(At(Start, 520));
        b.Hide(At(Start, 520));
        for (int f = 1; f * 0.0167f < 0.62f; f++)
            a.Evaluate(Start + f * 0.0167f);
        check(Same(a.Evaluate(At(Start, 450)), b.Evaluate(At(Start, 450))) && Same(a.Evaluate(At(Start, 560)), b.Evaluate(At(Start, 560)))
            && Same(a.Evaluate(At(Start, 700)), b.Evaluate(At(Start, 700))) && !b.Evaluate(At(Start, 700)).Active,
            "SN2 ScanNodeMotion: evaluating frame by frame must not change what a later Evaluate returns for a replay and a hide.");
    }

    private static void NodeCut(Action<bool, string> check)
    {
        HudScanNodeMotion m = Appeared(Start);
        m.Cut();
        check(!m.Evaluate(At(Start, 400)).Active, "SN2 ScanNodeMotion: Cut on a settled node must leave it inactive at once.");

        HudScanNodeMotion hiding = Appeared(Start);
        float h = At(Start, 400);
        hiding.Hide(h);
        hiding.Cut();
        check(!hiding.Evaluate(At(h, 30)).Active, "SN2 ScanNodeMotion: Cut during a hide must leave it inactive at once.");

        HudScanNodeMotion replay = Appeared(Start);
        replay.Appear(h);
        replay.Cut();
        check(!replay.Evaluate(At(h, 30)).Active && !replay.Evaluate(At(h, 200)).Active, "SN2 ScanNodeMotion: Cut during a replay must leave it inactive and drop the pending grow.");

        float c = At(h, 600);
        m.Appear(c);
        HudScanNodeDraw regrown = m.Evaluate(c);
        check(regrown.Active && regrown.Scale == 0f && regrown.BoxAlpha == 0f, "SN2 ScanNodeMotion: an appear after a Cut must grow from scale 0, got " + Show(regrown));
    }
}
