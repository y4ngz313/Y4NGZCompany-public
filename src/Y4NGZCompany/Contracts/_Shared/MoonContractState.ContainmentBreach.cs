using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.ContainmentBreach;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Facility.Lockdown;
namespace Y4NGZCompany.Contracts._Shared
{
    internal static partial class MoonContractState
    {
        private static bool _containmentStarted;
        private static bool _containmentCompleted;
        private static float _containmentInsideSeconds;
        private static float _containmentNextWaveTime;
        private static float _containmentNextUpdateTime;
        private static float _containmentLastUpdateTime;
        private static float _containmentEntryTime;
        private static float _containmentLockdownWarningTime;
        private static float _containmentLockdownStartTime;
        private static float _containmentNextPowerRestoreTime;
        private static BreakerBox _containmentBreakerBox;
        // Fixed length of the wave-start alarm pulse (blackout + fixture/lens
        // strobe); presentation only, never detection-driven.
        private const float ContainmentWaveAlarmPulseSeconds = 7f;
        private static int _containmentWave;
        // A wave's enemies spawn one per containment tick instead of all in the
        // wave-start frame: SpawnEnemyGameObject on a modded enemy prefab can stall
        // the ContractBranch for 20-60 ms.
        private static int _containmentPendingWaveSpawns;
        private static int _containmentPendingWaveNumber;
        private static int _containmentPendingWaveSpawned;
        // Highest wave already credited as survived, so a wave pays exactly once.
        private static int _containmentCreditedWave;
        private static System.Random _containmentRandom;
        private static List<ContainmentEnemyCandidate> _containmentEnemyPool;
        private static List<EnemyVent> _containmentVents;
        private static bool _containmentLockdownLinePlayed;
        private static bool _containmentLockedDown;
        // True while the Containment Breach contract itself is holding the
        // lockdown gates closed. Other lockdown users (protocol drill, CCTV
        // alarm) must not release the shared gates while this holds.
        internal static bool ContainmentLockdownHeld => _containmentLockedDown && !_containmentCompleted;
        private static bool _containmentEndSequencePlayed;
        private static bool _containmentPowerRestored;

        internal static int GetContainmentWaveCountForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).WaveCount.Value, 1, 8);
        }

        internal static int GetContainmentWaveDurationSecondsForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).WaveDurationSeconds.Value, 15, 300);
        }

        /// <summary>Round-lifetime BreakerBox cache for the Containment power keep-alive.
        /// Unity's overloaded null check covers destruction, so a destroyed
        /// breaker falls back to one fresh scan.</summary>
        private static BreakerBox ResolveContainmentBreakerBox()
        {
            if (_containmentBreakerBox == null)
                _containmentBreakerBox = UnityEngine.Object.FindObjectOfType<BreakerBox>();
            return _containmentBreakerBox;
        }

        private static void EnsureContainmentInteriorPowerOn(string reason)
        {
            if (GetCurrentContract() != MoonContractType.ContainmentBreach)
                return;

            // While the CCTV security alarm (or a protocol drill) blackout holds the
            // interior lights off, this 1 Hz restore loop would fight it: snapping every
            // powered light back on while the blackout slams it off again reads as facility-wide
            // flicker with the vanilla zap SFX on the alarm beat. The blackout restores power
            // itself when it ends, so stand down while it is holding the lights. Both sides run
            // locally on every machine off the replicated alarm state, so no extra sync is needed.
            if (LethalCctvCompat.SecurityLightPulseActive)
                return;

            float now = Time.time;
            if (now < _containmentNextPowerRestoreTime)
                return;

            _containmentNextPowerRestoreTime = now + 1f;

            var round = RoundManager.Instance;
            if (round == null)
                return;

            EnsurePoweredLightListsRefreshed(round);

            int poweredLights = round.allPoweredLights != null ? round.allPoweredLights.Count : 0;
            int enabledLights = 0;
            if (round.allPoweredLights != null)
            {
                for (int i = 0; i < round.allPoweredLights.Count; i++)
                {
                    Light light = round.allPoweredLights[i];
                    if (light != null && light.enabled)
                        enabledLights++;
                }
            }

            // There is one breaker per interior and it lives as long as the round,
            // so it is resolved once and re-resolved only if it is destroyed.
            BreakerBox breaker = ResolveContainmentBreakerBox();
            bool breakerOff = breaker != null && (!breaker.isPowerOn || breaker.leversSwitchedOff > 0);
            bool lightsOff = poweredLights > 0 && enabledLights < poweredLights;

            // The animator sweep only decides whether to act; if the breaker or the light
            // list already says power is off, the answer is settled and the sweep is skipped.
            bool hasAnimatorOff = false;
            if (!breakerOff && !lightsOff && round.allPoweredLightsAnimators != null)
            {
                for (int i = 0; i < round.allPoweredLightsAnimators.Count; i++)
                {
                    Animator animator = round.allPoweredLightsAnimators[i];
                    if (animator != null && !animator.GetBool(BlackoutFixturePoweredParameter))
                    {
                        hasAnimatorOff = true;
                        break;
                    }
                }
            }

            if (!breakerOff && !lightsOff && !hasAnimatorOff)
                return;

            if (breaker != null)
            {
                breaker.leversSwitchedOff = 0;
                breaker.isPowerOn = true;
                if (breaker.breakerBoxHum != null && !breaker.breakerBoxHum.isPlaying)
                    breaker.breakerBoxHum.Play();
            }

            if (round.IsServer)
                round.SwitchPower(on: true);
            else
                round.TurnOnAllLights(on: true);

            SetPoweredLightAnimators(on: true);
            SetPoweredLights(on: true);

            string message =
                $"[MoonContracts] Containment power restored ({reason}): lights={enabledLights}/{poweredLights}, breakerOff={breakerOff}, animatorOff={hasAnimatorOff}.";
            if (_containmentPowerRestored)
                ContractsBootstrap.Log?.LogDebug(message);
            else
                ContractsBootstrap.Log?.LogInfo(message);
            _containmentPowerRestored = true;
        }

        private static List<MoonContractObjective> GetContainmentBreachObjectives()
        {
            int required = GetContainmentRequiredSeconds();
            int interval = GetContainmentWaveDurationSecondsForCurrentMoon();
            int totalWaves = GetContainmentTotalWaves();
            var objectives = new List<MoonContractObjective>();
            for (int wave = 1; wave <= totalWaves; wave++)
            {
                int target = Mathf.Min(required, wave * interval);
                bool complete = _containmentCompleted || _containmentInsideSeconds >= target;
                int remaining = Mathf.Max(0, Mathf.CeilToInt(target - _containmentInsideSeconds));
                string text = $"Survive wave {wave}";
                if (!complete) text += $" \u00B7 {FormatCountdown(remaining)}";
                objectives.Add(new MoonContractObjective(text, complete ? 1 : 0, 1,
                    key: $"containment.wave.{wave}"));
            }
            return objectives;
        }

        private static void UpdateContainmentBreach()
        {
            if (_containmentCompleted)
                return;

            float now = Time.time;
            if (now < _containmentNextUpdateTime)
                return;

            _containmentNextUpdateTime = now + 0.25f;
            ContainmentWaveHunter.Tick();
            if (_containmentLastUpdateTime <= 0f)
                _containmentLastUpdateTime = now;

            float elapsed = Mathf.Max(0f, now - _containmentLastUpdateTime);
            _containmentLastUpdateTime = now;

            LockdownGates.EnsurePrepared();
            EnsureContainmentInteriorPowerOn("containment update");

            bool playerInside = AnyPlayerInsideFactory();
            if (!_containmentStarted && !playerInside)
                return;

            if (!_containmentStarted)
            {
                _containmentStarted = true;
                _containmentEntryTime = now;
                _containmentNextWaveTime = 0f;
                _containmentRandom = new System.Random((StartOfRound.Instance?.randomMapSeed ?? 0) ^ 918273);

                var round = RoundManager.Instance;
                if (round != null)
                {
                    round.currentMaxInsidePower = Mathf.Max(
                        round.currentMaxInsidePower,
                        round.currentLevel.maxEnemyPowerCount +
                        ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).EnemiesPerWave.Value * GetContainmentTotalWaves());
                    round.cannotSpawnMoreInsideEnemies = false;
                    CacheContainmentSpawnData(round);
                }

                float entryStart = ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Entry);
                float countdownStart = ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Lockdown);
                _containmentLockdownWarningTime = countdownStart;
                _containmentLockdownStartTime = countdownStart + 10f;
                LockdownGates.Prepare();
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Containment Breach entry sequence started; countdown scheduled for {Mathf.Max(0f, countdownStart - now):0.00}s from now and lockdown for {Mathf.Max(0f, _containmentLockdownStartTime - now):0.00}s from now.");
            }

            if (!_containmentLockdownLinePlayed && now >= _containmentLockdownWarningTime)
            {
                _containmentLockdownLinePlayed = true;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Containment Breach lockdown countdown started.");
            }

            if (!_containmentLockedDown && now >= _containmentLockdownStartTime)
            {
                _containmentLockedDown = true;
                _containmentNextWaveTime = Time.time;
                LockdownGates.Begin();
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Containment Breach lockdown engaged.");
            }

            if (!_containmentLockedDown)
                return;

            if (playerInside)
                _containmentInsideSeconds += elapsed;

            if (_containmentInsideSeconds >= GetContainmentRequiredSeconds())
            {
                CompleteContainmentBreach();
                return;
            }

            if (_containmentWave < GetContainmentTotalWaves() && Time.time >= _containmentNextWaveTime)
            {
                // A wave is survived the moment the next one starts. Credit the wave that
                // just closed before spawning its successor.
                CreditContainmentWavesUpTo(_containmentWave);
                _containmentWave++;
                SpawnContainmentWave(_containmentWave);
                _containmentNextWaveTime = Time.time + GetContainmentWaveDurationSecondsForCurrentMoon();
            }

            SpawnPendingContainmentWaveEnemy();
        }

        /// <summary>
        /// Publishes one ContainmentBreachWaveSurvived per wave that has closed and not yet been
        /// credited. Server-authoritative through <c>BroadcastServer</c>; a client's copy of this
        /// tick publishes nothing and receives the host's mirror instead.
        /// </summary>
        private static void CreditContainmentWavesUpTo(int lastClosedWave)
        {
            int total = GetContainmentTotalWaves();
            for (int wave = _containmentCreditedWave + 1; wave <= Mathf.Min(lastClosedWave, total); wave++)
                ContractProgressionEvents.PublishContainmentBreachWaveSurvived(wave, total);

            if (lastClosedWave > _containmentCreditedWave)
                _containmentCreditedWave = Mathf.Min(lastClosedWave, total);
        }

        private static void CompleteContainmentBreach()
        {
            _containmentCompleted = true;
            _containmentPendingWaveSpawns = 0;
            // The final wave closes with the contract itself, so it is credited here rather than
            // by a successor that never spawns.
            CreditContainmentWavesUpTo(_containmentWave);
            if (_containmentEndSequencePlayed)
                return;

            _containmentEndSequencePlayed = true;
            ContainmentWaveHunter.ClearTrackedEnemies();
            ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.End);
            ContainmentBreachDirector.IgniteInteriorEnemies();
            LockdownGates.End();
            ContractsBootstrap.Log?.LogInfo("[MoonContracts] Containment Breach complete; lockdown released.");
        }

        private static int GetContainmentTotalWaves()
        {
            return GetContainmentWaveCountForCurrentMoon();
        }

        private static int GetContainmentRequiredSeconds()
        {
            return Mathf.Max(1, GetContainmentTotalWaves() * GetContainmentWaveDurationSecondsForCurrentMoon());
        }

        private static void SpawnContainmentWave(int waveNumber)
        {
            // Wave-start alarm pulse: the normal CCTV alarm presentation (facility
            // blackout, alarm fixtures + camera lenses strobing on the shared
            // clock) time-boxed to 7 s, ending in the pulse's smooth restore. Runs
            // here on every machine — the same deterministic local path that plays
            // the wave voice lines — so no extra sync is needed. Detection stays
            // suppressed for the whole contract; this is presentation only.
            LethalCctvCompat.BeginContainmentWavePulse(ContainmentWaveAlarmPulseSeconds);

            switch (Mathf.Clamp(waveNumber, 1, 3))
            {
                case 1:
                    ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Wave1);
                    LockdownGates.PlaySlam();
                    break;
                case 2:
                    ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Wave2);
                    break;
                default:
                    ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Wave3);
                    break;
            }

            var round = RoundManager.Instance;
            if (round == null || !round.IsServer || round.currentLevel?.Enemies == null || round.currentLevel.Enemies.Count == 0)
                return;

            CacheContainmentSpawnData(round);
            if (_containmentEnemyPool == null || _containmentEnemyPool.Count == 0)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts] Containment Breach wave {waveNumber} skipped because the moon has no valid native indoor enemy entries.");
                return;
            }
            if (_containmentVents == null || _containmentVents.Count == 0)
                return;

            // The wave only queues its spawns here. SpawnPendingContainmentWaveEnemy
            // drains one enemy per containment tick, so a wave start pays the alarm/voice
            // presentation and nothing else in its frame.
            _containmentPendingWaveSpawns = Mathf.Max(1, ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).EnemiesPerWave.Value);
            _containmentPendingWaveNumber = waveNumber;
            _containmentPendingWaveSpawned = 0;
        }

        private static readonly List<EnemyAI> ContainmentWaveSpawnBuffer = new List<EnemyAI>(4);

        private static void SpawnPendingContainmentWaveEnemy()
        {
            if (_containmentPendingWaveSpawns <= 0)
                return;

            var round = RoundManager.Instance;
            if (round == null || !round.IsServer)
            {
                _containmentPendingWaveSpawns = 0;
                return;
            }

            _containmentPendingWaveSpawns--;
            var vent = PickContainmentVent(round);
            int enemyIndex = PickContainmentEnemyIndex();
            if (vent != null && vent.floorNode != null && enemyIndex >= 0)
            {
                ContainmentWaveSpawnBuffer.Clear();
                int beforeCount = round.SpawnedEnemies.Count;
                round.SpawnEnemyGameObject(vent.floorNode.position, vent.floorNode.eulerAngles.y, enemyIndex);
                CaptureContainmentEnemies(round, beforeCount, ContainmentWaveSpawnBuffer);
                ContainmentWaveHunter.RegisterSpawnedEnemies(ContainmentWaveSpawnBuffer);
                _containmentPendingWaveSpawned += ContainmentWaveSpawnBuffer.Count;
            }

            if (_containmentPendingWaveSpawns <= 0)
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Containment Breach wave {_containmentPendingWaveNumber} spawned {_containmentPendingWaveSpawned} enemy/enemies from the native weighted indoor pool.");
        }

        private static void CacheContainmentSpawnData(RoundManager round)
        {
            if (round == null)
                return;

            if (_containmentEnemyPool == null)
                _containmentEnemyPool = ResolveContainmentEnemyPool(round);

            if (_containmentVents == null)
            {
                _containmentVents = round.allEnemyVents == null
                    ? new List<EnemyVent>()
                    : round.allEnemyVents
                        .Where(vent => vent != null && vent.floorNode != null)
                        .ToList();
            }
        }

        private static List<ContainmentEnemyCandidate> ResolveContainmentEnemyPool(RoundManager round)
        {
            var pool = new List<ContainmentEnemyCandidate>();
            for (int i = 0; i < round.currentLevel.Enemies.Count; i++)
            {
                var entry = round.currentLevel.Enemies[i];
                EnemyType enemy = entry?.enemyType;
                if (entry == null
                    || entry.rarity <= 0
                    || enemy == null
                    || enemy.spawningDisabled
                    || enemy.enemyPrefab == null)
                {
                    continue;
                }

                pool.Add(new ContainmentEnemyCandidate(i, entry.rarity));
            }

            return pool;
        }

        private static int PickContainmentEnemyIndex()
        {
            if (_containmentEnemyPool == null || _containmentEnemyPool.Count == 0 || _containmentRandom == null)
                return -1;

            int totalRarity = 0;
            for (int i = 0; i < _containmentEnemyPool.Count; i++)
                totalRarity += _containmentEnemyPool[i].Rarity;
            if (totalRarity <= 0)
                return -1;

            int roll = _containmentRandom.Next(totalRarity);
            for (int i = 0; i < _containmentEnemyPool.Count; i++)
            {
                ContainmentEnemyCandidate candidate = _containmentEnemyPool[i];
                if (roll < candidate.Rarity)
                    return candidate.EnemyIndex;

                roll -= candidate.Rarity;
            }

            return _containmentEnemyPool[_containmentEnemyPool.Count - 1].EnemyIndex;
        }

        private static EnemyVent PickContainmentVent(RoundManager round)
        {
            if (_containmentVents == null || _containmentVents.Count == 0)
                return null;

            return _containmentVents[_containmentRandom.Next(_containmentVents.Count)];
        }

        private static void CaptureContainmentEnemies(RoundManager round, int beforeCount, List<EnemyAI> captured)
        {
            if (round.SpawnedEnemies == null || round.SpawnedEnemies.Count <= beforeCount)
                return;

            for (int i = beforeCount; i < round.SpawnedEnemies.Count; i++)
            {
                var enemy = round.SpawnedEnemies[i];
                if (enemy == null)
                    continue;

                captured.Add(enemy);
            }
        }

        private struct ContainmentEnemyCandidate
        {
            internal readonly int EnemyIndex;
            internal readonly int Rarity;

            internal ContainmentEnemyCandidate(int enemyIndex, int rarity)
            {
                EnemyIndex = enemyIndex;
                Rarity = rarity;
            }
        }

        private static bool AnyPlayerInsideFactory()
        {
            var players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
                return false;

            foreach (var player in players)
            {
                if (player != null && player.isPlayerControlled && !player.isPlayerDead && player.isInsideFactory)
                    return true;
            }
            return false;
        }
    }
}
