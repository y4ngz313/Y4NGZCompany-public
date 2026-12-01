using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using static Checks;

internal static class RoundLatchRows
{
    internal static void Run()
    {
        AttackerCannotBreakAgain();
        PlayerCannotDamageAgain();
        ExplosionCannotBreakAgain();
        DepartureClearsLatch();
        RunResetClearsLatch();
        CrewLossClearsHealthyLatch();
        FiringClearsLatch();
        FiringRefillsFuelOnHostOnly();
        LastAttackerEndsAlarm();
        ContactGraceRows();
    }

    private static ExternalBatteryStation NewStation(int required = 6)
    {
        ShipSystemsController.Server = true;
        ShipSystemsController.Landed = true;
        StartOfRound.Instance = new() { shipHasLanded = true, inShipPhase = false };
        RoundManager.Instance = new();
        Time.unscaledTime = 0f;
        Physics.Blocked = false;
        Physics.Hits = Array.Empty<RaycastHit>();
        ExternalBatteryStation.DamageModifier = null;
        ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value = ExternalBatteryStation.HitInterval;
        ShipSystemsBootstrap.AdditionalBatteryAttackers.Value = "";
        var station = new ExternalBatteryStation { Required = required };
        station._controller.Station = station;
        station._controller.TestTickBatteryTargetLifecycle();
        return station;
    }

    private static ExternalBatteryStation BreakAndRepair(out bool spent)
    {
        var station = NewStation();
        bool firstHit = station.ApplyDamage(station.Required, "player");
        spent = firstHit && station._controller.Breaks == 1 && station._controller.BatteryBroken &&
            !station._controller.BatteryBreakSpentThisRound;
        station.Repair();
        spent &= station.DamageAvailable && !station._controller.BatteryBroken && station._controller.ShipPowerOnline;
        bool secondHit = station.ApplyDamage(station.Required, "player");
        spent &= secondHit && station._controller.Breaks == 2 && station._controller.BatteryBroken &&
            station._controller.BatteryBreakSpentThisRound;
        station.Repair();
        spent &= station.DamageAvailable && !station._controller.BatteryBroken && station._controller.ShipPowerOnline;
        return station;
    }

    private static void AttackerCannotBreakAgain()
    {
        var station = NewStation();
        RoundManager.Instance.SpawnedEnemies.Add(new MaskedPlayerEnemy { AtSocket = true });
        bool bothBreaks = true;
        for (int outage = 1; outage <= 2; outage++)
        {
            Time.unscaledTime += ExternalBatteryStation.HitInterval + .01f;
            station.TestTickSabotage();
            for (int pulse = 1; pulse <= station.Required; pulse++)
            {
                Time.unscaledTime += ExternalBatteryStation.HitInterval + .01f;
                station.TestTickSabotage();
            }
            bothBreaks &= station._controller.Breaks == outage && station._controller.BatteryBroken &&
                station._controller.SabotageFeedback == outage * station.Required &&
                station._controller.BatteryBreakSpentThisRound == (outage == 2);
            station.Repair();
        }
        int feedback = station._controller.SabotageFeedback;
        for (int pulse = 0; pulse < 5; pulse++)
        {
            Time.unscaledTime += ExternalBatteryStation.HitInterval + .01f;
            station.TestTickSabotage();
        }
        Check(bothBreaks && station.DamageAvailable && !station._controller.BatteryBroken &&
            station._controller.Breaks == 2 && station._controller.SabotageFeedback == feedback &&
            station.TestAccumulatedHits == 0,
            "[1560-B2-R1] After two same-landing breaks and repairs, continuing attacker pulses cause no break, feedback or wear");
    }

    private static void PlayerCannotDamageAgain()
    {
        var station = BreakAndRepair(out bool spent);
        int feedback = station._controller.DamageFeedback;
        bool player = station.ApplyDamage(1, "player");
        bool gun = station.ApplyDamage(station.Required, "gun");
        Check(spent && !player && !gun && station._controller.Breaks == 2 &&
            station._controller.DamageFeedback == feedback && station.TestAccumulatedHits == 0,
            "[1560-B2-R2] After two same-landing repairs, player and gun damage cause no feedback or wear");
    }

    private static void ExplosionCannotBreakAgain()
    {
        var station = BreakAndRepair(out bool spent);
        int feedback = station._controller.DamageFeedback;
        bool lightning = station.HitFromExplosion(new Vector3(0, 0, -2.4f), 2.4f, 5f, 50);
        bool missile = station.HitFromExplosion(new Vector3(0, 0, -1f), 1f, 7f, 30);
        Check(spent && !lightning && !missile && station._controller.Breaks == 2 &&
            station._controller.DamageFeedback == feedback && station.TestAccumulatedHits == 0,
            "[1560-B2-R3] After two same-landing repairs, lethal lightning and Old Bird blasts cannot break the battery");
    }

    private static void DepartureClearsLatch()
    {
        var station = BreakAndRepair(out bool spent);
        station._controller.TestTickBatteryTargetLifecycle();
        station._controller.TestTickBatteryTargetLifecycle();
        bool stayedSpent = station._controller.BatteryBreakSpentThisRound &&
            !station.ApplyDamage(station.Required, "player");
        ShipSystemsController.Landed = false;
        StartOfRound.Instance.shipHasLanded = false;
        station._controller.TestTickBatteryTargetLifecycle();
        bool cleared = !station._controller.BatteryBreakSpentThisRound;
        ShipSystemsController.Landed = true;
        StartOfRound.Instance.shipHasLanded = true;
        station._controller.TestTickBatteryTargetLifecycle();
        bool nextBreak = station.ApplyDamage(station.Required, "player");
        Check(spent && stayedSpent && cleared && nextBreak && station._controller.Breaks == 3,
            "[1560-B2-R4] Stable landed ticks keep two breaks spent; departure and the next landing re-arm damage");
    }

    private static void RunResetClearsLatch()
    {
        var station = BreakAndRepair(out bool spent);
        station._controller.TestResetRunState();
        bool cleared = !station._controller.BatteryBreakSpentThisRound;
        bool nextBreak = station.ApplyDamage(station.Required, "player");
        Check(spent && cleared && nextBreak && station._controller.Breaks == 3,
            "[1560-B2-R5] Run reset clears the two-break spent latch and permits a new break");
    }

    private static void CrewLossClearsHealthyLatch()
    {
        var station = BreakAndRepair(out bool spent);
        station._controller.OnEndOfGame(allPlayersDead: false);
        bool survivorsPreserved = station._controller.BatteryBreakSpentThisRound && station.AlarmEnds.Count == 0;
        station._controller.OnEndOfGame(allPlayersDead: true);
        bool cleared = !station._controller.BatteryBreakSpentThisRound;
        bool nextBreak = station.ApplyDamage(station.Required, "player");
        Check(spent && survivorsPreserved && cleared && station.Resets == 0 && nextBreak &&
            station._controller.Breaks == 3 && station.AlarmEnds.Count == 1 && station.AlarmEnds[0] == "crew-loss",
            "[1560-B2-R6] Crew loss clears a healthy twice-restored latch and ends its alarm before the healthy return; survivors do not");
    }

    private static void FiringClearsLatch()
    {
        var station = BreakAndRepair(out bool spent);
        station._controller.OnCrewFired();
        bool cleared = !station._controller.BatteryBreakSpentThisRound;
        bool nextBreak = station.ApplyDamage(station.Required, "player");
        Check(spent && cleared && nextBreak && station._controller.Breaks == 3 &&
            station.AlarmEnds.Count == 1 && station.AlarmEnds[0] == "crew-loss",
            "[1560-B2-R7] Crew firing clears the two-break spent latch and ends the alarm");
    }

    private static void FiringRefillsFuelOnHostOnly()
    {
        bool wasServer = ShipSystemsController.Server;
        try
        {
            var host = NewStation()._controller;
            host.OnCrewFired();
            int afterOne = host.FuelResets;
            host.OnCrewFired();

            var client = NewStation()._controller;
            ShipSystemsController.Server = false;
            client.OnCrewFired();
            client.OnCrewFired();
            Check(afterOne == 1 && host.FuelResets == 2 && client.FuelResets == 0,
                "[1955-S13-FUEL] Crew firing refills the fuel tank once per call on the host and never on a client");
        }
        finally
        {
            ShipSystemsController.Server = wasServer;
        }
    }

    private static ExternalBatteryStation AttackingStation(out MaskedPlayerEnemy enemy, bool pair = false)
    {
        var station = NewStation(required: 100);
        enemy = new MaskedPlayerEnemy { AtSocket = true };
        RoundManager.Instance.SpawnedEnemies.Add(enemy);
        if (pair) RoundManager.Instance.SpawnedEnemies.Add(new MaskedPlayerEnemy { AtSocket = true });
        station.TestTickSabotage();
        Time.unscaledTime = ExternalBatteryStation.HitInterval + .01f;
        station.TestTickSabotage();
        return station;
    }

    private static bool HasAlarmRequest(ExternalBatteryStation station) =>
        station._controller.SabotageFeedback == 1 && !station._controller.BatteryBroken &&
        station._controller.ShipPowerOnline && !station._controller.BatteryBreakSpentThisRound &&
        station.AlarmEnds.Count == 0;

    private static bool EndsOnce(ExternalBatteryStation station)
    {
        station.TestTickSabotage();
        bool endedImmediately = station.AlarmEnds.Count == 1 && station.AlarmEnds[0] == "attackers-gone";
        Time.unscaledTime += 1f / 60f;
        station.TestTickSabotage();
        return endedImmediately && station.AlarmEnds.Count == 1;
    }

    private static void LastAttackerEndsAlarm()
    {
        var station = AttackingStation(out var enemy);
        bool requested = HasAlarmRequest(station);
        enemy.isEnemyDead = true;
        // Still inside the 0.25 s scan gap: the shipped per-frame contact filter must remove it now.
        Time.unscaledTime += 1f / 60f;
        bool ended = EndsOnce(station);
        Check(requested && ended,
            "[1560-B2-R8] Last attacker's death ends the healthy alarm once before the next candidate scan");

        station = AttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        RoundManager.Instance.SpawnedEnemies.Remove(enemy);
        // A removed live stub is not Unity fake-null; it disappears at the next production roster scan.
        Time.unscaledTime += BatteryAttackerScan<EnemyAI>.IntervalSeconds;
        ended = EndsOnce(station);
        Check(requested && ended,
            "[1560-B2-R8] Last attacker's roster removal ends the healthy alarm once on the next candidate scan");

        station = AttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        enemy.AtSocket = false;
        enemy.transform.position = new Vector3(100, 0, 0);
        Time.unscaledTime += 1f / 60f;
        ended = EndsOnce(station);
        Check(requested && ended && !enemy.isEnemyDead,
            "[1560-B2-R8] Last living attacker the director no longer holds (released) leaving contact ends the healthy alarm once");

        station = AttackingStation(out enemy, pair: true);
        requested = HasAlarmRequest(station);
        enemy.isEnemyDead = true;
        Time.unscaledTime += 1f / 60f;
        station.TestTickSabotage();
        bool firstDeathKeptAlarm = station.AlarmEnds.Count == 0;
        RoundManager.Instance.SpawnedEnemies[1].isEnemyDead = true;
        Time.unscaledTime += 1f / 60f;
        ended = EndsOnce(station);
        Check(requested && firstDeathKeptAlarm && ended,
            "[1560-B2-R8] Two attackers keep the alarm until the last one dies, then end it once");
    }

    private static ExternalBatteryStation TargetAttackingStation(out MaskedPlayerEnemy enemy)
    {
        var station = AttackingStation(out enemy);
        enemy.BatteryTarget = true;
        return station;
    }

    // One 60 fps frame at a time, so a row can assert at any point inside the 1 s grace.
    private static void TickFrames(ExternalBatteryStation station, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            Time.unscaledTime += 1f / 60f;
            station.TestTickSabotage();
        }
    }

    private static void LeaveContact(ExternalBatteryStation station, EnemyAI enemy)
    {
        enemy.AtSocket = false;
        enemy.transform.position = new Vector3(100, 0, 0);
        TickFrames(station, 1);
    }

    private static void ContactGraceRows()
    {
        // R18: a brief drop that returns inside the grace never ends the alarm.
        var station = TargetAttackingStation(out var enemy);
        bool requested = HasAlarmRequest(station);
        bool quiet = true, tracked = true;
        LeaveContact(station, enemy);
        for (int i = 0; i < 29; i++)
        {
            TickFrames(station, 1);
            quiet &= station.AlarmEnds.Count == 0;
            tracked &= station.TestHasTrackedAttackers;
        }
        enemy.AtSocket = true;
        enemy.transform.position = new Vector3(0, 0, 0);
        for (int i = 0; i < 90; i++)
        {
            TickFrames(station, 1);
            quiet &= station.AlarmEnds.Count == 0;
            tracked &= station.TestHasTrackedAttackers;
        }
        Check(requested && quiet && tracked,
            "[1560-B2-R18] A battery-target attacker that leaves contact for 0.5 s and returns never ends the alarm");

        // R19: a drop that stays ends the alarm once, at the 1 s grace deadline and not before.
        station = TargetAttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        LeaveContact(station, enemy);
        quiet = true;
        tracked = true;
        for (int i = 0; i < 59; i++)
        {
            TickFrames(station, 1);
            quiet &= station.AlarmEnds.Count == 0;
            tracked &= station.TestHasTrackedAttackers;
        }
        TickFrames(station, 4);
        bool endedAtDeadline = station.AlarmEnds.Count == 1 && station.AlarmEnds[0] == "attackers-gone";
        TickFrames(station, 120);
        Check(requested && quiet && tracked && endedAtDeadline && station.AlarmEnds.Count == 1 &&
            !station.TestHasTrackedAttackers,
            "[1560-B2-R19] A battery-target attacker that stays out of contact ends the alarm once, 1 s after it left");

        // R20: death, roster removal or the director's release ends it at once, in contact or inside the grace.
        station = TargetAttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        enemy.isEnemyDead = true;
        Check(requested && EndsOnce(station),
            "[1560-B2-R20] A battery-target attacker dying in contact ends the alarm at once with no grace");

        station = TargetAttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        LeaveContact(station, enemy);
        TickFrames(station, 12);
        bool held = station.AlarmEnds.Count == 0 && station.TestHasTrackedAttackers;
        enemy.isEnemyDead = true;
        Check(requested && held && EndsOnce(station),
            "[1560-B2-R20] An attacker that left contact and then dies ends the alarm at once, inside the grace");

        station = TargetAttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        LeaveContact(station, enemy);
        TickFrames(station, 12);
        held = station.AlarmEnds.Count == 0;
        RoundManager.Instance.SpawnedEnemies.Remove(enemy);
        Check(requested && held && EndsOnce(station),
            "[1560-B2-R20] An attacker that left contact and then despawns ends the alarm at once, inside the grace");

        station = TargetAttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        LeaveContact(station, enemy);
        TickFrames(station, 12);
        held = station.AlarmEnds.Count == 0;
        enemy.BatteryTarget = false;
        Check(requested && held && EndsOnce(station),
            "[1560-B2-R20] An attacker the director releases inside the grace ends the alarm at once");

        // R21: a counted hit ends the grace without an end; a refused hit does not.
        station = TargetAttackingStation(out enemy);
        requested = HasAlarmRequest(station);
        LeaveContact(station, enemy);
        TickFrames(station, 12);
        bool refused = !station.ApplyDamage(0, "player");
        bool stillTracked = station.TestHasTrackedAttackers;
        bool accepted = station.ApplyDamage(1, "player");
        bool released = !station.TestHasTrackedAttackers;
        TickFrames(station, 90);
        Check(requested && refused && stillTracked && accepted && released && station.AlarmEnds.Count == 0,
            "[1560-B2-R21] An accepted player hit inside the grace cancels it with no end; a refused hit does not");
    }
}

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal sealed partial class ShipSystemsController
    {
        internal void TestTickBatteryTargetLifecycle() => ServerTickBatteryTargetLifecycle();
        internal void TestResetRunState() => ResetRunState(fullPower: true);
    }
}

namespace Y4NGZCompany.ShipSystems.Power
{
    internal sealed partial class ExternalBatteryStation
    {
        // The audio-only suite exercises the real stop. Here record the real sabotage/reset callers.
        internal readonly List<string> AlarmEnds = new();
        internal void EndSabotageAlarm(string reason) => AlarmEnds.Add(reason);
        internal bool TestHasTrackedAttackers => HasTrackedAttackers;
    }
}
