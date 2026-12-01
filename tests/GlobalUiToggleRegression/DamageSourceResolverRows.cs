using System;
using UnityEngine;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1789 (S1): where the danger arc points for vanilla's damage cases. Drives the production scope slot through
    /// <see cref="DamageSourceResolver.Enter"/> and <see cref="DamageSourceResolver.Exit"/>, exactly as the recorders'
    /// prefixes and finalizers do, and resolves each hit the way the DamagePlayer postfix does; the Harmony recorders
    /// and the transform reads are engine-bound and need the game.
    /// </summary>
    internal static class DamageSourceResolverRows
    {
        private static readonly Vector3 Player = new Vector3(10f, 0f, 10f);

        // Stands in for the enemy's, the Blob's or the turret's transform: read only when the hit lands.
        private sealed class Owner
        {
            internal Vector3? Position;
        }

        private static readonly Func<object, Vector3?> OwnerPosition = owner => ((Owner)owner).Position;

        internal static void Run(Action<bool, string> assert)
        {
            ContactEnemyResolvesToTheEnemyWhereItIsWhenTheHitLands(assert);
            TurretResolvesToItsAimPoint(assert);
            LandmineScopeWinsOverItsOutwardForce(assert);
            ShotgunWithoutAScopeStepsBackAlongItsForce(assert);
            DirectionlessCausesHaveNoSource(assert);
            PlayerHitResolvesToTheHitter(assert);
            ARestoredScopeLeavesNothingForTheNextHit(assert);
        }

        private static Vector3? Hit(Vector3 force, CauseOfDeath cause) =>
            DamageSourceResolver.Resolve(
                DamageSourceResolver.ScopedPoint(DamageSourceResolver.Current, OwnerPosition), force, cause, Player);

        private static Vector3? HitInScope(DamageSourceRecord record, Vector3 force, CauseOfDeath cause)
        {
            DamageSourceRecord previous = DamageSourceResolver.Enter(record);
            try
            {
                return Hit(force, cause);
            }
            finally
            {
                DamageSourceResolver.Exit(previous);
            }
        }

        private static bool Is(Vector3? actual, Vector3 expected) => actual.HasValue && actual.Value == expected;

        private static string Describe(Vector3? point) =>
            point.HasValue ? $"({point.Value.x:0.###}, {point.Value.y:0.###}, {point.Value.z:0.###})" : "none";

        private static void ContactEnemyResolvesToTheEnemyWhereItIsWhenTheHitLands(Action<bool, string> assert)
        {
            var enemy = new Owner { Position = new Vector3(13f, 0f, 10f) };
            DamageSourceRecord previous = DamageSourceResolver.Enter(DamageSourceRecord.Deferred(enemy));
            enemy.Position = new Vector3(12f, 0f, 11f);
            Vector3? source = Hit(default, CauseOfDeath.Mauling);
            DamageSourceResolver.Exit(previous);
            assert(Is(source, new Vector3(12f, 0f, 11f)),
                $"S1-SRC1: a contact enemy's hit must point at the enemy where it is when the hit lands (got {Describe(source)}).");

            var destroyed = new Owner();
            Vector3? gone = HitInScope(DamageSourceRecord.Deferred(destroyed), new Vector3(0f, 0f, 6f), CauseOfDeath.Mauling);
            assert(Is(gone, new Vector3(10f, 0f, 8f)),
                $"S1-SRC1: a destroyed contact enemy must fall back to its push, never point at a stale or zero position (got {Describe(gone)}).");
        }

        private static void TurretResolvesToItsAimPoint(Action<bool, string> assert)
        {
            var turret = new Owner { Position = new Vector3(10f, 1.5f, 25f) };
            Vector3? source = HitInScope(DamageSourceRecord.Deferred(turret), default, CauseOfDeath.Gunshots);
            assert(Is(source, new Vector3(10f, 1.5f, 25f)),
                $"S1-SRC2: a turret's hit must point at its aim point (got {Describe(source)}).");
        }

        private static void LandmineScopeWinsOverItsOutwardForce(Action<bool, string> assert)
        {
            // The mine sits off to the side; its push is away from it, so the force alone would point elsewhere.
            var mine = new Vector3(13f, 0f, 10f);
            Vector3 outward = new Vector3(-0.8f, 0.6f, 0.3f) * 12f;
            Vector3? source = HitInScope(DamageSourceRecord.AtPoint(mine), outward, CauseOfDeath.Blast);
            assert(Is(source, mine),
                $"S1-SRC3: a landmine's hit must point at the explosion, not back along its push (got {Describe(source)}).");
        }

        private static void ShotgunWithoutAScopeStepsBackAlongItsForce(Action<bool, string> assert)
        {
            Vector3 forward = new Vector3(0f, 0f, 1f);
            Vector3? source = Hit(forward * 30f, CauseOfDeath.Gunshots);
            assert(Is(source, Player - forward * 2f),
                $"S1-SRC4: an unscoped shotgun hit must point 2 m back along its force, toward the shooter (got {Describe(source)}).");
        }

        private static void DirectionlessCausesHaveNoSource(Action<bool, string> assert)
        {
            Vector3? stomp = Hit(new Vector3(0f, -40f, 0f), CauseOfDeath.Crushing);
            assert(!stomp.HasValue,
                $"S1-SRC5: a RadMech stomp (straight down, Crushing) must have no source (got {Describe(stomp)}).");

            Vector3? vehicle = Hit(new Vector3(14f, 0.5f, -6f), CauseOfDeath.Crushing);
            assert(!vehicle.HasValue,
                $"S1-SRC5: a vehicle's Crushing hit carries the car's velocity and must have no source (got {Describe(vehicle)}).");

            Vector3? fall = Hit(new Vector3(1.5f, -22f, 0.5f), CauseOfDeath.Gravity);
            assert(!fall.HasValue,
                $"S1-SRC5: a fall (Gravity with the landing velocity) must have no source (got {Describe(fall)}).");
        }

        private static void PlayerHitResolvesToTheHitter(Action<bool, string> assert)
        {
            var hitter = new Vector3(9f, 0f, 11.5f);
            Vector3? source = HitInScope(DamageSourceRecord.AtPoint(hitter), default, CauseOfDeath.Bludgeoning);
            assert(Is(source, hitter),
                $"S1-SRC6: a PvP hit must point at the hitter (got {Describe(source)}).");
        }

        private static void ARestoredScopeLeavesNothingForTheNextHit(Action<bool, string> assert)
        {
            // An explosion that hurt nobody: its recorder's prefix and finalizer run with no damage between them.
            DamageSourceRecord previous = DamageSourceResolver.Enter(DamageSourceRecord.AtPoint(new Vector3(30f, 0f, 30f)));
            DamageSourceResolver.Exit(previous);

            Vector3? fall = Hit(new Vector3(0f, -18f, 0f), CauseOfDeath.Gravity);
            assert(!DamageSourceResolver.Current.IsSet && !fall.HasValue,
                $"S1-SRC7: a scope restored without damage must leave nothing set, so a later fall has no source (got {Describe(fall)}).");
        }
    }
}
