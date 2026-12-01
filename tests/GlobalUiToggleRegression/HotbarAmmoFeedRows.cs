using System;
using System.Collections.Generic;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The hotbar ammo provider's binding (<see cref="HotbarAmmoSource{TItem, TIcon}"/> over a stand-in item and icon),
    /// engine-free: the required ammo read, the optional spare, pull, throwable and keys members, which signatures bind,
    /// what a throwing member reads and reports, and that every read is allocation-free.
    /// </summary>
    internal static class HotbarAmmoFeedRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            ProviderBindsOnceAndLastWins(assert);
            OptionalMembersBindByExactSignature(assert);
            ReRegisteringDropsStaleMembers(assert);
            ThrowingMembersReportOnceEach(assert);
            ReadsAllocateNothing(assert);
        }

        private static void ProviderBindsOnceAndLastWins(Action<bool, string> assert)
        {
            int reported = 0;
            object reportedBy = null;
            var source = new HotbarAmmoSource<Gun, Icon>((provider, member, thrown) =>
            {
                reported++;
                reportedBy = provider;
            });
            var rifle = new Gun { Rounds = 17, Capacity = 30, HasBar = true };
            var knife = new Gun { Rounds = 3, Capacity = 4, HasBar = false };
            var first = new GoodProvider(0);
            var second = new GoodProvider(100);

            bool refused = !source.Register(null) && !source.Register(new object()) && !source.Register(new RefProvider())
                && !source.Register(new IntProvider()) && !source.IsRegistered && !source.TryRead(rifle, out _, out _);
            bool good = source.Register(first) && source.IsRegistered
                && source.TryRead(rifle, out int rounds, out int capacity) && rounds == 17 && capacity == 30
                && !source.TryRead(knife, out int knifeRounds, out int knifeCapacity) && knifeRounds == 0 && knifeCapacity == 0
                && !source.TryRead(null, out _, out _);
            bool keptOnRefusal = !source.Register(new RefProvider()) && source.TryRead(rifle, out rounds, out _) && rounds == 17;
            bool lastWins = source.Register(second) && source.TryRead(rifle, out rounds, out capacity) && rounds == 117 && capacity == 130;
            source.Unregister(first);
            bool otherKept = source.IsRegistered && source.TryRead(rifle, out rounds, out _) && rounds == 117;
            source.Unregister(second);
            bool dropped = !source.IsRegistered && !source.TryRead(rifle, out _, out _);
            var throwing = new ThrowingProvider();
            bool thrower = source.Register(throwing) && !source.TryRead(rifle, out rounds, out capacity) && rounds == 0
                && capacity == 0 && source.IsRegistered && !source.TryRead(knife, out _, out _) && reported == 1
                && ReferenceEquals(reportedBy, throwing);
            bool reportedAgain = source.Register(new ThrowingProvider()) && !source.TryRead(rifle, out _, out _) && reported == 2;
            source.Reset();
            bool reset = !source.IsRegistered && !source.TryRead(rifle, out _, out _);
            assert(refused && good && keptOnRefusal && lastWins && otherKept && dropped && thrower && reportedAgain && reset,
                $"VF-AMMO-FEED: an object with public bool TryGetHotbarAmmo(item, out int, out int) registers and answers its own guns (true with rounds and capacity) and refuses the rest (false, 0 and 0); null, a plain object, ref parameters or a non-bool return are refused and keep the earlier provider; the last registration wins and unregistering another object changes nothing; unregistering it or a reset leaves none; a provider that throws answers false and stays registered, its first throw reported once with the provider over two reads, and a new registration's first throw reported again (got refused {refused}, good {good}, kept {keptOnRefusal}, last wins {lastWins}, other kept {otherKept}, dropped {dropped}, thrower {thrower}, reported {reported}, again {reportedAgain}, reset {reset}).");
        }

        private static void OptionalMembersBindByExactSignature(Action<bool, string> assert)
        {
            var source = new HotbarAmmoSource<Gun, Icon>();
            var rifle = new Gun { Rounds = 17, Capacity = 30, HasBar = true, Spare = 45, HasSpare = true };
            var saw = new Gun { Landed = 1, Needed = 3, HasPull = true };

            bool old = source.Register(new OldProvider()) && source.IsRegistered && !source.BindsReadout && NoReadout(source, rifle, saw);

            bool spareOnly = source.Register(new SpareOnly()) && !source.BindsReadout
                && source.TryReadSpare(rifle, out int spare) && spare == 45
                && !source.TryReadPull(saw, out _, out _) && !source.TryReadThrowable(out _, out _, out _) && !source.TryReadKeys(out _, out _);
            bool pullOnly = source.Register(new PullOnly()) && !source.BindsReadout
                && source.TryReadPull(saw, out int landed, out int needed) && landed == 1 && needed == 3
                && !source.TryReadPull(new Gun { Landed = 2, Needed = 5 }, out landed, out needed) && landed == 0 && needed == 0
                && !source.TryReadSpare(rifle, out _) && !source.TryReadThrowable(out _, out _, out _) && !source.TryReadKeys(out _, out _);
            bool throwableOnly = source.Register(new ThrowableOnly()) && !source.BindsReadout
                && source.TryReadThrowable(out Icon icon, out int count, out bool held) && ReferenceEquals(icon, Icon.Grenade) && count == 2 && held
                && !source.TryReadSpare(rifle, out _) && !source.TryReadPull(saw, out _, out _) && !source.TryReadKeys(out _, out _);
            bool keysOnly = source.Register(new KeysOnly()) && !source.BindsReadout
                && source.TryReadKeys(out string reload, out string throwKey) && reload == "R" && throwKey == "G"
                && !source.TryReadSpare(rifle, out _) && !source.TryReadPull(saw, out _, out _) && !source.TryReadThrowable(out _, out _, out _);

            var full = new FullProvider();
            bool all = source.Register(full) && source.BindsReadout
                && source.TryReadSpare(rifle, out spare) && spare == 45
                && !source.TryReadSpare(new Gun { Spare = 9 }, out spare) && spare == 0 && !source.TryReadSpare(null, out _)
                && source.TryReadPull(saw, out landed, out needed) && landed == 1 && needed == 3 && !source.TryReadPull(null, out _, out _)
                && source.TryReadThrowable(out icon, out count, out held) && ReferenceEquals(icon, Icon.Grenade) && count == 2 && held
                && source.TryReadKeys(out reload, out throwKey) && reload == "R" && throwKey == "G";
            full.ThrowableShown = false;
            bool noThrowable = !source.TryReadThrowable(out icon, out count, out held) && icon == null && count == 0 && !held;

            bool shapes = source.Register(new WrongShapeProvider()) && source.IsRegistered && !source.BindsReadout
                && NoReadout(source, rifle, saw);
            bool types = source.Register(new WrongTypeProvider()) && source.IsRegistered && !source.BindsReadout
                && NoReadout(source, rifle, saw);
            bool rejectedKeepsFull = source.Register(full) && !source.Register(new MembersWithoutAmmo()) && source.BindsReadout;
            source.Unregister(full);
            bool unregistered = !source.IsRegistered && !source.BindsReadout && NoReadout(source, rifle, saw);
            source.Register(full);
            source.Reset();
            bool reset = !source.BindsReadout && NoReadout(source, rifle, saw);
            assert(old && spareOnly && pullOnly && throwableOnly && keysOnly && all && noThrowable && shapes && types
                    && rejectedKeepsFull && unregistered && reset,
                $"VF-AMMO-MEMBERS: a provider with only TryGetHotbarAmmo registers and reads no spare, pull, throwable or keys, so it does not bind the readout; each optional member present alone binds and reads its own answer while the other three read false; all four bind the readout and read the spare, the pulls landed and needed, the throwable's icon, count and held flag and the key labels, and an item or a throwable without an answer reads false with zeroed outs; a member with another return type, ref instead of out or another parameter type (a base item type, another icon or number type) stays unbound while the provider still registers; an object with the members but no TryGetHotbarAmmo is refused and keeps the earlier provider; an unregister or a reset drops every member (got old {old}, spare only {spareOnly}, pull only {pullOnly}, throwable only {throwableOnly}, keys only {keysOnly}, all {all}, no throwable {noThrowable}, wrong shapes {shapes}, wrong types {types}, refused keeps {rejectedKeepsFull}, unregistered {unregistered}, reset {reset}).");
        }

        private static void ReRegisteringDropsStaleMembers(Action<bool, string> assert)
        {
            const int All = HotbarAmmoSource<Gun, Icon>.AmmoBit | HotbarAmmoSource<Gun, Icon>.ReadoutBits;
            const int AmmoAndSpare = HotbarAmmoSource<Gun, Icon>.AmmoBit | HotbarAmmoSource<Gun, Icon>.SpareBit;
            var source = new HotbarAmmoSource<Gun, Icon>();
            var rifle = new Gun { Rounds = 17, Capacity = 30, HasBar = true, Spare = 45, HasSpare = true };
            var saw = new Gun { Landed = 1, Needed = 3, HasPull = true };
            int version = source.Version;

            bool full = source.Register(new FullProvider()) && source.BoundMembers == All && source.Version != version;
            version = source.Version;
            bool fewer = source.Register(new SpareOnly()) && source.BoundMembers == AmmoAndSpare && !source.BindsReadout
                && source.Version != version && source.TryReadSpare(rifle, out int spare) && spare == 45
                && !source.TryReadPull(saw, out _, out _) && !source.TryReadThrowable(out _, out _, out _) && !source.TryReadKeys(out _, out _);
            version = source.Version;
            bool oldest = source.Register(new OldProvider()) && source.BoundMembers == HotbarAmmoSource<Gun, Icon>.AmmoBit
                && source.Version != version && NoReadout(source, rifle, saw);
            version = source.Version;
            bool refusedKeeps = !source.Register(new MembersWithoutAmmo()) && source.Version == version
                && source.BoundMembers == HotbarAmmoSource<Gun, Icon>.AmmoBit;
            source.Reset();
            bool reset = source.BoundMembers == 0 && source.Version != version;
            assert(full && fewer && oldest && refusedKeeps && reset,
                $"VF-AMMO-REREG: re-registering replaces all five members, so a provider with fewer members than the last one drops the stale ones (all five, then ammo and spare, then ammo alone, each reading only its own); every registration and reset changes the version a cache asks again on, and a refused one changes nothing (got full {full}, fewer {fewer}, ammo only {oldest}, refused {refusedKeeps}, reset {reset}).");
        }

        private static void ThrowingMembersReportOnceEach(Action<bool, string> assert)
        {
            var reports = new List<string>();
            object reportedBy = null;
            var source = new HotbarAmmoSource<Gun, Icon>((provider, member, thrown) =>
            {
                reports.Add(member);
                reportedBy = provider;
            });
            var rifle = new Gun { Rounds = 17, Capacity = 30, HasBar = true, Spare = 45, HasSpare = true };
            var throwing = new ThrowingMembers();

            bool bound = source.Register(throwing) && source.BindsReadout;
            bool spare = !source.TryReadSpare(rifle, out int spareRounds) && spareRounds == 0
                && !source.TryReadSpare(rifle, out spareRounds) && spareRounds == 0 && reports.Count == 1;
            bool pull = !source.TryReadPull(rifle, out int landed, out int needed) && landed == 0 && needed == 0
                && !source.TryReadPull(rifle, out _, out _) && reports.Count == 2;
            bool throwable = !source.TryReadThrowable(out Icon icon, out int count, out bool held) && icon == null && count == 0 && !held
                && !source.TryReadThrowable(out _, out _, out _) && reports.Count == 3;
            bool keys = !source.TryReadKeys(out string reload, out string throwKey) && reload == null && throwKey == null
                && !source.TryReadKeys(out _, out _) && reports.Count == 4;
            bool named = reports.Count == 4 && reports[0] == "TryGetHotbarSpare" && reports[1] == "TryGetHotbarPull"
                && reports[2] == "TryGetHotbarThrowable" && reports[3] == "TryGetHotbarKeys" && ReferenceEquals(reportedBy, throwing);
            bool ammoStill = source.TryRead(rifle, out int rounds, out _) && rounds == 17 && source.IsRegistered && source.BindsReadout
                && reports.Count == 4;
            bool again = source.Register(new ThrowingMembers()) && !source.TryReadSpare(rifle, out _) && reports.Count == 5
                && reports[4] == "TryGetHotbarSpare";
            assert(bound && spare && pull && throwable && keys && named && ammoStill && again,
                $"VF-AMMO-THROW: a spare, pull, throwable or keys member that throws reads false with zeroed outs (0, null, false) and leaves the provider registered with its ammo answer; each member's first throw is reported once, naming the provider and that member, a second throw of the same member is not, another member's first throw is, and a new registration reports again (got bound {bound}, spare {spare}, pull {pull}, throwable {throwable}, keys {keys}, named {named}, ammo kept {ammoStill}, again {again}; reports {string.Join(", ", reports)}).");
        }

        private static void ReadsAllocateNothing(Action<bool, string> assert)
        {
            var source = new HotbarAmmoSource<Gun, Icon>();
            source.Register(new FullProvider());
            var rifle = new Gun { Rounds = 17, Capacity = 30, HasBar = true, Spare = 45, HasSpare = true };
            var saw = new Gun { Landed = 1, Needed = 3, HasPull = true };
            int sink = ReadAll(source, rifle, saw, 100);
            long before = GC.GetAllocatedBytesForCurrentThread();
            sink += ReadAll(source, rifle, saw, 1000);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0 && sink > 0,
                $"VF-AMMO-COST: after warm-up 1000 reads of the ammo, spare, pull, throwable and keys members allocate nothing ({allocated} bytes).");
        }

        private static int ReadAll(HotbarAmmoSource<Gun, Icon> source, Gun rifle, Gun saw, int times)
        {
            int sink = 0;
            for (int i = 0; i < times; i++)
            {
                if (source.TryRead(rifle, out int rounds, out _))
                    sink += rounds;
                if (source.TryReadSpare(rifle, out int spare))
                    sink += spare;
                if (source.TryReadPull(saw, out int landed, out _))
                    sink += landed;
                if (source.TryReadThrowable(out _, out int count, out _))
                    sink += count;
                if (source.TryReadKeys(out string reload, out _))
                    sink += reload.Length;
            }
            return sink;
        }

        // Every optional read is false with zeroed outs.
        private static bool NoReadout(HotbarAmmoSource<Gun, Icon> source, Gun rifle, Gun saw) =>
            !source.TryReadSpare(rifle, out int spare) && spare == 0
            && !source.TryReadPull(saw, out int landed, out int needed) && landed == 0 && needed == 0
            && !source.TryReadThrowable(out Icon icon, out int count, out bool held) && icon == null && count == 0 && !held
            && !source.TryReadKeys(out string reload, out string throwKey) && reload == null && throwKey == null;

        // The ammo provider's stand-ins: an item, an icon, and objects with and without the provider's members.
        private sealed class Gun
        {
            internal int Rounds;
            internal int Capacity;
            internal bool HasBar;
            internal int Spare;
            internal bool HasSpare;
            internal int Landed;
            internal int Needed;
            internal bool HasPull;
        }

        private sealed class Icon
        {
            internal static readonly Icon Grenade = new Icon();
        }

        private sealed class GoodProvider
        {
            private readonly int _offset;

            internal GoodProvider(int offset) => _offset = offset;

            public bool TryGetHotbarAmmo(Gun item, out int rounds, out int capacity)
            {
                rounds = item.Rounds + _offset;
                capacity = item.Capacity + _offset;
                return item.HasBar;
            }
        }

        private sealed class RefProvider
        {
            public bool TryGetHotbarAmmo(Gun item, ref int rounds, ref int capacity) => true;
        }

        private sealed class IntProvider
        {
            public int TryGetHotbarAmmo(Gun item, out int rounds, out int capacity)
            {
                rounds = capacity = 1;
                return 1;
            }
        }

        private sealed class ThrowingProvider
        {
            public bool TryGetHotbarAmmo(Gun item, out int rounds, out int capacity) => throw new InvalidOperationException("provider failed");
        }

        // A provider from before the optional members: the ammo read only.
        private class OldProvider
        {
            public bool TryGetHotbarAmmo(Gun item, out int rounds, out int capacity)
            {
                rounds = item.Rounds;
                capacity = item.Capacity;
                return item.HasBar;
            }
        }

        private sealed class SpareOnly : OldProvider
        {
            public bool TryGetHotbarSpare(Gun item, out int spare) => Members.Spare(item, out spare);
        }

        private sealed class PullOnly : OldProvider
        {
            public bool TryGetHotbarPull(Gun item, out int landed, out int needed) => Members.Pull(item, out landed, out needed);
        }

        private sealed class ThrowableOnly : OldProvider
        {
            public bool TryGetHotbarThrowable(out Icon icon, out int count, out bool held) => Members.Throwable(true, out icon, out count, out held);
        }

        private sealed class KeysOnly : OldProvider
        {
            public bool TryGetHotbarKeys(out string reload, out string throwKey) => Members.Keys(out reload, out throwKey);
        }

        private sealed class FullProvider : OldProvider
        {
            internal bool ThrowableShown = true;

            public bool TryGetHotbarSpare(Gun item, out int spare) => Members.Spare(item, out spare);

            public bool TryGetHotbarPull(Gun item, out int landed, out int needed) => Members.Pull(item, out landed, out needed);

            public bool TryGetHotbarThrowable(out Icon icon, out int count, out bool held) =>
                Members.Throwable(ThrowableShown, out icon, out count, out held);

            public bool TryGetHotbarKeys(out string reload, out string throwKey) => Members.Keys(out reload, out throwKey);
        }

        // Each member with another return type, or ref where the provider's is out.
        private sealed class WrongShapeProvider : OldProvider
        {
            public int TryGetHotbarSpare(Gun item, out int spare)
            {
                spare = 1;
                return 1;
            }

            public bool TryGetHotbarPull(Gun item, ref int landed, ref int needed) => true;

            public void TryGetHotbarThrowable(out Icon icon, out int count, out bool held) => Members.Throwable(true, out icon, out count, out held);

            public bool TryGetHotbarKeys(ref string reload, out string throwKey) => Members.Keys(out reload, out throwKey);
        }

        // Each member with another parameter type: a base item type, another number, icon or label type.
        private sealed class WrongTypeProvider : OldProvider
        {
            public bool TryGetHotbarSpare(object item, out int spare)
            {
                spare = 1;
                return true;
            }

            public bool TryGetHotbarPull(Gun item, out int landed, out long needed)
            {
                landed = 0;
                needed = 1;
                return true;
            }

            public bool TryGetHotbarThrowable(out object icon, out int count, out bool held)
            {
                icon = Icon.Grenade;
                count = 1;
                held = false;
                return true;
            }

            public bool TryGetHotbarKeys(out string reload, out int throwKey)
            {
                reload = "R";
                throwKey = 0;
                return true;
            }
        }

        // The optional members without the required ammo read.
        private sealed class MembersWithoutAmmo
        {
            public bool TryGetHotbarSpare(Gun item, out int spare) => Members.Spare(item, out spare);

            public bool TryGetHotbarKeys(out string reload, out string throwKey) => Members.Keys(out reload, out throwKey);
        }

        private sealed class ThrowingMembers : OldProvider
        {
            public bool TryGetHotbarSpare(Gun item, out int spare) => throw new InvalidOperationException("spare failed");

            public bool TryGetHotbarPull(Gun item, out int landed, out int needed) => throw new InvalidOperationException("pull failed");

            public bool TryGetHotbarThrowable(out Icon icon, out int count, out bool held) => throw new InvalidOperationException("throwable failed");

            public bool TryGetHotbarKeys(out string reload, out string throwKey) => throw new InvalidOperationException("keys failed");
        }

        // The stand-in members' answers: cached strings and one icon, so a read allocates nothing.
        private static class Members
        {
            internal static bool Spare(Gun item, out int spare)
            {
                spare = item.Spare;
                return item.HasSpare;
            }

            internal static bool Pull(Gun item, out int landed, out int needed)
            {
                landed = item.Landed;
                needed = item.Needed;
                return item.HasPull;
            }

            internal static bool Throwable(bool shown, out Icon icon, out int count, out bool held)
            {
                icon = Icon.Grenade;
                count = 2;
                held = true;
                return shown;
            }

            internal static bool Keys(out string reload, out string throwKey)
            {
                reload = "R";
                throwKey = "G";
                return true;
            }
        }
    }
}
