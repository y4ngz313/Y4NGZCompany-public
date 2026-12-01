using UnityEngine;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>
    /// The gauge an item shows on the Immersive frame's bars (<see cref="VisorHotbarGauge.OfItem"/>): the ammo provider's
    /// answer, a stock shotgun's shells, a battery's charge. One per set of slots it reads (the hotbar's cells, the
    /// utility slot); BetterArmory's weapon marker is looked up only when a slot's item changes. A reader of the hotbar's
    /// cells also reads the provider's pull prompt, which replaces the bar, the gun's spare rounds, the throwable slot and
    /// the key labels; the pull, spare and throwable only while the frame owns the readout. The provider is asked at most
    /// once a frame per slot (<see cref="HotbarFeedCache{TItem, TIcon}"/>).
    /// </summary>
    internal sealed class HotbarGaugeReader
    {
        private readonly GrabbableObject[] _items;
        private readonly bool[] _marked;
        private readonly HotbarFeedCache<GrabbableObject, Sprite> _feed;

        /// <param name="feed">The provider's answers for the slots it reads.</param>
        internal HotbarGaugeReader(HotbarFeedCache<GrabbableObject, Sprite> feed)
        {
            _items = new GrabbableObject[feed.SlotCount];
            _marked = new bool[feed.SlotCount];
            _feed = feed;
        }

        /// <summary>
        /// The gauge of <paramref name="item"/> in slot <paramref name="slot"/>; none for no item. With
        /// <paramref name="readout"/> false (the frame does not own the readout) no pull and no spare.
        /// </summary>
        internal VisorHotbarGauge Read(int slot, GrabbableObject item, bool readout)
        {
            if (item == null)
            {
                _items[slot] = null;
                return VisorHotbarGauge.None;
            }

            var shotgun = item as ShotgunItem;
            if (!ReferenceEquals(item, _items[slot]))
            {
                _items[slot] = item;
                _marked[slot] = shotgun != null && HotbarWeaponMarker.Marks(item);
            }

            HotbarSlotFeed feed = _feed.Drawn(Time.frameCount, slot, item, readout);
            VisorHotbarGauge gauge;
            if (feed.Pulling)
            {
                gauge = VisorHotbarGauge.OfPull(feed.Landed, feed.Needed);
            }
            else
            {
                Battery battery = item.insertedBattery;
                gauge = VisorHotbarGauge.OfItem(feed.Fed, feed.Rounds, feed.Capacity, shotgun != null, _marked[slot],
                    shotgun != null ? shotgun.shellsLoaded : 0, item.itemProperties != null && item.itemProperties.requiresBattery,
                    battery != null, battery != null ? battery.charge : 0f, battery != null && battery.empty);
            }

            return feed.Spared ? gauge.WithSpare(feed.Spare) : gauge;
        }

        /// <summary>The provider's throwable slot this frame: true with its icon, count and held flag; false without the readout.</summary>
        internal bool ReadThrowable(bool readout, out Sprite icon, out int count, out bool held) =>
            _feed.Throwable(Time.frameCount, readout, out icon, out count, out held);

        /// <summary>The provider's reload and throw key labels this frame.</summary>
        internal bool ReadKeys(out string reload, out string throwKey) => _feed.Keys(Time.frameCount, out reload, out throwKey);
    }
}
