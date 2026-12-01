using System;
using System.Reflection;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>#1882: the listener pair of BloodVFX's gore signal a <see cref="VisorBloodSplashBinding"/> bound.</summary>
    internal enum VisorBloodSplashBindingKind
    {
        /// <summary>The type offers no complete pair; nothing subscribes.</summary>
        None,

        /// <summary><c>Subscribe</c> and <c>Unsubscribe</c>: the handler gets isGib false and <c>Color.clear</c>.</summary>
        Plain,

        /// <summary><c>SubscribeWithGibFlag</c> and <c>UnsubscribeWithGibFlag</c>: the handler gets the gib flag and <c>Color.clear</c>.</summary>
        GibFlag,

        /// <summary><c>SubscribeWithTint</c> and <c>UnsubscribeWithTint</c>: the handler gets the gib flag and the burst's tint.</summary>
        Tint,
    }

    /// <summary>
    /// #1882: how the visor blood splash listens to <c>BloodFXGoreSignal</c>, found by reflection because BloodVFX is an
    /// optional sibling. Given the signal type and one handler it binds the best complete listener pair the type offers:
    /// <c>SubscribeWithTint</c>/<c>UnsubscribeWithTint</c>, else <c>SubscribeWithGibFlag</c>/<c>UnsubscribeWithGibFlag</c>,
    /// else <c>Subscribe</c>/<c>Unsubscribe</c>. A pair counts only when both of its methods are public static void and
    /// take exactly one parameter of the pair's listener type; a half pair falls through to the next. The handler hears
    /// every burst whichever pair bound: a value an older pair does not carry reaches it as isGib false and
    /// <c>Color.clear</c> (alpha 0, the authored red). Every delegate, the adapters for the older pairs included, is made
    /// here once, so subscribing, unsubscribing and each burst allocate nothing. Nothing here catches: a reflection fault
    /// or a signal method that throws reaches the caller, which owns the warning and the disable.
    /// </summary>
    internal sealed class VisorBloodSplashBinding
    {
        private const string SubscribeTint = "SubscribeWithTint";
        private const string UnsubscribeTint = "UnsubscribeWithTint";
        private const string SubscribeGibFlag = "SubscribeWithGibFlag";
        private const string UnsubscribeGibFlag = "UnsubscribeWithGibFlag";
        private const string SubscribePlain = "Subscribe";
        private const string UnsubscribePlain = "Unsubscribe";

        private readonly Action<Vector3, Vector3, float, bool, Color> _handler;

        // Exactly the pair Kind names is set, with its adapter for the older pairs; None sets none of them.
        private readonly Action<Action<Vector3, Vector3, float, bool, Color>> _subscribeTint;
        private readonly Action<Action<Vector3, Vector3, float, bool, Color>> _unsubscribeTint;
        private readonly Action<Action<Vector3, Vector3, float, bool>> _subscribeGibFlag;
        private readonly Action<Action<Vector3, Vector3, float, bool>> _unsubscribeGibFlag;
        private readonly Action<Vector3, Vector3, float, bool> _gibFlagListener;
        private readonly Action<Action<Vector3, Vector3, float>> _subscribePlain;
        private readonly Action<Action<Vector3, Vector3, float>> _unsubscribePlain;
        private readonly Action<Vector3, Vector3, float> _plainListener;

        /// <summary>
        /// Binds <paramref name="handler"/> to the best complete listener pair of <paramref name="signal"/>; a null
        /// <paramref name="signal"/> binds nothing. Subscribes nothing yet: see <see cref="Subscribe"/>.
        /// </summary>
        internal VisorBloodSplashBinding(Type signal, Action<Vector3, Vector3, float, bool, Color> handler)
        {
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            if (signal == null)
                return;

            MethodInfo subscribe = FindListenerMethod(signal, SubscribeTint, typeof(Action<Vector3, Vector3, float, bool, Color>));
            MethodInfo unsubscribe = FindListenerMethod(signal, UnsubscribeTint, typeof(Action<Vector3, Vector3, float, bool, Color>));
            if (subscribe != null && unsubscribe != null)
            {
                _subscribeTint = Call<Action<Action<Vector3, Vector3, float, bool, Color>>>(subscribe);
                _unsubscribeTint = Call<Action<Action<Vector3, Vector3, float, bool, Color>>>(unsubscribe);
                Bound(VisorBloodSplashBindingKind.Tint, SubscribeTint, UnsubscribeTint);
                return;
            }

            subscribe = FindListenerMethod(signal, SubscribeGibFlag, typeof(Action<Vector3, Vector3, float, bool>));
            unsubscribe = FindListenerMethod(signal, UnsubscribeGibFlag, typeof(Action<Vector3, Vector3, float, bool>));
            if (subscribe != null && unsubscribe != null)
            {
                _subscribeGibFlag = Call<Action<Action<Vector3, Vector3, float, bool>>>(subscribe);
                _unsubscribeGibFlag = Call<Action<Action<Vector3, Vector3, float, bool>>>(unsubscribe);
                _gibFlagListener = OnGibFlagBurst;
                Bound(VisorBloodSplashBindingKind.GibFlag, SubscribeGibFlag, UnsubscribeGibFlag);
                return;
            }

            subscribe = FindListenerMethod(signal, SubscribePlain, typeof(Action<Vector3, Vector3, float>));
            unsubscribe = FindListenerMethod(signal, UnsubscribePlain, typeof(Action<Vector3, Vector3, float>));
            if (subscribe != null && unsubscribe != null)
            {
                _subscribePlain = Call<Action<Action<Vector3, Vector3, float>>>(subscribe);
                _unsubscribePlain = Call<Action<Action<Vector3, Vector3, float>>>(unsubscribe);
                _plainListener = OnPlainBurst;
                Bound(VisorBloodSplashBindingKind.Plain, SubscribePlain, UnsubscribePlain);
            }
        }

        /// <summary>The pair bound; <see cref="VisorBloodSplashBindingKind.None"/> when the type offers no complete one.</summary>
        internal VisorBloodSplashBindingKind Kind { get; private set; }

        /// <summary>The bound pair's subscribe method name, for log lines; null for <see cref="VisorBloodSplashBindingKind.None"/>.</summary>
        internal string SubscribeName { get; private set; }

        /// <summary>The bound pair's unsubscribe method name, for log lines; null for <see cref="VisorBloodSplashBindingKind.None"/>.</summary>
        internal string UnsubscribeName { get; private set; }

        /// <summary>
        /// Subscribes the handler through the bound pair: true when it called the pair, false for
        /// <see cref="VisorBloodSplashBindingKind.None"/>. The signal ignores a listener already subscribed.
        /// </summary>
        internal bool Subscribe()
        {
            switch (Kind)
            {
                case VisorBloodSplashBindingKind.Tint:
                    _subscribeTint(_handler);
                    return true;
                case VisorBloodSplashBindingKind.GibFlag:
                    _subscribeGibFlag(_gibFlagListener);
                    return true;
                case VisorBloodSplashBindingKind.Plain:
                    _subscribePlain(_plainListener);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Unsubscribes exactly the delegate <see cref="Subscribe"/> added: true when it called the pair, false for
        /// <see cref="VisorBloodSplashBindingKind.None"/>.
        /// </summary>
        internal bool Unsubscribe()
        {
            switch (Kind)
            {
                case VisorBloodSplashBindingKind.Tint:
                    _unsubscribeTint(_handler);
                    return true;
                case VisorBloodSplashBindingKind.GibFlag:
                    _unsubscribeGibFlag(_gibFlagListener);
                    return true;
                case VisorBloodSplashBindingKind.Plain:
                    _unsubscribePlain(_plainListener);
                    return true;
                default:
                    return false;
            }
        }

        private void Bound(VisorBloodSplashBindingKind kind, string subscribeName, string unsubscribeName)
        {
            Kind = kind;
            SubscribeName = subscribeName;
            UnsubscribeName = unsubscribeName;
        }

        // A public static void method taking exactly one parameter of exactly the listener type, or null. The binder's
        // assignability rule alone would also accept a parameter of a base type such as Delegate or object.
        private static MethodInfo FindListenerMethod(Type signal, string name, Type listenerType)
        {
            MethodInfo method = signal.GetMethod(name, BindingFlags.Public | BindingFlags.Static, null, new[] { listenerType }, null);
            if (method == null || method.ReturnType != typeof(void))
                return null;

            ParameterInfo[] parameters = method.GetParameters();
            return parameters.Length == 1 && parameters[0].ParameterType == listenerType ? method : null;
        }

        private static T Call<T>(MethodInfo method) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), method);

        private void OnGibFlagBurst(Vector3 origin, Vector3 direction, float weight, bool isGib) =>
            _handler(origin, direction, weight, isGib, Color.clear);

        private void OnPlainBurst(Vector3 origin, Vector3 direction, float weight) =>
            _handler(origin, direction, weight, false, Color.clear);
    }
}
