using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S4): one claim group covers only the three stock notification objects. Reference identity
    /// follows HotbarStockClaims so replaced panels are released, and unchanged syncs call nothing.
    /// The reused hand-back buffer and restore delegate keep repeated ownership transitions balanced.
    /// </summary>
    internal sealed class NotificationStockClaims<T> where T : class
    {
        private readonly Action<T> _suppress;
        private readonly Action<T> _release;
        private readonly Action<object[], Action> _handBack;
        private readonly List<T> _held = new List<T>(3);
        private readonly Dictionary<T, int> _stamps = new Dictionary<T, int>(3, ReferenceComparer.Instance);
        private readonly Action _restore;
        private object[] _handedBack = Array.Empty<object>();
        private int _stamp;
        private int _pending;

        public NotificationStockClaims(Action<T> suppress, Action<T> release, Action<object[], Action> handBack = null)
        {
            _suppress = suppress ?? throw new ArgumentNullException(nameof(suppress));
            _release = release ?? throw new ArgumentNullException(nameof(release));
            _handBack = handBack;
            _restore = ReleasePending;
        }

        public int ClaimCount => _held.Count;

        public void Sync(bool owned, T tipPanel, T globalPanel, T statusPanel)
        {
            if (!owned)
            {
                ReleaseAll();
                return;
            }

            int stamp = ++_stamp;
            Claim(tipPanel, stamp);
            Claim(globalPanel, stamp);
            Claim(statusPanel, stamp);
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                T target = _held[i];
                if (_stamps[target] == stamp)
                    continue;

                _stamps.Remove(target);
                _held[i] = _held[_held.Count - 1];
                _held.RemoveAt(_held.Count - 1);
                _release(target);
            }
        }

        public void ReleaseAll()
        {
            int count = _held.Count;
            if (count == 0)
                return;

            if (_handedBack.Length != count)
                _handedBack = new object[count];
            for (int i = 0; i < count; i++)
                _handedBack[i] = _held[i];
            _held.Clear();
            _stamps.Clear();

            _pending = count;
            try
            {
                if (_handBack != null)
                    _handBack(_handedBack, _restore);
            }
            finally
            {
                // A missing callback or one that omits restore still owes every release exactly once.
                _restore();
                Array.Clear(_handedBack, 0, count);
            }
        }

        private void Claim(T target, int stamp)
        {
            if (target == null)
                return;
            if (_stamps.TryGetValue(target, out int seen))
            {
                if (seen != stamp)
                    _stamps[target] = stamp;
                return;
            }
            _suppress(target);
            _held.Add(target);
            _stamps.Add(target, stamp);
        }

        private void ReleasePending()
        {
            int count = _pending;
            _pending = 0;
            for (int i = 0; i < count; i++)
                _release((T)_handedBack[i]);
        }

        // Stock objects can override value equality; a suppression claim belongs to one reference.
        private sealed class ReferenceComparer : IEqualityComparer<T>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(T x, T y) => ReferenceEquals(x, y);

            public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
