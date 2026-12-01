using System;
using Y4NGZUI;

// The hotbar ammo provider asked at most once a frame (HotbarFeedCache over the real HotbarAmmoSource, the frame number
// stepped by hand): ApplyPrefabRow paints several times a frame, and each paint reads every slot, the throwable and the
// key labels. A pickup within the frame asks that slot again, a registration change asks everything again at once, and
// a value change is seen from the next frame, whose first paint wakes the hotbar (HotbarWake). Every message starts with
// its row id (VF-AMMO-FRAMEn:).
internal static class HotbarFeedCacheRows
{
    private const int Slots = 8;
    private const int NoSpare = -1;

    internal static void Run(Action<bool, string> check)
    {
        OneAskPerFrame(check);
        PickupWithinTheFrameAsksThatSlot(check);
        RegistrationChangeAsksAgainAtOnce(check);
        ChangeWakesOnTheNextFrame(check);
        UtilityReaderAsksOnlyAmmo(check);
        PaintsAllocateNothing(check);
    }

    private static void OneAskPerFrame(Action<bool, string> check)
    {
        var source = new HotbarAmmoSource<Gun, Icon>();
        var feed = new CountingFeed();
        source.Register(feed);
        var cache = new HotbarFeedCache<Gun, Icon>(source, Slots, true);
        Gun[] guns = Guns();
        Paint(cache, 7, guns);
        Paint(cache, 7, guns);
        Paint(cache, 7, guns);
        int calls = feed.Calls;

        ref readonly HotbarSlotFeed slot = ref cache.Slot(7, 3, guns[3]);
        bool answers = slot.Fed && slot.Rounds == 13 && slot.Capacity == 30 && slot.Spared && slot.Spare == 3 && !slot.Pulling;
        bool throwable = cache.Throwable(7, true, out Icon icon, out int count, out bool held) && ReferenceEquals(icon, feed.ThrowIcon)
            && count == 2 && !held;
        bool keys = cache.Keys(7, out string reload, out string throwKey) && reload == "R" && throwKey == "G";
        check(calls == Slots * 3 + 2 && answers && throwable && keys && feed.Calls == calls,
            $"VF-AMMO-FRAME1: three paints in one frame must ask the provider {Slots * 3 + 2} times (each slot's ammo, spare and pull, the throwable and the keys once), and later reads that frame must reuse the answers (got {calls} calls, then {feed.Calls}; answers {answers}, throwable {throwable}, keys {keys}).");
    }

    private static void PickupWithinTheFrameAsksThatSlot(Action<bool, string> check)
    {
        var source = new HotbarAmmoSource<Gun, Icon>();
        var feed = new CountingFeed();
        source.Register(feed);
        var cache = new HotbarFeedCache<Gun, Icon>(source, Slots, true);
        Gun[] guns = Guns();
        Paint(cache, 7, guns);
        int before = feed.Calls;

        guns[5] = new Gun { Rounds = 4, Spare = 9 };
        Paint(cache, 7, guns);
        int pickup = feed.Calls - before;
        ref readonly HotbarSlotFeed picked = ref cache.Slot(7, 5, guns[5]);
        bool pickedAnswer = picked.Fed && picked.Rounds == 4 && picked.Spare == 9;

        guns[6] = null;
        int beforeDrop = feed.Calls;
        Paint(cache, 7, guns);
        ref readonly HotbarSlotFeed dropped = ref cache.Slot(7, 6, null);
        bool droppedAnswer = !dropped.Fed && !dropped.Spared && !dropped.Pulling && feed.Calls == beforeDrop;

        int beforeNext = feed.Calls;
        Paint(cache, 8, guns);
        int next = feed.Calls - beforeNext;
        check(pickup == 3 && pickedAnswer && droppedAnswer && next == (Slots - 1) * 3 + 2,
            $"VF-AMMO-FRAME2: an item picked up within the frame must have its slot asked again (3 calls) and read its own answer, a slot emptied within the frame must read no answer without asking, and the next frame must ask every occupied slot again (got pickup {pickup} calls, answer {pickedAnswer}, emptied {droppedAnswer}, next frame {next} calls).");
    }

    private static void RegistrationChangeAsksAgainAtOnce(Action<bool, string> check)
    {
        var source = new HotbarAmmoSource<Gun, Icon>();
        var feed = new CountingFeed();
        source.Register(feed);
        var cache = new HotbarFeedCache<Gun, Icon>(source, Slots, true);
        Gun[] guns = Guns();
        Paint(cache, 7, guns);

        source.Unregister(feed);
        int before = feed.Calls;
        Paint(cache, 7, guns);
        bool none = feed.Calls == before && NoSlotAnswers(cache, 7, guns)
            && !cache.Throwable(7, true, out Icon icon, out int count, out bool held) && icon == null && count == 0 && !held
            && !cache.Keys(7, out string reload, out string throwKey) && reload == null && throwKey == null;

        var fewer = new AmmoOnlyFeed();
        source.Register(feed);
        Paint(cache, 7, guns);
        source.Register(fewer);
        Paint(cache, 7, guns);
        ref readonly HotbarSlotFeed slot = ref cache.Slot(7, 0, guns[0]);
        bool dropped = fewer.Calls == Slots && slot.Fed && slot.Rounds == 10 && !slot.Spared && !slot.Pulling
            && !cache.Throwable(7, true, out _, out _, out _) && !cache.Keys(7, out _, out _) && !source.BindsReadout;
        check(none && dropped,
            $"VF-AMMO-FRAME3: an unregister within the frame must make the next paint read no ammo, spare, pull, throwable or keys without asking, and re-registering a provider with only TryGetHotbarAmmo within the frame must drop the earlier provider's spare, pull, throwable and keys at once (got unregistered {none}, fewer members {dropped}, ammo-only calls {fewer.Calls}).");
    }

    private static void ChangeWakesOnTheNextFrame(Action<bool, string> check)
    {
        var source = new HotbarAmmoSource<Gun, Icon>();
        var feed = new CountingFeed();
        source.Register(feed);
        var cache = new HotbarFeedCache<Gun, Icon>(source, Slots, true);
        Gun[] guns = Guns();
        var wake = new HotbarWake();
        bool primed = !PaintAndStep(cache, 20, guns, ref wake);
        guns[2].Rounds--;
        bool unseen = !PaintAndStep(cache, 20, guns, ref wake);
        bool woke = PaintAndStep(cache, 21, guns, ref wake);
        bool once = !PaintAndStep(cache, 21, guns, ref wake);
        feed.Throwables = 1;
        bool thrownUnseen = !PaintAndStep(cache, 21, guns, ref wake);
        bool thrownWoke = PaintAndStep(cache, 22, guns, ref wake);
        check(primed && unseen && woke && once && thrownUnseen && thrownWoke,
            $"VF-AMMO-FRAME4: a shot answered after the frame's first paint must not be seen until the next frame, whose first paint must wake the hotbar once, and so must a throwable thrown (got primed {primed}, unseen {unseen}, woke {woke}, once {once}, throwable unseen {thrownUnseen}, woke {thrownWoke}).");
    }

    private static void UtilityReaderAsksOnlyAmmo(Action<bool, string> check)
    {
        var source = new HotbarAmmoSource<Gun, Icon>();
        var feed = new CountingFeed();
        source.Register(feed);
        var cache = new HotbarFeedCache<Gun, Icon>(source, 1, false);
        var gun = new Gun { Rounds = 6, Spare = 12 };
        cache.Slot(30, 0, gun);
        cache.Slot(30, 0, gun);
        cache.Slot(30, 0, gun);
        ref readonly HotbarSlotFeed slot = ref cache.Slot(30, 0, gun);
        check(feed.Calls == 1 && slot.Fed && slot.Rounds == 6 && !slot.Spared && !slot.Pulling,
            $"VF-AMMO-FRAME5: the utility slot's reader must ask only TryGetHotbarAmmo, once a frame (got {feed.Calls} calls, fed {slot.Fed}, spare {slot.Spared}, pull {slot.Pulling}).");
    }

    private static void PaintsAllocateNothing(Action<bool, string> check)
    {
        var source = new HotbarAmmoSource<Gun, Icon>();
        source.Register(new CountingFeed());
        var cache = new HotbarFeedCache<Gun, Icon>(source, Slots, true);
        Gun[] guns = Guns();
        Paint(cache, 0, guns);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 1; frame <= 1000; frame++)
        {
            Paint(cache, frame, guns);
            Paint(cache, frame, guns);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0,
            $"VF-AMMO-FRAME6: 1000 frames of two paints each must allocate nothing (got {allocated} bytes).");
    }

    // One paint of the frame hotbar's row as ApplyPrefabRow reads it: every slot, then the throwable and the keys.
    private static void Paint(HotbarFeedCache<Gun, Icon> cache, int frame, Gun[] guns)
    {
        for (int i = 0; i < guns.Length; i++)
            cache.Slot(frame, i, guns[i]);
        cache.Throwable(frame, true, out _, out _, out _);
        cache.Keys(frame, out _, out _);
    }

    // A paint, then the wake step for selected slot 2 with what it painted.
    private static bool PaintAndStep(HotbarFeedCache<Gun, Icon> cache, int frame, Gun[] guns, ref HotbarWake wake)
    {
        Paint(cache, frame, guns);
        ref readonly HotbarSlotFeed slot = ref cache.Slot(frame, 2, guns[2]);
        bool shown = cache.Throwable(frame, true, out _, out int count, out bool held);
        return wake.Step(2, HotbarWake.Ammo, slot.Rounds, slot.Capacity, slot.Spared ? slot.Spare : NoSpare, shown, count, held);
    }

    private static bool NoSlotAnswers(HotbarFeedCache<Gun, Icon> cache, int frame, Gun[] guns)
    {
        for (int i = 0; i < guns.Length; i++)
        {
            ref readonly HotbarSlotFeed slot = ref cache.Slot(frame, i, guns[i]);
            if (slot.Fed || slot.Spared || slot.Pulling || slot.Rounds != 0 || slot.Spare != 0)
                return false;
        }

        return true;
    }

    // Slot i holds a gun with 10 + i rounds and i spare.
    private static Gun[] Guns()
    {
        var guns = new Gun[Slots];
        for (int i = 0; i < Slots; i++)
            guns[i] = new Gun { Rounds = 10 + i, Spare = i };
        return guns;
    }

    private sealed class Gun
    {
        internal int Rounds;
        internal int Spare;
    }

    private sealed class Icon
    {
    }

    // A provider with every member, counting each call: 30-round guns, no pull, a throwable slot of Throwables.
    private sealed class CountingFeed
    {
        internal readonly Icon ThrowIcon = new Icon();
        internal int Calls;
        internal int Throwables = 2;

        public bool TryGetHotbarAmmo(Gun item, out int rounds, out int capacity)
        {
            Calls++;
            rounds = item.Rounds;
            capacity = 30;
            return true;
        }

        public bool TryGetHotbarSpare(Gun item, out int spare)
        {
            Calls++;
            spare = item.Spare;
            return true;
        }

        public bool TryGetHotbarPull(Gun item, out int landed, out int needed)
        {
            Calls++;
            landed = needed = 0;
            return false;
        }

        public bool TryGetHotbarThrowable(out Icon icon, out int count, out bool held)
        {
            Calls++;
            icon = ThrowIcon;
            count = Throwables;
            held = false;
            return true;
        }

        public bool TryGetHotbarKeys(out string reload, out string throwKey)
        {
            Calls++;
            reload = "R";
            throwKey = "G";
            return true;
        }
    }

    // A provider with only TryGetHotbarAmmo, counting each call.
    private sealed class AmmoOnlyFeed
    {
        internal int Calls;

        public bool TryGetHotbarAmmo(Gun item, out int rounds, out int capacity)
        {
            Calls++;
            rounds = item.Rounds;
            capacity = 30;
            return true;
        }
    }
}
