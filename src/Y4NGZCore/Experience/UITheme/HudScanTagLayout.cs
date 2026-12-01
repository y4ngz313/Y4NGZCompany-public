using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Where each scan tag goes (#2066 S3, the mock's scan.py place_tags): above its box's top-left corner; if that
    /// hits a placed tag or another item's box, outside-left at the box's top edge, then outside-right; if all three
    /// hit, the first spot raised above the placed tags it overlaps. Every tag, its tick included, ends 4 px inside the
    /// screen. A tag keeps the spot it took last call while it is still clear there, so boxes that jitter do not flip it;
    /// a tag that took spot 2 or 3 goes back to spot 1 as soon as spot 1 is clear with the margin 4 px wider, so a tag
    /// pushed aside by a passing blocker returns. The raised spot is never kept, and <see cref="Forget"/> drops an
    /// item's kept spot. Tags are placed in the caller's order (nearest first), so the nearest item gets the first
    /// choice. Coordinates are the Scan root's (y up); every gap is in screen pixels and converts with <c>pixel</c>
    /// (root units per screen pixel). Sized at construction: a call allocates nothing. Engine-free apart from
    /// <see cref="Rect"/> and <see cref="Vector2"/>.
    /// </summary>
    internal sealed class HudScanTagLayout
    {
        /// <summary>Sixteen nodes and four pins.</summary>
        internal const int Capacity = 20;

        // Pixels, from the mock: the tick's lead (2 + 5), which every tag rect covers on its left, and the gap above
        // the box; outside-left's gap and its drop from the top edge; outside-right's gap (10 + the lead); the margin
        // around a placed tag; the screen inset.
        private const float LeadPx = 7f;
        private const float AbovePx = 6f;
        private const float LeftGapPx = 10f;
        private const float EdgeDropPx = 2f;
        private const float RightGapPx = 17f;
        private const float MarginPx = 8f;
        private const float InsetPx = 4f;
        private const float ReturnPx = 4f;
        private const int Spots = 3;

        private readonly Rect[] _box = new Rect[Capacity];
        private readonly bool[] _hasBox = new bool[Capacity];
        private readonly Vector2[] _size = new Vector2[Capacity];
        private readonly Vector2[] _topLeft = new Vector2[Capacity];

        // The spot each item's tag took last call (1..3), 0 for none or the raised spot; and the rect it took this call.
        private readonly byte[] _spot = new byte[Capacity];
        private readonly Rect[] _placed = new Rect[Capacity];

        /// <summary>
        /// Gives item <paramref name="item"/> (0..<see cref="Capacity"/> - 1) its final box and its tag's text size (the
        /// tick's 7 px lead on the left is added here). An item without a box (a pin) passes <paramref name="hasBox"/>
        /// false and a zero-size rect on its point: its tag is placed against that point and it blocks no other tag.
        /// </summary>
        internal void Set(int item, Rect box, bool hasBox, Vector2 tagSize)
        {
            _box[item] = box;
            _hasBox[item] = hasBox;
            _size[item] = tagSize;
        }

        /// <summary>The top-left of item <paramref name="item"/>'s tag from the last <see cref="Place"/> that listed it.</summary>
        internal Vector2 TopLeft(int item) => _topLeft[item];

        /// <summary>Drops item <paramref name="item"/>'s kept spot (its node starts over), so its next placing tries spot 1 first.</summary>
        internal void Forget(int item) => _spot[item] = 0;

        /// <summary>
        /// Places the tags of the items in <c>order[0..count)</c>, in that order, inside <paramref name="screen"/>.
        /// Only listed items take part: an unlisted item blocks nothing.
        /// </summary>
        internal void Place(int[] order, int count, Rect screen, float pixel)
        {
            float lead = LeadPx * pixel;
            float margin = MarginPx * pixel;
            float returnMargin = (MarginPx + ReturnPx) * pixel;

            for (int n = 0; n < count; n++)
            {
                int item = order[n];
                Rect r = default;
                int used = 0;

                // A tag that took spot 2 or 3 returns to spot 1 once it is clear there by ReturnPx more than the margin,
                // so a transient blocker does not push it aside for good; then the spot kept from last time, so a box
                // jittering a pixel around a margin does not flip it between spots.
                int kept = _spot[item];
                if (kept > 1)
                {
                    r = Candidate(1, item, screen, pixel);
                    if (!Blocked(r, order, n, count, item, returnMargin))
                        used = 1;
                }

                if (used == 0 && kept != 0)
                {
                    r = Candidate(kept, item, screen, pixel);
                    if (!Blocked(r, order, n, count, item, margin))
                        used = kept;
                }

                for (int spot = 1; used == 0 && spot <= Spots; spot++)
                {
                    r = Candidate(spot, item, screen, pixel);
                    if (!Blocked(r, order, n, count, item, margin))
                        used = spot;
                }

                if (used == 0)
                {
                    Rect first = Candidate(1, item, screen, pixel);
                    r = Raised(new Rect(first.xMin, _box[item].yMax + AbovePx * pixel, first.width, first.height), order, n, margin, screen, pixel);
                }

                // The raised spot is not kept: it is chosen again from the order every call.
                _spot[item] = (byte)used;
                _placed[item] = r;
                _topLeft[item] = new Vector2(r.xMin + lead, r.yMax);
            }
        }

        // Spot 1 above the box's top-left corner, 2 outside-left, 3 outside-right: each the text's left and top edge,
        // clamped before it is tried.
        private Rect Candidate(int spot, int item, Rect screen, float pixel)
        {
            Rect box = _box[item];
            float w = _size[item].x;
            float h = _size[item].y;
            float top = box.yMax - EdgeDropPx * pixel;
            switch (spot)
            {
                case 1:
                    return Clamped(box.xMin + LeadPx * pixel, box.yMax + AbovePx * pixel + h, w, h, screen, pixel);
                case 2:
                    return Clamped(box.xMin - LeftGapPx * pixel - w, top, w, h, screen, pixel);
                default:
                    return Clamped(box.xMax + RightGapPx * pixel, top, w, h, screen, pixel);
            }
        }

        // The tag whose text starts at left, with its top edge at top, moved to lie 4 px inside the screen (the screen's
        // top edge wins in a screen too short for it, its left edge in one too narrow). The rect returned also covers
        // the tick's lead on the left, so the tick stays inside the screen and counts in every overlap test.
        private static Rect Clamped(float left, float top, float w, float h, Rect screen, float pixel)
        {
            float inset = InsetPx * pixel;
            float lead = LeadPx * pixel;
            float x = System.Math.Max(screen.xMin + inset + lead, System.Math.Min(screen.xMax - inset - w, left));
            float y = System.Math.Min(screen.yMax - inset, System.Math.Max(screen.yMin + inset + h, top));
            return new Rect(x - lead, y - h, w + lead, h);
        }

        // True when r overlaps a tag placed before position n grown by the margin, or the box of any other listed item.
        private bool Blocked(Rect r, int[] order, int n, int count, int self, float margin)
        {
            for (int i = 0; i < n; i++)
            {
                if (Overlaps(r, _placed[order[i]], margin))
                    return true;
            }

            for (int i = 0; i < count; i++)
            {
                int other = order[i];
                if (other != self && _hasBox[other] && Overlaps(r, _box[other], 0f))
                    return true;
            }

            return false;
        }

        // Raises r above the lowest placed tag it overlaps (the margin clear of it) until it is clear; each pass clears
        // one placed tag for good, so the passes are bounded by the tags placed. The screen clamp comes last.
        private Rect Raised(Rect r, int[] order, int n, float margin, Rect screen, float pixel)
        {
            for (int pass = 0; pass < n; pass++)
            {
                bool hit = false;
                float lowest = 0f;
                float hitTop = 0f;
                for (int i = 0; i < n; i++)
                {
                    Rect p = _placed[order[i]];
                    if (!Overlaps(r, p, margin))
                        continue;

                    if (!hit || p.yMin < lowest)
                    {
                        lowest = p.yMin;
                        hitTop = p.yMax;
                    }

                    hit = true;
                }

                if (!hit)
                    break;

                r = new Rect(r.xMin, hitTop + margin, r.width, r.height);
            }

            return Clamped(r.xMin + LeadPx * pixel, r.yMax, r.width - LeadPx * pixel, r.height, screen, pixel);
        }

        // Rectangles that only touch do not overlap; the margin grows b on every side.
        private static bool Overlaps(Rect a, Rect b, float pad) =>
            !(a.xMax + pad <= b.xMin || b.xMax + pad <= a.xMin || a.yMax + pad <= b.yMin || b.yMax + pad <= a.yMin);
    }
}
