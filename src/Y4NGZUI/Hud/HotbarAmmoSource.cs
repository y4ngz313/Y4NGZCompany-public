using System;
using System.Reflection;

namespace Y4NGZUI
{
    /// <summary>
    /// A provider's per-item read with two numbers, bound: <c>TryGetHotbarAmmo</c> (rounds loaded and capacity) and
    /// <c>TryGetHotbarPull</c> (pulls landed and pulls needed). False for an item without that readout.
    /// </summary>
    internal delegate bool HotbarAmmoRead<in TItem>(TItem item, out int rounds, out int capacity);

    /// <summary>A provider's <c>TryGetHotbarSpare</c>, bound: true with the spare rounds carried for <paramref name="item"/>'s gun.</summary>
    internal delegate bool HotbarSpareRead<in TItem>(TItem item, out int spare);

    /// <summary>A provider's <c>TryGetHotbarThrowable</c>, bound: true with the throwable slot's icon, count and whether it is held.</summary>
    internal delegate bool HotbarThrowableRead<TIcon>(out TIcon icon, out int count, out bool held);

    /// <summary>A provider's <c>TryGetHotbarKeys</c>, bound: the reload and throw key labels, null or empty when unbound.</summary>
    internal delegate bool HotbarKeysRead(out string reload, out string throwKey);

    /// <summary>
    /// The one ammo provider behind <see cref="HotbarAmmoProvider"/>, for items of type <typeparamref name="TItem"/> (the
    /// game's <c>GrabbableObject</c>) and icons of type <typeparamref name="TIcon"/> (its <c>Sprite</c>); stand-ins in the
    /// regression suites. A provider is any object with a public instance method
    /// <c>bool TryGetHotbarAmmo(TItem item, out int rounds, out int capacity)</c>; it may also have
    /// <c>bool TryGetHotbarSpare(TItem item, out int spare)</c>, <c>bool TryGetHotbarPull(TItem item, out int landed, out int needed)</c>,
    /// <c>bool TryGetHotbarThrowable(out TIcon icon, out int count, out bool held)</c> and
    /// <c>bool TryGetHotbarKeys(out string reload, out string throwKey)</c>. Each is found once at registration by exact
    /// name, return and parameter types and bound to a delegate, so a read is one delegate call: no reflection and no
    /// allocation. An optional member that is missing or has another signature stays unbound and reads false. The last
    /// registration wins; an object without <c>TryGetHotbarAmmo</c> is refused and the earlier provider kept. A read that
    /// throws has no answer, and the provider stays registered; each member's first throw is reported once through
    /// the callback given at construction, again only after another registration. Engine-free.
    /// </summary>
    internal sealed class HotbarAmmoSource<TItem, TIcon>
        where TItem : class
        where TIcon : class
    {
        internal const string MethodName = "TryGetHotbarAmmo";
        internal const string SpareName = "TryGetHotbarSpare";
        internal const string PullName = "TryGetHotbarPull";
        internal const string ThrowableName = "TryGetHotbarThrowable";
        internal const string KeysName = "TryGetHotbarKeys";

        private static readonly Type IntOut = typeof(int).MakeByRefType();
        private static readonly Type[] TwoNumbers = { typeof(TItem), IntOut, IntOut };
        private static readonly Type[] OneNumber = { typeof(TItem), IntOut };
        private static readonly Type[] Throwable = { typeof(TIcon).MakeByRefType(), IntOut, typeof(bool).MakeByRefType() };
        private static readonly Type[] Keys = { typeof(string).MakeByRefType(), typeof(string).MakeByRefType() };

        /// <summary>One bit per member, bit <c>i</c> for <see cref="MemberNames"/>[i]: bound (<see cref="BoundMembers"/>) or reported thrown.</summary>
        internal const int AmmoBit = 1, SpareBit = 2, PullBit = 4, ThrowableBit = 8, KeysBit = 16;

        /// <summary>The members the frame's readout needs besides <c>TryGetHotbarAmmo</c>.</summary>
        internal const int ReadoutBits = SpareBit | PullBit | ThrowableBit | KeysBit;

        internal static readonly string[] MemberNames = { MethodName, SpareName, PullName, ThrowableName, KeysName };

        private object _provider;
        private HotbarAmmoRead<TItem> _read;
        private HotbarSpareRead<TItem> _spare;
        private HotbarAmmoRead<TItem> _pull;
        private HotbarThrowableRead<TIcon> _throwable;
        private HotbarKeysRead _keys;
        // The members whose first throw since the last registration has been reported.
        private int _threw;

        // Called on each member's first throw, with the provider, the member's name and what it threw; null for none.
        private readonly Action<object, string, Exception> _firstThrow;

        /// <param name="firstThrow">Called on each member's first throw, with the provider, the member's name and what it threw.</param>
        internal HotbarAmmoSource(Action<object, string, Exception> firstThrow = null) => _firstThrow = firstThrow;

        internal bool IsRegistered => _read != null;

        /// <summary>Changes with every registration, unregister and reset, so a cache of the answers asks again.</summary>
        internal int Version { get; private set; }

        /// <summary>The bound members' bits.</summary>
        internal int BoundMembers =>
            (_read != null ? AmmoBit : 0) | (_spare != null ? SpareBit : 0) | (_pull != null ? PullBit : 0)
            | (_throwable != null ? ThrowableBit : 0) | (_keys != null ? KeysBit : 0);

        /// <summary>True while the provider binds the spare, pull, throwable and keys members.</summary>
        internal bool BindsReadout => (BoundMembers & ReadoutBits) == ReadoutBits;

        /// <summary>
        /// Makes <paramref name="provider"/> the provider, replacing every member of the earlier one (null where it lacks
        /// one) and clearing every reported throw; false, and nothing changed, for null or an object without
        /// <c>TryGetHotbarAmmo</c>.
        /// </summary>
        internal bool Register(object provider)
        {
            HotbarAmmoRead<TItem> read = Bind<HotbarAmmoRead<TItem>>(provider, MethodName, TwoNumbers);
            if (read == null)
                return false;

            _provider = provider;
            _read = read;
            _spare = Bind<HotbarSpareRead<TItem>>(provider, SpareName, OneNumber);
            _pull = Bind<HotbarAmmoRead<TItem>>(provider, PullName, TwoNumbers);
            _throwable = Bind<HotbarThrowableRead<TIcon>>(provider, ThrowableName, Throwable);
            _keys = Bind<HotbarKeysRead>(provider, KeysName, Keys);
            _threw = 0;
            Version++;
            return true;
        }

        /// <summary>Drops <paramref name="provider"/> when it is the registered one; any other object changes nothing.</summary>
        internal void Unregister(object provider)
        {
            if (_provider != null && ReferenceEquals(_provider, provider))
                Reset();
        }

        internal void Reset()
        {
            _provider = null;
            _read = null;
            _spare = null;
            _pull = null;
            _throwable = null;
            _keys = null;
            _threw = 0;
            Version++;
        }

        /// <summary>
        /// The provider's answer for <paramref name="item"/>: true with its rounds and capacity; false, with both 0, without a
        /// provider, for a null item, when the provider answers false and when it throws (the first throw reported).
        /// </summary>
        internal bool TryRead(TItem item, out int rounds, out int capacity)
        {
            HotbarAmmoRead<TItem> read = _read;
            if (read != null && item != null)
            {
                try
                {
                    if (read(item, out rounds, out capacity))
                        return true;
                }
                catch (Exception e)
                {
                    Threw(AmmoBit, MethodName, e);
                }
            }

            rounds = capacity = 0;
            return false;
        }

        /// <summary>The spare rounds for <paramref name="item"/>'s gun; false, with 0, as <see cref="TryRead"/>.</summary>
        internal bool TryReadSpare(TItem item, out int spare)
        {
            HotbarSpareRead<TItem> read = _spare;
            if (read != null && item != null)
            {
                try
                {
                    if (read(item, out spare))
                        return true;
                }
                catch (Exception e)
                {
                    Threw(SpareBit, SpareName, e);
                }
            }

            spare = 0;
            return false;
        }

        /// <summary>The pulls landed and needed to start <paramref name="item"/>; false, with both 0, as <see cref="TryRead"/>.</summary>
        internal bool TryReadPull(TItem item, out int landed, out int needed)
        {
            HotbarAmmoRead<TItem> read = _pull;
            if (read != null && item != null)
            {
                try
                {
                    if (read(item, out landed, out needed))
                        return true;
                }
                catch (Exception e)
                {
                    Threw(PullBit, PullName, e);
                }
            }

            landed = needed = 0;
            return false;
        }

        /// <summary>The throwable slot: true with its icon, count and whether it is held; false, with null, 0 and false, without an answer.</summary>
        internal bool TryReadThrowable(out TIcon icon, out int count, out bool held)
        {
            HotbarThrowableRead<TIcon> read = _throwable;
            if (read != null)
            {
                try
                {
                    if (read(out icon, out count, out held))
                        return true;
                }
                catch (Exception e)
                {
                    Threw(ThrowableBit, ThrowableName, e);
                }
            }

            icon = null;
            count = 0;
            held = false;
            return false;
        }

        /// <summary>The reload and throw key labels; false, with both null, without an answer.</summary>
        internal bool TryReadKeys(out string reload, out string throwKey)
        {
            HotbarKeysRead read = _keys;
            if (read != null)
            {
                try
                {
                    if (read(out reload, out throwKey))
                        return true;
                }
                catch (Exception e)
                {
                    Threw(KeysBit, KeysName, e);
                }
            }

            reload = throwKey = null;
            return false;
        }

        // A provider that throws has no answer for this read, as the reticle provider's fallback.
        private void Threw(int member, string name, Exception thrown)
        {
            if ((_threw & member) != 0)
                return;
            _threw |= member;
            _firstThrow?.Invoke(_provider, name, thrown);
        }

        // The public instance method `name` returning bool with exactly `parameters` (a by-ref one must be `out`), bound to
        // the provider; null when there is none.
        private static TDelegate Bind<TDelegate>(object provider, string name, Type[] parameters)
            where TDelegate : Delegate
        {
            if (provider == null)
                return null;

            try
            {
                MethodInfo method = provider.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, parameters, null);
                if (method == null || method.ReturnType != typeof(bool))
                    return null;
                ParameterInfo[] found = method.GetParameters();
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (found[i].ParameterType != parameters[i] || (parameters[i].IsByRef && !found[i].IsOut))
                        return null;
                }

                return Delegate.CreateDelegate(typeof(TDelegate), provider, method, false) as TDelegate;
            }
            catch
            {
                return null;
            }
        }
    }
}
