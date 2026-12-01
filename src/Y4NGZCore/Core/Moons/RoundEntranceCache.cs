using Y4NGZCore.Lifecycle;

namespace Y4NGZCore.Moons
{
    /// <summary>
    /// The scene's <see cref="EntranceTeleport"/>s, scanned once and reused: entrances do not move
    /// once the dungeon is generated. A cache that is empty or holds a destroyed entrance (a scene
    /// change) needs a rescan. It is dropped on <see cref="RoundEvent.ShipReadyToLand"/>,
    /// <see cref="RoundEvent.Disconnected"/> and every <see cref="Clear"/>. One cache serves every
    /// caller. Local scene state only, no network state; main thread only.
    /// </summary>
    internal static class RoundEntranceCache
    {
        private static EntranceTeleport[] _entrances;
        private static bool _subscribed;

        /// <summary>
        /// True with the cached entrances while none is destroyed; false, with null, when nothing
        /// is cached, the last scan found none, or one has been destroyed, so the caller
        /// <see cref="Rescan"/>s.
        /// </summary>
        internal static bool TryGet(out EntranceTeleport[] entrances)
        {
            entrances = null;
            EntranceTeleport[] cached = _entrances;
            if (cached == null || cached.Length == 0)
                return false;

            for (int i = 0; i < cached.Length; i++)
            {
                if (cached[i] == null)
                    return false;
            }

            entrances = cached;
            return true;
        }

        /// <summary>Scans the scene, caches what it found (none included) and returns it.</summary>
        internal static EntranceTeleport[] Rescan()
        {
            if (!_subscribed)
            {
                _subscribed = true;
                RoundEvents.Subscribe(RoundEvent.ShipReadyToLand, ModuleHarmonyIds.Core, 0, "RoundEntranceCache.Clear", Clear);
                RoundEvents.Subscribe(RoundEvent.Disconnected, ModuleHarmonyIds.Core, 0, "RoundEntranceCache.Clear", Clear);
            }

            _entrances = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>();
            return _entrances;
        }

        /// <summary>Drops the cached entrances; the next <see cref="TryGet"/> is false.</summary>
        internal static void Clear()
        {
            _entrances = null;
        }
    }
}
