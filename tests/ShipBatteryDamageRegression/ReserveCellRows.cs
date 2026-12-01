using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Upgrades.ReserveCell;
using Y4NGZCompany.ShipSystems.Upgrades.SurgeGuard;
using Outcome = Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.SurgeGuardOutcome;

// #1760 W13-S2: execute the host-only extra break, normal third repair and independent shock latch.
// Damage/recovery decisions are linked production code; Unity restore effects remain fixture seams.
internal static class ReserveCellRows
{
    internal static void ClientApplyKeepsTwoBreakCap(Action<bool, string> check)
    {
        var station = SurgeGuardRows.NewStation();
        var ship = station._controller;
        ShipSystemsController.Server = false;
        ReserveCellHost.Apply(1, false);
        bool uninstalled = !ReserveCellHost.Installed;
        ShipSystemsController.Server = true;
        bool restoredTwice = FirstBreakRepairRows.RepairTwice(station);
        bool thirdBreak = FirstBreakRepairRows.DamageToBreak(station);
        check(uninstalled && restoredTwice && !thirdBreak && ship.Breaks == 2 && !ship.BatteryBroken &&
            ship.BatteryBreakSpentThisRound,
            "[1760-W13S2-RC1] a client Reserve Cell apply cannot install the refit; after two repairs the host refuses a third break and keeps the two-break landing spent");
    }

    internal static void ThirdBreakRequiresMechanicAndSpendsCap(Action<bool, string> check)
    {
        var station = SurgeGuardRows.NewStation();
        var ship = station._controller;
        ReserveCellHost.Apply(1, true);
        bool installed = ReserveCellHost.Installed;
        bool restoredTwice = FirstBreakRepairRows.RepairTwice(station, spentAfterSecondBreak: false);
        bool thirdBreak = FirstBreakRepairRows.DamageToBreak(station) && ship.Breaks == 3 &&
            ship.BatteryBreakSpentThisRound && !ship.BatteryFreeRepairAvailable &&
            ship.LastBroadcast.Broken && !ship.LastBroadcast.FreeRepair;
        int restores = ship.Restores;
        var player = FirstBreakRepairRows.Crew(176012);
        ship.TestTechnicianRequest(player.actualClientId, player);
        bool refused = ship.Restores == restores && ship.BatteryBroken;
        var mechanic = FirstBreakRepairRows.Crew(176013, mechanic: true);
        ship.TestTechnicianRequest(mechanic.actualClientId, mechanic);
        bool restoredThird = ship.Restores == restores + 1 && ship.Restores == 3 && ship.RestoredBy == mechanic &&
            !ship.RestoredWithApparatus && !ship.BatteryBroken && ship.ShipPowerOnline;
        station.TestTickDamageReceiver();
        int feedback = ship.DamageFeedback;
        ship.TestTickBatteryTargetLifecycle();
        ship.TestTickBatteryTargetLifecycle();
        bool smallHit = station.ApplyDamage(1, "player");
        bool breakingHit = FirstBreakRepairRows.DamageToBreak(station);
        check(installed && restoredTwice && thirdBreak && refused && restoredThird && !smallHit && !breakingHit &&
            ship.Breaks == 3 && !ship.BatteryBroken && ship.BatteryBreakSpentThisRound &&
            station.TestAccumulatedHits == 0 && ship.DamageFeedback == feedback,
            "[1760-W13S2-RC2] a host Reserve Cell permits exactly three breaks; the third outage is not free, refuses a bare-handed non-mechanic, accepts Field Mechanic III and then rejects small and breaking hits without wear or feedback");
    }

    internal static void ThirdBreakDoesNotRearmSurgeGuard(Action<bool, string> check)
    {
        var station = SurgeGuardRows.NewStation();
        var ship = station._controller;
        ReserveCellHost.Apply(1, true);
        SurgeGuardHost.Apply(1, true);
        var enemy = SurgeGuardRows.NewEnemy();
        SurgeGuardRows.DriveLethalAttack(station, enemy);
        bool spent = SurgeGuardRows.Saved(station, enemy, 1, Outcome.Killed) &&
            ship.TestCapturePowerSnapshot().ShockSpent;
        bool restoredTwice = FirstBreakRepairRows.RepairTwice(station, spentAfterSecondBreak: false);
        bool thirdBreak = FirstBreakRepairRows.DamageToBreak(station);
        check(spent && restoredTwice && thirdBreak && ship.Breaks == 3 && ship.BatteryBroken &&
            ship.BatterySurgeGuardSpent && ship.TestCapturePowerSnapshot().ShockSpent && ship.LastBroadcast.ShockSpent,
            "[1760-W13S2-RC3] after Surge Guard saves a lethal swing, three non-monster breaks with repairs between them leave its spent latch set in both captured and broadcast snapshots");
    }
}
