using System;

namespace Y4NGZUI
{
    /// <summary>A fixed, desk-only set of claims. Handback releases before applying the live preset.</summary>
    internal sealed class DeskSaleStockClaims<T> where T : class
    {
        private readonly T[] _targets;
        private readonly object[] _graphics;
        private readonly Action<T> _suppress;
        private readonly Action<T> _release;
        private readonly Action<object[], Action> _handBack;
        private readonly Action _releaseTargets;
        internal bool Held { get; private set; }

        internal DeskSaleStockClaims(T[] targets, object[] graphics, Action<T> suppress,
            Action<T> release, Action<object[], Action> handBack)
        {
            _targets = targets;
            _graphics = graphics;
            _suppress = suppress;
            _release = release;
            _handBack = handBack;
            _releaseTargets = ReleaseTargets;
        }

        internal void Sync(bool replaceStock, bool applyPreset = true)
        {
            if (replaceStock == Held)
                return;
            if (replaceStock)
            {
                // Arm before acquiring: a failed claim is still released by the fail-open path.
                Held = true;
                for (int i = 0; i < _targets.Length; i++)
                    _suppress(_targets[i]);
            }
            else if (applyPreset)
                _handBack(_graphics, _releaseTargets);
            else
                ReleaseTargets();
        }

        private void ReleaseTargets()
        {
            Held = false;
            for (int i = 0; i < _targets.Length; i++)
                _release(_targets[i]);
        }
    }
}
