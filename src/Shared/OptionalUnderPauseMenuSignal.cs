using System;
using System.Reflection;

namespace Y4NGZ.Compatibility
{
    // Compiled into each caller: an old Core cannot supply a new adapter.
    // Bind once; HUD ticks perform no reflection or exception handling.
    internal sealed class OptionalUnderPauseMenuSignal
    {
        private readonly Func<bool> _read;
        private readonly Action<Action<bool>> _subscribe;
        private readonly Action<Action<bool>> _unsubscribe;
        private readonly Action<Func<bool>> _installProbe;
        private readonly Action<bool> _publish;

        internal OptionalUnderPauseMenuSignal(Type signal, Action<string> warn)
        {
            var read = Bind<Func<bool>>(signal, "get_IsVisibleUnderPauseMenu");
            var subscribe = Bind<Action<Action<bool>>>(signal, "add_UnderPauseMenuChanged");
            var unsubscribe = Bind<Action<Action<bool>>>(signal, "remove_UnderPauseMenuChanged");
            var install = Bind<Action<Func<bool>>>(signal, "InstallUnderPauseMenuLiveProbe");
            var publish = Bind<Action<bool>>(signal, "SetUnderPauseMenu");
            if (read != null && subscribe != null && unsubscribe != null && install != null && publish != null)
            {
                _read = read;
                _subscribe = subscribe;
                _unsubscribe = unsubscribe;
                _installProbe = install;
                _publish = publish;
                return;
            }

            _read = Bind<Func<bool>>(signal, "get_IsVisible");
            _subscribe = Bind<Action<Action<bool>>>(signal, "add_Changed");
            _unsubscribe = Bind<Action<Action<bool>>>(signal, "remove_Changed");
            // The legacy publisher still owns its channel. Never publish a pause-independent
            // value into it, which would make overlay consumers draw over the pause menu.
            warn?.Invoke("[HUD compatibility] Core lacks the pause-independent visibility channel. " +
                "Using legacy visibility (HUD hides during pause); install the rebuilt Y4NGZCore package.");
        }

        internal bool IsVisible => _read();
        internal void Subscribe(Action<bool> handler) => _subscribe(handler);
        internal void Unsubscribe(Action<bool> handler) => _unsubscribe(handler);
        internal void InstallLiveProbe(Func<bool> probe) => _installProbe?.Invoke(probe);
        internal void Publish(bool visible) => _publish?.Invoke(visible);

        private static T Bind<T>(Type signal, string member) where T : Delegate
        {
            var method = signal.GetMethod(member, BindingFlags.Public | BindingFlags.Static);
            return method == null ? null : Delegate.CreateDelegate(typeof(T), method, false) as T;
        }
    }
}
