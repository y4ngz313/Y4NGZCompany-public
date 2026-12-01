using System;
using TMPro;

namespace Y4NGZUI
{
    /// <summary>
    /// #1614 (S2): producer lines fill below stock tips or suffix the last tip when full, never slot 0.
    /// Records re-anchor intact owned blocks when surrounding text changes, preserving Base + Ours + Tail.
    /// Lost writes are reclaimed only by their recorded Base + Ours prefix.
    /// Whole-line stock presence and per-line filtering prevent duplicates. Sustained direct clears pause
    /// additions, not removals; Release also reclaims restored snapshots. Only .text changes.
    /// </summary>
    internal sealed class PromptStockTipLines
    {
        private const int FightFrames = 8; // Longer than vanilla's five-frame ForceChangeText coroutine.

        private struct Record
        {
            internal string Base;
            internal string Ours; // null means no record.
            internal string Tail;
        }

        // A range of desired indices represents target text without concatenating on unchanged frames.
        private struct Target
        {
            internal int First;
            internal int End;
            internal string Text;
        }

        private readonly Record[] _records;
        private readonly Record[] _lost;
        private readonly string[] _virtual;
        private readonly string[] _tails;
        private readonly Target[] _targets;
        private TextMeshProUGUI[] _lines;
        private int _ownedCount;
        private int _streak;
        private bool _backedOff;

        internal PromptStockTipLines(int capacity)
        {
            int size = Math.Max(0, capacity);
            _records = new Record[size];
            _lost = new Record[size];
            _virtual = new string[size];
            _tails = new string[size];
            _targets = new Target[size];
        }

        internal int OwnedCount => _ownedCount;

        internal bool BackedOff => _backedOff;

        /// <summary>
        /// #1614 (S2): reconcile Base + Ours + Tail, reclaim lost writes, then plan against foreign lines only.
        /// Unchanged frames neither write nor allocate; foreign tail changes do not count as disturbances.
        /// </summary>
        internal bool Sync(TextMeshProUGUI[] lines, string[] desired, int desiredCount, bool vanillaWrite)
        {
            // 1. A new or missing array forgets the old column without writing to it.
            if (lines == null || !ReferenceEquals(lines, _lines))
                Forget();
            if (lines == null)
                return false;
            _lines = lines;

            int limit = Math.Min(lines.Length, _records.Length);
            desiredCount = desired == null ? 0 : Math.Max(0, Math.Min(desiredCount, desired.Length));

            // 2. Disturbed records become lost provenance, never permission to clear the replacement.
            bool disturbed = false;
            for (int i = 1; i < limit; i++)
            {
                if (_records[i].Ours == null || RefreshOwned(lines[i], ref _records[i]))
                    continue;
                _lost[i] = _records[i];
                _records[i] = default;
                _ownedCount--;
                disturbed = true;
            }

            // 3. Tolerate vanilla's coroutine, but stop fighting a sustained direct writer.
            if (vanillaWrite)
            {
                _backedOff = false;
                _streak = 0;
            }
            else if (disturbed)
            {
                _streak++;
                if (_streak >= FightFrames)
                    _backedOff = true;
            }
            else
            {
                _streak = 0;
            }

            // 4. Restored snapshots of our own writes regain ownership even during back-off.
            Reclaim(lines, limit);

            // 5. Snapshot foreign ranges so later writes cannot change W during this sync.
            for (int i = 0; i < limit; i++)
            {
                _virtual[i] = _records[i].Ours != null ? _records[i].Base
                    : lines[i] != null ? lines[i].text : null;
                _tails[i] = _records[i].Ours != null ? _records[i].Tail : null;
                _targets[i] = default;
            }

            // 6. Normal planning filters W once into distinct slots; back-off filters existing lines in place.
            if (!_backedOff)
                PlanTargets(lines, desired, desiredCount, limit);
            for (int i = 1; i < limit; i++)
            {
                _targets[i].Text = _backedOff ? FilterOwned(i, desired, desiredCount, limit)
                    : TargetText(i, _records[i].Ours, desired, limit);
            }

            // 7. Materialize target text only when different. A slot's Base is always kept verbatim.
            bool wrote = false;
            for (int i = 1; i < limit; i++)
            {
                if (lines[i] == null)
                    continue;
                string current = _records[i].Ours;
                string target = _targets[i].Text;
                if (string.Equals(current, target, StringComparison.Ordinal))
                    continue;

                lines[i].text = ComposeText(_virtual[i], target, _tails[i]);
                if (current != null)
                    _ownedCount--;
                _records[i] = target == null ? default
                    : new Record { Base = _virtual[i], Ours = target, Tail = _tails[i] };
                if (target != null)
                    _ownedCount++;
                _lost[i] = default;
                wrote = true;
            }
            // 8. Only actual text writes count as activity.
            return wrote;
        }

        /// <summary>#1614 (S2): reclaim restored writes, restore Base + Tail, then forget all provenance.</summary>
        internal bool Release(TextMeshProUGUI[] lines)
        {
            bool wrote = false;
            if (lines != null && ReferenceEquals(lines, _lines))
            {
                int limit = Math.Min(lines.Length, _records.Length);
                Reclaim(lines, limit);
                for (int i = 1; i < limit; i++)
                {
                    if (_records[i].Ours == null || !RefreshOwned(lines[i], ref _records[i]))
                        continue;
                    lines[i].text = ComposeText(_records[i].Base, null, _records[i].Tail);
                    wrote = true;
                }
            }
            Forget();
            return wrote;
        }

        /// <summary>#1614 (S2): drop records, lost provenance and back-off without touching any column.</summary>
        internal void Forget()
        {
            Array.Clear(_records, 0, _records.Length);
            Array.Clear(_lost, 0, _lost.Length);
            Array.Clear(_virtual, 0, _virtual.Length);
            Array.Clear(_tails, 0, _tails.Length);
            Array.Clear(_targets, 0, _targets.Length);
            _ownedCount = 0;
            _streak = 0;
            _backedOff = false;
            _lines = null;
        }

        private void Reclaim(TextMeshProUGUI[] lines, int limit)
        {
            for (int i = 1; i < limit; i++)
            {
                if (_records[i].Ours != null || _lost[i].Ours == null || !RefreshTail(lines[i], ref _lost[i]))
                    continue;
                _records[i] = _lost[i];
                _lost[i] = default;
                _ownedCount++;
            }
        }

        private static bool RefreshOwned(TextMeshProUGUI line, ref Record record)
        {
            if (RefreshTail(line, ref record))
                return true;
            if (line == null || line.text == null)
                return false;

            string text = line.text;
            string ours = record.Ours;
            bool suffix = ours[0] == '\n';
            // Only active ownership can follow its block; lost provenance still requires the exact prefix.
            for (int start = text.Length - ours.Length; start >= 0; start--)
            {
                int end = start + ours.Length;
                if ((!suffix && start > 0 && text[start - 1] != '\n')
                    || (end < text.Length && text[end] != '\n')
                    || string.CompareOrdinal(text, start, ours, 0, ours.Length) != 0)
                    continue;

                record.Base = text.Substring(0, suffix ? start : Math.Max(0, start - 1));
                if (!suffix && start > 0)
                    record.Ours = "\n" + ours;
                CaptureTail(text, end, ref record);
                return true;
            }
            // Removing a foreign Base can also remove the separator ahead of our suffix.
            int fillLength = ours.Length - 1;
            if (suffix && text.Length >= fillLength
                && (text.Length == fillLength || text[fillLength] == '\n')
                && string.CompareOrdinal(text, 0, ours, 1, fillLength) == 0)
            {
                record.Base = string.Empty;
                record.Ours = ours.Substring(1);
                CaptureTail(text, fillLength, ref record);
                return true;
            }
            return false;
        }

        private static bool RefreshTail(TextMeshProUGUI line, ref Record record)
        {
            if (line == null)
                return false;
            string text = line.text;
            int baseLength = record.Base == null ? 0 : record.Base.Length;
            int prefixLength = baseLength + record.Ours.Length;
            if (text == null || text.Length < prefixLength
                || (baseLength != 0 && string.CompareOrdinal(text, 0, record.Base, 0, baseLength) != 0)
                || string.CompareOrdinal(text, baseLength, record.Ours, 0, record.Ours.Length) != 0
                || (text.Length > prefixLength && text[prefixLength] != '\n'))
                return false;

            CaptureTail(text, prefixLength, ref record);
            return true;
        }

        private static void CaptureTail(string text, int start, ref Record record)
        {
            int tailLength = text.Length - start;
            int oldLength = record.Tail == null ? 0 : record.Tail.Length;
            if (tailLength != oldLength
                || (tailLength != 0 && string.CompareOrdinal(text, start, record.Tail, 0, tailLength) != 0))
                record.Tail = tailLength == 0 ? null : text.Substring(start);
        }

        private static string ComposeText(string basis, string ours, string tail)
        {
            if (ours != null)
                return string.Concat(basis, ours, tail);
            if (string.IsNullOrEmpty(tail))
                return basis;
            if (string.IsNullOrWhiteSpace(basis) && tail[0] == '\n')
                return string.Create((basis?.Length ?? 0) + tail.Length - 1, (basis, tail),
                    static (text, state) =>
                    {
                        state.basis.AsSpan().CopyTo(text);
                        state.tail.AsSpan(1).CopyTo(text.Slice(state.basis?.Length ?? 0));
                    });
            return string.Concat(basis, tail);
        }

        private bool IsWanted(string[] desired, int index, int limit)
        {
            string line = desired[index];
            if (string.IsNullOrWhiteSpace(line) || Contains(desired, index, line))
                return false;
            for (int i = 0; i < limit; i++)
            {
                if (ContainsLine(_virtual[i], line, 0, line.Length)
                    || ContainsLine(_tails[i], line, 0, line.Length))
                    return false;
            }
            return true;
        }

        private void PlanTargets(TextMeshProUGUI[] lines, string[] desired, int desiredCount, int limit)
        {
            int last = limit - 1;
            while (last >= 0 && string.IsNullOrWhiteSpace(_virtual[last]) && string.IsNullOrWhiteSpace(_tails[last]))
                last--;
            int next = Math.Max(1, last + 1);
            int suffix = last >= 1 ? last : -1;
            for (int k = 0; k < desiredCount; k++)
            {
                if (!IsWanted(desired, k, limit))
                    continue;
                while (next < limit && lines[next] == null)
                    next++;
                if (next < limit)
                {
                    _targets[next] = new Target { First = k, End = k + 1 };
                    suffix = next++;
                }
                else if (suffix >= 1)
                {
                    if (_targets[suffix].End == 0)
                        _targets[suffix].First = k;
                    _targets[suffix].End = k + 1;
                }
                else
                {
                    break;
                }
            }
        }

        private string TargetText(int index, string current, string[] desired, int limit)
        {
            Target target = _targets[index];
            if (target.End == 0)
                return null;
            bool leadingNewline = !string.IsNullOrWhiteSpace(_virtual[index])
                || (current != null && current[0] == '\n');
            if (MatchesTarget(current, target, desired, limit, leadingNewline))
                return current;

            // This path always leads to a write; unchanged suffixes never build a temporary string.
            string text = null;
            for (int k = target.First; k < target.End; k++)
            {
                if (!IsWanted(desired, k, limit))
                    continue;
                text = text == null ? (leadingNewline ? "\n" + desired[k] : desired[k])
                    : text + "\n" + desired[k];
            }
            return text;
        }

        private bool MatchesTarget(string current, Target target, string[] desired, int limit, bool newline)
        {
            if (current == null)
                return false;
            int offset = 0;
            for (int k = target.First; k < target.End; k++)
            {
                if (!IsWanted(desired, k, limit))
                    continue;
                if (newline && (offset >= current.Length || current[offset++] != '\n'))
                    return false;
                string line = desired[k];
                if (current.Length - offset < line.Length
                    || string.CompareOrdinal(current, offset, line, 0, line.Length) != 0)
                    return false;
                offset += line.Length;
                newline = true;
            }
            return offset == current.Length;
        }

        private string FilterOwned(int index, string[] desired, int desiredCount, int limit)
        {
            string ours = _records[index].Ours;
            if (ours == null)
                return null;
            bool dropped = false;
            int kept = 0;
            for (int start = 0; start < ours.Length;)
            {
                int end = LineEnd(ours, start);
                if (end > start)
                {
                    if (KeptDesiredIndex(index, ours, start, end - start, desired, desiredCount, limit) < 0)
                        dropped = true;
                    else
                        kept++;
                }
                start = end + 1;
            }
            if (!dropped)
                return ours;
            if (kept == 0)
                return null;

            // Only a changed target gets materialized; use desired references, not per-line substrings.
            string text = null;
            bool suffix = ours[0] == '\n';
            for (int start = 0; start < ours.Length;)
            {
                int end = LineEnd(ours, start);
                int k = end == start ? -1
                    : KeptDesiredIndex(index, ours, start, end - start, desired, desiredCount, limit);
                if (k >= 0)
                    text = text == null ? (suffix ? "\n" + desired[k] : desired[k]) : text + "\n" + desired[k];
                start = end + 1;
            }
            return text;
        }

        private int KeptDesiredIndex(int index, string ours, int start, int length,
            string[] desired, int desiredCount, int limit)
        {
            for (int i = 1; i < index; i++)
            {
                if (ContainsLine(_targets[i].Text, ours, start, length))
                    return -1;
            }
            if (ContainsLine(ours, ours, start, length, start))
                return -1;
            for (int k = 0; k < desiredCount; k++)
            {
                string line = desired[k];
                if (line != null && line.Length == length
                    && string.CompareOrdinal(ours, start, line, 0, length) == 0 && IsWanted(desired, k, limit))
                    return k;
            }
            return -1;
        }

        private static int LineEnd(string text, int start)
        {
            int end = text.IndexOf('\n', start);
            return end < 0 ? text.Length : end;
        }

        private static bool ContainsLine(string text, string line, int start, int length, int end = -1)
        {
            if (text == null)
                return false;
            if (end < 0)
                end = text.Length;
            for (int offset = 0; offset < end;)
            {
                int next = text.IndexOf('\n', offset, end - offset);
                int boundary = next < 0 ? end : next;
                if (boundary - offset == length && string.CompareOrdinal(text, offset, line, start, length) == 0)
                    return true;
                offset = boundary + 1;
            }
            return false;
        }

        private static bool Contains(string[] lines, int count, string text)
        {
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(lines[i], text, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }
}
