using System;
using System.Collections.Generic;

namespace Y4NGZUI.Themes
{
    /// <summary>
    /// #1523 H4: the consumer properties a theme attachment overrides, so its <c>Dispose</c> hands the
    /// view back exactly as the consumer last set it.
    ///
    /// <para><b>Stock follows the consumer.</b> Each <see cref="Apply{T}"/> reads the live value. A value
    /// that differs from the theme's last write was written by the consumer after it, so it becomes the
    /// new stock; the theme's value is then derived from that stock. <see cref="RestoreAll"/> writes the
    /// latest stock back, newest entry first, but only where the live value is still the theme's own: a
    /// consumer write that landed after the theme's last write is the consumer's current view and stays,
    /// unless it is a partial one (the adopted stock would derive exactly the live value, as with TMP's
    /// alpha over a themed RGB), which is undone to the adopted stock. A consumer write equal to the
    /// theme's value cannot be told apart and is not adopted.</para>
    ///
    /// <para>Main-thread, allocation-free after the first <see cref="Apply{T}"/> of an entry. Engine-free
    /// on purpose: <c>GlobalUiToggleRegression</c> links this file (rows H4-U1).</para>
    /// </summary>
    internal sealed class HudStockRestoreLedger
    {
        private readonly List<Entry> _entries = new List<Entry>();

        /// <summary>Reads or writes that threw, over the ledger's lifetime; each entry is isolated.</summary>
        internal int Failures { get; private set; }

        /// <summary>
        /// Tracks <paramref name="key"/> of <paramref name="target"/> (the same pair updates its entry) and
        /// writes <paramref name="fromStock"/> of the stock unless the live value already equals it.
        /// <paramref name="adopt"/> merges a consumer write into the stock (previous stock, live value,
        /// theme's last write); null adopts the live value whole. A target <paramref name="alive"/> reports
        /// dead is skipped. Returns false when the entry threw.
        /// </summary>
        internal bool Apply<T>(object target, string key, Func<T> read, Action<T> write, Func<T, T> fromStock,
            Func<bool> alive, Func<T, T, T, T> adopt = null)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));

            Entry<T> entry = Find<T>(target, key);
            if (entry == null)
            {
                entry = new Entry<T>(target, key);
                _entries.Add(entry);
            }

            entry.Read = read;
            entry.Write = write;
            entry.FromStock = fromStock;
            entry.Alive = alive;
            entry.Adopt = adopt;
            return Run(entry, restore: false);
        }

        /// <summary>Re-applies every entry with the delegates it was last given. Change-guarded per entry.</summary>
        internal void ReapplyAll()
        {
            for (int i = 0; i < _entries.Count; i++)
                Run(_entries[i], restore: false);
        }

        /// <summary>
        /// Writes each live entry's stock back, in reverse order of first <see cref="Apply{T}"/>, where the
        /// live value is still the theme's last write or a partial consumer write over it (the adopted stock
        /// would derive exactly the live value), then forgets every entry: a second call does nothing.
        /// Returns how many entries threw.
        /// </summary>
        internal int RestoreAll()
        {
            int before = Failures;
            for (int i = _entries.Count - 1; i >= 0; i--)
                Run(_entries[i], restore: true);
            _entries.Clear();
            return Failures - before;
        }

        private bool Run(Entry entry, bool restore)
        {
            try
            {
                if (restore)
                    entry.Restore();
                else
                    entry.Apply();
                return true;
            }
            catch (Exception)
            {
                Failures++;
                return false;
            }
        }

        private Entry<T> Find<T>(object target, string key)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i] is Entry<T> entry && ReferenceEquals(entry.Target, target)
                    && string.Equals(entry.Key, key, StringComparison.Ordinal))
                {
                    return entry;
                }
            }

            return null;
        }

        private abstract class Entry
        {
            internal abstract void Apply();

            internal abstract void Restore();
        }

        private sealed class Entry<T> : Entry
        {
            private static readonly EqualityComparer<T> Comparer = EqualityComparer<T>.Default;

            internal readonly object Target;
            internal readonly string Key;
            internal Func<T> Read;
            internal Action<T> Write;
            internal Func<T, T> FromStock;
            internal Func<bool> Alive;
            internal Func<T, T, T, T> Adopt;

            private T _stock;
            private T _written;
            private bool _hasWritten;

            internal Entry(object target, string key)
            {
                Target = target;
                Key = key;
            }

            private bool IsAlive => Alive == null || Alive();

            internal override void Apply()
            {
                if (!IsAlive)
                    return;

                T current = Read();
                if (!_hasWritten)
                    _stock = current;
                else if (!Comparer.Equals(current, _written))
                    _stock = Adopt != null ? Adopt(_stock, current, _written) : current;

                T themed = FromStock(_stock);
                if (!Comparer.Equals(themed, current))
                {
                    Write(themed);
                    // What the target holds after the write, so a normalising setter is not mistaken
                    // for a consumer write on the next Apply.
                    current = Read();
                }

                _written = current;
                _hasWritten = true;
            }

            internal override void Restore()
            {
                if (!_hasWritten || !IsAlive)
                    return;

                T current = Read();
                if (Comparer.Equals(current, _written))
                {
                    if (!Comparer.Equals(current, _stock))
                        Write(_stock);
                    return;
                }

                // The consumer wrote after the theme. Only a partial write (one the theme would still derive
                // from the adopted stock, e.g. TMP's alpha over the themed RGB) is undone; a recolor stays.
                T adopted = Adopt != null ? Adopt(_stock, current, _written) : current;
                if (!Comparer.Equals(adopted, current) && Comparer.Equals(FromStock(adopted), current))
                    Write(adopted);
            }
        }
    }
}
