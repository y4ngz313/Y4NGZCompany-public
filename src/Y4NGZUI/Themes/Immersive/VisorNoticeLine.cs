using System;
using System.Globalization;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The warning line's look, text and clock rules, one function or constant each, so a change lands in one place.
    /// </summary>
    internal static class VisorNoticeRules
    {
        // Lawson, 2026-11-14 (#1954 B3 design note point 1): "All four kinds on the one line". The look by tier: a warning
        // or a danger (warning tips, status effects) has the triangle and the warning colour at full level; an info or a
        // global line has no triangle and the frame's ink at a little less, its text centred on its own.
        internal const float InfoLevel = 0.92f;
        internal const float WarningLevel = 1f;

        internal static bool TriangleFor(NotificationTier tier) => tier >= NotificationTier.Warning;

        internal static float LevelFor(NotificationTier tier) => TriangleFor(tier) ? WarningLevel : InfoLevel;

        // Lawson, 2026-11-14 (#1954 B3 design note point 2): "Header and body on one line, cut with an ellipsis". The text
        // is one upper-case line: the header's first line, two spaces and the body (its line breaks and whitespace runs
        // one space each), the body cut with CutMark so the whole fits MaxTextWidth. The header is never cut; with no
        // header the body's first line stands alone and is cut the same way. The font has no U+2026 (its character set is
        // ASCII, Latin-1, U+2192, U+26A0, U+25AE and U+2588), so the cut ends in three dots.
        internal const float MaxTextWidth = 720f; // frame px, the text's laid-out width without the triangle
        internal const string CutMark = "...";
        internal const string Separator = "  ";

        internal static bool HasText(string header, string body) => !string.IsNullOrWhiteSpace(header) || !string.IsNullOrWhiteSpace(body);

        /// <summary>
        /// The warning line's text for an entry's header and body; <paramref name="measure"/> reads a text's laid-out width
        /// in frame px. Allocates: call it when the header or body changed, never per frame.
        /// </summary>
        internal static string TextOf(string header, string body, Func<string, float> measure)
        {
            string head = FirstLine(header);
            if (head.Length == 0)
            {
                string line = FirstLine(body);
                return line.Length == 0 || measure(line) <= MaxTextWidth ? line : Cut(string.Empty, line, measure, true);
            }

            string rest = Collapse(body);
            if (rest.Length == 0)
                return head;
            string whole = head + Separator + rest;
            return measure(whole) <= MaxTextWidth ? whole : Cut(head + Separator, rest, measure, false) ?? head;
        }

        // The prefix and the most of the tail that fits MaxTextWidth once cut and marked; with none of it fitting, null, or
        // with forced one character of it.
        private static string Cut(string prefix, string tail, Func<string, float> measure, bool forced)
        {
            int fits = 0;
            int over = tail.Length;
            while (fits + 1 < over)
            {
                int middle = (fits + over) / 2;
                if (measure(Marked(prefix, tail, middle)) <= MaxTextWidth)
                    fits = middle;
                else
                    over = middle;
            }

            return fits > 0 ? Marked(prefix, tail, fits) : forced ? Marked(prefix, tail, 1) : null;
        }

        private static string Marked(string prefix, string tail, int length) => prefix + tail.Substring(0, length).TrimEnd() + CutMark;

        // The first non-blank line, trimmed and upper-cased; empty with none.
        private static string FirstLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            int start = 0;
            while (start < text.Length)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0)
                    end = text.Length;
                string line = text.Substring(start, end - start).Trim();
                if (line.Length > 0)
                    return line.ToUpper(CultureInfo.InvariantCulture);
                start = end + 1;
            }

            return string.Empty;
        }

        // Every run of whitespace, line breaks included, one space; trimmed and upper-cased.
        private static string Collapse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var joined = new System.Text.StringBuilder(text.Length);
            bool space = false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                {
                    space = joined.Length > 0;
                    continue;
                }

                if (space)
                {
                    joined.Append(' ');
                    space = false;
                }

                joined.Append(c);
            }

            return joined.ToString().ToUpper(CultureInfo.InvariantCulture);
        }

        // Lawson, 2026-11-14 (#1954 B3 design note point 4): "As long as the stock message". A tip or a notice starts its
        // fade-out the fade's length before it expires; a status line starts it StatusHoldSeconds after its last post, so
        // it is gone a fade later and never stays to its expiry.
        internal static float FadeOutStart(NotificationLane lane, float lastPostAt, float expiresAt) =>
            lane == NotificationLane.Status
                ? lastPostAt + NotificationThemeRules.StatusHoldSeconds
                : expiresAt - VisorFrameNoticeModel.WarningFadeOut;
    }

    /// <summary>One queue entry's fields the line reads, copied inside the replay's call: entries are pooled and never kept.</summary>
    internal struct VisorNoticeCandidate
    {
        internal bool Used;
        internal long Sequence;
        internal NotificationLane Lane;
        internal NotificationTier Tier;
        internal string Header;
        internal string Body;
        internal float LastPostAt;
        internal float ExpiresAt;
    }

    /// <summary>
    /// The warning line's pick: one message at a time, out of the nine slots the replay hands it each frame. An entry is
    /// known by its sequence. A newer entry of at least the shown one's tier replaces it at once; a lower or older one waits
    /// and shows when the shown one ends, if it still has a second to live, and the shown one gives way after its hold when
    /// another waits, if that one will still have a second after the fade-out; it stays if the one it gave way to leaves
    /// before the fade ends. A tip or a notice that was replaced or gave way does not come back, a status that did comes back
    /// after the others, the one deferred longest first. A refresh keeps its place. Engine-free; it allocates only when a
    /// text is made.
    /// </summary>
    internal sealed class VisorNoticeLine
    {
        internal const int Slots = NotificationQueue.LaneCount * NotificationQueue.VisiblePerLane;
        internal const float MinLeft = 1f; // a waiting entry shows only with this long before its own fade-out
        internal const float Hold = 3.15f; // at full strength, before the shown entry gives way to a waiting one

        // Each list holds only entries still in a slot (Forget), at most Slots of them, and one more may be added as it leaves.
        private const int Remembered = Slots + 1;

        private readonly VisorNoticeCandidate[] _slots = new VisorNoticeCandidate[Slots];
        private readonly long[] _retired = new long[Remembered];
        private readonly long[] _deferred = new long[Remembered]; // oldest first
        private readonly Func<string, float> _measure;
        private int _retiredCount;
        private int _deferredCount;
        private int _used;
        private string _header;
        private string _body;
        private float _start;
        private float _fadeAt;
        private float _yieldAt = float.PositiveInfinity;

        /// <summary>The line over <paramref name="measure"/>, which reads a text's laid-out width in frame px (<see cref="VisorNoticeRules.TextOf"/>).</summary>
        internal VisorNoticeLine(Func<string, float> measure)
        {
            _measure = measure ?? throw new ArgumentNullException(nameof(measure));
        }

        /// <summary>True while a message shows.</summary>
        internal bool Active { get; private set; }

        internal long Sequence { get; private set; }

        internal NotificationLane Lane { get; private set; }

        internal NotificationTier Tier { get; private set; }

        /// <summary>The shown message's text; empty while nothing shows.</summary>
        internal string Text { get; private set; } = string.Empty;

        /// <summary>Moves whenever what shows changes: another message, none, its text or its tier.</summary>
        internal int Version { get; private set; }

        /// <summary>Nothing shows and no slot holds an entry: <see cref="Step"/> has nothing to do.</summary>
        internal bool Idle => !Active && _used == 0;

        /// <summary>Copies slot <paramref name="index"/> of <paramref name="lane"/>; a null entry empties the slot.</summary>
        internal void Set(NotificationLane lane, int index, NotificationEntry entry)
        {
            if ((uint)index >= NotificationQueue.VisiblePerLane || (uint)lane >= NotificationQueue.LaneCount)
                return;

            ref VisorNoticeCandidate slot = ref _slots[(int)lane * NotificationQueue.VisiblePerLane + index];
            if (entry == null)
            {
                if (slot.Used)
                {
                    slot.Used = false;
                    _used--;
                }

                return;
            }

            if (!slot.Used)
            {
                slot.Used = true;
                _used++;
            }

            slot.Sequence = entry.Sequence;
            slot.Lane = entry.Lane;
            slot.Tier = entry.Tier;
            slot.Header = entry.Header;
            slot.Body = entry.Body;
            slot.LastPostAt = entry.LastPostAt;
            slot.ExpiresAt = entry.ExpiresAt;
        }

        /// <summary>Settles what shows at <paramref name="now"/>, after the frame's slots were set.</summary>
        internal void Step(float now)
        {
            if (Idle)
                return;

            Forget(_retired, ref _retiredCount);
            Forget(_deferred, ref _deferredCount);
            if (Active)
                Follow(now);
            if (!Active)
            {
                ShowBest(now);
                return;
            }

            int better = Preempting(now);
            if (better >= 0)
            {
                Leave();
                Begin(better, now);
            }
            else if (float.IsPositiveInfinity(_yieldAt))
            {
                // Gives way only to one that will still have MinLeft when the fade-out is over.
                if (now >= _start + VisorFrameNoticeModel.WarningFadeIn + Hold && Waiting(now, MinLeft + VisorFrameNoticeModel.WarningFadeOut))
                    _yieldAt = now;
            }
            else if (!Waiting(now, MinLeft))
            {
                // The one it gave way to left the slots: the shown one stays, at full strength again.
                _yieldAt = float.PositiveInfinity;
            }
        }

        /// <summary>The shown message's alpha at <paramref name="now"/>: its fade-in times its fade-out, 0 while nothing shows.</summary>
        internal float Alpha(float now)
        {
            if (!Active)
                return 0f;
            float fadeOut = _fadeAt < _yieldAt ? _fadeAt : _yieldAt;
            return VisorFrameNoticeModel.WarningFadeInAlpha(now - _start) * VisorFrameNoticeModel.WarningFadeOutAlpha(now - fadeOut);
        }

        // The shown message's own slot: its clocks and text follow it, and it ends at its fade-out's end or when it left the queue.
        private void Follow(float now)
        {
            int at = Find(Sequence);
            if (at < 0)
            {
                Active = false;
                Version++;
                return;
            }

            ref VisorNoticeCandidate slot = ref _slots[at];
            _fadeAt = VisorNoticeRules.FadeOutStart(slot.Lane, slot.LastPostAt, slot.ExpiresAt);
            if (!string.Equals(slot.Header, _header, StringComparison.Ordinal) || !string.Equals(slot.Body, _body, StringComparison.Ordinal))
            {
                _header = slot.Header;
                _body = slot.Body;
                string text = VisorNoticeRules.TextOf(slot.Header, slot.Body, _measure);
                if (!string.Equals(text, Text, StringComparison.Ordinal))
                {
                    Text = text;
                    Version++;
                }
            }

            if (now >= (_fadeAt < _yieldAt ? _fadeAt : _yieldAt) + VisorFrameNoticeModel.WarningFadeOut)
            {
                Leave();
                Active = false;
                Version++;
            }
        }

        // The shown message goes without being missed: a tip or a notice is done with, a status waits its turn.
        private void Leave()
        {
            if (Lane == NotificationLane.Status)
                Add(_deferred, ref _deferredCount, Sequence);
            else
                Add(_retired, ref _retiredCount, Sequence);
        }

        // The best of those that never showed, else the status deferred longest: statuses take turns.
        private void ShowBest(float now)
        {
            int best = Best(now, NotificationTier.Info, long.MinValue);
            if (best < 0)
                best = Longest(now);
            if (best >= 0)
                Begin(best, now);
        }

        // A waiting entry of at least the shown one's tier and newer than it, never one that has given way.
        private int Preempting(float now) => Best(now, Tier, Sequence);

        // Whether another message with at least left before its fade-out waits.
        private bool Waiting(float now, float left)
        {
            for (int i = 0; i < Slots; i++)
            {
                if (Eligible(i, now, left))
                    return true;
            }

            return false;
        }

        // The slot of the highest tier, then the newest, among those that may show: past the shown one's tier and sequence
        // when it is one, and never a deferred one.
        private int Best(float now, NotificationTier minTier, long after)
        {
            int best = -1;
            for (int i = 0; i < Slots; i++)
            {
                ref VisorNoticeCandidate slot = ref _slots[i];
                if (!Eligible(i, now, MinLeft) || slot.Tier < minTier || slot.Sequence <= after || Has(_deferred, _deferredCount, slot.Sequence))
                    continue;
                if (best < 0 || slot.Tier > _slots[best].Tier || (slot.Tier == _slots[best].Tier && slot.Sequence > _slots[best].Sequence))
                    best = i;
            }

            return best;
        }

        // The slot of the first deferred status, oldest first, that may show.
        private int Longest(float now)
        {
            for (int i = 0; i < _deferredCount; i++)
            {
                int at = Find(_deferred[i]);
                if (at >= 0 && Eligible(at, now, MinLeft))
                    return at;
            }

            return -1;
        }

        // A used slot of another message that was not retired, has text and has at least left before its fade-out.
        private bool Eligible(int index, float now, float left)
        {
            ref VisorNoticeCandidate slot = ref _slots[index];
            if (!slot.Used || (Active && slot.Sequence == Sequence) || Has(_retired, _retiredCount, slot.Sequence)
                || !VisorNoticeRules.HasText(slot.Header, slot.Body))
                return false;
            return VisorNoticeRules.FadeOutStart(slot.Lane, slot.LastPostAt, slot.ExpiresAt) - now >= left;
        }

        private void Begin(int index, float now)
        {
            ref VisorNoticeCandidate slot = ref _slots[index];
            Remove(_deferred, ref _deferredCount, slot.Sequence);

            Active = true;
            Sequence = slot.Sequence;
            Lane = slot.Lane;
            Tier = slot.Tier;
            _start = now;
            _yieldAt = float.PositiveInfinity;
            _fadeAt = VisorNoticeRules.FadeOutStart(slot.Lane, slot.LastPostAt, slot.ExpiresAt);
            _header = slot.Header;
            _body = slot.Body;
            Text = VisorNoticeRules.TextOf(slot.Header, slot.Body, _measure);
            Version++;
        }

        private int Find(long sequence)
        {
            for (int i = 0; i < Slots; i++)
            {
                if (_slots[i].Used && _slots[i].Sequence == sequence)
                    return i;
            }

            return -1;
        }

        private static bool Has(long[] list, int count, long sequence)
        {
            for (int i = 0; i < count; i++)
            {
                if (list[i] == sequence)
                    return true;
            }

            return false;
        }

        // Appends at the end; a full list drops its oldest, which Forget keeps from happening in practice.
        private static void Add(long[] list, ref int count, long sequence)
        {
            if (Has(list, count, sequence))
                return;
            if (count == list.Length)
            {
                Array.Copy(list, 1, list, 0, count - 1);
                count--;
            }

            list[count++] = sequence;
        }

        private static void Remove(long[] list, ref int count, long sequence)
        {
            for (int i = 0; i < count; i++)
            {
                if (list[i] != sequence)
                    continue;
                Array.Copy(list, i + 1, list, i, count - i - 1);
                count--;
                return;
            }
        }

        // Keeps only the entries still in a slot, in their order: an entry that left every slot is not shown again, so nothing
        // remembers it, and what stays is at most the nine slots' entries, which Remembered has room for.
        private void Forget(long[] list, ref int count)
        {
            int kept = 0;
            for (int i = 0; i < count; i++)
            {
                if (Find(list[i]) >= 0)
                    list[kept++] = list[i];
            }

            count = kept;
        }
    }
}
