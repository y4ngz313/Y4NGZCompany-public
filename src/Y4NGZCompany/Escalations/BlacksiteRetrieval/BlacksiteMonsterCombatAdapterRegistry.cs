using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Escalations._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal static class BlacksiteMonsterCombatAdapterRegistry
    {
        private const float ActiveUpdateInterval = 0.12f;
        private const float AcquireInterval = 0.32f;
        private const float RetargetInterval = 0.24f;
        private const float PassiveAcquireRange = 20f;
        private const float ForcedAcquireRange = 36f;
        private const float CloseAcquireRange = 6f;

        private static readonly IBlacksiteMonsterCombatAdapter[] Adapters =
        {
            new NativeVisibleThreatAdapter(),
            new MouthDogCollisionAdapter(),
            new CrawlerStateAdapter(),
            new SandSpiderStateAdapter(),
            new NutcrackerStateAdapter()
        };

        private static readonly Dictionary<EnemyAI, TargetState> Targets = new Dictionary<EnemyAI, TargetState>();
        private static readonly List<EnemyAI> EnemyScratch = new List<EnemyAI>();
        private static readonly List<BlacksiteSoldierAI> SoldierScratch = new List<BlacksiteSoldierAI>();
        private static float _nextActiveUpdateAt;
        private static float _nextAcquireAt;
        private static bool _matrixLogged;

        internal static void Reset()
        {
            ReleaseAllTargets("runtime reset");
            EnemyScratch.Clear();
            SoldierScratch.Clear();
            _nextActiveUpdateAt = 0f;
            _nextAcquireAt = 0f;
            LogCompatibilityMatrixOnce();
        }

        internal static void ForceAggro(EnemyAI enemy, BlacksiteSoldierAI soldier, float seconds)
        {
            if (!IsServerAuthority()
                || !CanUseEnemy(enemy)
                || !CanUseSoldier(soldier)
                || !CanShareCombatSpace(enemy, soldier)
                || HasBetterPlayerTarget(enemy, Vector3.Distance(enemy.transform.position, soldier.transform.position)))
            {
                return;
            }

            IBlacksiteMonsterCombatAdapter adapter = ResolveAdapter(enemy);
            if (adapter == null || !adapter.TryAcquire(enemy, soldier, forced: true))
                return;

            if (!Targets.TryGetValue(enemy, out TargetState state))
            {
                state = new TargetState { Adapter = adapter };
                Targets.Add(enemy, state);
            }

            state.Soldier = soldier;
            ClaimAdapterAuthority(enemy, state);
            state.ForcedUntil = Mathf.Max(state.ForcedUntil, Time.time + Mathf.Max(0.5f, seconds));
            state.NextPursuitAt = 0f;
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.LogRateLimited(
                    $"adapter.force.{enemy.GetInstanceID()}.{soldier.MemberIndex}",
                    2f,
                    "MonsterAdapter",
                    $"forced acquire enemy={DescribeEnemy(enemy)}, adapter={adapter.Id}/{adapter.SupportLevel}, soldier={soldier.MemberIndex}, duration={seconds:0.0}s.");
            }
        }

        internal static void SignalSoldierThreat(BlacksiteSoldierAI soldier, float radius, float seconds)
        {
            if (!IsServerAuthority() || !CanUseSoldier(soldier))
                return;

            List<EnemyAI> enemies = RoundManager.Instance?.SpawnedEnemies;
            if (enemies == null)
                return;

            float range = Mathf.Max(CloseAcquireRange, radius);
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyAI enemy = enemies[i];
                if (!CanUseEnemy(enemy)
                    || Vector3.Distance(enemy.transform.position, soldier.transform.position) > range)
                {
                    continue;
                }
                ForceAggro(enemy, soldier, seconds);
            }
        }

        internal static void UpdateRuntime()
        {
            if (!MoonEscalationState.IsBlacksiteActive || !IsServerAuthority())
            {
                Reset();
                return;
            }

            if (Time.time >= _nextActiveUpdateAt)
            {
                _nextActiveUpdateAt = Time.time + ActiveUpdateInterval;
                UpdateActiveTargets();
            }

            if (Time.time >= _nextAcquireAt)
            {
                _nextAcquireAt = Time.time + AcquireInterval;
                AcquirePassiveTargets();
            }
        }

        internal static bool TryHandleEnemyCollision(EnemyAI enemy, BlacksiteSoldierAI soldier)
        {
            if (!IsServerAuthority()
                || !CanUseEnemy(enemy)
                || !CanUseSoldier(soldier)
                || !CanShareCombatSpace(enemy, soldier))
            {
                return false;
            }

            IBlacksiteMonsterCombatAdapter adapter = ResolveAdapter(enemy);
            if (adapter == null
                || !adapter.TryHandleCollision(enemy, soldier, out BlacksiteMonsterAttack attack))
            {
                return false;
            }

            if (!Targets.TryGetValue(enemy, out TargetState state))
            {
                state = new TargetState { Adapter = adapter, Soldier = soldier };
                Targets.Add(enemy, state);
                ClaimAdapterAuthority(enemy, state);
            }

            if (Time.time < state.NextAttackAllowedAt || state.HasPendingAttack)
                return true;

            state.Soldier = soldier;
            state.PendingAttack = attack;
            state.PendingAttackAt = Time.time + Mathf.Max(0.05f, attack.WindupSeconds);
            state.HasPendingAttack = true;
            state.NextAttackAllowedAt = Time.time + Mathf.Max(0.75f, attack.WindupSeconds + 0.65f);
            soldier.PresentMonsterAttack(enemy, attack.Presentation);
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "MonsterAdapter",
                    $"native hit window armed enemy={DescribeEnemy(enemy)}, adapter={adapter.Id}, soldier={soldier.MemberIndex}, presentation={attack.Presentation}, windup={attack.WindupSeconds:0.00}s, range={attack.MaximumDistance:0.0}m.");
            }
            return true;
        }

        internal static void NotifyRadMechStomp(RadMechAI mech)
        {
            if (!IsServerAuthority() || !CanUseEnemy(mech))
                return;

            BlacksiteSoldierAI soldier = ResolveAssociatedOrNearestSoldier(mech, 4.75f);
            if (!CanUseSoldier(soldier) || Vector3.Distance(mech.transform.position, soldier.transform.position) > 4.75f)
                return;

            TargetState state = GetOrCreateState(mech, ResolveAdapter(mech), soldier);
            if (state == null || Time.time < state.NextAttackAllowedAt || !HasLineOfEffect(mech, soldier))
                return;

            state.NextAttackAllowedAt = Time.time + 0.7f;
            ApplyMonsterDamage(mech, soldier, 2, "Old Bird stomp event");
        }

        internal static void NotifyNutcrackerShot(NutcrackerEnemyAI nutcracker)
        {
            if (!IsServerAuthority() || !CanUseEnemy(nutcracker) || !Targets.TryGetValue(nutcracker, out TargetState state))
                return;

            BlacksiteSoldierAI soldier = state.Soldier;
            if (!CanUseSoldier(soldier) || Time.time < state.NextAttackAllowedAt)
                return;

            Transform muzzle = nutcracker.gun != null ? nutcracker.gun.shotgunRayPoint : null;
            Vector3 origin = muzzle != null ? muzzle.position : nutcracker.transform.position + Vector3.up * 1.7f;
            Vector3 forward = muzzle != null ? muzzle.forward : nutcracker.transform.forward;
            Vector3 target = soldier.GetThreatLookTransform().position;
            Vector3 delta = target - origin;
            if (delta.magnitude > 24f || Vector3.Angle(forward, delta) > 20f || !HasUnobstructedRay(origin, target, soldier))
                return;

            state.NextAttackAllowedAt = Time.time + 1f;
            ApplyMonsterDamage(nutcracker, soldier, 2, "Nutcracker FireGun event");
        }

        private static void UpdateActiveTargets()
        {
            if (Targets.Count == 0)
                return;

            EnemyScratch.Clear();
            foreach (EnemyAI enemy in Targets.Keys)
                EnemyScratch.Add(enemy);

            for (int i = 0; i < EnemyScratch.Count; i++)
            {
                EnemyAI enemy = EnemyScratch[i];
                if (!Targets.TryGetValue(enemy, out TargetState state))
                    continue;

                bool forced = Time.time <= state.ForcedUntil;
                if (!CanUseEnemy(enemy)
                    || !CanUseSoldier(state.Soldier)
                    || !CanShareCombatSpace(enemy, state.Soldier))
                {
                    ReleaseTarget(enemy, "enemy/soldier invalid or combat spaces separated");
                    continue;
                }

                float distance = Vector3.Distance(enemy.transform.position, state.Soldier.transform.position);
                float range = forced ? ForcedAcquireRange : PassiveAcquireRange;
                if (distance > range
                    || HasBetterPlayerTarget(enemy, distance)
                    || (!forced && distance > CloseAcquireRange && !HasLineOfEffect(enemy, state.Soldier)))
                {
                    ReleaseTarget(enemy, "range, line-of-effect, or native player priority");
                    continue;
                }

                if (state.HasPendingAttack && Time.time >= state.PendingAttackAt)
                    ResolvePendingAttack(enemy, state);

                if (Time.time >= state.NextPursuitAt)
                {
                    state.NextPursuitAt = Time.time + RetargetInterval;
                    state.Adapter.TickPursuit(enemy, state.Soldier);
                }
            }
        }

        private static void ResolvePendingAttack(EnemyAI enemy, TargetState state)
        {
            state.HasPendingAttack = false;
            BlacksiteSoldierAI soldier = state.Soldier;
            if (!CanUseEnemy(enemy)
                || !CanUseSoldier(soldier)
                || Vector3.Distance(enemy.transform.position, soldier.transform.position) > state.PendingAttack.MaximumDistance
                || !HasLineOfEffect(enemy, soldier))
            {
                return;
            }

            ApplyMonsterDamage(enemy, soldier, state.PendingAttack.Force, $"{state.Adapter.Id} collision hit window");
        }

        private static void AcquirePassiveTargets()
        {
            CollectSoldiers();
            if (SoldierScratch.Count == 0)
            {
                ReleaseAllTargets("no living Blacksite soldiers");
                return;
            }

            List<EnemyAI> enemies = RoundManager.Instance?.SpawnedEnemies;
            if (enemies == null)
                return;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyAI enemy = enemies[i];
                if (!CanUseEnemy(enemy) || Targets.ContainsKey(enemy))
                    continue;

                IBlacksiteMonsterCombatAdapter adapter = ResolveAdapter(enemy);
                if (adapter == null)
                    continue;

                BlacksiteSoldierAI soldier = FindBestSoldier(enemy, out float distance);
                if (soldier == null || HasBetterPlayerTarget(enemy, distance) || !adapter.TryAcquire(enemy, soldier, forced: false))
                    continue;

                var state = new TargetState
                {
                    Adapter = adapter,
                    Soldier = soldier,
                    NextPursuitAt = 0f
                };
                Targets.Add(enemy, state);
                ClaimAdapterAuthority(enemy, state);
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "MonsterAdapter",
                        $"passive acquire enemy={DescribeEnemy(enemy)}, adapter={adapter.Id}/{adapter.SupportLevel}, soldier={soldier.MemberIndex}, distance={distance:0.0}m.");
                }
            }
        }

        private static BlacksiteSoldierAI FindBestSoldier(EnemyAI enemy, out float bestDistance)
        {
            bestDistance = float.MaxValue;
            BlacksiteSoldierAI best = null;
            for (int i = 0; i < SoldierScratch.Count; i++)
            {
                BlacksiteSoldierAI soldier = SoldierScratch[i];
                if (!CanUseSoldier(soldier) || !CanShareCombatSpace(enemy, soldier))
                    continue;
                float distance = Vector3.Distance(enemy.transform.position, soldier.transform.position);
                if (distance > PassiveAcquireRange || distance >= bestDistance)
                    continue;
                if (distance > CloseAcquireRange && !HasLineOfEffect(enemy, soldier))
                    continue;
                best = soldier;
                bestDistance = distance;
            }
            return best;
        }

        private static BlacksiteSoldierAI ResolveAssociatedOrNearestSoldier(EnemyAI enemy, float range)
        {
            if (Targets.TryGetValue(enemy, out TargetState state) && CanUseSoldier(state.Soldier))
                return state.Soldier;

            CollectSoldiers();
            BlacksiteSoldierAI best = null;
            float bestDistance = range;
            for (int i = 0; i < SoldierScratch.Count; i++)
            {
                BlacksiteSoldierAI candidate = SoldierScratch[i];
                if (!CanUseSoldier(candidate))
                    continue;
                float distance = Vector3.Distance(enemy.transform.position, candidate.transform.position);
                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private static TargetState GetOrCreateState(
            EnemyAI enemy,
            IBlacksiteMonsterCombatAdapter adapter,
            BlacksiteSoldierAI soldier)
        {
            if (adapter == null || soldier == null)
                return null;
            if (!Targets.TryGetValue(enemy, out TargetState state))
            {
                state = new TargetState { Adapter = adapter, Soldier = soldier };
                Targets.Add(enemy, state);
                ClaimAdapterAuthority(enemy, state);
            }
            return state;
        }

        private static void ApplyMonsterDamage(EnemyAI enemy, BlacksiteSoldierAI soldier, int force, string source)
        {
            if (!CanUseEnemy(enemy) || !CanUseSoldier(soldier))
                return;
            soldier.NotifyAttackedByEnemy(enemy);
            soldier.HitEnemy(Mathf.Max(1, force), null, playHitSFX: true);
            ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] {source} damaged soldier {soldier.MemberIndex}.");
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "MonsterAdapter",
                    $"native hit callback enemy={DescribeEnemy(enemy)}, soldier={soldier.MemberIndex}, force={Mathf.Max(1, force)}, source={source}.");
            }
        }

        private static void ReleaseTarget(EnemyAI enemy, string reason)
        {
            if (ReferenceEquals(enemy, null) || !Targets.TryGetValue(enemy, out TargetState state))
                return;
            try
            {
                if (enemy != null)
                    state.Adapter?.Reset(enemy);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Adapter reset skipped: {e.Message}");
            }
            try
            {
                RestorePreviousAuthority(enemy, state);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Adapter ownership restore skipped: {e.Message}");
            }
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "MonsterAdapter",
                    $"release enemy={DescribeEnemy(enemy)}, adapter={state.Adapter?.Id ?? "<none>"}, soldier={state.Soldier?.MemberIndex.ToString() ?? "<none>"}, reason={reason}.");
            }
            Targets.Remove(enemy);
        }

        private static void ReleaseAllTargets(string reason)
        {
            if (Targets.Count == 0)
                return;
            EnemyScratch.Clear();
            foreach (EnemyAI enemy in Targets.Keys)
                EnemyScratch.Add(enemy);
            for (int i = 0; i < EnemyScratch.Count; i++)
                ReleaseTarget(EnemyScratch[i], reason);
            Targets.Clear();
        }

        private static void ClaimAdapterAuthority(EnemyAI enemy, TargetState state)
        {
            if (enemy == null
                || state == null
                || state.Adapter == null
                || state.Adapter.SupportLevel != BlacksiteMonsterSupportLevel.ExplicitStateAdapter
                || enemy.NetworkObject == null
                || !enemy.NetworkObject.IsSpawned
                || StartOfRound.Instance == null)
            {
                return;
            }

            ulong authority = StartOfRound.Instance.OwnerClientId;
            if (!state.HasPreviousOwner)
            {
                state.PreviousOwnerClientId = enemy.NetworkObject.OwnerClientId;
                state.HasPreviousOwner = true;
            }
            if (enemy.NetworkObject.OwnerClientId != authority)
                enemy.ChangeOwnershipOfEnemy(authority);
        }

        private static void RestorePreviousAuthority(EnemyAI enemy, TargetState state)
        {
            if (enemy == null
                || state == null
                || !state.HasPreviousOwner
                || enemy.NetworkObject == null
                || !enemy.NetworkObject.IsSpawned
                || NetworkManager.Singleton == null
                || !NetworkManager.Singleton.ConnectedClients.ContainsKey(state.PreviousOwnerClientId))
            {
                return;
            }
            if (enemy.NetworkObject.OwnerClientId != state.PreviousOwnerClientId)
                enemy.ChangeOwnershipOfEnemy(state.PreviousOwnerClientId);
        }

        private static void EnterBehaviourStateServer(EnemyAI enemy, int stateIndex)
        {
            if (enemy == null || enemy.isEnemyDead || enemy.currentBehaviourStateIndex == stateIndex)
                return;
            enemy.SwitchToBehaviourStateOnLocalClient(stateIndex);
            if (enemy.NetworkObject != null && enemy.NetworkObject.IsSpawned)
                enemy.SwitchToBehaviourClientRpc(stateIndex);
        }

        private static IBlacksiteMonsterCombatAdapter ResolveAdapter(EnemyAI enemy)
        {
            if (enemy == null)
                return null;
            if (!BlacksiteThreatCompatibility.IsSupported(enemy))
            {
                if (BlacksiteDiagnostics.Enabled)
                {
                    string typeName = enemy.GetType().FullName ?? enemy.GetType().Name;
                    BlacksiteDiagnostics.LogRateLimited(
                        $"adapter.unsupported.{typeName}",
                        30f,
                        "MonsterAdapter",
                        $"unsupported enemy={DescribeEnemy(enemy)}; no adapter selected and no simulated damage fallback will run.");
                }
                return null;
            }
            for (int i = 0; i < Adapters.Length; i++)
            {
                if (Adapters[i].Matches(enemy))
                    return Adapters[i];
            }
            return null;
        }

        private static string DescribeEnemy(EnemyAI enemy)
        {
            return enemy == null
                ? "<null>"
                : $"{enemy.GetType().Name}/{enemy.GetInstanceID()}";
        }

        private static bool HasBetterPlayerTarget(EnemyAI enemy, float soldierDistance)
        {
            PlayerControllerB player = enemy.targetPlayer;
            if (player == null || !player.isPlayerControlled || player.isPlayerDead)
                return false;
            float playerDistance = Vector3.Distance(enemy.transform.position, player.transform.position);
            return playerDistance <= Mathf.Max(CloseAcquireRange, soldierDistance * 0.85f);
        }

        private static bool HasLineOfEffect(EnemyAI enemy, BlacksiteSoldierAI soldier)
        {
            return HasUnobstructedRay(
                enemy.transform.position + Vector3.up * 1.1f,
                soldier.GetThreatLookTransform().position,
                soldier);
        }

        private static bool HasUnobstructedRay(Vector3 origin, Vector3 target, BlacksiteSoldierAI expected)
        {
            Vector3 delta = target - origin;
            if (delta.sqrMagnitude <= 0.01f)
                return true;
            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : ~0;
            if (!Physics.Raycast(origin, delta.normalized, out RaycastHit hit, delta.magnitude, mask, QueryTriggerInteraction.Ignore))
                return true;
            return hit.collider != null && hit.collider.GetComponentInParent<BlacksiteSoldierAI>() == expected;
        }

        private static bool CanUseEnemy(EnemyAI enemy)
        {
            return enemy != null
                && !enemy.isEnemyDead
                && !(enemy is BlacksiteSoldierAI)
                && enemy.gameObject != null
                && enemy.gameObject.activeInHierarchy;
        }

        private static bool CanUseSoldier(BlacksiteSoldierAI soldier)
        {
            return soldier != null
                && !soldier.isEnemyDead
                && soldier.gameObject != null
                && soldier.gameObject.activeInHierarchy;
        }

        private static bool CanShareCombatSpace(EnemyAI enemy, BlacksiteSoldierAI soldier)
        {
            if (enemy.isOutside == soldier.isOutside)
                return true;
            Vector3 delta = enemy.transform.position - soldier.transform.position;
            delta.y = 0f;
            return delta.magnitude <= CloseAcquireRange;
        }

        private static void CollectSoldiers()
        {
            SoldierScratch.Clear();
            MoonEscalationState.CollectActiveBlacksiteSoldiers(SoldierScratch);
        }

        private static bool IsServerAuthority()
        {
            return RoundManager.Instance != null && RoundManager.Instance.IsServer;
        }

        private static void LogCompatibilityMatrixOnce()
        {
            if (_matrixLogged)
                return;
            _matrixLogged = true;
            IReadOnlyList<BlacksiteMonsterCompatibilityEntry> matrix = BlacksiteThreatCompatibility.Matrix;
            for (int i = 0; i < matrix.Count; i++)
            {
                BlacksiteMonsterCompatibilityEntry entry = matrix[i];
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Monster compatibility {entry.DisplayName}/{entry.RuntimeTypeName}: " +
                    $"{entry.Support}; acquire={entry.Acquisition}; hit={entry.HitWindow}; reset={entry.Reset}.");
            }
        }

        private sealed class TargetState
        {
            internal IBlacksiteMonsterCombatAdapter Adapter;
            internal BlacksiteSoldierAI Soldier;
            internal float ForcedUntil;
            internal float NextPursuitAt;
            internal float NextAttackAllowedAt;
            internal bool HasPendingAttack;
            internal BlacksiteMonsterAttack PendingAttack;
            internal float PendingAttackAt;
            internal bool HasPreviousOwner;
            internal ulong PreviousOwnerClientId;
        }

        private sealed class NativeVisibleThreatAdapter : IBlacksiteMonsterCombatAdapter
        {
            public string Id => "native-visible-threat";
            public BlacksiteMonsterSupportLevel SupportLevel => BlacksiteMonsterSupportLevel.NativeVisibleThreat;
            public bool Matches(EnemyAI enemy) => BlacksiteThreatCompatibility.IsVerifiedVisibleThreatConsumer(enemy);
            public bool TryAcquire(EnemyAI enemy, BlacksiteSoldierAI soldier, bool forced) => true;
            public void TickPursuit(EnemyAI enemy, BlacksiteSoldierAI soldier) { }
            public bool TryHandleCollision(EnemyAI enemy, BlacksiteSoldierAI soldier, out BlacksiteMonsterAttack attack)
            {
                attack = default;
                return false;
            }
            public void Reset(EnemyAI enemy) { }
        }

        private sealed class MouthDogCollisionAdapter : IBlacksiteMonsterCombatAdapter
        {
            public string Id => "mouth-dog-native-noise";
            public BlacksiteMonsterSupportLevel SupportLevel => BlacksiteMonsterSupportLevel.NativeEnemyCollision;
            public bool Matches(EnemyAI enemy) => enemy != null && enemy.GetType() == typeof(MouthDogAI);
            public bool TryAcquire(EnemyAI enemy, BlacksiteSoldierAI soldier, bool forced)
            {
                if (forced && enemy is MouthDogAI dog)
                    dog.DetectNoise(soldier.transform.position, 1f, 0, 7);
                return true;
            }
            public void TickPursuit(EnemyAI enemy, BlacksiteSoldierAI soldier) { }
            public bool TryHandleCollision(EnemyAI enemy, BlacksiteSoldierAI soldier, out BlacksiteMonsterAttack attack)
            {
                attack = default;
                return false;
            }
            public void Reset(EnemyAI enemy) { }
        }

        private sealed class CrawlerStateAdapter : IBlacksiteMonsterCombatAdapter
        {
            public string Id => "crawler-state-1";
            public BlacksiteMonsterSupportLevel SupportLevel => BlacksiteMonsterSupportLevel.ExplicitStateAdapter;
            public bool Matches(EnemyAI enemy) => enemy != null && enemy.GetType() == typeof(CrawlerAI);
            public bool TryAcquire(EnemyAI enemy, BlacksiteSoldierAI soldier, bool forced) => Matches(enemy);
            public void TickPursuit(EnemyAI enemy, BlacksiteSoldierAI soldier)
            {
                if (!(enemy is CrawlerAI) || enemy.stunNormalizedTimer > 0f)
                    return;
                if (enemy.currentBehaviourStateIndex != 1)
                    EnterBehaviourStateServer(enemy, 1);
                enemy.movingTowardsTargetPlayer = false;
                enemy.moveTowardsDestination = true;
                enemy.SetDestinationToPosition(soldier.transform.position, checkForPath: false);
            }
            public bool TryHandleCollision(EnemyAI enemy, BlacksiteSoldierAI soldier, out BlacksiteMonsterAttack attack)
            {
                attack = new BlacksiteMonsterAttack(BlacksiteMonsterAttackPresentation.CrawlerBite, 2, 0.12f, 2.4f);
                return enemy is CrawlerAI && enemy.currentBehaviourStateIndex == 1 && enemy.stunNormalizedTimer <= 0f;
            }
            public void Reset(EnemyAI enemy)
            {
                if (!(enemy is CrawlerAI))
                    return;
                if (HasValidNativePlayerTarget(enemy))
                {
                    enemy.movingTowardsTargetPlayer = true;
                    enemy.moveTowardsDestination = false;
                    return;
                }
                enemy.movingTowardsTargetPlayer = false;
                enemy.moveTowardsDestination = false;
                if (!enemy.isEnemyDead && enemy.currentBehaviourStateIndex == 1)
                    EnterBehaviourStateServer(enemy, 0);
            }
        }

        private sealed class SandSpiderStateAdapter : IBlacksiteMonsterCombatAdapter
        {
            public string Id => "sand-spider-state-2";
            public BlacksiteMonsterSupportLevel SupportLevel => BlacksiteMonsterSupportLevel.ExplicitStateAdapter;
            public bool Matches(EnemyAI enemy) => enemy != null && enemy.GetType() == typeof(SandSpiderAI);
            public bool TryAcquire(EnemyAI enemy, BlacksiteSoldierAI soldier, bool forced) => Matches(enemy);
            public void TickPursuit(EnemyAI enemy, BlacksiteSoldierAI soldier)
            {
                if (!(enemy is SandSpiderAI) || enemy.stunNormalizedTimer > 0f)
                    return;
                if (enemy.currentBehaviourStateIndex != 2)
                    EnterBehaviourStateServer(enemy, 2);
                enemy.movingTowardsTargetPlayer = false;
                enemy.moveTowardsDestination = true;
                enemy.SetDestinationToPosition(soldier.transform.position, checkForPath: false);
            }
            public bool TryHandleCollision(EnemyAI enemy, BlacksiteSoldierAI soldier, out BlacksiteMonsterAttack attack)
            {
                attack = new BlacksiteMonsterAttack(BlacksiteMonsterAttackPresentation.SandSpiderMaul, 3, 0.16f, 2.5f);
                return enemy is SandSpiderAI && enemy.currentBehaviourStateIndex == 2 && enemy.stunNormalizedTimer <= 0f;
            }
            public void Reset(EnemyAI enemy)
            {
                if (!(enemy is SandSpiderAI))
                    return;
                if (HasValidNativePlayerTarget(enemy))
                {
                    enemy.movingTowardsTargetPlayer = true;
                    enemy.moveTowardsDestination = false;
                    return;
                }
                enemy.movingTowardsTargetPlayer = false;
                enemy.moveTowardsDestination = false;
                if (!enemy.isEnemyDead && enemy.currentBehaviourStateIndex == 2)
                    EnterBehaviourStateServer(enemy, 0);
            }
        }

        private sealed class NutcrackerStateAdapter : IBlacksiteMonsterCombatAdapter
        {
            private readonly Dictionary<NutcrackerEnemyAI, float> _nextAimAt = new Dictionary<NutcrackerEnemyAI, float>();
            private readonly Dictionary<NutcrackerEnemyAI, float> _serverOwnedFireAt = new Dictionary<NutcrackerEnemyAI, float>();
            public string Id => "nutcracker-native-gun";
            public BlacksiteMonsterSupportLevel SupportLevel => BlacksiteMonsterSupportLevel.ExplicitStateAdapter;
            public bool Matches(EnemyAI enemy) => enemy != null && enemy.GetType() == typeof(NutcrackerEnemyAI);
            public bool TryAcquire(EnemyAI enemy, BlacksiteSoldierAI soldier, bool forced) => Matches(enemy);
            public void TickPursuit(EnemyAI enemy, BlacksiteSoldierAI soldier)
            {
                if (!(enemy is NutcrackerEnemyAI nutcracker)
                    || enemy.stunNormalizedTimer > 0f
                    || Vector3.Distance(enemy.transform.position, soldier.transform.position) < 4f
                    || Vector3.Distance(enemy.transform.position, soldier.transform.position) > 24f)
                {
                    return;
                }
                if (_serverOwnedFireAt.TryGetValue(nutcracker, out float fireAt)
                    && Time.time >= fireAt)
                {
                    _serverOwnedFireAt.Remove(nutcracker);
                    nutcracker.FireGunClientRpc();
                    return;
                }
                if (_nextAimAt.TryGetValue(nutcracker, out float next) && Time.time < next)
                    return;
                _nextAimAt[nutcracker] = Time.time + 3.1f;
                nutcracker.AimGunClientRpc(soldier.GetThreatLookTransform().position);
                if (nutcracker.IsOwner && !nutcracker.IsClient)
                    _serverOwnedFireAt[nutcracker] = Time.time + 1.75f;
            }
            public bool TryHandleCollision(EnemyAI enemy, BlacksiteSoldierAI soldier, out BlacksiteMonsterAttack attack)
            {
                attack = default;
                return false;
            }
            public void Reset(EnemyAI enemy)
            {
                if (enemy is NutcrackerEnemyAI nutcracker)
                {
                    _nextAimAt.Remove(nutcracker);
                    _serverOwnedFireAt.Remove(nutcracker);
                }
            }
        }

        private static bool HasValidNativePlayerTarget(EnemyAI enemy)
        {
            PlayerControllerB player = enemy != null ? enemy.targetPlayer : null;
            return player != null && player.isPlayerControlled && !player.isPlayerDead;
        }
    }

    [HarmonyPatch(typeof(RadMechAI))]
    internal static class BlacksiteRadMechAttackEventPatches
    {
        [HarmonyPatch(nameof(RadMechAI.StompLeftFoot))]
        [HarmonyPostfix]
        private static void AfterLeftStomp(RadMechAI __instance)
        {
            BlacksiteMonsterCombatAdapterRegistry.NotifyRadMechStomp(__instance);
        }

        [HarmonyPatch(nameof(RadMechAI.StompRightFoot))]
        [HarmonyPostfix]
        private static void AfterRightStomp(RadMechAI __instance)
        {
            BlacksiteMonsterCombatAdapterRegistry.NotifyRadMechStomp(__instance);
        }

        [HarmonyPatch(nameof(RadMechAI.StompBothFeet))]
        [HarmonyPostfix]
        private static void AfterBothFeetStomp(RadMechAI __instance)
        {
            BlacksiteMonsterCombatAdapterRegistry.NotifyRadMechStomp(__instance);
        }
    }

    [HarmonyPatch(typeof(NutcrackerEnemyAI), nameof(NutcrackerEnemyAI.FireGunClientRpc))]
    internal static class BlacksiteNutcrackerAttackEventPatch
    {
        [HarmonyPostfix]
        private static void AfterNativeGunEvent(NutcrackerEnemyAI __instance)
        {
            BlacksiteMonsterCombatAdapterRegistry.NotifyNutcrackerShot(__instance);
        }
    }
}
