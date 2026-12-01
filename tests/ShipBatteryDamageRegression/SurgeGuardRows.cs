using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCompany.ShipSystems.Upgrades.BatteryShield;
using Y4NGZCompany.ShipSystems.Upgrades.ReserveCell;
using Y4NGZCompany.ShipSystems.Upgrades.SurgeGuard;
using Outcome = Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.SurgeGuardOutcome;

// #1760 S3: execute the linked sabotage, damage, shock, landing/reset and snapshot decisions.
// Kill RPCs and shock broadcasts are recorded fixture boundaries, not multiplayer/presentation proof.
internal static class SurgeGuardRows
{
    private static readonly Vector3 Socket = new(3f, 2f, -4f);

    internal static void Run(Action<bool, string> check)
    {
        bool server = ShipSystemsController.Server;
        bool landed = ShipSystemsController.Landed;
        bool surgeInstalled = SurgeGuardHost.Installed;
        bool reserveInstalled = ReserveCellHost.Installed;
        var round = StartOfRound.Instance;
        var enemies = RoundManager.Instance;
        var worldItems = ShipSystemsController.WorldItems;
        var modifier = ExternalBatteryStation.DamageModifier;
        var shieldEnabled = BatteryShieldSettings.Enabled;
        var shieldDamage = BatteryShieldSettings.DamageFactor;
        var shieldInterval = BatteryShieldSettings.AttackIntervalFactor;
        var shieldVisible = BatteryShieldSettings.FieldVisible;
        var shieldVolume = BatteryShieldSettings.HumVolume;
        var log = ShipSystemsBootstrap.Log;
        float time = Time.unscaledTime;
        float interval = ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value;
        string additionalAttackers = ShipSystemsBootstrap.AdditionalBatteryAttackers.Value;
        bool blocked = Physics.Blocked;
        var hits = Physics.Hits;
        var failures = new List<Exception>();
        try
        {
            ShipSystemsBootstrap.Log = new();
            TechnicianUpgradeBridge.BindAccessorForTests(typeof(FieldMechanicRanks));
            foreach (var row in new Action<Action<bool, string>>[]
            {
                LethalSwingSavesAndKills,
                SecondLethalSwingBreaks,
                UnkillableAttackersStillSpend,
                NonMonsterDamageDoesNotDischarge,
                MissingOrClientRefitDoesNotProtect,
                LandingEdgesRearm,
                TouchdownBeforeTickStaysSpent,
                RunResetAndCrewLossRearm,
                SnapshotsMirrorSpentState,
                ShieldAndSurgeGuardCompose,
                ReserveCellRows.ClientApplyKeepsTwoBreakCap,
                ReserveCellRows.ThirdBreakRequiresMechanicAndSpendsCap,
                ReserveCellRows.ThirdBreakDoesNotRearmSurgeGuard
            })
            {
                ResetRefits();
                try
                {
                    row((ok, description) =>
                    {
                        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {description}");
                        check(ok, description);
                    });
                }
                catch (Exception failure)
                {
                    // Keep the expected row visible even when a mutation also breaks an earlier row.
                    failures.Add(failure);
                }
                finally
                {
                    ResetRefits();
                }
            }
        }
        finally
        {
            ShipSystemsController.Server = server;
            ShipSystemsController.Landed = landed;
            StartOfRound.Instance = round;
            RoundManager.Instance = enemies;
            ShipSystemsController.WorldItems = worldItems;
            SurgeGuardHost.Apply(surgeInstalled ? 1 : 0, true);
            ReserveCellHost.Apply(reserveInstalled ? 1 : 0, true);
            ExternalBatteryStation.DamageModifier = modifier;
            BatteryShieldSettings.Enabled = shieldEnabled;
            BatteryShieldSettings.DamageFactor = shieldDamage;
            BatteryShieldSettings.AttackIntervalFactor = shieldInterval;
            BatteryShieldSettings.FieldVisible = shieldVisible;
            BatteryShieldSettings.HumVolume = shieldVolume;
            ShipSystemsBootstrap.Log = log;
            Time.unscaledTime = time;
            ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value = interval;
            ShipSystemsBootstrap.AdditionalBatteryAttackers.Value = additionalAttackers;
            Physics.Blocked = blocked;
            Physics.Hits = hits;
            FieldMechanicRanks.Rank2.Clear();
            TechnicianUpgradeBridge.BindAccessorForTests(null);
        }
        if (failures.Count != 0)
            throw new AggregateException("Battery refit regression rows failed", failures);
    }

    private static void ResetRefits()
    {
        SurgeGuardHost.Apply(0, true);
        ReserveCellHost.Apply(0, true);
        BatteryShieldHost.Apply(0, true);
        ExternalBatteryStation.DamageModifier = null;
        BatteryShieldSettings.Reset();
        FieldMechanicRanks.Rank2.Clear();
    }

    internal static ExternalBatteryStation NewStation(bool landed = true)
    {
        ShipSystemsController.Server = true;
        StartOfRound.Instance = new();
        RoundManager.Instance = new();
        ShipSystemsController.WorldItems = Array.Empty<GrabbableObject>();
        SetLanded(landed);
        Time.unscaledTime = 0f;
        Physics.Blocked = false;
        Physics.Hits = Array.Empty<RaycastHit>();
        ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value = ExternalBatteryStation.HitInterval;
        ShipSystemsBootstrap.AdditionalBatteryAttackers.Value = "";
        var station = new ExternalBatteryStation();
        station.TestSetSocketPosition(Socket);
        station._controller.Socket = Socket;
        station._controller.Station = station;
        station._controller.TestTickBatteryTargetLifecycle();
        return station;
    }

    private static void SetLanded(bool landed)
    {
        ShipSystemsController.Landed = landed;
        StartOfRound.Instance.shipHasLanded = landed;
        StartOfRound.Instance.inShipPhase = !landed;
        StartOfRound.Instance.shipIsLeaving = false;
    }

    internal static EnemyAI NewEnemy(ulong id = 4242, string name = "Masked") => new()
    {
        enemyName = name,
        enemyType = new EnemyType { enemyName = name, canDie = true },
        name = name,
        IsSpawned = true,
        NetworkObjectId = id,
        AtSocket = true,
        BatteryTarget = true,
        transform = new Transform { position = Socket }
    };

    private static void Pulse(ExternalBatteryStation station, int count = 1)
    {
        float interval = ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value;
        interval = ExternalBatteryStation.DamageModifier?.ModifyHitInterval(interval) ?? interval;
        for (int i = 0; i < count; i++)
        {
            Time.unscaledTime += interval + .01f;
            station.TestTickSabotage();
        }
    }

    private static void StartAttack(ExternalBatteryStation station, EnemyAI enemy)
    {
        // Let the real candidate scan and contact tracking observe the old attacker's departure.
        RoundManager.Instance.SpawnedEnemies.Clear();
        Pulse(station);
        RoundManager.Instance.SpawnedEnemies.Add(enemy);
        Pulse(station); // First contact starts the swing timer; it is not a damaging pulse.
    }

    internal static void DriveLethalAttack(ExternalBatteryStation station, EnemyAI enemy)
    {
        int remaining = station.Required - station.TestAccumulatedHits;
        StartAttack(station, enemy);
        Pulse(station, remaining);
    }

    internal static bool Saved(ExternalBatteryStation station, EnemyAI enemy, int shocks, Outcome outcome)
    {
        var ship = station._controller;
        return !ship.BatteryBroken && ship.Breaks == 0 && station.DamageAvailable &&
            station.TestAccumulatedHits == station.Required - 1 && ship.BatterySurgeGuardSpent &&
            ship.BatteryShocks == shocks && ReferenceEquals(ship.LastShockAttacker, enemy) &&
            Vector3.Distance(ship.LastShockSocket, Socket) < .001f && ship.LastShockOutcome == outcome &&
            ship.LastBroadcast.ShockSpent;
    }

    private static string Observe(ExternalBatteryStation station, params EnemyAI[] enemies)
    {
        var ship = station._controller;
        string attackers = string.Join(", ", enemies.Select(enemy =>
            $"{enemy.enemyName}#{enemy.NetworkObjectId}:kills={enemy.KillCalls},destroy={enemy.LastKillDestroy},dead={enemy.isEnemyDead}"));
        return $"broken={ship.BatteryBroken},breaks={ship.Breaks},hits={station.TestAccumulatedHits}/{station.Required}," +
            $"spent={ship.BatterySurgeGuardSpent},shocks={ship.BatteryShocks},outcome={ship.LastShockOutcome}," +
            $"shockAttacker={ship.LastShockAttacker?.NetworkObjectId}," +
            $"shockSocket=({ship.LastShockSocket.x},{ship.LastShockSocket.y},{ship.LastShockSocket.z})," +
            $"snapshotSpent={ship.LastBroadcast.ShockSpent},freeRepair={ship.BatteryFreeRepairAvailable}; {attackers}";
    }

    private static bool Evidence(bool ok, string observed)
    {
        if (!ok) Console.WriteLine("OBSERVED: " + observed);
        return ok;
    }

    private static void LethalSwingSavesAndKills(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        SurgeGuardHost.Apply(1, true);
        var enemy = NewEnemy();
        StartAttack(station, enemy);
        Pulse(station, station.Required - 1);
        bool before = station.TestAccumulatedHits == station.Required - 1 && !ship.BatteryBroken &&
            !ship.BatterySurgeGuardSpent && ship.BatteryShocks == 0 && enemy.KillCalls == 0;
        Pulse(station);
        check(Evidence(before && Saved(station, enemy, 1, Outcome.Killed) && enemy.KillCalls == 1 &&
            !enemy.LastKillDestroy && enemy.isEnemyDead, $"before={before}; {Observe(station, enemy)}"),
            "[1760-S3-R1] the host's lethal sabotage pulse saves the battery at required-1 with zero breaks, kills credited enemy 4242 once without despawning, and broadcasts its socket, Killed outcome and spent latch");
    }

    private static void SecondLethalSwingBreaks(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        SurgeGuardHost.Apply(1, true);
        var first = NewEnemy();
        DriveLethalAttack(station, first);
        bool saved = Saved(station, first, 1, Outcome.Killed) && first.KillCalls == 1;
        var second = NewEnemy(4243);
        StartAttack(station, second);
        Pulse(station);
        check(Evidence(saved && ship.BatteryBroken && ship.Breaks == 1 && ship.BatteryFreeRepairAvailable &&
            ship.LastBroadcast.FreeRepair && ship.BatterySurgeGuardSpent && first.KillCalls == 1 &&
            second.KillCalls == 0 && !second.isEnemyDead && ship.BatteryShocks == 1,
            $"firstSaved={saved}; {Observe(station, first, second)}"),
            "[1760-S3-R2] a second monster's lethal pulse in the same landing causes the first free-repairable break without another kill or shock");
    }

    private static void UnkillableAttackersStillSpend(Action<bool, string> check)
    {
        SurgeGuardHost.Apply(1, true);
        var cannotDie = NewEnemy();
        cannotDie.enemyType.canDie = false;
        var missingType = NewEnemy();
        missingType.enemyType = null;
        var unspawned = NewEnemy();
        unspawned.IsSpawned = false;
        var bundy = NewEnemy(name: "BundyChainsaw");
        var dead = NewEnemy();
        dead.isEnemyDead = true;
        bool classified = ShipSystemsController.ClassifySurgeGuardTarget(null) == Outcome.NotSpawned &&
            ShipSystemsController.ClassifySurgeGuardTarget(dead) == Outcome.AlreadyDead &&
            ShipSystemsController.ClassifySurgeGuardTarget(NewEnemy()) == Outcome.Killed;
        bool savedAll = true;
        var observed = new List<string>();
        foreach (var (enemy, expected) in new[]
        {
            (cannotDie, Outcome.CannotDie), (missingType, Outcome.CannotDie),
            (unspawned, Outcome.NotSpawned), (bundy, Outcome.Exempt)
        })
        {
            var station = NewStation();
            Outcome classification = ShipSystemsController.ClassifySurgeGuardTarget(enemy);
            classified &= classification == expected;
            DriveLethalAttack(station, enemy);
            savedAll &= Saved(station, enemy, 1, expected) && enemy.KillCalls == 0 && !enemy.isEnemyDead;
            observed.Add($"expected={expected},classify={classification}; {Observe(station, enemy)}");
        }
        check(Evidence(classified && savedAll, $"pureClassification={classified}; " + string.Join(" | ", observed)),
            "[1760-S3-R3] canDie=false, missing enemyType, unspawned and canDie BundyChainsaw each spend one save without a kill and report CannotDie/CannotDie/NotSpawned/Exempt; pure classification also distinguishes AlreadyDead");
    }

    private static void NonMonsterDamageDoesNotDischarge(Action<bool, string> check)
    {
        SurgeGuardHost.Apply(1, true);
        bool unaffected = true;
        var observed = new List<string>();
        foreach (string reason in new[] { "direct hit", "gunfire", "explosion", "blast entry", "unattributed sabotage" })
        {
            var station = NewStation();
            var ship = station._controller;
            var enemy = NewEnemy();
            RoundManager.Instance.SpawnedEnemies.Add(enemy);
            bool accepted = reason == "blast entry"
                ? station.HitFromExplosion(new Vector3(0f, 0f, -2f), 3f, 5f, 50)
                : station.ApplyDamage(station.Required, reason, sabotage: reason == "unattributed sabotage", attacker: null);
            unaffected &= accepted && ship.BatteryBroken && ship.Breaks == 1 && !ship.BatterySurgeGuardSpent &&
                enemy.KillCalls == 0 && ship.BatteryShocks == 0 && !ship.LastBroadcast.ShockSpent;
            observed.Add($"{reason}:accepted={accepted}; {Observe(station, enemy)}");
        }
        check(Evidence(unaffected, string.Join(" | ", observed)),
            "[1760-S3-R4] lethal direct hit, gunfire, explosion, HitFromExplosion and sabotage without an attributed attacker break normally without spending Surge Guard, killing or broadcasting a shock");
    }

    private static void MissingOrClientRefitDoesNotProtect(Action<bool, string> check)
    {
        bool unaffected = true;
        var observed = new List<string>();
        foreach (bool clientApply in new[] { false, true })
        {
            var station = NewStation();
            ShipSystemsController.Server = !clientApply;
            SurgeGuardHost.Apply(clientApply ? 1 : 0, !clientApply);
            bool notInstalled = !SurgeGuardHost.Installed;
            // A client-applied refit must not arm even a subsequent host-authoritative damage call.
            ShipSystemsController.Server = true;
            var enemy = NewEnemy();
            DriveLethalAttack(station, enemy);
            var ship = station._controller;
            unaffected &= notInstalled && ship.BatteryBroken && ship.Breaks == 1 && enemy.KillCalls == 0 &&
                ship.BatteryShocks == 0 && !ship.BatterySurgeGuardSpent;
            observed.Add($"clientApply={clientApply},notInstalled={notInstalled}; {Observe(station, enemy)}");
        }
        check(Evidence(unaffected, string.Join(" | ", observed)),
            "[1760-S3-R5] level zero and a client-only Apply(1,false) leave Surge Guard uninstalled, so lethal host sabotage breaks the battery without a kill or shock");
    }

    private static void LandingEdgesRearm(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        SurgeGuardHost.Apply(1, true);
        var first = NewEnemy();
        DriveLethalAttack(station, first);
        bool firstSaved = Saved(station, first, 1, Outcome.Killed);
        SetLanded(false);
        ship.TestTickBatteryTargetLifecycle();
        bool leftRearmed = !ship.BatterySurgeGuardSpent;
        SetLanded(true);
        ship.TestTickBatteryTargetLifecycle();
        bool landedRearmed = !ship.BatterySurgeGuardSpent;
        var second = NewEnemy(4243);
        DriveLethalAttack(station, second);
        check(Evidence(firstSaved && leftRearmed && landedRearmed && Saved(station, second, 2, Outcome.Killed) &&
            first.KillCalls == 1 && second.KillCalls == 1 && !second.LastKillDestroy,
            $"firstSaved={firstSaved},leftRearmed={leftRearmed},landedRearmed={landedRearmed}; {Observe(station, first, second)}"),
            "[1760-S3-R6] departure and touchdown lifecycle edges re-arm a spent Surge Guard so the next landing's lethal monster pulse saves again and kills a second attacker");
    }

    private static void TouchdownBeforeTickStaysSpent(Action<bool, string> check)
    {
        var station = NewStation(landed: false);
        var ship = station._controller;
        SurgeGuardHost.Apply(1, true);
        SetLanded(true); // Deliberately no lifecycle tick before the monster's lethal pulse.
        var first = NewEnemy();
        DriveLethalAttack(station, first);
        bool firstSaved = Saved(station, first, 1, Outcome.Killed);
        ship.TestTickBatteryTargetLifecycle();
        bool stillSpent = ship.BatterySurgeGuardSpent;
        var second = NewEnemy(4243);
        StartAttack(station, second);
        Pulse(station);
        check(Evidence(firstSaved && stillSpent && ship.BatteryBroken && ship.Breaks == 1 &&
            ship.BatteryFreeRepairAvailable && first.KillCalls == 1 && second.KillCalls == 0 && ship.BatteryShocks == 1,
            $"firstSaved={firstSaved},spentAfterTick={stillSpent}; {Observe(station, first, second)}"),
            "[1760-S3-R7] a touchdown hit before the lifecycle tick spends the new landing's save; the later tick cannot re-arm it and the second lethal monster pulse breaks normally");
    }

    private static void RunResetAndCrewLossRearm(Action<bool, string> check)
    {
        SurgeGuardHost.Apply(1, true);
        bool bothRearmed = true;
        var observed = new List<string>();
        foreach (bool crewLoss in new[] { false, true })
        {
            var station = NewStation();
            var ship = station._controller;
            var first = NewEnemy();
            DriveLethalAttack(station, first);
            bool firstSaved = Saved(station, first, 1, Outcome.Killed);
            if (crewLoss) ship.OnEndOfGame(allPlayersDead: true);
            else ship.TestResetRunState();
            bool rearmed = !ship.BatterySurgeGuardSpent;
            var second = NewEnemy(4243);
            DriveLethalAttack(station, second);
            bothRearmed &= firstSaved && rearmed && Saved(station, second, 2, Outcome.Killed) &&
                first.KillCalls == 1 && second.KillCalls == 1;
            observed.Add($"crewLoss={crewLoss},firstSaved={firstSaved},rearmed={rearmed}; {Observe(station, first, second)}");
        }
        check(Evidence(bothRearmed, string.Join(" | ", observed)),
            "[1760-S3-R8] run reset and all-players-dead crew loss each re-arm a spent save, allowing the next lethal monster pulse to save and kill again");
    }

    private static void SnapshotsMirrorSpentState(Action<bool, string> check)
    {
        NewStation();
        ShipSystemsController.Server = false;
        var client = new ShipSystemsController();
        client.TestReceivePowerState(55f, 100f, true, false, false, false, false, shockSpent: true);
        bool mirroredSpent = client.BatterySurgeGuardSpent;
        client.TestReceivePowerState(55f, 100f, true, false, false, false, false, shockSpent: false);
        bool mirroredReady = !client.BatterySurgeGuardSpent;
        client.TestReceivePowerState(55f, 100f, true, false, false, false, false, shockSpent: true);
        // The seven-field fixture entry supplies the reader's older-payload default, not a wire decode.
        client.TestReceivePowerState(55f, 100f, true, false, false, false, false);
        bool defaultReady = !client.BatterySurgeGuardSpent;
        bool clientSilent = client.Broadcasts == 0 && client.BatteryShocks == 0;

        var station = NewStation();
        var ship = station._controller;
        SurgeGuardHost.Apply(1, true);
        bool initialReady = !ship.TestCapturePowerSnapshot().ShockSpent;
        var enemy = NewEnemy();
        DriveLethalAttack(station, enemy);
        bool capturedSpent = ship.BatterySurgeGuardSpent && ship.TestCapturePowerSnapshot().ShockSpent;
        SetLanded(false);
        ship.TestTickBatteryTargetLifecycle();
        bool capturedReady = !ship.BatterySurgeGuardSpent && !ship.TestCapturePowerSnapshot().ShockSpent;
        check(Evidence(mirroredSpent && mirroredReady && defaultReady && clientSilent && initialReady && capturedSpent && capturedReady,
            $"clientSpent={mirroredSpent},clientReady={mirroredReady},defaultReady={defaultReady},clientSilent={clientSilent}," +
            $"hostInitialReady={initialReady},hostSpent={capturedSpent},hostRearmed={capturedReady}; {Observe(station, enemy)}"),
            "[1760-S3-R9] a fresh client mirrors true then false ShockSpent and the seven-field receive defaults false without broadcasting; host captures track ready, spent and re-armed latch state");
    }

    private static void ShieldAndSurgeGuardCompose(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        SurgeGuardHost.Apply(1, true);
        BatteryShieldHost.Apply(1, true);
        var enemy = NewEnemy();
        StartAttack(station, enemy);
        Pulse(station, station.Required - 1);
        bool before = BatteryShieldHost.Installed && station.TestAccumulatedHits == station.Required - 1 &&
            !ship.BatteryBroken && !ship.BatterySurgeGuardSpent && enemy.KillCalls == 0 && ship.BatteryShocks == 0;
        Pulse(station);
        check(Evidence(before && Saved(station, enemy, 1, Outcome.Killed) && enemy.KillCalls == 1 && !enemy.LastKillDestroy,
            $"shieldInstalled={BatteryShieldHost.Installed},before={before}; {Observe(station, enemy)}"),
            "[1760-S3-R10] with Battery Shield installed, real slowed sabotage pulses reach the post-modifier lethal threshold and Surge Guard still saves at required-1 and kills once");
    }
}
