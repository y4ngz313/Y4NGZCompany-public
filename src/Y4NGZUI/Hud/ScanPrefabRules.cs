using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S10): the Scan prefab reader's engine-free rules, so ScanRendererRegression runs the real
    /// numbers. Every point is in the Scan prefab root's units relative to its centre (the crosshair). A node's box
    /// projects its bounds corners exactly as vanilla projects a node
    /// (<c>HUDManager.UpdateScanNodes</c>: the gameplay camera's viewport point, mapped through the corners
    /// of <c>playerScreenRectTransform</c>), so it lands in the stock label's frame. The total reads
    /// <c>TOTAL $79</c>, or with the sweep reveal <c>TOTAL $412 · 6 ITEMS</c> (#1523 K1), plus the sweep's timing and
    /// the quota bar's fraction.
    /// <para>#1523 (K2): the threat tag's rules (an enemy tag's corners, pulse and <c>UNKNOWN ENTITY</c> header) and
    /// the hold-to-pin marker's placement.</para>
    /// <para>#2066 (S3): the node box's rules: the projected box's screen extent (<see cref="ScreenBox"/>), its clamp to
    /// 40..720 px and its clip to the screen and the hotbar lane (<see cref="ClampBox"/>), the renderer filter and join of
    /// the bounds source, the scrap count of vanilla's total, and the tag's header, stack and second-line texts.</para>
    /// </summary>
    internal static class ScanPrefabRules
    {
        /// <summary>The corners of an object's bounds box.</summary>
        internal const int BoundsCorners = 8;

        /// <summary>#1523 (K1): how long the sweep ring takes from the crosshair to past the far corner.</summary>
        internal const float SweepSeconds = 0.6f;

        /// <summary>
        /// #1523 (K1): the distance, in meters from the eye, at which a node appears as the sweep ends. Vanilla's sphere
        /// cast starts 20 m ahead of the eye with a 20 m radius and travels 80 m, so it reaches about 120 m
        /// (<c>HUDManager.AssignNewNodes</c>: <c>Physics.SphereCastNonAlloc(new Ray(eye + forward * 20f, forward), 20f,
        /// scanNodesHit, 80f, 4194304)</c>), but scrap only registers inside its node's <c>ScanNodeProperties.maxRange</c>
        /// (<c>MeetsScanNodeRequirements</c>; 13 m on the repo's own scrap nodes, vanilla's serialized item values not
        /// read), so the full cast reach would squeeze scrap into the sweep's first 0.1 s.
        /// 20 m spreads a room's scrap over the sweep; anything past 20 m appears as the ring ends.
        /// </summary>
        internal const float SweepRange = 20f;

        private const string Separator = " \u00B7 ";

        /// <summary>#2066 (S3): the smallest side a node's box keeps, in screen pixels.</summary>
        internal const float BoxMinPixels = 40f;

        /// <summary>#2066 (S3): the largest side a node's box keeps, in screen pixels.</summary>
        internal const float BoxMaxPixels = 720f;

        /// <summary>#2066 (S3): how far inside the player screen's edge a box is kept, in screen pixels.</summary>
        internal const float BoxInsetPixels = 8f;

        /// <summary>
        /// #2066 (S3): the hotbar lane's height above the Scan root's bottom, in root units: 190 px at 1080p
        /// (the mock's lane line, y 890 of 1080), 190 x 506.25 / 1080 = 89.0625. A box's bottom stays at or above
        /// <c>root bottom + LaneRootUnits</c> (<see cref="ClampBox"/>'s <c>laneY</c>).
        /// </summary>
        internal const float LaneRootUnits = 89.0625f;

        /// <summary>#2066 (S3): the most renderers one node's bounds join keeps (<see cref="KeepLargest"/>).</summary>
        internal const int BoundsKeep = 8;

        /// <summary>#2066 (S3): the longest name a tag header shows whole, in glyphs (<see cref="HeaderText"/>).</summary>
        internal const int HeaderGlyphs = 24;

        /// <summary>#2066 (S3): how many values a scrap stack's line holds (<see cref="ScrapStackText"/>).</summary>
        internal const int StackLineValues = 5;

        /// <summary>
        /// #1523 (K1): seconds after the sweep's start (the first node's arrival after the ping) at which a node
        /// <paramref name="distance"/> meters away appears:
        /// <c>min(distance / SweepRange, 1) * SweepSeconds</c>; an unknown distance (negative or not a number) appears at once.
        /// </summary>
        internal static float SweepDelay(float distance)
        {
            return distance > 0f ? Math.Min(distance / SweepRange, 1f) * SweepSeconds : 0f;
        }

        /// <summary>
        /// Vanilla's viewport-to-screen mapping: <paramref name="screen"/> holds
        /// <c>playerScreenRectTransform</c>'s world corners in frame units, in <c>GetWorldCorners</c> order
        /// (bottom-left, top-left, top-right, bottom-right). Like vanilla's <c>Vector3.Lerp</c> it clamps the
        /// viewport to 0..1, and <paramref name="flip"/> (<c>IngamePlayerSettings.flipCamera</c>) mirrors x.
        /// </summary>
        internal static Vector2 MapViewport(float x, float y, Vector2[] screen, bool flip)
        {
            return MapScreen(Clamp(x, 0f, 1f), Clamp(y, 0f, 1f), screen, flip);
        }

        // The mapping itself, with no clamp: a viewport point off screen lands off the player screen's rect.
        private static Vector2 MapScreen(float tx, float ty, Vector2[] screen, bool flip)
        {
            Vector2 bottomFrom = flip ? screen[3] : screen[0];
            Vector2 bottomTo = flip ? screen[0] : screen[3];
            Vector2 topFrom = flip ? screen[2] : screen[1];
            Vector2 topTo = flip ? screen[1] : screen[2];
            float bottomX = bottomFrom.x + (bottomTo.x - bottomFrom.x) * tx;
            float bottomY = bottomFrom.y + (bottomTo.y - bottomFrom.y) * tx;
            float topX = topFrom.x + (topTo.x - topFrom.x) * tx;
            float topY = topFrom.y + (topTo.y - topFrom.y) * tx;
            return new Vector2(bottomX + (topX - bottomX) * ty, bottomY + (topY - bottomY) * ty);
        }

        /// <summary>
        /// #2066 (S3): the screen extent of the first <paramref name="count"/> <paramref name="viewport"/> corners in
        /// frame units, <paramref name="min"/> and <paramref name="max"/> on both axes. It maps without the 0..1 clamp
        /// vanilla's node point takes, so a box running off screen keeps its real size for <see cref="ClampBox"/>.
        /// False, leaving both at zero, when a corner is at or behind the camera (viewport z &lt;= 0) or not a number,
        /// or an input is missing.
        /// </summary>
        internal static bool ScreenBox(Vector3[] viewport, int count, Vector2[] screen, bool flip, out Vector2 min, out Vector2 max)
        {
            min = default;
            max = default;
            if (viewport == null || screen == null || screen.Length < 4 || count <= 0 || count > viewport.Length)
                return false;

            float minX = float.PositiveInfinity;
            float minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                Vector3 corner = viewport[i];
                if (!(corner.z > 0f) || float.IsNaN(corner.x) || float.IsNaN(corner.y))
                    return false;

                Vector2 mapped = MapScreen(corner.x, corner.y, screen, flip);
                minX = Math.Min(minX, mapped.x);
                minY = Math.Min(minY, mapped.y);
                maxX = Math.Max(maxX, mapped.x);
                maxY = Math.Max(maxY, mapped.y);
            }

            min = new Vector2(minX, minY);
            max = new Vector2(maxX, maxY);
            return true;
        }

        /// <summary>
        /// #2066 (S3): the box a node draws, from its projected <paramref name="min"/> and <paramref name="max"/> (frame
        /// units). Each side is clamped to 40..720 px about the box's centre first (<paramref name="pixel"/> is the
        /// Scan root's units per screen pixel, root height / 1080), then the box is clipped to the player screen's rect
        /// (<paramref name="screenMin"/>, <paramref name="screenMax"/>) inset 8 px and its bottom to
        /// <paramref name="laneY"/>. A side the clip leaves under 40 px is pushed back out to 40 px from the edge that
        /// clipped it, so a box beyond an edge is a 40 px box hugging it.
        /// </summary>
        internal static void ClampBox(Vector2 min, Vector2 max, float pixel, Vector2 screenMin, Vector2 screenMax,
            float laneY, out Vector2 centre, out Vector2 size)
        {
            float minSide = BoxMinPixels * pixel;
            float maxSide = BoxMaxPixels * pixel;
            float inset = BoxInsetPixels * pixel;
            float centreX = (min.x + max.x) * 0.5f;
            float centreY = (min.y + max.y) * 0.5f;
            float halfWidth = Clamp(max.x - min.x, minSide, maxSide) * 0.5f;
            float halfHeight = Clamp(max.y - min.y, minSide, maxSide) * 0.5f;
            float left = centreX - halfWidth;
            float right = centreX + halfWidth;
            float bottom = centreY - halfHeight;
            float top = centreY + halfHeight;
            ClipAxis(ref left, ref right, screenMin.x + inset, screenMax.x - inset, minSide);
            ClipAxis(ref bottom, ref top, Math.Max(screenMin.y + inset, laneY), screenMax.y - inset, minSide);
            centre = new Vector2((left + right) * 0.5f, (bottom + top) * 0.5f);
            size = new Vector2(right - left, top - bottom);
        }

        /// <summary>
        /// #2066 (S3): the box of a node whose projection has no box (a corner behind the camera): 720 px square about
        /// <paramref name="point"/>, clipped as <see cref="ClampBox"/> clips.
        /// </summary>
        internal static void FallbackBox(Vector2 point, float pixel, Vector2 screenMin, Vector2 screenMax, float laneY,
            out Vector2 centre, out Vector2 size)
        {
            float half = BoxMaxPixels * pixel * 0.5f;
            ClampBox(new Vector2(point.x - half, point.y - half), new Vector2(point.x + half, point.y + half),
                pixel, screenMin, screenMax, laneY, out centre, out size);
        }

        // One axis of the clip: into [limitLow, limitHigh], then a side under minSide goes back out to minSide from the
        // limit that clipped it (the low one first when both did).
        private static void ClipAxis(ref float low, ref float high, float limitLow, float limitHigh, float minSide)
        {
            bool clippedLow = low < limitLow;
            bool clippedHigh = high > limitHigh;
            if (clippedLow)
                low = limitLow;
            if (clippedHigh)
                high = limitHigh;
            if (!(high - low < minSide))
                return;

            if (clippedLow)
            {
                high = low + minSide;
            }
            else if (clippedHigh)
            {
                low = high - minSide;
            }
        }

        /// <summary>
        /// #2066 (S3): whether a renderer joins a node's bounds: a mesh or skinned mesh renderer with a mesh, enabled,
        /// on an active object, not on the map-radar layer and not under a canvas. Particle, line and trail renderers
        /// are not <paramref name="meshOrSkinned"/>; their bounds can be huge.
        /// </summary>
        internal static bool IsBoundsRenderer(bool meshOrSkinned, bool hasMesh, bool enabled, bool activeInHierarchy,
            bool radarLayer, bool underCanvas)
        {
            return meshOrSkinned && hasMesh && enabled && activeInHierarchy && !radarLayer && !underCanvas;
        }

        /// <summary>
        /// #2066 (S3): writes into <paramref name="picked"/> the indices of the <paramref name="keep"/> largest of the first
        /// <paramref name="count"/> <paramref name="volumes"/>, largest first, a tie going to the lower index (a NaN volume
        /// is never picked), and returns how many it wrote (fewer than <paramref name="keep"/> when fewer qualify).
        /// Allocates nothing; <paramref name="picked"/> must hold <paramref name="keep"/> entries.
        /// </summary>
        internal static int KeepLargest(float[] volumes, int count, int keep, int[] picked)
        {
            if (volumes == null || picked == null)
                return 0;

            count = Math.Min(count, volumes.Length);
            keep = Math.Min(keep, picked.Length);
            int written = 0;
            while (written < keep)
            {
                int best = -1;
                for (int i = 0; i < count; i++)
                {
                    float volume = volumes[i];
                    if (float.IsNaN(volume) || Contains(picked, written, i))
                        continue;

                    if (best < 0 || volume > volumes[best])
                        best = i;
                }

                if (best < 0)
                    break;

                picked[written++] = best;
            }

            return written;
        }

        private static bool Contains(int[] values, int count, int value)
        {
            for (int i = 0; i < count; i++)
            {
                if (values[i] == value)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// #2066 (S3): the union of the first <paramref name="count"/> boxes, skipping an entry with a component that is
        /// not a number. False, leaving both at zero, when nothing is left or the union has no size on any of the three
        /// axes (the caller then draws the minimum box on the node's point).
        /// </summary>
        internal static bool JoinBounds(Vector3[] mins, Vector3[] maxs, int count, out Vector3 min, out Vector3 max)
        {
            min = default;
            max = default;
            if (mins == null || maxs == null)
                return false;

            count = Math.Min(count, Math.Min(mins.Length, maxs.Length));
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity, minZ = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity, maxZ = float.NegativeInfinity;
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                Vector3 low = mins[i];
                Vector3 high = maxs[i];
                if (float.IsNaN(low.x) || float.IsNaN(low.y) || float.IsNaN(low.z)
                    || float.IsNaN(high.x) || float.IsNaN(high.y) || float.IsNaN(high.z))
                    continue;

                any = true;
                minX = Math.Min(minX, low.x);
                minY = Math.Min(minY, low.y);
                minZ = Math.Min(minZ, low.z);
                maxX = Math.Max(maxX, high.x);
                maxY = Math.Max(maxY, high.y);
                maxZ = Math.Max(maxZ, high.z);
            }

            if (!any || (!(maxX > minX) && !(maxY > minY) && !(maxZ > minZ)))
                return false;

            min = new Vector3(minX, minY, minZ);
            max = new Vector3(maxX, maxY, maxZ);
            return true;
        }

        /// <summary>The scan total reads <c>TOTAL $79</c>; an empty or null total stays empty.</summary>
        internal static string TotalText(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : "TOTAL " + text;
        }

        /// <summary>
        /// #1523 (K1): the sweep reveal's total, <c>TOTAL $412 · 6 ITEMS</c> (<c>1 ITEM</c>, <c>0 ITEMS</c>), digits
        /// without grouping as vanilla's <c>$412</c>.
        /// </summary>
        internal static string TallyText(int value, int items)
        {
            return "TOTAL $" + value.ToString(CultureInfo.InvariantCulture) + Separator
                + items.ToString(CultureInfo.InvariantCulture) + (items == 1 ? " ITEM" : " ITEMS");
        }

        /// <summary>
        /// #1523 (K1): the quota bar's fill, the share of what is left of the quota (<paramref name="profitQuota"/> less
        /// <paramref name="quotaFulfilled"/>, at least 1) that <paramref name="total"/> covers, clamped to 0..1; 0 without
        /// a quota.
        /// </summary>
        internal static float QuotaFraction(int total, int profitQuota, int quotaFulfilled)
        {
            if (profitQuota <= 0)
                return 0f;
            return Clamp(total / (float)Math.Max(1, profitQuota - quotaFulfilled), 0f, 1f);
        }

        /// <summary>
        /// #1523 (K2): the header an enemy tag reads, with Threat Tags on, while its creature is not in the bestiary
        /// (<see cref="ScanBestiary.IsKnown"/>).
        /// </summary>
        internal const string UnknownEntityHeader = "UNKNOWN ENTITY";

        /// <summary>#1523 (K2): the threat pulse's lowest alpha.</summary>
        internal const float ThreatPulseMin = 0.7f;

        /// <summary>#1523 (K2): the threat pulse's highest alpha, where it starts each cycle.</summary>
        internal const float ThreatPulseMax = 1f;

        /// <summary>#1523 (K2): the threat pulse's cycles per second (unscaled time).</summary>
        internal const float ThreatPulseHz = 1f;

        // #1523 (K2): an off-screen direction shorter than this (a node dead ahead or dead behind) points down.
        private const float MinPinDirection = 1e-4f;

        // #1523 (K2): the largest inset each side of the screen keeps; past it the two edges would cross.
        private const float MaxPinInset = 0.49f;

        /// <summary>
        /// #1523 (K2): a tag draws threat brackets and pulses: Threat Tags on (<paramref name="threatTags"/>) and a
        /// creature node (<see cref="ScanLabelClass.Enemy"/>). Scrap and locations never do.
        /// </summary>
        internal static bool IsThreat(bool threatTags, ScanLabelClass nodeClass)
        {
            return threatTags && nodeClass == ScanLabelClass.Enemy;
        }

        /// <summary>
        /// #1523 (K2): an enemy tag's header: <see cref="UnknownEntityHeader"/> with Threat Tags on while the creature
        /// is not <paramref name="known"/>, else vanilla's <paramref name="header"/> unchanged (null stays null).
        /// </summary>
        internal static string ThreatHeader(string header, bool threatTags, bool enemy, bool known)
        {
            return threatTags && enemy && !known ? UnknownEntityHeader : header;
        }

        /// <summary>
        /// #1523 (K2): the threat tags' alpha at <paramref name="unscaledTime"/>: <c>0.85 + 0.15 cos(2 pi t)</c> at
        /// <see cref="ThreatPulseHz"/>, so <see cref="ThreatPulseMax"/> on each whole second and
        /// <see cref="ThreatPulseMin"/> half way, clamped to that range; a time that is not finite reads the maximum.
        /// </summary>
        internal static float ThreatPulse(float unscaledTime)
        {
            if (float.IsNaN(unscaledTime) || float.IsInfinity(unscaledTime))
                return ThreatPulseMax;

            double cycles = (double)unscaledTime * ThreatPulseHz;
            double phase = cycles - Math.Floor(cycles);
            double middle = (ThreatPulseMin + ThreatPulseMax) * 0.5;
            double swing = (ThreatPulseMax - ThreatPulseMin) * 0.5;
            return Clamp((float)(middle + swing * Math.Cos(2.0 * Math.PI * phase)), ThreatPulseMin, ThreatPulseMax);
        }

        /// <summary>
        /// #1523 (K2): where a pinned node's marker sits, in viewport units (0..1 each way, origin bottom-left).
        /// <paramref name="viewport"/> is the gameplay camera's viewport point of the node. In front of the camera
        /// (z &gt; 0) and inside the viewport (edges included) the marker sits on it: <paramref name="placed"/> is its
        /// x and y, <paramref name="edge"/> <see cref="ScanEdge.None"/>, and the result true. Otherwise the marker is an
        /// edge arrow: the direction from the screen centre to the point (negated at or behind the camera, where the
        /// projection mirrors; straight down when it is not finite or shorter than 1e-4) is followed to the rectangle
        /// <paramref name="insetX"/> and <paramref name="insetY"/> in from each side (each clamped to 0..0.49), and
        /// <paramref name="placed"/> is where it crosses, on <paramref name="edge"/>; the result is false.
        /// </summary>
        internal static bool PinPlacement(Vector3 viewport, float insetX, float insetY, out Vector2 placed, out ScanEdge edge)
        {
            if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f)
            {
                placed = new Vector2(viewport.x, viewport.y);
                edge = ScanEdge.None;
                return true;
            }

            float dx = viewport.x - 0.5f;
            float dy = viewport.y - 0.5f;
            if (viewport.z <= 0f)
            {
                dx = -dx;
                dy = -dy;
            }

            if (!IsFinite(dx) || !IsFinite(dy) || Math.Sqrt((double)dx * dx + (double)dy * dy) < MinPinDirection)
            {
                dx = 0f;
                dy = -1f;
            }

            float halfX = 0.5f - PinInset(insetX);
            float halfY = 0.5f - PinInset(insetY);
            float tx = dx == 0f ? float.PositiveInfinity : halfX / Math.Abs(dx);
            float ty = dy == 0f ? float.PositiveInfinity : halfY / Math.Abs(dy);
            float t = Math.Min(tx, ty);
            placed = new Vector2(0.5f + dx * t, 0.5f + dy * t);
            edge = tx <= ty
                ? dx > 0f ? ScanEdge.Right : ScanEdge.Left
                : dy > 0f ? ScanEdge.Top : ScanEdge.Bottom;
            return false;
        }

        /// <summary>
        /// #2066 (S3): a tag's first line, <c>[LARGE AXLE]</c> (the name in the invariant upper case; a name over
        /// <see cref="HeaderGlyphs"/> glyphs is cut to its first 23 and <c>…</c>) and, for a merged <paramref name="count"/>
        /// above 1, <c> ×10</c>. <paramref name="tail"/> is where the count starts (the space), the length without one.
        /// A null or empty name reads <c>[]</c>. Allocates: the caller rebuilds it only when the name or the count change.
        /// </summary>
        internal static string HeaderText(string name, int count, out int tail)
        {
            string shown = string.IsNullOrEmpty(name) ? string.Empty : name.ToUpperInvariant();
            if (shown.Length > HeaderGlyphs)
            {
                int keep = HeaderGlyphs - 1;
                if (char.IsHighSurrogate(shown[keep - 1]))
                    keep--;
                shown = shown.Substring(0, keep) + "\u2026";
            }

            string header = "[" + shown + "]";
            tail = header.Length;
            return count > 1 ? header + " \u00D7" + count.ToString(CultureInfo.InvariantCulture) : header;
        }

        /// <summary>
        /// #2066 (S3): a scrap stack's second line: the first <paramref name="count"/> <paramref name="values"/> highest
        /// first (a negative one reads $0), <c>$55 $53 $53 $51 $50</c>, five to a line and the lines joined with a line
        /// feed, then <c> · 4 m</c> on the last line while the distance shows. The values part is the accent
        /// (<paramref name="accentStart"/> to <paramref name="accentEnd"/>). <paramref name="sorted"/> is the caller's
        /// scratch for the order, at least <paramref name="count"/> long. Allocates: built only on a change.
        /// </summary>
        internal static string ScrapStackText(int[] values, int count, int[] sorted, int meters, bool showDistance,
            out int accentStart, out int accentEnd)
        {
            accentStart = 0;
            accentEnd = 0;
            if (values == null || sorted == null)
                return string.Empty;

            count = Math.Min(count, Math.Min(values.Length, sorted.Length));
            if (count <= 0)
                return string.Empty;

            for (int i = 0; i < count; i++)
            {
                int value = Math.Max(values[i], 0);
                int at = i;
                while (at > 0 && sorted[at - 1] < value)
                {
                    sorted[at] = sorted[at - 1];
                    at--;
                }

                sorted[at] = value;
            }

            StringBuilder text = new StringBuilder(count * 6 + 12);
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                    text.Append(i % StackLineValues == 0 ? '\n' : ' ');
                text.Append('$').Append(sorted[i].ToString(CultureInfo.InvariantCulture));
            }

            accentEnd = text.Length;
            if (HasDistance(showDistance, meters))
                text.Append(Separator).Append(meters.ToString(CultureInfo.InvariantCulture)).Append(" m");
            return text.ToString();
        }

        /// <summary>
        /// #2066 (S3): a single node's second line, by <paramref name="kind"/>. Scrap: <c>$62</c> (a negative value reads
        /// $0) and <c> · 23 m</c>, the accent on the value. A creature, or a point of interest whose vanilla subtext
        /// (<paramref name="vanillaSub"/>) is empty: <c>9 m</c>, all accent, empty with the distance off. A point of
        /// interest with a subtext: <c>subtext · 38 m</c> with the accent on <c>38 m</c>, or the subtext alone with no
        /// accent; the subtext's rich-text tags are stripped and its text kept (<c>&lt;color=red&gt;Hot&lt;/color&gt;</c>
        /// reads <c>Hot</c>), and a subtext of tags alone reads as none. The distance shows only while
        /// <paramref name="showDistance"/> holds and <paramref name="meters"/> is not negative (unknown). Allocates: built
        /// only on a change.
        /// </summary>
        internal static string SecondLine(ScanLabelClass kind, int value, string vanillaSub, int meters, bool showDistance,
            out int accentStart, out int accentEnd)
        {
            bool distance = HasDistance(showDistance, meters);
            string metres = distance ? meters.ToString(CultureInfo.InvariantCulture) + " m" : string.Empty;
            accentStart = 0;
            if (kind == ScanLabelClass.Scrap)
            {
                string amount = "$" + Math.Max(value, 0).ToString(CultureInfo.InvariantCulture);
                accentEnd = amount.Length;
                return distance ? amount + Separator + metres : amount;
            }

            string subtext = kind == ScanLabelClass.Location ? StripTags(vanillaSub) : null;
            if (!string.IsNullOrEmpty(subtext))
            {
                accentStart = accentEnd = subtext.Length;
                if (!distance)
                    return subtext;

                accentStart = subtext.Length + Separator.Length;
                accentEnd = accentStart + metres.Length;
                return subtext + Separator + metres;
            }

            accentEnd = metres.Length;
            return metres;
        }

        /// <summary>
        /// #2066 (S3): a pin's second line, <c>PINNED · $62 · 23 m</c> with the accent on <c>$62</c>, or
        /// <c>PINNED · $62</c> without the distance (<see cref="SecondLine"/>'s distance rule).
        /// </summary>
        internal static string PinText(int value, int meters, bool showDistance, out int accentStart, out int accentEnd)
        {
            string amount = "$" + Math.Max(value, 0).ToString(CultureInfo.InvariantCulture);
            string head = "PINNED" + Separator;
            accentStart = head.Length;
            accentEnd = accentStart + amount.Length;
            return HasDistance(showDistance, meters)
                ? head + amount + Separator + meters.ToString(CultureInfo.InvariantCulture) + " m"
                : head + amount;
        }

        /// <summary>
        /// #2066 (S3): how many of the first <paramref name="count"/> <paramref name="nodeTypes"/> are scrap nodes, by
        /// vanilla's own test for its total (<c>nodeType</c> 2, <see cref="ScanLabelClass.Scrap"/>). Every slot counts, a
        /// merged one too: a merge changes neither the total's value nor this count.
        /// </summary>
        internal static int CountScrap(int[] nodeTypes, int count)
        {
            if (nodeTypes == null)
                return 0;

            int scrap = 0;
            for (int i = 0; i < Math.Min(count, nodeTypes.Length); i++)
            {
                if (nodeTypes[i] == (int)ScanLabelClass.Scrap)
                    scrap++;
            }

            return scrap;
        }

        /// <summary>
        /// #2066 (S3): the Scan prefab view an attachment draws through, or null. Only an attachment that implements
        /// <see cref="IHudScanView"/> (Hairline's) is called by the overlay's prefab path; the Immersive frame's attachment
        /// is an <c>IScanModelView</c> and never is.
        /// </summary>
        internal static IHudScanView PrefabViewOf(HudSurfaceAttachment attachment)
        {
            return attachment as IHudScanView;
        }

        private static bool HasDistance(bool showDistance, int meters)
        {
            return showDistance && meters >= 0;
        }

        // A subtext without its rich-text tags (every <...> run), the text between kept: <color=red>Hot</color> reads Hot.
        // A < with no closing > stays as it is. Null stays null; a text with no tag is returned as it is, unallocated.
        private static string StripTags(string text)
        {
            if (text == null || text.IndexOf('<') < 0)
                return text;

            StringBuilder plain = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                int close = text[i] == '<' ? text.IndexOf('>', i + 1) : -1;
                if (close >= 0)
                {
                    i = close + 1;
                    continue;
                }

                plain.Append(text[i]);
                i++;
            }

            return plain.ToString();
        }

        private static float PinInset(float inset)
        {
            return !(inset > 0f) ? 0f : inset > MaxPinInset ? MaxPinInset : inset;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float Clamp(float value, float min, float max)
        {
            return value < min ? min : value > max ? max : value;
        }
    }

    /// <summary>
    /// #1523 (K2): the screen edge a pin's arrow sits on (<see cref="ScanPrefabRules.PinPlacement"/>);
    /// <see cref="None"/> while the node is on screen and the pin draws a dot.
    /// </summary>
    internal enum ScanEdge
    {
        None,
        Left,
        Right,
        Bottom,
        Top
    }
}
