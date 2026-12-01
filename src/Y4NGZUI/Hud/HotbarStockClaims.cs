using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S2): the stock hotbar objects our renderer hides while it owns a surface, read live on
    /// every call so a replaced or extended slot array is seen on the next <see cref="HotbarStockClaims{T}.Sync"/>.
    /// </summary>
    internal interface IHotbarStockObjects<T> where T : class
    {
        /// <summary>Slot frames, slot icons and <c>holdingTwoHandedItem</c>: the Hotbar surface.</summary>
        int MainCount { get; }

        /// <summary>May be null.</summary>
        T GetMain(int index);

        /// <summary>Utility frame, icon and key text: the UtilitySlot surface.</summary>
        int UtilityCount { get; }

        /// <summary>May be null.</summary>
        T GetUtility(int index);
    }

    /// <summary>
    /// #1523 (S2): the suppression claims on the stock hotbar, one group per surface. While a group's
    /// surface is owned every live non-null object in it is suppressed exactly once, and an object
    /// that leaves the live set (array replaced or shrunk) is released. Losing a surface hands back
    /// exactly that group through <c>handBack(objects, restore)</c>, whose <c>restore</c> releases each
    /// one, so the stock color comes back before the preset tint (<see cref="StockHudHandback"/>);
    /// the other group is untouched.
    ///
    /// <para>Engine-free on purpose: <c>GlobalUiToggleRegression</c> links this file and drives it with
    /// counting delegates. A sync that changes nothing calls neither delegate and allocates nothing;
    /// the hand-back array is reused while its length matches.</para>
    /// </summary>
    internal sealed class HotbarStockClaims<T> where T : class
    {
        private readonly Action<T> _suppress;
        private readonly Action<T> _release;
        private readonly Action<object[], Action> _handBack;
        private readonly ClaimGroup _main;
        private readonly ClaimGroup _utility;

        public HotbarStockClaims(Action<T> suppress, Action<T> release, Action<object[], Action> handBack = null)
        {
            _suppress = suppress ?? throw new ArgumentNullException(nameof(suppress));
            _release = release ?? throw new ArgumentNullException(nameof(release));
            _handBack = handBack ?? StockHudHandback.HandBack;
            _main = new ClaimGroup(release);
            _utility = new ClaimGroup(release);
        }

        public int MainClaimCount => _main.Held.Count;

        public int UtilityClaimCount => _utility.Held.Count;

        public void Sync(bool hotbarOwned, bool utilityOwned, IHotbarStockObjects<T> objects)
        {
            if (hotbarOwned)
                Claim(_main, objects, true);
            else
                HandBack(_main);

            if (utilityOwned)
                Claim(_utility, objects, false);
            else
                HandBack(_utility);
        }

        /// <summary>Teardown: hands back every held claim.</summary>
        public void ReleaseAll()
        {
            HandBack(_main);
            HandBack(_utility);
        }

        private void Claim(ClaimGroup group, IHotbarStockObjects<T> objects, bool main)
        {
            int stamp = ++group.Stamp;
            int count = main ? objects.MainCount : objects.UtilityCount;
            for (int i = 0; i < count; i++)
            {
                T target = main ? objects.GetMain(i) : objects.GetUtility(i);
                if (target == null)
                    continue;

                if (group.Stamps.TryGetValue(target, out int seen))
                {
                    if (seen != stamp)
                        group.Stamps[target] = stamp;
                    continue;
                }

                _suppress(target);
                group.Held.Add(target);
                group.Stamps.Add(target, stamp);
            }

            List<T> held = group.Held;
            for (int i = held.Count - 1; i >= 0; i--)
            {
                T target = held[i];
                if (group.Stamps[target] == stamp)
                    continue;

                // Left the live set: swap-remove so the order of the rest does not matter.
                group.Stamps.Remove(target);
                held[i] = held[held.Count - 1];
                held.RemoveAt(held.Count - 1);
                _release(target);
            }
        }

        private void HandBack(ClaimGroup group)
        {
            List<T> held = group.Held;
            int count = held.Count;
            if (count == 0)
                return;

            if (group.HandedBack.Length != count)
                group.HandedBack = new object[count];
            for (int i = 0; i < count; i++)
                group.HandedBack[i] = held[i];
            held.Clear();
            group.Stamps.Clear();

            group.Pending = count;
            try
            {
                _handBack(group.HandedBack, group.Restore);
            }
            finally
            {
                // A hand-back that never restored still owes the releases: claims stay balanced.
                group.Restore();
                Array.Clear(group.HandedBack, 0, count);
            }
        }

        private sealed class ClaimGroup
        {
            internal readonly List<T> Held = new List<T>();
            internal readonly Dictionary<T, int> Stamps = new Dictionary<T, int>(ReferenceComparer.Instance);
            internal readonly Action Restore;
            internal object[] HandedBack = Array.Empty<object>();
            internal int Stamp;
            internal int Pending;
            private readonly Action<T> _release;

            internal ClaimGroup(Action<T> release)
            {
                _release = release;
                Restore = ReleasePending;
            }

            // Releases each handed-back object once, however many times the hand-back calls it.
            private void ReleasePending()
            {
                int count = Pending;
                Pending = 0;
                for (int i = 0; i < count; i++)
                    _release((T)HandedBack[i]);
            }
        }

        // Unity objects override Equals; a claim is about the reference itself.
        private sealed class ReferenceComparer : IEqualityComparer<T>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(T x, T y) => ReferenceEquals(x, y);

            public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
