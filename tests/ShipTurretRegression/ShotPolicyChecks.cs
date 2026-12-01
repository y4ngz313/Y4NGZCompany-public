using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 S8 R5, R7: what a host shot strikes. An enemy touching the muzzle beats any world hit, a cast enemy
    // wins up to 1.15 m beyond the nearest world hit (R5), and an overlap enemy wholly behind the muzzle never
    // counts (R7).
    internal static class ShotPolicyChecks
    {
        private const float WorldAt = 5f;

        internal static void EnemyVersusWorld()
        {
            Check.Equal(ShipTurretHitKind.Enemy,
                ShipTurretShotPolicy.Resolve(overlapEnemy: true, castEnemy: false, castEnemyDistance: 0f, worldHit: true, worldDistance: 0.05f),
                "an enemy touching the muzzle must beat a world hit 0.05 m out (a giant engulfing the barrel)");
            Check.Equal(ShipTurretHitKind.Enemy,
                ShipTurretShotPolicy.Resolve(overlapEnemy: true, castEnemy: true, castEnemyDistance: 40f, worldHit: true, worldDistance: 0.05f),
                "an enemy touching the muzzle must win even when the casts found a farther enemy behind the world hit");

            Check.Equal(ShipTurretHitKind.Enemy,
                ShipTurretShotPolicy.Resolve(false, true, 3f, true, WorldAt),
                "a cast enemy in front of the world hit must win");
            Check.Equal(ShipTurretHitKind.Enemy,
                ShipTurretShotPolicy.Resolve(false, true, WorldAt + 1.1f, true, WorldAt),
                "a cast enemy 1.1 m beyond the world hit is inside the 1.15 m leeway and must win");
            Check.Equal(ShipTurretHitKind.World,
                ShipTurretShotPolicy.Resolve(false, true, WorldAt + 1.2f, true, WorldAt),
                "a cast enemy 1.2 m beyond the world hit is past the 1.15 m leeway; the world hit must win");
            Check.Equal(ShipTurretHitKind.Enemy,
                ShipTurretShotPolicy.Resolve(false, true, 200f, false, 0f),
                "a cast enemy with no world hit in the way must win at any range");

            Check.Equal(ShipTurretHitKind.World,
                ShipTurretShotPolicy.Resolve(false, false, 0f, true, WorldAt),
                "a world hit with no enemy must resolve to World");
            Check.Equal(ShipTurretHitKind.None,
                ShipTurretShotPolicy.Resolve(false, false, 0f, false, 0f),
                "a shot that found nothing must resolve to None");
        }

        internal static void OverlapEnemyMustNotBeBehindTheMuzzle()
        {
            Check.That(ShipTurretShotPolicy.IsOverlapAhead(0f),
                "a collider containing the muzzle (nearest point = the muzzle) must count");
            Check.That(ShipTurretShotPolicy.IsOverlapAhead(0.5f),
                "a collider whose nearest point is ahead of the muzzle must count");
            Check.That(ShipTurretShotPolicy.IsOverlapAhead(-0.05f),
                "a nearest point 0.05 m behind the muzzle is within tolerance and must count");
            Check.That(!ShipTurretShotPolicy.IsOverlapAhead(-0.06f),
                "a nearest point 0.06 m behind the muzzle is wholly behind it and must not count");
            Check.That(!ShipTurretShotPolicy.IsOverlapAhead(-0.6f),
                "an enemy behind the turret inside the overlap radius must not count");
            Check.That(!ShipTurretShotPolicy.IsOverlapAhead(float.NaN) && !ShipTurretShotPolicy.IsOverlapAhead(float.PositiveInfinity),
                "a non-finite reading must never count");
        }
    }
}
