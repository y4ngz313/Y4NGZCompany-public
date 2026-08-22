using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Escalations._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteCombatController
    {
        private const int MagazineCapacity = 18;
        private const int StartingGrenades = 1;
        private const float MaximumShotRange = 16f;
        private const float AimSettleSeconds = 0.55f;
        private const float BurstCadenceSeconds = 0.12f;
        private const float SingleRecoverySeconds = 0.82f;
        private const float BurstRecoverySeconds = 1.3f;
        private const float ReloadSeconds = 1.78f;
        private const float MagazineReleaseMinimumSeconds = 0.12f;
        private const float MagazineInsertMinimumSeconds = 0.62f;
        private const float GrenadeReleaseSeconds = 0.43f;
        private const float GrenadeFuseSeconds = 0.95f;
        private const float GrenadeMinimumRange = 7f;
        private const float GrenadeMaximumRange = 14f;
        private const float GrenadeBlastRadius = 4.3f;
        private const float FriendlyGrenadeSafetyRadius = 5.2f;
        private const float TargetStickSeconds = 3f;
        private const float SuppressionMemorySeconds = 4f;
        private const float CoverSearchInterval = 1.45f;
        private const float AcquisitionRampHoldSeconds = 0.16f;
        private const float RepositionCommitSeconds = 1.1f;
        private const float MinimumEngagementDistance = 4.5f;
        private const float MaximumEngagementDistance = 11f;
        private const float MinimumRepositionDistance = 1.5f;
        private const float FormationSlotLifetimeSeconds = 1.2f;
        private const float SlotSearchMaximumPathLength = 12f;
        private const float TacticalSearchMaximumPathLength = 8f;
        private const float PlayerKillConfirmSeconds = 2.5f;
        private const float SprintSpreadMultiplier = 2.5f;
        private const float SuppressionRetrySeconds = 0.25f;

        private static readonly RaycastHitDistanceComparer HitComparer = new RaycastHitDistanceComparer();

        private readonly BlacksiteSoldierAI _soldier;
        private readonly RaycastHit[] _rayHits = new RaycastHit[32];
        private readonly RaycastHit[] _laneHits = new RaycastHit[24];
        private readonly List<BlacksiteSoldierAI> _squadScratch = new List<BlacksiteSoldierAI>();
        private readonly NavMeshPath _coverPath = new NavMeshPath();

        private PlayerControllerB _playerTarget;
        private EnemyAI _enemyTarget;
        private PlayerControllerB _immediatePlayerAttacker;
        private EnemyAI _immediateAttacker;
        private Vector3 _lastKnownPoint;
        private Vector3 _grenadeLandingPoint;
        private Vector3 _grenadeOrigin;
        private float _targetStickyUntil;
        private float _lastVisibleAt = float.NegativeInfinity;
        private float _aimSettleUntil;
        private float _nextShotAt;
        private float _stateEndsAt;
        private float _grenadeReleaseAt;
        private float _grenadeExplodesAt;
        private float _nextGrenadeDecisionAt;
        private float _nextCoverSearchAt;
        private float _repositionCommittedUntil;
        private float _immediateAttackerUntil;
        private float _reloadStartedAt;
        private object _rampTarget;
        private float _rampBeganAt = float.NegativeInfinity;
        private float _rampLostSightAt = float.NegativeInfinity;
        private float _rampRequiredSeconds;
        private Vector3 _formationSlot;
        private float _formationSlotSetAt = float.NegativeInfinity;
        private PlayerControllerB _pendingKillCheckPlayer;
        private float _pendingKillCheckUntil;
        private int _pendingKillCheckHealth;
        private float _nextSuppressionAttemptAt;
        private int _burstsFromCurrentPosition;
        private int _burstsBeforeReposition = 3;
        private int _shotsRemaining;
        private int _burstSize;
        private bool _grenadeInFlight;
        private bool _magazineReleased;
        private bool _initialized;

        internal BlacksiteCombatController(BlacksiteSoldierAI soldier)
        {
            _soldier = soldier ?? throw new ArgumentNullException(nameof(soldier));
        }

        internal bool HasCombatIntent => HasValidTarget()
            || Time.time - _lastVisibleAt <= SuppressionMemorySeconds
            || CurrentState == BlacksiteWeaponState.FiringBurst
            || CurrentState == BlacksiteWeaponState.GrenadeCommitted;

        internal void InitializeServer()
        {
            if (_initialized)
                return;

            _initialized = true;
            _burstsBeforeReposition =
                BlacksiteRetrievalTuning.GetBurstsBeforeReposition(_soldier.AnimationSeed);
            BlacksiteWeaponSnapshot snapshot = _soldier.WeaponSnapshot;
            if (snapshot.Sequence == 0)
            {
                int grenades = _soldier.TacticalRole == BlacksiteSoldierTacticalRole.Pointman
                    ? StartingGrenades
                    : 0;
                _soldier.SetWeaponSnapshotServer(BlacksiteWeaponSnapshot.CreateReady(MagazineCapacity, grenades));
            }
        }

        internal void ConfigureServerLoadout()
        {
            _initialized = true;
            _burstsBeforeReposition =
                BlacksiteRetrievalTuning.GetBurstsBeforeReposition(_soldier.AnimationSeed);
            int grenades = _soldier.TacticalRole == BlacksiteSoldierTacticalRole.Pointman
                ? StartingGrenades
                : 0;
            _soldier.SetWeaponSnapshotServer(BlacksiteWeaponSnapshot.CreateReady(MagazineCapacity, grenades));
        }

        // #314: a soldier in contact still fights from his slot in the squad's formation. The
        // caller supplies the destination of his awareness-bound member order -- never the raw
        // squad order -- and it becomes the centre of the tactical position search.
        internal void SetFormationSlot(Vector3 destination)
        {
            _formationSlot = destination;
            _formationSlotSetAt = Time.time;
        }

        internal void ClearFormationSlot()
        {
            _formationSlotSetAt = float.NegativeInfinity;
        }

        private bool HasLiveFormationSlot =>
            Time.time - _formationSlotSetAt <= FormationSlotLifetimeSeconds;

        // Single source for where a round leaves the rifle. The suppression lane check and the
        // authoritative shot trace must start from the identical point or the friendly-lane veto
        // stops describing the shot it is vetoing.
        private Vector3 CombatShotOrigin => _soldier.CombatMuzzlePosition;

        internal void TickServer(bool disabled)
        {
            InitializeServer();
            TickGrenadeInFlight();
            TickPendingKillReport();

            if (disabled)
            {
                CancelCommittedAction();
                SetState(BlacksiteWeaponState.Disabled);
                return;
            }

            if (CurrentState == BlacksiteWeaponState.Disabled)
            {
                SetState(BlacksiteWeaponState.Ready);
                if (Magazine <= 0)
                    BeginReload();
            }

            if (!HasValidTarget() && Time.time - _lastVisibleAt > SuppressionMemorySeconds)
                ClearTarget();

            Vector3 aimPoint = GetCurrentAimPoint();
            if (aimPoint != Vector3.zero
                && (CurrentState == BlacksiteWeaponState.FiringBurst
                    || CurrentState == BlacksiteWeaponState.GrenadeCommitted
                    || Time.time >= _repositionCommittedUntil))
            {
                _soldier.FaceCombatPoint(aimPoint, 240f);
            }

            switch (CurrentState)
            {
                case BlacksiteWeaponState.FiringBurst:
                    if (Time.time >= _nextShotAt)
                        FireShotEvent();
                    break;
                case BlacksiteWeaponState.Recovering:
                    if (Time.time >= _stateEndsAt)
                        CompleteRecovery();
                    break;
                case BlacksiteWeaponState.Reloading:
                    if (Time.time >= _stateEndsAt)
                        CompleteReload();
                    break;
                case BlacksiteWeaponState.GrenadeCommitted:
                    if (Time.time >= _grenadeReleaseAt)
                        ReleaseGrenadeEvent();
                    break;
            }

            if (CurrentState == BlacksiteWeaponState.Ready
                && !HasValidTarget()
                && _lastKnownPoint != Vector3.zero
                && Time.time - _lastVisibleAt <= SuppressionMemorySeconds)
            {
                BeginSuppressionFire();
            }
        }

        internal void EngagePlayer(PlayerControllerB target)
        {
            if (!IsValidPlayer(target))
                return;

            SelectTarget(target, null);
            EngageSelectedTarget();
        }

        internal void EngageEnemy(EnemyAI target)
        {
            if (!IsValidEnemy(target))
                return;

            SelectTarget(null, target);
            EngageSelectedTarget();
        }

        internal void NotifyImmediateAttacker(EnemyAI attacker)
        {
            if (!IsValidEnemy(attacker))
                return;

            _immediatePlayerAttacker = null;
            _immediateAttacker = attacker;
            _immediateAttackerUntil = Time.time + 3f;
            SelectTarget(null, attacker, forcePriority: true);
        }

        internal void NotifyImmediateAttacker(PlayerControllerB attacker)
        {
            if (!IsValidPlayer(attacker))
                return;
            _immediateAttacker = null;
            _immediatePlayerAttacker = attacker;
            _immediateAttackerUntil = Time.time + 3f;
            SelectTarget(attacker, null, forcePriority: true);
        }

        internal void NotifyNoContact()
        {
            if (Time.time - _lastVisibleAt <= SuppressionMemorySeconds)
            {
                _playerTarget = null;
                _enemyTarget = null;
                return;
            }
            ClearTarget();
        }

        internal void NotifyShotAnimationEvent()
        {
            if (CurrentState == BlacksiteWeaponState.FiringBurst
                && Time.time >= _nextShotAt - 0.04f)
            {
                FireShotEvent();
            }
        }

        internal void NotifyGrenadeReleaseAnimationEvent()
        {
            if (CurrentState == BlacksiteWeaponState.GrenadeCommitted
                && Time.time >= _grenadeReleaseAt - 0.08f)
            {
                ReleaseGrenadeEvent();
            }
        }

        internal void NotifyMagazineReleaseAnimationEvent()
        {
            if (CurrentState != BlacksiteWeaponState.Reloading
                || Time.time < _reloadStartedAt + MagazineReleaseMinimumSeconds)
            {
                return;
            }
            _magazineReleased = true;
        }

        internal void NotifyMagazineInsertAnimationEvent()
        {
            if (CurrentState != BlacksiteWeaponState.Reloading
                || Time.time < _reloadStartedAt + MagazineInsertMinimumSeconds)
            {
                return;
            }
            if (!_magazineReleased && Time.time < _reloadStartedAt + ReloadSeconds * 0.7f)
                return;
            CompleteReload();
        }

        internal void NotifyActionCompleteAnimationEvent()
        {
            if (CurrentState == BlacksiteWeaponState.Reloading
                && Time.time >= _reloadStartedAt + MagazineInsertMinimumSeconds)
            {
                CompleteReload();
                return;
            }
            if (CurrentState == BlacksiteWeaponState.Recovering
                && Time.time >= _stateEndsAt - 0.25f)
            {
                CompleteRecovery();
            }
        }

        internal void Reset()
        {
            ClearTarget();
            ClearFormationSlot();
            _grenadeInFlight = false;
            _shotsRemaining = 0;
            _burstSize = 0;
            _burstsFromCurrentPosition = 0;
            _pendingKillCheckPlayer = null;
            _pendingKillCheckUntil = 0f;
            _reloadStartedAt = 0f;
            _magazineReleased = false;
            _initialized = false;
        }

        // The authoritative damage call lands on the victim's owning client, so a kill is
        // confirmed a few frames later off the replicated death flag rather than in-line.
        private void TickPendingKillReport()
        {
            if (_pendingKillCheckPlayer == null)
                return;
            if (_pendingKillCheckPlayer.isPlayerDead)
            {
                _pendingKillCheckPlayer = null;
                _soldier.ReportKillClearToSquad();
                return;
            }
            // Healed back above where he was when the round landed: the hit no longer explains a
            // later death inside the window, so drop the claim rather than bark someone else's kill.
            if (_pendingKillCheckPlayer.health > _pendingKillCheckHealth
                || Time.time > _pendingKillCheckUntil)
            {
                _pendingKillCheckPlayer = null;
            }
        }

        private void EngageSelectedTarget()
        {
            if (CurrentState == BlacksiteWeaponState.Disabled
                || CurrentState == BlacksiteWeaponState.Reloading
                || CurrentState == BlacksiteWeaponState.GrenadeCommitted)
            {
                return;
            }

            Vector3 aimPoint = GetCurrentAimPoint();
            if (aimPoint == Vector3.zero)
                return;

            float distance = Vector3.Distance(_soldier.transform.position, aimPoint);
            bool visible = distance <= MaximumShotRange + 6f && _soldier.HasCombatLineOfSight(aimPoint, _playerTarget, _enemyTarget);
            if (visible)
            {
                _lastKnownPoint = aimPoint;
                _lastVisibleAt = Time.time;
            }

            UpdateAcquisitionRamp(visible);
            if (UpdateTacticalMovement(aimPoint, distance, visible))
                return;
            if (CurrentState != BlacksiteWeaponState.Ready)
                return;

            if (Magazine <= 0)
            {
                BeginReload();
                return;
            }

            if (visible && TryBeginGrenade(aimPoint, distance))
                return;
            if (distance > MaximumShotRange || (!visible && Time.time - _lastVisibleAt > SuppressionMemorySeconds))
                return;

            if (!IsAcquisitionRampComplete())
            {
                _soldier.HoldForCombatAction(AcquisitionRampHoldSeconds);
                return;
            }

            if (_aimSettleUntil <= 0f)
            {
                _aimSettleUntil = Time.time + AimSettleSeconds;
                _soldier.HoldForCombatAction(AimSettleSeconds + 0.08f);
                return;
            }

            if (Time.time < _aimSettleUntil)
            {
                _soldier.HoldForCombatAction(_aimSettleUntil - Time.time + 0.06f);
                return;
            }

            BeginFiring(distance);
        }

        // #314 acquisition ramp: a target has to be held in sight for the soldier's own beat before
        // the first shot, so contact reads as spot-call-fire instead of an instant volley. A soldier
        // already alerted by nearby gunfire or a bark was expecting it and ramps faster.
        private void UpdateAcquisitionRamp(bool visible)
        {
            object target = (object)_playerTarget ?? _enemyTarget;
            if (target == null)
            {
                ResetAcquisitionRamp();
                return;
            }

            if (!ReferenceEquals(target, _rampTarget))
            {
                _rampTarget = target;
                _rampBeganAt = float.NegativeInfinity;
                _rampLostSightAt = float.NegativeInfinity;
            }

            if (!visible)
            {
                if (float.IsNegativeInfinity(_rampLostSightAt))
                    _rampLostSightAt = Time.time;
                return;
            }

            bool sightBroke = !float.IsNegativeInfinity(_rampLostSightAt)
                && Time.time - _rampLostSightAt
                    > BlacksiteRetrievalTuning.AcquisitionRampLineOfSightGraceSeconds;
            _rampLostSightAt = float.NegativeInfinity;
            if (!float.IsNegativeInfinity(_rampBeganAt) && !sightBroke)
                return;

            BlacksiteSoldierAwareness awareness = _soldier.Awareness;
            float alertedMultiplier = awareness != null && awareness.IsAlerted
                ? BlacksiteRetrievalTuning.AlertedAcquisitionRampMultiplier
                : 1f;
            _rampBeganAt = Time.time;
            _rampRequiredSeconds =
                BlacksiteRetrievalTuning.GetAcquisitionRampSeconds(_soldier.AnimationSeed)
                    * alertedMultiplier;
            _soldier.RequestAcquisitionVoice();
        }

        private bool IsAcquisitionRampComplete()
        {
            return !float.IsNegativeInfinity(_rampBeganAt)
                && Time.time - _rampBeganAt >= _rampRequiredSeconds;
        }

        private void ResetAcquisitionRamp()
        {
            _rampTarget = null;
            _rampBeganAt = float.NegativeInfinity;
            _rampLostSightAt = float.NegativeInfinity;
            _rampRequiredSeconds = 0f;
        }

        private void SelectTarget(
            PlayerControllerB player,
            EnemyAI enemy,
            bool forcePriority = false)
        {
            int incomingPriority = GetTargetPriority(player, enemy);
            int currentPriority = GetTargetPriority(_playerTarget, _enemyTarget);
            bool same = player != null ? player == _playerTarget : enemy != null && enemy == _enemyTarget;

            if (!same
                && HasValidTarget()
                && Time.time < _targetStickyUntil
                && !forcePriority
                && incomingPriority < currentPriority + 80)
            {
                return;
            }

            _playerTarget = player;
            _enemyTarget = enemy;
            _targetStickyUntil = Time.time + TargetStickSeconds;
            if (same)
            {
                _lastKnownPoint = GetCurrentAimPoint();
                return;
            }

            // #314: a newly selected target may have been propagated by the squad rather than seen
            // by this soldier. His own visibility stamp belongs to the target he just dropped, so
            // it is cleared here and only re-earned if he can actually see the new one -- otherwise
            // the suppression gate would let him hose a point he was never shown.
            _aimSettleUntil = 0f;
            _lastVisibleAt = float.NegativeInfinity;
            _lastKnownPoint = Vector3.zero;
            Vector3 acquiredPoint = GetCurrentAimPoint();
            if (acquiredPoint == Vector3.zero)
                return;
            if (Vector3.Distance(_soldier.transform.position, acquiredPoint) > MaximumShotRange + 6f
                || !_soldier.HasCombatLineOfSight(acquiredPoint, player, enemy))
            {
                return;
            }

            _lastKnownPoint = acquiredPoint;
            _lastVisibleAt = Time.time;
        }

        private int GetTargetPriority(PlayerControllerB player, EnemyAI enemy)
        {
            if (player != null)
            {
                if (_soldier.IsConfirmedDriveCarrier(player))
                    return 500;
                return player == _immediatePlayerAttacker && Time.time <= _immediateAttackerUntil
                    ? 420
                    : 220;
            }
            if (enemy == null)
                return 0;
            if (enemy == _immediateAttacker && Time.time <= _immediateAttackerUntil)
                return 420;
            float distance = Vector3.Distance(_soldier.transform.position, enemy.transform.position);
            return distance <= BlacksiteSoldierAwareness.MonsterPriorityRange ? 340 : 190;
        }

        private void BeginFiring(float distance)
        {
            bool burst = Magazine >= 3 && _soldier.ShouldFireBurst(distance);
            _burstSize = burst ? 3 : 1;
            _shotsRemaining = _burstSize;
            _burstsFromCurrentPosition++;
            _nextShotAt = Time.time + 0.09f;
            _aimSettleUntil = 0f;
            SetState(BlacksiteWeaponState.FiringBurst);
            _soldier.HoldForCombatAction((burst ? BurstRecoverySeconds : SingleRecoverySeconds) + 0.25f);
            _soldier.TriggerCombatFireAnimation();
        }

        // #314 D9: suppression is the Support gunner's job, not a squad-wide reflex, and it is
        // aimed at a point he can actually see. The Leader picks it up only once Support is down.
        private void BeginSuppressionFire()
        {
            if (Magazine <= 0)
            {
                BeginReload();
                return;
            }
            if (!_soldier.IsSuppressionFireRole || _lastKnownPoint == Vector3.zero)
                return;
            // Ready-with-no-target re-enters here every frame; the gate is raycast-backed, so it
            // gets its own retry throttle rather than one occlusion trace per frame.
            if (Time.time < _nextSuppressionAttemptAt)
                return;
            _nextSuppressionAttemptAt = Time.time + SuppressionRetrySeconds;
            if (!_soldier.HasCombatLineOfSight(_lastKnownPoint, null, null))
                return;

            Vector3 laneOrigin = CombatShotOrigin;
            Vector3 laneDelta = _lastKnownPoint - laneOrigin;
            float laneDistance = Mathf.Min(MaximumShotRange, laneDelta.magnitude);
            if (laneDistance < 0.2f
                || IsFriendlyLaneBlocked(laneOrigin, laneDelta.normalized, laneDistance))
            {
                return;
            }

            _burstSize = 1;
            _shotsRemaining = 1;
            // Suppression rounds count against the same reposition budget as aimed fire, otherwise a
            // Support gunner could hold one spot indefinitely by suppressing instead of engaging.
            _burstsFromCurrentPosition++;
            _nextShotAt = Time.time + 0.09f;
            SetState(BlacksiteWeaponState.FiringBurst);
            _soldier.HoldForCombatAction(SingleRecoverySeconds + 0.2f);
            _soldier.TriggerCombatFireAnimation();
        }

        private void FireShotEvent()
        {
            if (CurrentState != BlacksiteWeaponState.FiringBurst || _shotsRemaining <= 0)
                return;

            Vector3 origin = CombatShotOrigin;
            Vector3 targetPoint = GetCurrentAimPoint();
            if (targetPoint == Vector3.zero)
                targetPoint = _lastKnownPoint;
            Vector3 toTarget = targetPoint - origin;
            float targetDistance = Mathf.Min(MaximumShotRange, toTarget.magnitude);
            if (targetDistance < 0.2f)
            {
                FinishFiring();
                return;
            }

            Vector3 baseDirection = toTarget.normalized;
            if (IsFriendlyLaneBlocked(origin, baseDirection, targetDistance))
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Soldier {_soldier.MemberIndex} suppressed a shot because a squadmate occupied the muzzle lane.");
                _shotsRemaining = 0;
                FinishFiring();
                return;
            }

            int shotIndex = Mathf.Max(0, _burstSize - _shotsRemaining);
            float spread = (0.008f + shotIndex * 0.006f + Mathf.InverseLerp(4f, MaximumShotRange, targetDistance) * 0.012f)
                * GetTargetMotionSpreadMultiplier();
            Vector2 recoil = UnityEngine.Random.insideUnitCircle * spread;
            Vector3 right = Vector3.Cross(Vector3.up, baseDirection).normalized;
            Vector3 up = Vector3.Cross(baseDirection, right).normalized;
            Vector3 direction = (baseDirection + right * recoil.x + up * recoil.y).normalized;

            SetMagazine(Magazine - 1);
            ShotResolution resolution = ResolveAuthoritativeShot(origin, direction);
            bool burst = _burstSize > 1;
            ApplyShotDamage(resolution, burst);
            _soldier.PresentAuthoritativeShot(
                origin,
                resolution.EndPoint,
                burst,
                shotIndex == 0,
                resolution.ImpactKind);
            if (!burst || shotIndex == 0)
            {
                BlacksiteMonsterTargeting.SignalSoldierThreat(_soldier, burst ? 32f : 24f, burst ? 8f : 5.5f);
                _soldier.ReportGunfireToSquad();
            }

            _shotsRemaining--;
            if (_shotsRemaining > 0 && Magazine > 0)
            {
                _nextShotAt = Time.time + BurstCadenceSeconds;
                return;
            }

            FinishFiring();
        }

        // A sprinting target is genuinely hard to hit: the cone opens up to 2.5x, so running is
        // real counterplay against fire that would otherwise be near-hitscan.
        private float GetTargetMotionSpreadMultiplier()
        {
            return Mathf.Lerp(
                1f,
                SprintSpreadMultiplier,
                Mathf.InverseLerp(1.5f, 7f, GetTargetPlanarSpeed()));
        }

        private float GetTargetPlanarSpeed()
        {
            if (IsValidPlayer(_playerTarget))
                return BlacksiteSoldierAI.GetPlanarSpeed(_playerTarget);
            if (!IsValidEnemy(_enemyTarget)
                || _enemyTarget.agent == null
                || !_enemyTarget.agent.enabled
                || !_enemyTarget.agent.isOnNavMesh)
            {
                return 0f;
            }
            Vector3 velocity = _enemyTarget.agent.velocity;
            velocity.y = 0f;
            return velocity.magnitude;
        }

        private ShotResolution ResolveAuthoritativeShot(Vector3 origin, Vector3 direction)
        {
            int count = Physics.RaycastNonAlloc(
                origin,
                direction,
                _rayHits,
                MaximumShotRange,
                ~0,
                QueryTriggerInteraction.Collide);
            Array.Sort(_rayHits, 0, count, HitComparer);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _rayHits[i];
                Collider collider = hit.collider;
                if (collider == null || collider.transform.IsChildOf(_soldier.transform))
                    continue;

                BlacksiteSoldierAI teammate = collider.GetComponentInParent<BlacksiteSoldierAI>();
                if (teammate != null)
                    return new ShotResolution(hit.point, BlacksiteShotImpactKind.FriendlySuppressed, null, null);

                PlayerControllerB player = collider.GetComponentInParent<PlayerControllerB>();
                if (player != null)
                    return new ShotResolution(hit.point, BlacksiteShotImpactKind.Player, player, null);

                EnemyAI enemy = ResolveEnemy(collider);
                if (enemy != null)
                    return new ShotResolution(hit.point, BlacksiteShotImpactKind.Enemy, null, enemy);

                if (collider.isTrigger)
                    continue;

                return new ShotResolution(hit.point, BlacksiteShotImpactKind.World, null, null);
            }

            return new ShotResolution(origin + direction * MaximumShotRange, BlacksiteShotImpactKind.None, null, null);
        }

        private void ApplyShotDamage(ShotResolution resolution, bool burst)
        {
            if (resolution.ImpactKind == BlacksiteShotImpactKind.Player
                && IsValidPlayer(resolution.Player))
            {
                // A burst out-damages a single aimed shot: three rounds landing is meant to be the
                // punishing outcome, not the cheaper one.
                // Snapshot the pre-hit health so the confirm pass can tell a death that followed
                // this round from one that followed a full heal in between.
                int healthBeforeHit = resolution.Player.health;
                _soldier.ApplyAuthoritativePlayerDamage(
                    resolution.Player,
                    burst ? 6 : 4,
                    CauseOfDeath.Gunshots);
                _pendingKillCheckPlayer = resolution.Player;
                _pendingKillCheckHealth = healthBeforeHit;
                _pendingKillCheckUntil = Time.time + PlayerKillConfirmSeconds;
                return;
            }

            if (resolution.ImpactKind != BlacksiteShotImpactKind.Enemy
                || !IsValidEnemy(resolution.Enemy))
            {
                return;
            }

            try
            {
                resolution.Enemy.HitEnemy(1, null, playHitSFX: true);
                BlacksiteMonsterTargeting.ForceAggro(resolution.Enemy, _soldier, 7.5f);
                if (resolution.Enemy.isEnemyDead)
                    _soldier.ReportKillClearToSquad();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Authoritative enemy shot skipped: {e.Message}");
            }
        }

        private bool IsFriendlyLaneBlocked(Vector3 origin, Vector3 direction, float distance)
        {
            int count = Physics.SphereCastNonAlloc(
                origin,
                0.14f,
                direction,
                _laneHits,
                Mathf.Max(0.1f, distance),
                ~0,
                QueryTriggerInteraction.Collide);
            Array.Sort(_laneHits, 0, count, HitComparer);

            for (int i = 0; i < count; i++)
            {
                Collider collider = _laneHits[i].collider;
                if (collider == null || collider.transform.IsChildOf(_soldier.transform))
                    continue;
                if (collider.GetComponentInParent<BlacksiteSoldierAI>() != null)
                    return true;
                if (collider.GetComponentInParent<PlayerControllerB>() != null
                    || ResolveEnemy(collider) != null)
                {
                    return false;
                }
                if (!collider.isTrigger)
                    return false;
            }

            return false;
        }

        private void FinishFiring()
        {
            _shotsRemaining = 0;
            _stateEndsAt = Time.time + (_burstSize > 1 ? BurstRecoverySeconds : SingleRecoverySeconds);
            SetState(BlacksiteWeaponState.Recovering);
        }

        private void CompleteRecovery()
        {
            if (CurrentState != BlacksiteWeaponState.Recovering)
                return;
            if (Magazine <= 0)
                BeginReload();
            else
                SetState(BlacksiteWeaponState.Ready);
        }

        private void BeginReload()
        {
            if (CurrentState == BlacksiteWeaponState.Disabled
                || CurrentState == BlacksiteWeaponState.GrenadeCommitted)
            {
                return;
            }

            _shotsRemaining = 0;
            _reloadStartedAt = Time.time;
            _magazineReleased = false;
            _stateEndsAt = Time.time + ReloadSeconds;
            SetState(BlacksiteWeaponState.Reloading);
            BeginReloadReposition();
            _soldier.TriggerCombatReloadAnimation();
        }

        // #314: the reload is the cheapest window to break the spot he just fired from. The
        // reload animation plays on the upper body regardless, so nothing here may hold position:
        // an existing HoldForCombatAction would leave the agent stopped for the whole 1.78s.
        private void BeginReloadReposition()
        {
            Vector3 aimPoint = GetCurrentAimPoint();
            if (aimPoint != Vector3.zero
                && TryFindCombatPosition(
                    aimPoint,
                    Vector3.Distance(_soldier.transform.position, aimPoint),
                    out Vector3 destination))
            {
                CommitReposition(destination, Mathf.Min(ReloadSeconds, RepositionCommitSeconds));
                return;
            }

            _soldier.HoldForCombatAction(ReloadSeconds);
        }

        private void CommitReposition(Vector3 destination, float commitSeconds)
        {
            _repositionCommittedUntil = Time.time + commitSeconds;
            _nextCoverSearchAt = Time.time + CoverSearchInterval;
            _burstsFromCurrentPosition = 0;
            _soldier.SetCombatDestination(destination);
        }

        private void CompleteReload()
        {
            if (CurrentState != BlacksiteWeaponState.Reloading)
                return;
            SetMagazine(MagazineCapacity);
            SetState(BlacksiteWeaponState.Ready);
            _aimSettleUntil = 0f;
            _reloadStartedAt = 0f;
            _magazineReleased = false;
            _soldier.PresentMagazineStateNetworked(visible: true);
        }

        private bool TryBeginGrenade(Vector3 targetPoint, float distance)
        {
            if (_soldier.TacticalRole != BlacksiteSoldierTacticalRole.Pointman
                || Grenades <= 0
                || Time.time < _nextGrenadeDecisionAt
                || distance < GrenadeMinimumRange
                || distance > GrenadeMaximumRange)
            {
                return false;
            }

            _nextGrenadeDecisionAt = Time.time + UnityEngine.Random.Range(5f, 8f);
            if (UnityEngine.Random.value > 0.42f)
                return false;

            Vector3 landing = ResolveGrenadeLanding(targetPoint);
            Vector3 origin = _soldier.CombatMuzzlePosition + Vector3.up * 0.18f;
            if (WouldThreatenSquad(landing) || !HasClearGrenadeArc(origin, landing))
                return false;

            _grenadeOrigin = origin;
            _grenadeLandingPoint = landing;
            _grenadeReleaseAt = Time.time + GrenadeReleaseSeconds;
            SetState(BlacksiteWeaponState.GrenadeCommitted);
            // #314 D5: the warning goes out at commit, not at release. Release is only ~1.4s from
            // detonation and a deferred line could easily land after the blast.
            _soldier.RequestGrenadeWarningVoice();
            _soldier.HoldForCombatAction(GrenadeReleaseSeconds + 0.2f);
            _soldier.TriggerCombatGrenadeAnimation();
            return true;
        }

        private void ReleaseGrenadeEvent()
        {
            if (CurrentState != BlacksiteWeaponState.GrenadeCommitted)
                return;

            SetGrenades(Grenades - 1);
            _grenadeInFlight = true;
            _grenadeExplodesAt = Time.time + GrenadeFuseSeconds;
            _soldier.PresentAuthoritativeGrenade(_grenadeOrigin, _grenadeLandingPoint, GrenadeFuseSeconds);
            BlacksiteMonsterTargeting.SignalSoldierThreat(_soldier, 34f, 10f);
            _stateEndsAt = Time.time + 0.65f;
            SetState(BlacksiteWeaponState.Recovering);
        }

        private void TickGrenadeInFlight()
        {
            if (!_grenadeInFlight || Time.time < _grenadeExplodesAt)
                return;

            _grenadeInFlight = false;
            ApplyGrenadeExplosion(_grenadeLandingPoint);
        }

        private void ApplyGrenadeExplosion(Vector3 position)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerControllerB player = players[i];
                    if (!IsValidPlayer(player))
                        continue;
                    float distance = Vector3.Distance(player.transform.position, position);
                    if (distance > GrenadeBlastRadius || !HasExplosionLine(position, player.transform.position + Vector3.up, player, null))
                        continue;
                    int damage = Mathf.RoundToInt(Mathf.Lerp(8f, 22f, 1f - Mathf.Clamp01(distance / GrenadeBlastRadius)));
                    _soldier.ApplyAuthoritativePlayerDamage(player, damage, CauseOfDeath.Blast);
                }
            }

            List<EnemyAI> enemies = RoundManager.Instance?.SpawnedEnemies;
            if (enemies == null)
                return;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyAI enemy = enemies[i];
                if (!IsValidEnemy(enemy))
                    continue;
                float distance = Vector3.Distance(enemy.transform.position, position);
                if (distance > GrenadeBlastRadius || !HasExplosionLine(position, enemy.transform.position + Vector3.up, null, enemy))
                    continue;

                int force = Mathf.Clamp(Mathf.CeilToInt(Mathf.Lerp(2f, 5f, 1f - distance / GrenadeBlastRadius)), 1, 5);
                try
                {
                    enemy.HitEnemy(force, null, playHitSFX: true);
                    BlacksiteMonsterTargeting.ForceAggro(enemy, _soldier, 10f);
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Occlusion-checked grenade damage skipped: {e.Message}");
                }
            }
        }

        private bool HasExplosionLine(
            Vector3 explosion,
            Vector3 targetPoint,
            PlayerControllerB expectedPlayer,
            EnemyAI expectedEnemy)
        {
            Vector3 origin = explosion + Vector3.up * 0.18f;
            Vector3 delta = targetPoint - origin;
            float distance = delta.magnitude;
            if (distance <= 0.05f)
                return true;

            int count = Physics.RaycastNonAlloc(origin, delta.normalized, _rayHits, distance, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(_rayHits, 0, count, HitComparer);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _rayHits[i].collider;
                if (collider == null || collider.transform.IsChildOf(_soldier.transform))
                    continue;
                PlayerControllerB player = collider.GetComponentInParent<PlayerControllerB>();
                if (player != null)
                    return player == expectedPlayer;
                EnemyAI enemy = ResolveEnemy(collider);
                if (enemy != null)
                    return enemy == expectedEnemy;
                if (!collider.isTrigger)
                    return false;
            }

            return true;
        }

        private bool HasClearGrenadeArc(Vector3 origin, Vector3 landing)
        {
            const float travelSeconds = 0.9f;
            const int segments = 12;
            Vector3 velocity = CalculateGrenadeVelocity(origin, landing, travelSeconds);
            Vector3 previous = origin;
            for (int i = 1; i <= segments; i++)
            {
                float t = travelSeconds * i / segments;
                Vector3 next = origin + velocity * t + Physics.gravity * (0.5f * t * t);
                Vector3 delta = next - previous;
                float distance = delta.magnitude;
                if (distance > 0.01f)
                {
                    int count = Physics.SphereCastNonAlloc(
                        previous,
                        0.12f,
                        delta.normalized,
                        _laneHits,
                        distance,
                        ~0,
                        QueryTriggerInteraction.Collide);
                    for (int hitIndex = 0; hitIndex < count; hitIndex++)
                    {
                        RaycastHit arcHit = _laneHits[hitIndex];
                        Collider collider = arcHit.collider;
                        if (collider == null
                            || collider.isTrigger
                            || collider.transform.IsChildOf(_soldier.transform)
                            || collider.GetComponentInParent<PlayerControllerB>() != null
                            || ResolveEnemy(collider) != null)
                        {
                            continue;
                        }
                        if (i == segments && Vector3.Distance(arcHit.point, landing) <= 0.4f)
                            continue;
                        return false;
                    }
                }
                previous = next;
            }

            return true;
        }

        private static Vector3 CalculateGrenadeVelocity(Vector3 origin, Vector3 landing, float travelSeconds)
        {
            Vector3 delta = landing - origin;
            Vector3 horizontal = new Vector3(delta.x, 0f, delta.z) / travelSeconds;
            float vertical = (delta.y - 0.5f * Physics.gravity.y * travelSeconds * travelSeconds) / travelSeconds;
            return horizontal + Vector3.up * vertical;
        }

        private bool WouldThreatenSquad(Vector3 landing)
        {
            _squadScratch.Clear();
            MoonEscalationState.CollectActiveBlacksiteSoldiers(_squadScratch);
            for (int i = 0; i < _squadScratch.Count; i++)
            {
                BlacksiteSoldierAI teammate = _squadScratch[i];
                if (teammate == null || teammate.isEnemyDead)
                    continue;
                if (Vector3.Distance(teammate.transform.position, landing) <= FriendlyGrenadeSafetyRadius)
                    return true;
            }
            return false;
        }

        private static Vector3 ResolveGrenadeLanding(Vector3 targetPoint)
        {
            return NavMesh.SamplePosition(targetPoint, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)
                ? hit.position + Vector3.up * 0.08f
                : targetPoint;
        }

        private bool UpdateTacticalMovement(Vector3 targetPoint, float distance, bool visible)
        {
            if (CurrentState == BlacksiteWeaponState.FiringBurst
                || CurrentState == BlacksiteWeaponState.GrenadeCommitted)
            {
                _soldier.HoldForCombatAction(0.2f);
                return false;
            }

            // Reloading deliberately falls through: BeginReload already committed a reposition and
            // EngageSelectedTarget never reaches here in that state anyway.
            if (Time.time < _repositionCommittedUntil)
                return true;

            // #314 suggestion 4: moving is the default. Standing inside the band and trading fire
            // is only allowed for a couple of bursts before he shuffles off the spot.
            bool mustReposition = distance < MinimumEngagementDistance
                || distance > MaximumEngagementDistance
                || !visible
                || _burstsFromCurrentPosition >= _burstsBeforeReposition;
            if (!mustReposition && Time.time < _nextCoverSearchAt)
            {
                _soldier.HoldForCombatAction(0.18f);
                return false;
            }

            if (Time.time < _nextCoverSearchAt)
                return false;

            _nextCoverSearchAt = Time.time + CoverSearchInterval;
            if (TryFindCombatPosition(targetPoint, distance, out Vector3 destination))
            {
                CommitReposition(destination, RepositionCommitSeconds);
                return true;
            }
            else if (visible)
            {
                _soldier.HoldForCombatAction(0.2f);
            }
            return false;
        }

        // Formation first, weapon band second: the awareness-bound slot decides where he ought to
        // be standing, and the band scoring decides whether anything around it is somewhere he can
        // actually shoot from. A slot that satisfies neither falls back to a target-relative shuffle.
        private bool TryFindCombatPosition(Vector3 targetPoint, float distance, out Vector3 best)
        {
            if (HasLiveFormationSlot
                && TryFindBoundedCombatPosition(
                    targetPoint,
                    _formationSlot,
                    SlotSearchMaximumPathLength,
                    out best))
            {
                return true;
            }

            return TryFindBoundedCombatPosition(
                targetPoint,
                ResolveTargetRelativeCenter(targetPoint, distance),
                TacticalSearchMaximumPathLength,
                out best);
        }

        private Vector3 ResolveTargetRelativeCenter(Vector3 targetPoint, float distance)
        {
            Vector3 origin = _soldier.transform.position;
            Vector3 away = origin - targetPoint;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = -_soldier.transform.forward;
            away.Normalize();
            // Inside the band he only steps sideways; a backwards shift here would walk the whole
            // squad out of the fight one burst at a time.
            float shift = distance < MinimumEngagementDistance
                ? 4.5f
                : distance > MaximumEngagementDistance ? -3.5f : 0.8f;
            return origin + away * shift;
        }

        private bool TryFindBoundedCombatPosition(
            Vector3 targetPoint,
            Vector3 center,
            float maximumPathLength,
            out Vector3 best)
        {
            best = Vector3.zero;
            Vector3 origin = _soldier.transform.position;
            Vector3 away = center - targetPoint;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                away = origin - targetPoint;
                away.y = 0f;
            }
            if (away.sqrMagnitude < 0.01f)
                away = -_soldier.transform.forward;
            away.Normalize();
            Vector3 lateral = Vector3.Cross(Vector3.up, away).normalized;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < 7; i++)
            {
                Vector3 raw;
                if (i == 0)
                {
                    raw = center;
                }
                else
                {
                    float side = (i - 1) % 2 == 0 ? 1f : -1f;
                    float ring = 2.4f + ((i - 1) / 2) * 0.9f;
                    raw = center + lateral * side * ring;
                }

                if (!NavMesh.SamplePosition(raw, out NavMeshHit navHit, 2.2f, NavMesh.AllAreas))
                    continue;
                // Repositioning has to actually move him; otherwise the search keeps re-picking the
                // spot he is already standing on and he reads as rooted.
                if (HorizontalDistance(navHit.position, origin) < MinimumRepositionDistance)
                    continue;
                if (!NavMesh.CalculatePath(origin, navHit.position, NavMesh.AllAreas, _coverPath)
                    || _coverPath.status != NavMeshPathStatus.PathComplete)
                {
                    continue;
                }

                float pathLength = CalculatePathLength(_coverPath);
                if (pathLength > maximumPathLength)
                    continue;

                Vector3 bodyPoint = navHit.position + Vector3.up * 1.25f;
                bool bodyOccluded = IsWorldOccluded(bodyPoint, targetPoint);
                Vector3 peekPoint = bodyPoint + lateral * (i == 0 || (i - 1) % 2 == 0 ? 0.72f : -0.72f);
                bool peekClear = !IsWorldOccluded(peekPoint, targetPoint);
                float resultingDistance = Vector3.Distance(navHit.position, targetPoint);
                float bandPenalty = resultingDistance < MinimumEngagementDistance
                    ? (MinimumEngagementDistance - resultingDistance) * 3.5f
                    : resultingDistance > MaximumEngagementDistance
                        ? (resultingDistance - MaximumEngagementDistance) * 3.5f
                        : 0f;
                float score = (bodyOccluded ? 2.5f : 0f)
                    + (peekClear ? 3.5f : -4f)
                    - Mathf.Abs(resultingDistance - 8f) * 0.22f
                    - bandPenalty
                    - pathLength * 0.08f;
                if (score <= bestScore)
                    continue;
                bestScore = score;
                best = navHit.position;
            }

            return bestScore > -1f;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private static float CalculatePathLength(NavMeshPath path)
        {
            if (path == null || path.corners == null || path.corners.Length < 2)
                return 0f;
            float length = 0f;
            for (int i = 1; i < path.corners.Length; i++)
                length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            return length;
        }

        private bool IsWorldOccluded(Vector3 origin, Vector3 target)
        {
            Vector3 delta = target - origin;
            if (delta.sqrMagnitude < 0.01f)
                return false;
            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : ~0;
            return Physics.Raycast(origin, delta.normalized, delta.magnitude, mask, QueryTriggerInteraction.Ignore);
        }

        private void CancelCommittedAction()
        {
            _shotsRemaining = 0;
            _burstSize = 0;
            _aimSettleUntil = 0f;
            _grenadeReleaseAt = 0f;
            _reloadStartedAt = 0f;
            _magazineReleased = false;
            _soldier.PresentMagazineStateNetworked(visible: true);
        }

        private bool HasValidTarget()
        {
            return IsValidPlayer(_playerTarget) || IsValidEnemy(_enemyTarget);
        }

        private Vector3 GetCurrentAimPoint()
        {
            if (IsValidPlayer(_playerTarget))
                return _soldier.GetCombatAimPoint(_playerTarget);
            if (IsValidEnemy(_enemyTarget))
                return _enemyTarget.transform.position + Vector3.up * 1.1f;
            return _lastKnownPoint;
        }

        private void ClearTarget()
        {
            _playerTarget = null;
            _enemyTarget = null;
            _lastKnownPoint = Vector3.zero;
            _lastVisibleAt = float.NegativeInfinity;
            _targetStickyUntil = 0f;
            _aimSettleUntil = 0f;
            ResetAcquisitionRamp();
        }

        private static EnemyAI ResolveEnemy(Collider collider)
        {
            if (collider == null)
                return null;
            EnemyAICollisionDetect detect = collider.GetComponent<EnemyAICollisionDetect>();
            if (detect != null && detect.mainScript != null)
                return detect.mainScript;
            return collider.GetComponentInParent<EnemyAI>();
        }

        private static bool IsValidPlayer(PlayerControllerB player)
        {
            return player != null && player.isPlayerControlled && !player.isPlayerDead;
        }

        private bool IsValidEnemy(EnemyAI enemy)
        {
            return enemy != null
                && !enemy.isEnemyDead
                && enemy != _soldier
                && !(enemy is BlacksiteSoldierAI)
                && enemy.gameObject != null
                && enemy.gameObject.activeInHierarchy;
        }

        private BlacksiteWeaponState CurrentState => _soldier.WeaponSnapshot.State;
        private int Magazine => _soldier.WeaponSnapshot.Magazine;
        private int Grenades => _soldier.WeaponSnapshot.Grenades;

        private void SetState(BlacksiteWeaponState state)
        {
            BlacksiteWeaponSnapshot snapshot = _soldier.WeaponSnapshot;
            if (snapshot.State == state)
                return;
            snapshot.State = state;
            snapshot.Sequence++;
            _soldier.SetWeaponSnapshotServer(snapshot);
        }

        private void SetMagazine(int magazine)
        {
            BlacksiteWeaponSnapshot snapshot = _soldier.WeaponSnapshot;
            snapshot.Magazine = (byte)Mathf.Clamp(magazine, 0, MagazineCapacity);
            snapshot.Sequence++;
            _soldier.SetWeaponSnapshotServer(snapshot);
        }

        private void SetGrenades(int grenades)
        {
            BlacksiteWeaponSnapshot snapshot = _soldier.WeaponSnapshot;
            snapshot.Grenades = (byte)Mathf.Clamp(grenades, 0, StartingGrenades);
            snapshot.Sequence++;
            _soldier.SetWeaponSnapshotServer(snapshot);
        }

        private readonly struct ShotResolution
        {
            internal ShotResolution(
                Vector3 endPoint,
                BlacksiteShotImpactKind impactKind,
                PlayerControllerB player,
                EnemyAI enemy)
            {
                EndPoint = endPoint;
                ImpactKind = impactKind;
                Player = player;
                Enemy = enemy;
            }

            internal Vector3 EndPoint { get; }
            internal BlacksiteShotImpactKind ImpactKind { get; }
            internal PlayerControllerB Player { get; }
            internal EnemyAI Enemy { get; }
        }

        private sealed class RaycastHitDistanceComparer : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit x, RaycastHit y)
            {
                return x.distance.CompareTo(y.distance);
            }
        }
    }

    internal enum BlacksiteShotImpactKind : byte
    {
        None = 0,
        World = 1,
        Player = 2,
        Enemy = 3,
        FriendlySuppressed = 4
    }
}
