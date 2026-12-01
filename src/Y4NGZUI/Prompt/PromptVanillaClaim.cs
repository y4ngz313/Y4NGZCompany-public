using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S10): one vanilla object the prompt hides while a theme's prefab draws in its place (the cursor
    /// icon, the hold meter's outline). <see cref="Sync"/> claims the target once when it becomes active,
    /// reasserts the claim on every later sync (a forced restore or the registry's round-start failsafe may
    /// have dropped it), and releases it exactly once when the claim stops being active or the target changes
    /// (a new HUD), before the new target is claimed. Engine-free: <c>GlobalUiToggleRegression</c> links it
    /// (row CT12). The caller passes a destroyed Unity object as null.
    /// </summary>
    internal sealed class PromptVanillaClaim<T> where T : class
    {
        private readonly Action<T> _claim;
        private readonly Action<T> _reassert;
        private readonly Action<T> _release;
        private T _target;

        internal PromptVanillaClaim(Action<T> claim, Action<T> reassert, Action<T> release)
        {
            _claim = claim ?? throw new ArgumentNullException(nameof(claim));
            _reassert = reassert ?? throw new ArgumentNullException(nameof(reassert));
            _release = release ?? throw new ArgumentNullException(nameof(release));
        }

        /// <summary>The target this claim holds; null while it holds none.</summary>
        internal T Target => _target;

        /// <summary>Holds <paramref name="target"/> while <paramref name="active"/>; hands it back otherwise.</summary>
        internal void Sync(bool active, T target)
        {
            if (_target != null && (!active || !ReferenceEquals(target, _target)))
                Release();
            if (!active || target == null)
                return;

            if (_target != null)
            {
                _reassert(target);
                return;
            }

            _target = target;
            _claim(target);
        }

        /// <summary>Hands the held target back, once; nothing while none is held.</summary>
        internal void Release()
        {
            T target = _target;
            if (target == null)
                return;
            _target = null;
            _release(target);
        }
    }
}
