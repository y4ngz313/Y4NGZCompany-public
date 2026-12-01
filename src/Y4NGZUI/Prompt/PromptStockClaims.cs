using System;

namespace Y4NGZUI
{
    /// <summary>One balanced ownership lease over the live control tips and hold graphic.</summary>
    internal sealed class PromptStockClaims<T> where T : class
    {
        private readonly Action<T> _suppress;
        private readonly Action<T> _release;
        private readonly Action _restore;
        private T[] _sources;

        internal PromptStockClaims(Action<T> suppress, Action<T> release)
        {
            _suppress = suppress ?? throw new ArgumentNullException(nameof(suppress));
            _release = release ?? throw new ArgumentNullException(nameof(release));
            _restore = Restore;
        }

        internal void Sync(bool owned, T[] sources)
        {
            if (!owned || !ReferenceEquals(_sources, sources))
                Release();
            if (!owned || sources == null)
                return;

            _sources = sources;
            // Reassert after vanilla animations or the shared registry's round-start failsafe.
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] != null)
                    _suppress(sources[i]);
            }
        }

        internal void Release()
        {
            if (_sources == null)
                return;
            StockHudHandback.HandBack(_sources, _restore);
        }

        private void Restore()
        {
            T[] sources = _sources;
            _sources = null;
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] != null)
                    _release(sources[i]);
            }
        }
    }
}
