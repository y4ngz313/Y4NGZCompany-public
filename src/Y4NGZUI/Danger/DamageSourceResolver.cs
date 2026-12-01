using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (S1): the source a vanilla caller recorded for the duration of its call. A deferred record keeps only the
    /// caller, so the per-frame recorders (an enemy's contact trigger, a turret's Update) make no native call; its
    /// position is read only when a hit actually lands.
    /// </summary>
    internal readonly struct DamageSourceRecord
    {
        internal readonly object Owner;
        internal readonly Vector3 Point;
        internal readonly bool IsSet;

        private DamageSourceRecord(object owner, Vector3 point)
        {
            Owner = owner;
            Point = point;
            IsSet = true;
        }

        internal static DamageSourceRecord None => default;

        internal static DamageSourceRecord AtPoint(Vector3 point) => new DamageSourceRecord(null, point);

        internal static DamageSourceRecord Deferred(object owner) =>
            owner != null ? new DamageSourceRecord(owner, default) : None;
    }

    /// <summary>
    /// #1789 (S1): where a hit on the local player came from, engine-free. Resolution order: the scoped source,
    /// else a point behind the push when the cause has a direction, else none (pulse and vignette only, no arc).
    /// </summary>
    internal static class DamageSourceResolver
    {
        // Any distance gives the same arc; it only has to put the point off the player.
        private const float ForceFallbackDistance = 2f;

        /// <summary>The innermost recorder's source; main thread only, never left set outside a recorder's call.</summary>
        internal static DamageSourceRecord Current;

        /// <summary>A recorder's prefix: makes <paramref name="record"/> current and returns the one it replaced.</summary>
        internal static DamageSourceRecord Enter(DamageSourceRecord record)
        {
            DamageSourceRecord previous = Current;
            Current = record;
            return previous;
        }

        /// <summary>A recorder's finalizer: puts back what its prefix replaced, whether vanilla threw or not.</summary>
        internal static void Exit(DamageSourceRecord previous) => Current = previous;

        /// <summary>
        /// The recorded position: the record's point, or its owner's position read now through
        /// <paramref name="ownerPosition"/> (null once the owner is gone). Null when nothing is recorded.
        /// </summary>
        internal static Vector3? ScopedPoint(DamageSourceRecord record, Func<object, Vector3?> ownerPosition)
        {
            if (!record.IsSet)
                return null;
            return record.Owner != null ? ownerPosition(record.Owner) : record.Point;
        }

        /// <summary>The hit's source, or null when it has no direction.</summary>
        internal static Vector3? Resolve(Vector3? scopedPoint, Vector3 force, CauseOfDeath cause, Vector3 playerPosition)
        {
            if (scopedPoint.HasValue)
                return scopedPoint;
            if (force.sqrMagnitude > 0f && !IsDirectionless(cause))
                return playerPosition - force.normalized * ForceFallbackDistance;
            return null;
        }

        /// <summary>
        /// Crushing, Inertia and Gravity carry a vehicle's or a fall's velocity, or a stomp's straight-down push, as
        /// their force: it says nothing about where the hit came from.
        /// </summary>
        internal static bool IsDirectionless(CauseOfDeath cause) =>
            cause == CauseOfDeath.Crushing || cause == CauseOfDeath.Inertia || cause == CauseOfDeath.Gravity;
    }
}
