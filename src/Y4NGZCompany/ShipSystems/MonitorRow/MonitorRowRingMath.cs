using System;
using System.Text;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    internal enum MonitorRowScrollDirection
    {
        LeftToRight = 0,
        RightToLeft = 1
    }

    /// <summary>
    /// Orbit pages. The values keep the gaps left by the retired
    /// <c>Clearance</c> (1) and <c>Route</c> (2) members rather than being
    /// renumbered: nothing gains from compacting them, and an install that
    /// stored a raw integer somewhere cannot be silently re-pointed at a
    /// different page by the renumbering.
    /// </summary>
    [Flags]
    internal enum MonitorRowOrbitContent
    {
        None = 0,
        Crew = 4,

        /// <summary>Quotas completed, moons visited, credits and scrap.</summary>
        Save = 8
    }

    /// <summary>
    /// Surface pages. <c>Operations</c> (1), <c>BatteryAlert</c> (2) and
    /// <c>Escalation</c> (4) went with the pages Company#367 deleted; what they
    /// used to say is now said by the alert belts, which are selected by
    /// <see cref="MonitorRowBelts"/> instead.
    /// </summary>
    [Flags]
    internal enum MonitorRowLandedContent
    {
        None = 0,
        Crew = 8
    }

    /// <summary>
    /// Which alert belts may take the row. Separate from the page settings
    /// because a belt is not a page: it interrupts the rotation rather than
    /// joining it, so wanting the crew page says nothing about wanting DANGER.
    /// </summary>
    [Flags]
    internal enum MonitorRowBelts
    {
        None = 0,
        Objective = 1,
        Danger = 2,
        Escalation = 4,
        Seraphim = 8
    }

    internal readonly struct MonitorRowCopySegment
    {
        internal MonitorRowCopySegment(int sourceX, int destinationX, int width)
        {
            SourceX = sourceX;
            DestinationX = destinationX;
            Width = width;
        }

        internal int SourceX { get; }
        internal int DestinationX { get; }
        internal int Width { get; }
    }

    /// <summary>
    /// One physical screen's horizontal pixel range inside a full-row page. The
    /// range is measured from real wall position, so the pixels between two
    /// slots are exactly the pixels hidden behind a bezel.
    /// </summary>
    internal readonly struct MonitorRowFaceSlot
    {
        internal MonitorRowFaceSlot(int x, int width)
        {
            X = x;
            Width = width;
        }

        internal int X { get; }
        internal int Width { get; }
        internal int Right => X + Width;
    }

    /// <summary>
    /// The horizontal extent of the page outline. The outline is one banner
    /// across the whole row rather than a box per screen, so it deliberately
    /// crosses the pixels between two slots: those are exactly the pixels a
    /// bezel hides, which is what leaves the physical bezels as the only thing
    /// that interrupts it.
    /// </summary>
    internal readonly struct MonitorRowFrameSpan
    {
        internal MonitorRowFrameSpan(int x, int width)
        {
            X = x;
            Width = width;
        }

        internal int X { get; }
        internal int Width { get; }
        internal int Right => X + Width;
    }

    /// <summary>
    /// A belt's place in its own travel, kept across an interruption. The tile
    /// origin matters as much as the position: re-tiling from the position
    /// instead would put a tile boundary exactly at the window's left edge, so
    /// the composition would restart rather than continue, which is the visible
    /// difference between suppressing a belt and cancelling it.
    /// </summary>
    internal readonly struct MonitorRowBeltTravel
    {
        internal MonitorRowBeltTravel(int origin, float position)
        {
            Origin = origin;
            Position = position;
        }

        internal int Origin { get; }
        internal float Position { get; }

        /// <summary>A negative origin means the belt has never run.</summary>
        internal bool HasTravel => Origin >= 0;

        internal static MonitorRowBeltTravel None => new MonitorRowBeltTravel(-1, 0f);
    }

    /// <summary>
    /// The repeating unit of a belt's hazard ribbon. Its period has to divide
    /// the belt tile exactly or the ribbon steps at every seam between two
    /// tiles, so a requested stripe and gap are snapped onto a divisor rather
    /// than used as given.
    /// </summary>
    internal readonly struct MonitorRowHazardBand
    {
        internal MonitorRowHazardBand(int period, int stripePixels)
        {
            Period = period;
            StripePixels = stripePixels;
        }

        internal int Period { get; }
        internal int StripePixels { get; }
        internal int GapPixels => Period - StripePixels;
    }

    /// <summary>Pure arithmetic for the page ring; kept Unity-free for regression tests.</summary>
    internal static class MonitorRowRingMath
    {
        internal static float Wrap01(float value)
        {
            value -= (float)Math.Floor(value);
            return value < 0f ? value + 1f : value;
        }

        internal static int WrapIndex(int value, int ringWidth)
        {
            ringWidth = Math.Max(1, ringWidth);
            value %= ringWidth;
            return value < 0 ? value + ringWidth : value;
        }

        /// <summary>
        /// Maps each physical face onto the page it is sampled from. A face
        /// occupying <c>[min,max]</c> of a row starting at <c>rowMin</c> and
        /// spanning <c>rowSpan</c> covers the proportional pixel range of a
        /// page that is exactly one visible row wide. Content laid out inside
        /// these slots can never be bisected by a bezel while the page is
        /// aligned.
        /// </summary>
        internal static MonitorRowFaceSlot[] ComputeFaceSlots(
            float rowMin,
            float rowSpan,
            float[] faceMin,
            float[] faceMax,
            int visibleWidth)
        {
            if (faceMin == null || faceMax == null || faceMin.Length == 0 ||
                faceMin.Length != faceMax.Length || rowSpan <= 0f || visibleWidth <= 0)
            {
                return Array.Empty<MonitorRowFaceSlot>();
            }

            MonitorRowFaceSlot[] slots = new MonitorRowFaceSlot[faceMin.Length];
            for (int i = 0; i < faceMin.Length; i++)
            {
                int left = ToPageX(faceMin[i], rowMin, rowSpan, visibleWidth);
                int right = ToPageX(faceMax[i], rowMin, rowSpan, visibleWidth);
                if (right <= left)
                    right = Math.Min(visibleWidth, left + 1);
                slots[i] = new MonitorRowFaceSlot(left, right - left);
            }
            return slots;
        }

        private static int ToPageX(float wallRight, float rowMin, float rowSpan, int visibleWidth)
        {
            float normalized = (wallRight - rowMin) / rowSpan;
            if (normalized < 0f) normalized = 0f;
            if (normalized > 1f) normalized = 1f;
            int pixel = (int)Math.Round(normalized * visibleWidth);
            if (pixel < 0) pixel = 0;
            if (pixel > visibleWidth) pixel = visibleWidth;
            return pixel;
        }

        /// <summary>
        /// The outline runs from the first screen's left edge to the last
        /// screen's right edge, in one piece. A page with no measured slots
        /// falls back to the whole page rather than losing its outline.
        /// </summary>
        internal static MonitorRowFrameSpan ComputeRowFrame(
            MonitorRowFaceSlot[] slots,
            int pageWidth)
        {
            pageWidth = Math.Max(1, pageWidth);
            if (slots == null || slots.Length == 0)
                return new MonitorRowFrameSpan(0, pageWidth);

            int left = slots[0].X;
            int right = slots[0].Right;
            for (int i = 1; i < slots.Length; i++)
            {
                if (slots[i].X < left) left = slots[i].X;
                if (slots[i].Right > right) right = slots[i].Right;
            }

            if (left < 0) left = 0;
            if (right > pageWidth) right = pageWidth;
            if (right <= left)
                return new MonitorRowFrameSpan(0, pageWidth);
            return new MonitorRowFrameSpan(left, right - left);
        }

        /// <summary>
        /// Stable identity for a slot layout. Cached page textures are only
        /// valid for the topology they were laid out against, so this belongs
        /// in every page cache key.
        /// </summary>
        internal static string DescribeSlots(MonitorRowFaceSlot[] slots)
        {
            if (slots == null || slots.Length == 0)
                return "none";

            StringBuilder builder = new StringBuilder(slots.Length * 8);
            for (int i = 0; i < slots.Length; i++)
            {
                if (i > 0) builder.Append(',');
                builder.Append(slots[i].X).Append(':').Append(slots[i].Width);
            }
            return builder.ToString();
        }

        /// <summary>
        /// Where the next page is written so that one sweep of exactly one row
        /// width lands on it. Left-to-right travel moves content rightward,
        /// which walks the sampled window backwards through ring space, so the
        /// incoming page is stored immediately before the current one.
        /// </summary>
        internal static int ComputePageWriteStart(
            int ringWidth,
            int visibleWidth,
            int currentPageStart,
            MonitorRowScrollDirection direction)
        {
            int delta = direction == MonitorRowScrollDirection.LeftToRight
                ? -Math.Max(1, visibleWidth)
                : Math.Max(1, visibleWidth);
            return WrapIndex(currentPageStart + delta, ringWidth);
        }

        internal static float PageOffset(int ringWidth, int pageStart)
        {
            return Wrap01(pageStart / (float)Math.Max(1, ringWidth));
        }

        /// <summary>Symmetric ease so a sweep starts and settles softly.</summary>
        internal static float EaseInOut(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Offset partway through a sweep. Interpolation happens in ring pixels
        /// and wraps once at the end, so a sweep that crosses the ring seam
        /// still lands exactly on the destination page.
        /// </summary>
        internal static float SweepOffset(
            int ringWidth,
            int fromPageStart,
            int visibleWidth,
            MonitorRowScrollDirection direction,
            float normalizedTime)
        {
            float eased = EaseInOut(normalizedTime);
            float travelled = eased * Math.Max(1, visibleWidth);
            float pixels = direction == MonitorRowScrollDirection.LeftToRight
                ? fromPageStart - travelled
                : fromPageStart + travelled;
            return Wrap01(pixels / Math.Max(1, ringWidth));
        }

        /// <summary>
        /// The widest composition that still tiles the ring a whole number of
        /// times. A belt built on this width has no seam anywhere in ring
        /// space, which is what lets the wipe loop on UV offset alone instead
        /// of being repainted, and what lets it be cut at touchdown on any
        /// frame without landing mid-cycle.
        /// </summary>
        internal static int ComputeBeltTileWidth(int ringWidth, int maxTileWidth)
        {
            ringWidth = Math.Max(1, ringWidth);
            if (maxTileWidth >= ringWidth)
                return ringWidth;
            if (maxTileWidth < 1)
                return 0;

            for (int candidate = maxTileWidth; candidate >= 1; candidate--)
            {
                if (ringWidth % candidate == 0)
                    return candidate;
            }
            return 0;
        }

        /// <summary>
        /// Where each copy of the belt composition is written. The grid is
        /// phase-locked to the page the row swept onto, so the first tile lands
        /// exactly over the page already on screen and the handover from the
        /// entry sweep into the running belt shows nothing.
        /// </summary>
        internal static int[] ComputeBeltTileStarts(int ringWidth, int tileWidth, int originX)
        {
            ringWidth = Math.Max(1, ringWidth);
            if (tileWidth <= 0 || ringWidth % tileWidth != 0)
                return Array.Empty<int>();

            int count = ringWidth / tileWidth;
            int[] starts = new int[count];
            for (int i = 0; i < count; i++)
                starts[i] = WrapIndex(originX + i * tileWidth, ringWidth);
            return starts;
        }

        /// <summary>
        /// Advances the belt by a distance in ring pixels. Left-to-right travel
        /// moves content rightward, which walks the sampled window backwards
        /// through ring space: the same mapping a page sweep uses.
        /// </summary>
        internal static float AdvanceBeltPosition(
            float position,
            int ringWidth,
            MonitorRowScrollDirection direction,
            float pixels)
        {
            ringWidth = Math.Max(1, ringWidth);
            float moved = direction == MonitorRowScrollDirection.LeftToRight
                ? position - pixels
                : position + pixels;
            moved %= ringWidth;
            return moved < 0f ? moved + ringWidth : moved;
        }

        /// <summary>
        /// Whole periods of its own composition a belt has travelled. A pass is
        /// the unit an alert belt is handed the row for, because after exactly
        /// one period the tile grid is back where it started: the belt can be
        /// swept off on that frame from the same pixels the entry sweep arrived
        /// on, so the crew see the message once rather than being cut off
        /// mid-word by whatever length the caller happened to pick.
        /// </summary>
        internal static int CompletedBeltPasses(float travelledPixels, int tileWidth)
        {
            if (tileWidth <= 0 || travelledPixels <= 0f)
                return 0;
            return (int)(travelledPixels / tileWidth);
        }

        /// <summary>
        /// Packs a colour into the belt cache key. Colour is part of a belt's
        /// identity, not a detail of it: the objective, DANGER and escalation
        /// belts can carry the same headline and differ only by ribbon, and a
        /// key that ignored colour would silently hand one belt's texture to
        /// another.
        /// </summary>
        internal static uint PackRgba(byte r, byte g, byte b, byte a)
        {
            return ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | a;
        }

        /// <summary>
        /// Cache identity for one belt composition. Every parameter that
        /// changes a pixel is in here, because two belts sharing a key share a
        /// texture.
        /// </summary>
        internal static string DescribeBelt(
            string headline,
            int width,
            uint ribbonStripeRgba,
            uint ribbonGapRgba,
            uint headlineRgba,
            MonitorRowHazardBand band)
        {
            StringBuilder builder = new StringBuilder(80);
            builder.Append("wipe|").Append(headline ?? string.Empty);
            builder.Append('|').Append(width);
            builder.Append('|').Append(ribbonStripeRgba.ToString("x8"));
            builder.Append('|').Append(ribbonGapRgba.ToString("x8"));
            builder.Append('|').Append(headlineRgba.ToString("x8"));
            builder.Append('|').Append(band.StripePixels).Append(':').Append(band.GapPixels);
            return builder.ToString();
        }

        /// <summary>
        /// Snaps a requested stripe and gap onto a period that divides the belt
        /// tile, preferring the nearest divisor at or below the request so a
        /// ribbon never grows coarser than asked for by more than one step. The
        /// stripe keeps its proportion of the band.
        /// </summary>
        internal static MonitorRowHazardBand ResolveHazardBand(
            int stripePixels,
            int gapPixels,
            int tileWidth)
        {
            const int minimumPeriod = 4;
            tileWidth = Math.Max(1, tileWidth);
            stripePixels = Math.Max(1, stripePixels);
            gapPixels = Math.Max(1, gapPixels);
            int requested = stripePixels + gapPixels;

            int period = 0;
            for (int candidate = Math.Min(requested, tileWidth); candidate >= minimumPeriod; candidate--)
            {
                if (tileWidth % candidate == 0)
                {
                    period = candidate;
                    break;
                }
            }
            if (period == 0)
            {
                for (int candidate = requested + 1; candidate <= tileWidth; candidate++)
                {
                    if (tileWidth % candidate == 0)
                    {
                        period = candidate;
                        break;
                    }
                }
            }
            if (period == 0)
                period = tileWidth;

            int stripe = (int)Math.Round(period * (stripePixels / (double)requested));
            if (stripe < 1) stripe = 1;
            if (stripe > period - 1) stripe = Math.Max(1, period - 1);
            return new MonitorRowHazardBand(period, stripe);
        }

        internal static MonitorRowCopySegment[] SplitWrite(int ringWidth, int destinationX, int width)
        {
            ringWidth = Math.Max(1, ringWidth);
            width = Math.Max(0, Math.Min(width, ringWidth));
            destinationX = WrapIndex(destinationX, ringWidth);
            if (width == 0)
                return Array.Empty<MonitorRowCopySegment>();

            int firstWidth = Math.Min(width, ringWidth - destinationX);
            if (firstWidth == width)
                return new[] { new MonitorRowCopySegment(0, destinationX, width) };

            return new[]
            {
                new MonitorRowCopySegment(0, destinationX, firstWidth),
                new MonitorRowCopySegment(firstWidth, 0, width - firstWidth)
            };
        }
    }
}
