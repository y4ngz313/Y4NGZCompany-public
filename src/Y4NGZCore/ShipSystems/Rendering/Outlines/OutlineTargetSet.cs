using System;
using System.Collections.Generic;

namespace Y4NGZCompany.ShipSystems.Rendering.Outlines
{
    /// <summary>
    /// An owner-held outline registry: each target draws on one colour channel at its own opacity. Set is
    /// idempotent (a second call updates the channel and the opacity in place), entries keep insertion order,
    /// indexed iteration allocates nothing, and <see cref="RemoveAll"/> prunes dead targets. Targets compare by
    /// reference. No UnityEngine reference, so Unity-free tests link this file.
    /// </summary>
    internal sealed class OutlineTargetSet<T> where T : class
    {
        internal readonly struct Entry
        {
            internal readonly T Target;
            internal readonly int Channel;
            /// <summary>0-1; the effect draws nothing for a target at 0 or below.</summary>
            internal readonly float Opacity;

            internal Entry(T target, int channel, float opacity)
            {
                Target = target;
                Channel = channel;
                Opacity = opacity;
            }
        }

        private readonly List<Entry> _entries = new List<Entry>();

        internal int Count => _entries.Count;

        internal Entry this[int index] => _entries[index];

        internal void Set(T target, int channel, float opacity = 1f)
        {
            if (target == null)
                return;

            int index = IndexOf(target);
            if (index >= 0)
                _entries[index] = new Entry(target, channel, opacity);
            else
                _entries.Add(new Entry(target, channel, opacity));
        }

        internal bool Remove(T target)
        {
            int index = IndexOf(target);
            if (index < 0)
                return false;

            _entries.RemoveAt(index);
            return true;
        }

        internal void Clear()
        {
            _entries.Clear();
        }

        /// <summary>Removes every entry whose target matches, keeping the order of the rest.</summary>
        internal int RemoveAll(Predicate<T> match)
        {
            if (match == null)
                return 0;

            int kept = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry entry = _entries[i];
                if (match(entry.Target))
                    continue;

                _entries[kept++] = entry;
            }

            int removed = _entries.Count - kept;
            if (removed > 0)
                _entries.RemoveRange(kept, removed);
            return removed;
        }

        private int IndexOf(T target)
        {
            if (target == null)
                return -1;

            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Target, target))
                    return i;
            }

            return -1;
        }
    }
}
