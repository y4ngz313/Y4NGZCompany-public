namespace Y4NGZUI
{
    /// <summary>One slot's answers from the hotbar ammo provider; a false flag leaves its numbers 0.</summary>
    internal struct HotbarSlotFeed
    {
        /// <summary><c>TryGetHotbarAmmo</c> answered: <see cref="Rounds"/> of <see cref="Capacity"/>.</summary>
        internal bool Fed;
        internal int Rounds;
        internal int Capacity;

        /// <summary><c>TryGetHotbarSpare</c> answered: <see cref="Spare"/> rounds.</summary>
        internal bool Spared;
        internal int Spare;

        /// <summary><c>TryGetHotbarPull</c> answered: <see cref="Landed"/> of <see cref="Needed"/> pulls.</summary>
        internal bool Pulling;
        internal int Landed;
        internal int Needed;
    }

    /// <summary>
    /// The hotbar ammo provider's answers for one reader's slots, asked at most once a frame. The row repaints several
    /// times a frame (its LateUpdate and each vanilla writer's postfix): the first paint of a frame asks for each slot's
    /// ammo, with <c>readout</c> also its spare and pull, and for the throwable slot and the key labels; later paints of
    /// that frame reuse the answers. A slot whose item changed within the frame (a pickup) is asked again, and so is every
    /// slot after a provider registers or unregisters. The frame number is the caller's. What the frame draws passes the
    /// readout gate: while the frame does not own the readout (<c>HotbarAmmoProvider.OwnsAmmoReadout</c>) it gets no spare,
    /// no pull and no throwable. They are still asked, so the gate flips within a frame without asking again. Engine-free.
    /// </summary>
    internal sealed class HotbarFeedCache<TItem, TIcon>
        where TItem : class
        where TIcon : class
    {
        private const int Never = int.MinValue;

        private readonly HotbarAmmoSource<TItem, TIcon> _source;
        private readonly bool _readout;
        private readonly HotbarSlotFeed[] _slots;
        private readonly TItem[] _items;
        private readonly int[] _frames;
        private readonly int[] _versions;
        // The slot's pull has been asked for its current read: with readout by Slot, otherwise by Feeds.
        private readonly bool[] _pullAsked;

        private int _rowFrame = Never;
        private int _rowVersion;
        private bool _throwShown;
        private TIcon _throwIcon;
        private int _throwCount;
        private bool _throwHeld;
        private bool _keysShown;
        private string _reload;
        private string _throwKey;

        /// <param name="source">The provider asked.</param>
        /// <param name="slots">The slots it reads.</param>
        /// <param name="readout">Whether it asks for each slot's spare and pull too.</param>
        internal HotbarFeedCache(HotbarAmmoSource<TItem, TIcon> source, int slots, bool readout)
        {
            _source = source;
            _readout = readout;
            _slots = new HotbarSlotFeed[slots];
            _items = new TItem[slots];
            _frames = new int[slots];
            _versions = new int[slots];
            _pullAsked = new bool[slots];
            for (int i = 0; i < slots; i++)
                _frames[i] = Never;
        }

        /// <summary>The slots it reads.</summary>
        internal int SlotCount => _slots.Length;

        /// <summary>The provider's answers for <paramref name="item"/> in <paramref name="slot"/> on <paramref name="frame"/>.</summary>
        internal ref readonly HotbarSlotFeed Slot(int frame, int slot, TItem item)
        {
            ref HotbarSlotFeed feed = ref _slots[slot];
            int version = _source.Version;
            if (_frames[slot] == frame && _versions[slot] == version && ReferenceEquals(_items[slot], item))
                return ref feed;

            _frames[slot] = frame;
            _versions[slot] = version;
            _items[slot] = item;
            feed.Fed = _source.TryRead(item, out feed.Rounds, out feed.Capacity);
            _pullAsked[slot] = _readout;
            if (_readout)
            {
                feed.Spared = _source.TryReadSpare(item, out feed.Spare);
                feed.Pulling = _source.TryReadPull(item, out feed.Landed, out feed.Needed);
            }
            else
            {
                feed.Pulling = false;
                feed.Landed = feed.Needed = 0;
            }

            return ref feed;
        }

        /// <summary>
        /// <see cref="Slot"/> as the frame draws it: with <paramref name="readout"/> false (the frame does not own the
        /// readout) no spare and no pull, so the slot shows the ammo answer alone.
        /// </summary>
        internal HotbarSlotFeed Drawn(int frame, int slot, TItem item, bool readout)
        {
            ref readonly HotbarSlotFeed feed = ref Slot(frame, slot, item);
            return readout ? feed : new HotbarSlotFeed { Fed = feed.Fed, Rounds = feed.Rounds, Capacity = feed.Capacity };
        }

        /// <summary>
        /// Whether the provider answers for <paramref name="item"/> in <paramref name="slot"/> on <paramref name="frame"/>:
        /// its ammo (<see cref="Slot"/>'s read, shared with whatever else reads the slot that frame) or, without that, its
        /// pull (an idle chainsaw's), asked here at most once a frame when <see cref="Slot"/> does not ask it. What the slot
        /// draws without the readout (<see cref="Drawn"/>) stays the ammo answer alone.
        /// </summary>
        internal bool Feeds(int frame, int slot, TItem item)
        {
            Slot(frame, slot, item);
            ref HotbarSlotFeed feed = ref _slots[slot];
            if (feed.Fed)
                return true;
            if (!_pullAsked[slot])
            {
                _pullAsked[slot] = true;
                feed.Pulling = _source.TryReadPull(item, out feed.Landed, out feed.Needed);
            }

            return feed.Pulling;
        }

        /// <summary>
        /// The throwable slot on <paramref name="frame"/>: true with its icon, count and held flag; false, with null, 0 and
        /// false, while the frame does not own the readout (<paramref name="readout"/> false).
        /// </summary>
        internal bool Throwable(int frame, bool readout, out TIcon icon, out int count, out bool held)
        {
            Row(frame);
            bool shown = readout && _throwShown;
            icon = shown ? _throwIcon : null;
            count = shown ? _throwCount : 0;
            held = shown && _throwHeld;
            return shown;
        }

        /// <summary>The reload and throw key labels on <paramref name="frame"/>.</summary>
        internal bool Keys(int frame, out string reload, out string throwKey)
        {
            Row(frame);
            reload = _reload;
            throwKey = _throwKey;
            return _keysShown;
        }

        // The throwable slot and the key labels, asked together once a frame.
        private void Row(int frame)
        {
            int version = _source.Version;
            if (_rowFrame == frame && _rowVersion == version)
                return;

            _rowFrame = frame;
            _rowVersion = version;
            _throwShown = _source.TryReadThrowable(out _throwIcon, out _throwCount, out _throwHeld);
            _keysShown = _source.TryReadKeys(out _reload, out _throwKey);
        }
    }
}
