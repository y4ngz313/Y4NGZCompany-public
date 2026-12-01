using System;
using System.Collections.Generic;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): hides cracks by clearing each part's <c>enabled</c> flag and gives each one back exactly as it
    /// was before the first write. Engine-free flag accessors and liveness checks let the restore rules run
    /// off-engine; <see cref="VisorDriver"/> binds them to Unity components.
    /// </summary>
    internal sealed class EnabledHideSet<T> where T : class
    {
        private readonly Func<T, bool> _isAlive;
        private readonly Func<T, bool> _getEnabled;
        private readonly Action<T, bool> _setEnabled;
        private readonly Dictionary<T, bool> _snapshot = new Dictionary<T, bool>();
        private readonly List<T> _targets = new List<T>();
        private readonly HashSet<T> _wanted = new HashSet<T>();
        private readonly List<T> _stale = new List<T>();

        internal EnabledHideSet(Func<T, bool> isAlive, Func<T, bool> getEnabled, Action<T, bool> setEnabled)
        {
            _isAlive = isAlive ?? throw new ArgumentNullException(nameof(isAlive));
            _getEnabled = getEnabled ?? throw new ArgumentNullException(nameof(getEnabled));
            _setEnabled = setEnabled ?? throw new ArgumentNullException(nameof(setEnabled));
        }

        /// <summary>True while any part's original flag is held, so there is something to give back.</summary>
        internal bool Active => _snapshot.Count > 0;

        /// <summary>
        /// Replaces the parts this set owns. A held part that is no longer listed goes back to its snapshot
        /// (when it still exists) and is forgotten; nothing is written to a part that no longer exists.
        /// </summary>
        internal void SetTargets(IReadOnlyList<T> targets)
        {
            _targets.Clear();
            _wanted.Clear();
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    T target = targets[i];
                    if (target == null)
                        continue;
                    _targets.Add(target);
                    _wanted.Add(target);
                }
            }

            if (_snapshot.Count == 0)
                return;

            _stale.Clear();
            foreach (KeyValuePair<T, bool> held in _snapshot)
            {
                if (!_wanted.Contains(held.Key))
                    _stale.Add(held.Key);
            }
            for (int i = 0; i < _stale.Count; i++)
            {
                T part = _stale[i];
                if (_isAlive(part))
                    _setEnabled(part, _snapshot[part]);
                _snapshot.Remove(part);
            }
            _stale.Clear();
        }

        /// <summary>
        /// Hide: snapshots each living part not yet held, then keeps its flag clear; a write happens only when the
        /// flag is set, so a settled set writes nothing. Show: gives every held part its snapshot back.
        /// </summary>
        internal void Apply(bool hide)
        {
            if (!hide)
            {
                Release();
                return;
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                T part = _targets[i];
                if (!_isAlive(part))
                    continue;
                bool enabled = _getEnabled(part);
                if (!_snapshot.ContainsKey(part))
                    _snapshot[part] = enabled;
                if (enabled)
                    _setEnabled(part, false);
            }
        }

        /// <summary>Gives every living held part its snapshot and forgets all of them; destroyed parts get no write.</summary>
        internal void Release()
        {
            if (_snapshot.Count == 0)
                return;

            foreach (KeyValuePair<T, bool> held in _snapshot)
            {
                if (_isAlive(held.Key))
                    _setEnabled(held.Key, held.Value);
            }
            _snapshot.Clear();
        }
    }

    /// <summary>
    /// #1631 (SB1): after its first hide, owns the visor's force-off flag until session reset. No snapshot:
    /// another renderer owner may capture our temporary flag and restore it after Show Visor returns on.
    /// Reconcile to the setting on every engaged tick, leaving <c>enabled</c> entirely to those other owners.
    /// </summary>
    internal sealed class VisorRenderSet<T> where T : class
    {
        private readonly Func<T, bool> _isAlive;
        private readonly Func<T, bool> _getForceOff;
        private readonly Action<T, bool> _setForceOff;
        private HashSet<T> _targets = new HashSet<T>();
        private HashSet<T> _wanted = new HashSet<T>();

        internal VisorRenderSet(Func<T, bool> isAlive, Func<T, bool> getForceOff, Action<T, bool> setForceOff)
        {
            _isAlive = isAlive ?? throw new ArgumentNullException(nameof(isAlive));
            _getForceOff = getForceOff ?? throw new ArgumentNullException(nameof(getForceOff));
            _setForceOff = setForceOff ?? throw new ArgumentNullException(nameof(setForceOff));
        }

        internal bool Engaged { get; private set; }

        /// <summary>Clears departed live parts, retains engagement, and reuses both target sets between retargets.</summary>
        internal void SetTargets(IReadOnlyList<T> targets)
        {
            _wanted.Clear();
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    T part = targets[i];
                    if (part != null)
                        _wanted.Add(part);
                }
            }

            if (Engaged)
            {
                foreach (T part in _targets)
                {
                    if (!_wanted.Contains(part))
                        SetForceOff(part, false);
                }
            }

            HashSet<T> previous = _targets;
            _targets = _wanted;
            _wanted = previous;
            _wanted.Clear();
        }

        internal void Apply(bool hide)
        {
            if (hide)
                Engaged = true;
            if (!Engaged)
                return;

            foreach (T part in _targets)
                SetForceOff(part, hide);
        }

        internal void Reset()
        {
            if (!Engaged)
                return;

            foreach (T part in _targets)
                SetForceOff(part, false);
            Engaged = false;
        }

        private void SetForceOff(T part, bool hidden)
        {
            if (_isAlive(part) && _getForceOff(part) != hidden)
                _setForceOff(part, hidden);
        }
    }
}
