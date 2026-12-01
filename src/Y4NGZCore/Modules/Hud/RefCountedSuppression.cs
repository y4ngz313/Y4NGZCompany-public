using System;
using System.Collections.Generic;
using System.Text;

namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// Ref-counted suppression of a set of targets, with a first-observer snapshot.
    ///
    /// <para><b>The bug this exists to prevent.</b> Two features hide the same HUD element, each
    /// keeping its own "saved state" copy. Whichever suppresses second records the
    /// already-suppressed state as the value to restore, so the first one to release hands the
    /// element back suppressed — permanently, for the rest of the session. Two private snapshots
    /// of one shared object can never be made correct by being more careful in either of them;
    /// the only fix is one registry where the <em>first</em> observer's state is the snapshot,
    /// any number of holders stack on top of it, and the snapshot is written back only when the
    /// <em>last</em> holder releases.</para>
    ///
    /// <para><b>Nested suppression cannot prematurely un-suppress.</b> Holders are a set keyed by
    /// name, so a holder re-asserting every frame counts once, releases in any order are safe,
    /// and an unknown holder releasing changes nothing.</para>
    ///
    /// <para><b>Why it is generic and engine-free.</b> The real callers suppress Unity
    /// <c>CanvasGroup</c>s and <c>GameObject</c>s, but nothing about the refcounting is about
    /// Unity. Keeping the primitive in the plain-BCL contract layer lets the off-engine
    /// regression harnesses execute the real logic rather than a copy, and lets each assembly
    /// after the DLL split share one registry instead of reintroducing the duelling snapshots at
    /// an assembly boundary. Engine-typed adapters live next to their engine.</para>
    ///
    /// <para><b>Target identity is reference identity.</b> Deliberately: Unity's <c>==</c>
    /// reports a destroyed object as null, and an entry whose target has been destroyed must
    /// still be findable so it can be dropped. Adapters do their own live-null check before
    /// calling in.</para>
    ///
    /// <para>Not thread-safe by itself, because its callers are Unity main-thread presentation
    /// code and a lock per HUD element per frame would be pure cost. Instances are cheap; give
    /// each target type its own.</para>
    /// </summary>
    public sealed class RefCountedSuppressionRegistry<TTarget> where TTarget : class
    {
        private sealed class Entry
        {
            internal TTarget Target;
            internal object Snapshot;

            internal readonly HashSet<string> Holders =
                new HashSet<string>(StringComparer.Ordinal);
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly string _label;

        /// <summary>
        /// <paramref name="label"/> names this registry in <see cref="Describe"/>, e.g.
        /// <c>"canvasGroups"</c>. Diagnostics only.
        /// </summary>
        public RefCountedSuppressionRegistry(string label = null)
        {
            _label = string.IsNullOrWhiteSpace(label) ? typeof(TTarget).Name : label.Trim();
        }

        /// <summary>How many targets are suppressed right now.</summary>
        public int SuppressedCount => _entries.Count;

        /// <summary>
        /// The snapshot of the <paramref name="index"/>th suppressed target (0 to
        /// <see cref="SuppressedCount"/> - 1, in suppression order), for an adapter that keeps a
        /// held snapshot current in place without allocating. Indices shift on every release.
        /// </summary>
        public object SnapshotAt(int index) => _entries[index].Snapshot;

        /// <summary>
        /// Suppresses <paramref name="target"/> on behalf of <paramref name="holder"/>.
        ///
        /// <para><paramref name="capture"/> runs only on the first observation of this target and
        /// its result is the state handed back at the last release. <paramref name="apply"/> runs
        /// on every call, so this is safe — and intended — to re-assert every frame against
        /// something that lerps its own value back.</para>
        ///
        /// <para>Returns true when this call created the entry, i.e. this holder was the first
        /// observer and <paramref name="capture"/> ran.</para>
        /// </summary>
        public bool Suppress(
            TTarget target,
            string holder,
            Func<TTarget, object> capture,
            Action<TTarget, object> apply)
        {
            if (target == null || string.IsNullOrEmpty(holder))
                return false;

            Entry entry = Find(target);
            bool created = entry == null;

            if (created)
            {
                entry = new Entry
                {
                    Target = target,
                    Snapshot = capture != null ? capture(target) : null
                };
                _entries.Add(entry);
            }

            entry.Holders.Add(holder);
            apply?.Invoke(target, entry.Snapshot);
            return created;
        }

        /// <summary>
        /// Drops one holder's claim on <paramref name="target"/>. Returns true only when this
        /// was the last holder and <paramref name="restore"/> ran — which is the answer a caller
        /// needs to decide whether the target is its own again.
        ///
        /// <para>A holder that never claimed this target, or a target nobody suppressed, is a
        /// no-op returning false. Nothing here can un-suppress on behalf of somebody else.</para>
        /// </summary>
        public bool Release(TTarget target, string holder, Action<TTarget, object> restore)
        {
            if (target == null || string.IsNullOrEmpty(holder))
                return false;

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                if (!ReferenceEquals(entry.Target, target))
                    continue;

                if (!entry.Holders.Remove(holder))
                    return false;
                if (entry.Holders.Count > 0)
                    return false;

                restore?.Invoke(entry.Target, entry.Snapshot);
                _entries.RemoveAt(i);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Drops every claim owned by <paramref name="holder"/>, restoring only the targets
        /// nobody else is holding. Returns how many were restored.
        /// </summary>
        public int ReleaseAll(string holder, Action<TTarget, object> restore)
        {
            if (string.IsNullOrEmpty(holder))
                return 0;

            int restored = 0;

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                if (!entry.Holders.Remove(holder))
                    continue;
                if (entry.Holders.Count > 0)
                    continue;

                restore?.Invoke(entry.Target, entry.Snapshot);
                _entries.RemoveAt(i);
                restored++;
            }

            return restored;
        }

        /// <summary>True while anything is suppressing <paramref name="target"/>.</summary>
        public bool IsSuppressed(TTarget target) => target != null && Find(target) != null;

        /// <summary>
        /// How many holders are stacked on <paramref name="target"/>. Zero when it is not
        /// suppressed.
        /// </summary>
        public int HolderCount(TTarget target)
        {
            Entry entry = target != null ? Find(target) : null;
            return entry != null ? entry.Holders.Count : 0;
        }

        /// <summary>True when <paramref name="holder"/> is one of the holders on the target.</summary>
        public bool IsHeldBy(TTarget target, string holder)
        {
            if (string.IsNullOrEmpty(holder))
                return false;

            Entry entry = target != null ? Find(target) : null;
            return entry != null && entry.Holders.Contains(holder);
        }

        /// <summary>
        /// The first observer's snapshot for a suppressed target.
        ///
        /// <para>Anything that wants to animate or hand back a target the registry is already
        /// holding must ask for this rather than read the live (suppressed) value — reading live
        /// is exactly the duelling-snapshot bug this class exists to prevent.</para>
        /// </summary>
        public bool TryGetSnapshot(TTarget target, out object snapshot)
        {
            Entry entry = target != null ? Find(target) : null;
            snapshot = entry?.Snapshot;
            return entry != null;
        }

        /// <summary>
        /// Unwinds every claim from every holder and restores everything. Reserved for paths
        /// where a holder can no longer be trusted to release — a discarded sequence, a scene
        /// change mid-ceremony. Returns how many targets were restored, so a stuck element is
        /// provable from a log alone.
        /// </summary>
        public int ForceRestoreAll(Action<TTarget, object> restore)
        {
            int restored = _entries.Count;
            if (restored == 0)
                return 0;

            for (int i = _entries.Count - 1; i >= 0; i--)
                restore?.Invoke(_entries[i].Target, _entries[i].Snapshot);

            _entries.Clear();
            return restored;
        }

        /// <summary>
        /// #1789: <see cref="ForceRestoreAll"/> except for the targets <paramref name="keptHolder"/> holds: such an entry
        /// loses every other holder but keeps <paramref name="keptHolder"/> and its first observer's snapshot, so the
        /// snapshot is still written back exactly once, by the last holder to release. Every other entry is restored
        /// and dropped. Returns how many were restored; <paramref name="kept"/> is how many were kept. A null or empty
        /// <paramref name="keptHolder"/> keeps none.
        /// </summary>
        public int ForceRestoreAllExcept(string keptHolder, Action<TTarget, object> restore, out int kept)
        {
            kept = 0;
            int restored = 0;
            bool keeps = !string.IsNullOrEmpty(keptHolder);

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                if (keeps && entry.Holders.Contains(keptHolder))
                {
                    if (entry.Holders.Count > 1)
                    {
                        entry.Holders.Clear();
                        entry.Holders.Add(keptHolder);
                    }
                    kept++;
                    continue;
                }

                restore?.Invoke(entry.Target, entry.Snapshot);
                _entries.RemoveAt(i);
                restored++;
            }

            return restored;
        }

        /// <summary>
        /// <c>"canvasGroups: 2 suppressed (monitor-takeover x2, round-end-report x1)"</c> — what
        /// is held and by whom, for the ownership diagnostics.
        /// </summary>
        public string Describe()
        {
            if (_entries.Count == 0)
                return $"{_label}: none suppressed";

            Dictionary<string, int> byHolder = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _entries.Count; i++)
            {
                foreach (string holder in _entries[i].Holders)
                {
                    byHolder.TryGetValue(holder, out int count);
                    byHolder[holder] = count + 1;
                }
            }

            StringBuilder text = new StringBuilder();
            text.Append(_label).Append(": ").Append(_entries.Count).Append(" suppressed (");

            bool first = true;
            foreach (KeyValuePair<string, int> pair in byHolder)
            {
                if (!first)
                    text.Append(", ");
                text.Append(pair.Key).Append(" x").Append(pair.Value);
                first = false;
            }

            return text.Append(')').ToString();
        }

        private Entry Find(TTarget target)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Target, target))
                    return _entries[i];
            }

            return null;
        }
    }
}
