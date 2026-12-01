using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 W15-A rows R6-R7: the blast's enemy damage table and the guard that keeps vanilla's own explosion hit off enemies.
    internal static class BlastChecks
    {
        // 10 at the centre falling linearly to 5 at the 5 m edge, rounded half away from zero; nothing past the edge, and
        // nothing for an enemy whose line of sight to the burst is blocked.
        internal static void EnemyDamageFallsLinearlyAndNeedsLineOfSight()
        {
            Check.Equal(10, ShipTurretBlast.EnemyDamage(0f, false), "an enemy at the burst takes 10");
            Check.Equal(10, ShipTurretBlast.EnemyDamage(-0.5f, false), "a negative distance reads as the centre");
            Check.Equal(8, ShipTurretBlast.EnemyDamage(2.5f, false), "an enemy halfway out takes 8 (7.5 rounds up)");
            Check.Equal(5, ShipTurretBlast.EnemyDamage(5f, false), "an enemy at the 5 m edge still takes 5");
            Check.Equal(0, ShipTurretBlast.EnemyDamage(5.01f, false), "an enemy just past the 5 m edge takes nothing");
            Check.Equal(0, ShipTurretBlast.EnemyDamage(50f, false), "a far enemy takes nothing");
            Check.Equal(0, ShipTurretBlast.EnemyDamage(float.PositiveInfinity, false), "an infinite distance takes nothing");
            Check.Equal(0, ShipTurretBlast.EnemyDamage(float.NaN, false), "a NaN distance takes nothing");

            Check.Equal(0, ShipTurretBlast.EnemyDamage(1f, true), "an enemy behind cover takes nothing");
            Check.Equal(0, ShipTurretBlast.EnemyDamage(0f, true), "cover protects even an enemy at the burst");
            Check.Equal(0, ShipTurretBlast.EnemyDamage(5f, true), "cover protects an enemy at the edge");

            int previous = ShipTurretBlast.CentreDamage;
            for (int tenths = 0; tenths <= 50; tenths++)
            {
                float distance = tenths / 10f;
                int damage = ShipTurretBlast.EnemyDamage(distance, false);
                Check.That(damage <= previous, "damage never rises with distance: " + damage + " at " + distance + " m after " + previous);
                Check.That(damage >= ShipTurretBlast.EdgeDamage && damage <= ShipTurretBlast.CentreDamage,
                    "damage inside the radius stays between the edge and the centre value: " + damage + " at " + distance + " m");
                previous = damage;
            }
        }

        // Vanilla's SpawnExplosion hits every enemy within 4.5 m for 6 (hit id -1, no player). While the turret's own call runs
        // that hit must be skipped so the table above is the whole damage; every other hit, and every hit outside the call,
        // lands.
        internal static void VanillaExplosionHitIsSkippedOnlyInsideTheTurretsCall()
        {
            bool original = ShipTurretBlast.SuppressVanillaEnemyHit;
            try
            {
                ShipTurretBlast.SuppressVanillaEnemyHit = false;
                Check.That(!ShipTurretBlast.SuppressesEnemyHit(false, -1), "outside the turret's explosion call vanilla's enemy hit lands (a landmine must still hurt)");

                ShipTurretBlast.SuppressVanillaEnemyHit = true;
                Check.That(ShipTurretBlast.SuppressesEnemyHit(false, -1), "inside the call vanilla's explosion hit (no player, hit id -1) is skipped");
                Check.That(!ShipTurretBlast.SuppressesEnemyHit(true, -1), "inside the call a player's hit still lands");
                Check.That(!ShipTurretBlast.SuppressesEnemyHit(false, 1), "inside the call a hit with another hit id (the baton's) still lands");
                Check.That(!ShipTurretBlast.SuppressesEnemyHit(false, 0), "inside the call hit id 0 still lands");
                Check.That(!ShipTurretBlast.SuppressesEnemyHit(true, 1), "inside the call a player's hit with an id still lands");
            }
            finally
            {
                ShipTurretBlast.SuppressVanillaEnemyHit = original;
            }
        }
    }
}
