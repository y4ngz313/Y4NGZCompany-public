using System;

namespace Y4NGZUI
{
    /// <summary>#1523 (S4): independent vanilla writers must never consume each other's card budget.</summary>
    internal enum NotificationLane { Tip = 0, Global = 1, Status = 2 }

    /// <summary>#1523 (S4): numeric ranks keep urgent conditions visible ahead of ordinary hints.</summary>
    internal enum NotificationTier { Info = 0, Global = 1, Warning = 2, Danger = 3 }

    /// <summary>#1523 (S4): display lifetimes come from the vanilla clips, not the saved-tip policy timer.</summary>
    internal readonly struct NotificationDurations
    {
        public NotificationDurations(float info, float warning, float global, float danger)
        {
            Info = info;
            Warning = warning;
            Global = global;
            Danger = danger;
        }

        public float Info { get; }
        public float Warning { get; }
        public float Global { get; }
        public float Danger { get; }

        public float For(NotificationTier tier)
        {
            switch (tier)
            {
                case NotificationTier.Info: return Info;
                case NotificationTier.Warning: return Warning;
                case NotificationTier.Global: return Global;
                case NotificationTier.Danger: return Danger;
                default: throw new ArgumentOutOfRangeException(nameof(tier));
            }
        }

        public static NotificationDurations Vanilla { get; } = new NotificationDurations(7.05f, 6.95f, 6.95f, 4.52f);
    }

    /// <summary>
    /// #1523 (S4): a pooled card exposes live timers without republishing text on every refresh.
    /// Readers must reacquire visible entries when the queue version changes; removed entries are reused.
    /// </summary>
    internal sealed class NotificationEntry
    {
        internal NotificationEntry(NotificationLane lane)
        {
            Lane = lane;
        }

        public NotificationLane Lane { get; }
        public NotificationTier Tier { get; private set; }
        public string Header { get; private set; }
        public string Body { get; private set; }
        public string Raw { get; private set; }
        public float CreatedAt { get; private set; }
        public float LastPostAt { get; private set; }
        public float ExpiresAt { get; private set; }
        public float Duration { get; private set; }
        public long Sequence { get; private set; }

        internal void Initialize(NotificationTier tier, string header, string body, string raw,
            float now, float duration, long sequence)
        {
            Tier = tier;
            Header = header;
            Body = body;
            Raw = raw;
            CreatedAt = now;
            Duration = duration;
            Sequence = sequence;
            Refresh(now);
        }

        internal void Refresh(float now)
        {
            LastPostAt = now;
            ExpiresAt = now + Duration;
        }

        internal void ReplaceStatusBody(string body, string raw)
        {
            Body = body;
            Raw = raw;
        }

        internal void ReleaseText()
        {
            Header = null;
            Body = null;
            Raw = null;
        }
    }

    /// <summary>
    /// #1523 (S4): bounded, engine-free lanes mirror accepted vanilla notifications. Entries and visible
    /// indices are preallocated; only membership changes invalidate selection, never a timer refresh.
    /// </summary>
    internal sealed class NotificationQueue
    {
        public const int VisiblePerLane = 3;
        public const int MaxAlivePerLane = 16;
        public const float DedupeWindow = 2f;
        public const int LaneCount = 3;

        private readonly NotificationDurations _durations;
        private readonly Func<float> _clock;
        private readonly LaneState[] _lanes = new LaneState[LaneCount];
        private long _sequence;

        public NotificationQueue(NotificationDurations durations, Func<float> clock)
        {
            _durations = durations;
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            for (int i = 0; i < LaneCount; i++)
                _lanes[i] = new LaneState((NotificationLane)i);
        }

        public int Version { get; private set; }
        public float Now => _clock();

        public void Post(NotificationLane lane, NotificationTier tier, string header, string body)
        {
            float now = Now;
            LaneState state = _lanes[(int)lane];
            Expire(state, now);
            for (int i = 0; i < state.Count; i++)
            {
                NotificationEntry entry = state.Entries[i];
                if (now - entry.LastPostAt <= DedupeWindow
                    && string.Equals(header, entry.Header, StringComparison.Ordinal)
                    && string.Equals(body, entry.Body, StringComparison.Ordinal))
                {
                    // Identity is the text, not the incoming tier: refresh the existing card's timer.
                    entry.Refresh(now);
                    return;
                }
            }
            Add(state, tier, header, body, null, now);
        }

        /// <summary>
        /// #1523 (S4): a status condition is named by its first line. Raw-equal literal writes refresh
        /// without splitting or allocating, even beyond the dedupe window. A changed body within that
        /// window reuses the headline and allocates only its new body substring, not another card.
        /// </summary>
        public void PostStatus(string raw)
        {
            float now = Now;
            LaneState state = _lanes[(int)NotificationLane.Status];
            Expire(state, now);
            for (int i = 0; i < state.Count; i++)
            {
                NotificationEntry entry = state.Entries[i];
                if (string.Equals(raw, entry.Raw, StringComparison.Ordinal))
                {
                    entry.Refresh(now);
                    return;
                }
            }

            int newline = raw == null ? -1 : raw.IndexOf('\n');
            int headlineLength = newline < 0 ? raw?.Length ?? 0 : newline;
            for (int i = 0; i < state.Count; i++)
            {
                NotificationEntry entry = state.Entries[i];
                if (now - entry.LastPostAt <= DedupeWindow && SameHeadline(entry.Header, raw, headlineLength))
                {
                    entry.ReplaceStatusBody(StatusBody(raw, headlineLength), raw);
                    entry.Refresh(now);
                    Version++;
                    return;
                }
            }

            string header = newline < 0 ? raw : raw.Substring(0, headlineLength);
            Add(state, NotificationTier.Danger, header, StatusBody(raw, headlineLength), raw, now);
        }

        public bool Tick()
        {
            float now = Now;
            bool changed = false;
            for (int i = 0; i < LaneCount; i++)
                changed |= Expire(_lanes[i], now);
            return changed;
        }

        public void Clear()
        {
            for (int lane = 0; lane < LaneCount; lane++)
                ReleaseLane(_lanes[lane]);
            Version++;
        }

        /// <summary>Drops one lane's entries now; the version moves only if something went.</summary>
        public void ClearLane(NotificationLane lane)
        {
            if (ReleaseLane(_lanes[(int)lane]))
                Version++;
        }

        public int AliveCount(NotificationLane lane) => _lanes[(int)lane].Count;

        public int VisibleCount(NotificationLane lane)
        {
            LaneState state = _lanes[(int)lane];
            SelectVisible(state);
            return state.VisibleCount;
        }

        public NotificationEntry GetVisible(NotificationLane lane, int index)
        {
            LaneState state = _lanes[(int)lane];
            SelectVisible(state);
            if ((uint)index >= state.VisibleCount)
                throw new ArgumentOutOfRangeException(nameof(index));
            return state.Entries[state.Visible[index]];
        }

        public int Overflow(NotificationLane lane)
        {
            LaneState state = _lanes[(int)lane];
            SelectVisible(state);
            return state.Count - state.VisibleCount;
        }

        private void Add(LaneState state, NotificationTier tier, string header, string body, string raw, float now)
        {
            if (state.Count == MaxAlivePerLane)
            {
                int oldest = 0;
                for (int i = 1; i < state.Count; i++)
                {
                    if (HigherPriority(state.Entries[oldest], state.Entries[i]))
                        oldest = i;
                }
                NotificationEntry victim = state.Entries[oldest];
                // The incoming card participates in eviction too: an info cannot evict sixteen warnings.
                if (tier < victim.Tier || (tier == victim.Tier && now < victim.CreatedAt))
                    return;
                RemoveAt(state, oldest);
            }

            state.Entries[state.Count++].Initialize(tier, header, body, raw, now, _durations.For(tier), ++_sequence);
            state.Dirty = true;
            Version++;
        }

        private bool Expire(LaneState state, float now)
        {
            bool changed = false;
            for (int i = state.Count - 1; i >= 0; i--)
            {
                if (now >= state.Entries[i].ExpiresAt)
                {
                    RemoveAt(state, i);
                    changed = true;
                }
            }
            return changed;
        }

        private static bool ReleaseLane(LaneState state)
        {
            bool removed = state.Count > 0;
            for (int i = 0; i < state.Count; i++)
                state.Entries[i].ReleaseText();
            state.Count = 0;
            state.VisibleCount = 0;
            state.Dirty = false;
            return removed;
        }

        private void RemoveAt(LaneState state, int index)
        {
            NotificationEntry removed = state.Entries[index];
            state.Entries[index] = state.Entries[--state.Count];
            state.Entries[state.Count] = removed;
            removed.ReleaseText();
            state.Dirty = true;
            Version++;
        }

        private static bool SameHeadline(string header, string raw, int length)
        {
            if (raw == null)
                return header == null;
            return header != null && header.Length == length
                && string.CompareOrdinal(header, 0, raw, 0, length) == 0;
        }

        private static string StatusBody(string raw, int headlineLength)
        {
            if (raw == null)
                return null;
            int start = headlineLength;
            while (start < raw.Length && raw[start] == '\n')
                start++;
            return start == raw.Length ? null : raw.Substring(start);
        }

        private static bool Newer(NotificationEntry left, NotificationEntry right)
        {
            return left.CreatedAt > right.CreatedAt
                || (left.CreatedAt == right.CreatedAt && left.Sequence > right.Sequence);
        }

        private static bool HigherPriority(NotificationEntry left, NotificationEntry right)
        {
            return left.Tier > right.Tier || (left.Tier == right.Tier && Newer(left, right));
        }

        private static void SelectVisible(LaneState state)
        {
            if (!state.Dirty)
                return;

            int count = 0;
            for (int i = 0; i < state.Count; i++)
            {
                int position = 0;
                while (position < count && !HigherPriority(state.Entries[i], state.Entries[state.Visible[position]]))
                    position++;
                if (position == VisiblePerLane)
                    continue;
                if (count < VisiblePerLane)
                    count++;
                for (int move = count - 1; move > position; move--)
                    state.Visible[move] = state.Visible[move - 1];
                state.Visible[position] = i;
            }

            // Selection uses rank; presentation uses creation time only, with sequence breaking ties.
            for (int i = 1; i < count; i++)
            {
                int index = state.Visible[i];
                int position = i;
                while (position > 0 && Newer(state.Entries[index], state.Entries[state.Visible[position - 1]]))
                {
                    state.Visible[position] = state.Visible[position - 1];
                    position--;
                }
                state.Visible[position] = index;
            }
            state.VisibleCount = count;
            state.Dirty = false;
        }

        private sealed class LaneState
        {
            internal readonly NotificationEntry[] Entries = new NotificationEntry[MaxAlivePerLane];
            internal readonly int[] Visible = new int[VisiblePerLane];
            internal int Count;
            internal int VisibleCount;
            internal bool Dirty;

            internal LaneState(NotificationLane lane)
            {
                for (int i = 0; i < Entries.Length; i++)
                    Entries[i] = new NotificationEntry(lane);
            }
        }
    }
}
