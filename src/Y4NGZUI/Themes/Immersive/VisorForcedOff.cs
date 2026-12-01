using System;
using System.Collections.Generic;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The parts a force-off hide turned off and nothing else: a part already off is not taken, <see cref="Restore"/> gives back
    /// exactly the held ones and leaves the list empty. Engine-free through its three delegates.
    /// </summary>
    internal sealed class VisorForcedOff<T> where T : class
    {
        private readonly Func<T, bool> _alive;
        private readonly Func<T, bool> _isOff;
        private readonly Action<T, bool> _setOff;
        private readonly List<T> _held = new List<T>(8);

        internal VisorForcedOff(Func<T, bool> alive, Func<T, bool> isOff, Action<T, bool> setOff)
        {
            _alive = alive ?? throw new ArgumentNullException(nameof(alive));
            _isOff = isOff ?? throw new ArgumentNullException(nameof(isOff));
            _setOff = setOff ?? throw new ArgumentNullException(nameof(setOff));
        }

        internal int Count => _held.Count;

        internal IReadOnlyList<T> Held => _held;

        internal void Hide(IReadOnlyList<T> parts)
        {
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                if (!_alive(_held[i]))
                    _held.RemoveAt(i);
            }

            for (int i = 0; i < parts.Count; i++)
            {
                T part = parts[i];
                if (part == null || !_alive(part) || _isOff(part))
                    continue;
                _setOff(part, true);
                _held.Add(part);
            }
        }

        internal void Restore()
        {
            for (int i = 0; i < _held.Count; i++)
            {
                if (_alive(_held[i]))
                    _setOff(_held[i], false);
            }

            _held.Clear();
        }
    }
}
