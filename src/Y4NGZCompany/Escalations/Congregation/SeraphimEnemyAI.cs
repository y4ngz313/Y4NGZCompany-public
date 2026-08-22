using System;
using System.Collections;
using System.Collections.Generic;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.Congregation
{
    public sealed class SeraphimEnemyAI : EnemyAI
    {
        private const int AnimAwakening = 0;
        private const int AnimIdle = 1;
        private const int AnimIdleFast = 2;
        private const int AnimAttackStart = 3;
        private const int AnimAttackLoop = 4;
        private const int AnimAttackEnd = 5;
        private const float AttackStartLeadSeconds = 0.55f;
        private const float AttackEndSettleSeconds = 0.85f;
        private const float ExecutionHoldSeconds = 3f;
        private const float ExecutionImpactLeadSeconds = 0.12f;
        // The routed kill lands on the victim's client, so isPlayerDead only becomes true on the
        // server one round trip later. Ignore a just-executed player for this long so the seraphim
        // never re-acquires a target it has already killed.
        private const float PendingExecutionSuppressSeconds = 4f;
        // One confirmation window per attempt; two attempts stay inside PendingExecutionSuppressSeconds
        // so the fallback always runs before the suppression lapses on its own.
        private const float ExecutionConfirmSeconds = 1.75f;
        private const float ExecutionLiftMeters = 8f;
        private const float CultistExecutionCooldownSeconds = 0.9f;
        private const float BeamWidth = 0.34f;
        private const float BeamPulseWidth = 0.12f;
        private const float HolyEffectLifetimeSeconds = 4.25f;
        private const float BloodEffectLifetimeSeconds = 5.5f;
        private const float VisualScaleMultiplier = 4f;
        private const float HoverHeightMultiplier = 1.15f;
        private const float FlyingChaseSpeed = 9.5f;
        private const float FlyingReturnSpeed = 4.5f;
        private const float IdleDriftRadius = 5.25f;
        private const float HoverBobMeters = 1.1f;
        private const float FlightGroundProbeHeight = 160f;
        private const float FlightGroundProbeDistance = 360f;
        private const int SeraphimHealth = 18;
        private const int ScanNodeLayer = 22;
        private const int BeamTargetKindPlayer = 0;
        private const int BeamTargetKindCultist = 1;
        private const string ScanGlitchCharacters = "?#%@$&/\\|[]{}01";

        private NavMeshAgent _agent;
        private Animator _animator;
        private AudioSource _voiceSource;
        private AudioSource _beamSource;
        private AudioSource _chantSource;
        private AudioSource _executionImpactSource;
        private LineRenderer _beamLine;
        private Material _beamMaterial;
        private Material _auraMaterial;
        private Transform _visibilityAuraRoot;
        private Transform _compositeVisualRoot;
        private Transform _supplementalVisualRoot;
        private Animator[] _visualAnimators = Array.Empty<Animator>();
        private ScanNodeProperties _scanNode;
        private Light _passiveLight;
        private Light _riseLight;
        private GameObject _riseEffectObject;
        private GameObject _beamImpactEffect;
        private GameObject _lastExplosionEffect;
        private GameObject _lastBloodEffect;
        private PlayerControllerB _targetPlayer;
        private CongregantAI _targetCultist;
        private Coroutine _attackRoutine;
        private Vector3 _ritualPoint;
        private Vector3 _riseStartPosition;
        private Vector3 _hoverBasePosition;
        private Quaternion _ritualRotation = Quaternion.identity;
        private double _riseStartNetworkTime;
        private float _scale = 3f;
        private float _hoverHeight = 20f;
        private float _riseDuration = 4.5f;
        private float _nextSearchTime;
        private float _nextAttackReadyTime;
        private float _nextVoiceTime;
        private float _nextScanGlitchTime;
        private float _hoverSeed;
        private string _lockedAnimationState = string.Empty;
        private bool _lockedAnimationLoops;
        private float _lockedAnimationStartedAt;
        private bool _rendererVisibilityPrepared;
        private bool _eyeMaterialRepairLogged;
        private bool _compositeVisualPrepared;
        private bool _supplementalVisualPrepared;
        private bool _collisionPrepared;
        private bool _deadHandled;
        private bool _runtimeComponentFailureLogged;
        private ulong _targetClientId;
        private int _playerKillSerial;
        private int _lastAppliedPlayerKillSerial;
        private ulong _pendingExecutionClientId;
        private bool _hasPendingExecution;
        private float _pendingExecutionExpiry;
        private ulong _beamTargetId;
        private int _beamTargetKind = BeamTargetKindPlayer;
        private bool _initialized;
        private bool _rising;
        private bool _beamActive;
        private bool _hasTargetClientId;

        internal static float ResolveVisualScale()
        {
            float configured = ContractsBootstrap.CultSeraphimScale != null ? ContractsBootstrap.CultSeraphimScale.Value : 3f;
            float baseScale = Mathf.Clamp(configured, 1f, 8f);
            return Mathf.Clamp(baseScale * VisualScaleMultiplier, 8f, 18f);
        }

        internal static float ResolveHoverHeight()
        {
            float configured = ContractsBootstrap.CultSeraphimHoverHeight != null ? ContractsBootstrap.CultSeraphimHoverHeight.Value : 20f;
            return Mathf.Clamp(configured * HoverHeightMultiplier, 9f, 90f);
        }

        private static float ResolveAcquisitionRange()
        {
            return Mathf.Max(20f, ContractsBootstrap.CultSeraphimBeamRange != null ? ContractsBootstrap.CultSeraphimBeamRange.Value : 170f);
        }

        private static float ResolveAttackRange()
        {
            float configured = ContractsBootstrap.CultSeraphimAttackRange != null ? ContractsBootstrap.CultSeraphimAttackRange.Value : 42f;
            return Mathf.Clamp(configured, 8f, Mathf.Min(42f, ResolveAcquisitionRange()));
        }

        private float ResolvePlayerAttackStartRange()
        {
            float configured = ResolveAttackRange();
            float visualReachPadding = Mathf.Clamp(_scale * 0.85f, 8f, 20f);
            return Mathf.Min(ResolveAcquisitionRange(), Mathf.Max(configured, Mathf.Min(64f, configured + visualReachPadding)));
        }

        private float ResolvePlayerAttackContinueRange()
        {
            float followThroughPadding = Mathf.Clamp(_scale * 0.45f, 6f, 14f);
            return Mathf.Min(ResolveAcquisitionRange(), ResolvePlayerAttackStartRange() + followThroughPadding);
        }

        internal void InitializeServer(Vector3 ritualPoint, Quaternion ritualRotation)
        {
            _ritualPoint = ritualPoint;
            _ritualRotation = ritualRotation;
            _scale = ResolveVisualScale();
            _hoverHeight = ResolveHoverHeight();
            _riseDuration = Mathf.Clamp(ContractsBootstrap.CultSeraphimRiseDurationSeconds.Value, 1f, 12f);
            _riseStartPosition = ritualPoint - Vector3.up * Mathf.Max(7f, _scale * 1.05f);
            _hoverBasePosition = ritualPoint + Vector3.up * _hoverHeight;
            _riseStartNetworkTime = GetNetworkTime();
            _hoverSeed = UnityEngine.Random.Range(0f, 100f);
            _targetPlayer = null;
            _targetCultist = null;
            targetPlayer = null;
            _targetClientId = 0UL;
            _hasTargetClientId = false;
            _beamTargetId = 0UL;
            _beamTargetKind = BeamTargetKindPlayer;
            _initialized = true;
            _rising = true;
            _deadHandled = false;
            enemyHP = SeraphimHealth;
            isEnemyDead = false;
            isOutside = true;
            ventAnimationFinished = true;
            transform.position = _riseStartPosition;
            transform.rotation = ritualRotation;
            transform.localScale = Vector3.one * _scale;
            EnsureRuntimeComponentsSafe();
            StopAgentMotion();
            PlayAnimationLocal(AnimAwakening);
            NetworkManager networkManager = NetworkManager.Singleton;
            if (networkManager == null || !networkManager.IsListening)
                PlayRiseEffectsLocal();
            _nextSearchTime = Time.time + 0.15f;
            _nextAttackReadyTime = Time.time + _riseDuration + 0.75f;
            _nextVoiceTime = Time.time + Mathf.Max(6f, ContractsBootstrap.CultSeraphimPeriodicVoiceSeconds.Value) * UnityEngine.Random.Range(0.65f, 1.05f);
        }

        internal void SyncInitialState()
        {
            if (!IsServerAuthority() || NetworkObject == null || !NetworkObject.IsSpawned || !_initialized)
                return;

            InitializeClientRpc(_ritualPoint, _ritualRotation, _scale, _hoverHeight, _riseDuration, _riseStartNetworkTime);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            EnsureRuntimeComponentsSafe();
        }

        public override void Start()
        {
            EnsureBehaviourStates();
            base.Start();
            EnsureRuntimeComponentsSafe();
            enemyHP = Mathf.Max(enemyHP, SeraphimHealth);
            isOutside = true;
            ventAnimationFinished = true;
        }

        public override void OnNetworkDespawn()
        {
            StopBeamLocal();
            if (_chantSource != null)
                _chantSource.Stop();
            if (_riseEffectObject != null)
            {
                Destroy(_riseEffectObject);
                _riseEffectObject = null;
            }
            base.OnNetworkDespawn();
        }

        public override void Update()
        {
            base.Update();
            EnsureRuntimeComponentsSafe();
            UpdateRiseVisual();
            UpdateBeamVisual();
            UpdateVisibilityAura();
            UpdateSeraphimLights();
            UpdateScanNodeGlitch();
            MaintainLockedAnimationState();

            if (isEnemyDead)
            {
                StopAgentMotion();
                return;
            }

            if (!IsServerAuthority() || !_initialized)
                return;

            UpdateServerMovement();
            UpdateServerTargeting();
            UpdateServerVoices();
        }

        public override void DoAIInterval()
        {
            base.DoAIInterval();
        }

        public override void OnCollideWithPlayer(Collider other)
        {
        }

        public override void HitEnemy(int force = 1, PlayerControllerB playerWhoHit = null, bool playHitSFX = false, int hitID = -1)
        {
            if (isEnemyDead)
                return;

            if (IsServerAuthority())
                PlayRandomVoiceNetworked();

            try
            {
                base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim base HitEnemy skipped: {e.Message}");
            }

            enemyHP -= Mathf.Max(1, force);
            if (enemyHP <= 0 && !isEnemyDead && (IsOwner || IsServerAuthority()))
                KillEnemyOnOwnerClient();
        }

        public override void KillEnemy(bool destroy = false)
        {
            if (isEnemyDead && _deadHandled)
                return;

            _deadHandled = true;
            StopAgentMotion();
            StopBeamLocal();
            if (_chantSource != null)
                _chantSource.Stop();

            try
            {
                SwitchToBehaviourState(3);
            }
            catch
            {
            }

            try
            {
                base.KillEnemy(destroy);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim base KillEnemy skipped: {e.Message}");
            }

            isEnemyDead = true;
            _attackRoutine = null;
            if (IsServerAuthority() && NetworkObject != null && NetworkObject.IsSpawned)
                PlayAnimationClientRpc(AnimAttackEnd);
            else
                PlayAnimationLocal(AnimAttackEnd);
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Cult] Seraphim enemy killed.");
        }

        private void UpdateRiseVisual()
        {
            if (!_initialized || !_rising)
                return;

            float progress = Mathf.Clamp01((float)(GetNetworkTime() - _riseStartNetworkTime) / Mathf.Max(0.1f, _riseDuration));
            float eased = progress * progress * (3f - 2f * progress);
            if (!IsServerAuthority())
            {
                if (progress >= 1f)
                    _rising = false;
                return;
            }

            transform.position = GetRisePosition(eased);
            transform.rotation = _ritualRotation;
            if (progress >= 1f)
            {
                _rising = false;
                StopAgentMotion();
                transform.position = GetRisePosition(1f);
                PlayAnimationClientRpc(UnityEngine.Random.value > 0.35f ? AnimIdleFast : AnimIdle);
            }
        }

        private Vector3 GetRisePosition(float easedProgress)
        {
            float y = Mathf.Lerp(_riseStartPosition.y, _hoverBasePosition.y, Mathf.Clamp01(easedProgress));
            return new Vector3(_ritualPoint.x, y, _ritualPoint.z);
        }

        private void UpdateServerMovement()
        {
            if (_rising)
                return;

            StopAgentMotion();
            if (_attackRoutine != null)
            {
                if (TryResolveCurrentTargetPoint(out Vector3 attackPoint))
                    FacePosition(attackPoint, 120f);
                return;
            }

            CongregantAI cultistTarget = ResolveCurrentCultistTarget();
            if (cultistTarget != null)
            {
                MoveFlyingToward(BuildTargetHoverPosition(GetCultistGroundPosition(cultistTarget)), FlyingChaseSpeed);
                FacePosition(GetCultistAimPoint(cultistTarget), 105f);
                return;
            }

            PlayerControllerB target = ResolveCurrentTarget();
            if (target != null)
            {
                MoveFlyingToward(BuildTargetHoverPosition(GetPlayerGroundPosition(target)), FlyingChaseSpeed);
                FacePosition(GetPlayerAimPoint(target), 105f);
                return;
            }

            MoveFlyingToward(BuildIdleHoverPosition(), FlyingReturnSpeed);
            float time = Time.time + _hoverSeed;
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                _ritualRotation * Quaternion.Euler(0f, Mathf.Sin(time * 0.12f) * 18f, 0f),
                30f * Time.deltaTime);
        }

        private void UpdateServerTargeting()
        {
            if (Time.time < _nextSearchTime)
                return;

            _nextSearchTime = Time.time + 0.35f;
            CongregantAI cultist = FindBestCultistTarget();
            _targetCultist = cultist;
            if (cultist != null)
            {
                _targetPlayer = null;
                targetPlayer = null;
                _targetClientId = 0UL;
                _hasTargetClientId = false;

                if (_rising || _attackRoutine != null || Time.time < _nextAttackReadyTime || !CanAttackCultist(cultist))
                    return;

                _attackRoutine = StartCoroutine(AttackCultistRoutine(cultist));
                return;
            }

            PlayerControllerB best = FindBestTarget();
            ulong previousTarget = _targetClientId;
            bool hadPreviousTarget = _hasTargetClientId;
            _targetPlayer = best;
            targetPlayer = best;
            _targetClientId = best != null ? best.actualClientId : 0UL;
            _hasTargetClientId = best != null;

            if (best != null && (!hadPreviousTarget || _targetClientId != previousTarget))
                PlayRandomVoiceNetworked();

            if (_rising || _attackRoutine != null || Time.time < _nextAttackReadyTime || best == null)
                return;

            if (!CanAttackTarget(best))
                return;

            _attackRoutine = StartCoroutine(AttackPlayerRoutine(best));
        }

        private void UpdateServerVoices()
        {
            if (Time.time < _nextVoiceTime)
                return;

            PlayRandomVoiceNetworked();
            float cadence = Mathf.Max(6f, ContractsBootstrap.CultSeraphimPeriodicVoiceSeconds.Value);
            _nextVoiceTime = Time.time + UnityEngine.Random.Range(cadence * 0.85f, cadence * 1.25f);
        }

        private IEnumerator AttackPlayerRoutine(PlayerControllerB target)
        {
            if (!CanAttackTarget(target))
            {
                _attackRoutine = null;
                yield break;
            }

            StopAgentMotion();
            _targetPlayer = target;
            _targetClientId = target.actualClientId;
            _hasTargetClientId = true;
            FacePosition(GetPlayerAimPoint(target), 1000f);
            PlayRandomVoiceNetworked();
            PlayAnimationClientRpc(AnimAttackStart);
            PlayBeamCueClientRpc(GetPlayerAimPoint(target));

            yield return new WaitForSeconds(AttackStartLeadSeconds);

            if (!CanContinueAttackTarget(target))
            {
                PlayAnimationClientRpc(AnimAttackEnd);
                _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value * 0.5f);
                _attackRoutine = null;
                yield break;
            }

            float beamDuration = ExecutionHoldSeconds;
            PlayAnimationClientRpc(AnimAttackLoop);
            BeginBeamClientRpc(BeamTargetKindPlayer, target.actualClientId, beamDuration);

            float beamElapsed = 0f;
            while (beamElapsed < beamDuration)
            {
                if (!CanContinueAttackTarget(target))
                {
                    EndBeamClientRpc();
                    PlayAnimationClientRpc(AnimAttackEnd);
                    _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value * 0.5f);
                    _attackRoutine = null;
                    yield break;
                }

                beamElapsed += Time.deltaTime;
                yield return null;
            }

            if (!CanContinueAttackTarget(target))
            {
                EndBeamClientRpc();
                PlayAnimationClientRpc(AnimAttackEnd);
                _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value * 0.5f);
                _attackRoutine = null;
                yield break;
            }

            Vector3 impact = GetPlayerAimPoint(target);
            PlayExecutionImpactClientRpc(impact);
            yield return new WaitForSeconds(ExecutionImpactLeadSeconds);

            if (!CanContinueAttackTarget(target))
            {
                EndBeamClientRpc();
                PlayAnimationClientRpc(AnimAttackEnd);
                _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value * 0.5f);
                _attackRoutine = null;
                yield break;
            }

            ExplodeBeamClientRpc(BeamTargetKindPlayer, target.actualClientId, impact);
            EndBeamClientRpc();
            KillTarget(target);
            PlayRandomVoiceNetworked();
            PlayAnimationClientRpc(AnimAttackEnd);

            yield return new WaitForSeconds(AttackEndSettleSeconds);

            PlayAnimationClientRpc(UnityEngine.Random.value > 0.35f ? AnimIdleFast : AnimIdle);
            _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value);
            _attackRoutine = null;
        }

        private IEnumerator AttackCultistRoutine(CongregantAI target)
        {
            if (!CanAttackCultist(target))
            {
                _attackRoutine = null;
                yield break;
            }

            StopAgentMotion();
            _targetCultist = target;
            target.BeginSeraphimExecutionServer();
            FacePosition(GetCultistAimPoint(target), 1000f);
            PlayRandomVoiceNetworked();
            PlayAnimationClientRpc(AnimAttackStart);
            PlayBeamCueClientRpc(GetCultistAimPoint(target));

            yield return new WaitForSeconds(AttackStartLeadSeconds);

            if (!CanAttackCultist(target))
            {
                PlayAnimationClientRpc(AnimAttackEnd);
                _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value * 0.5f);
                _attackRoutine = null;
                yield break;
            }

            ulong networkId = GetNetworkObjectId(target);
            Vector3 liftStart = target.transform.position;
            float beamDuration = ExecutionHoldSeconds;
            PlayAnimationClientRpc(AnimAttackLoop);
            BeginBeamClientRpc(BeamTargetKindCultist, networkId, beamDuration);

            float beamElapsed = 0f;
            while (beamElapsed < beamDuration)
            {
                if (!IsCultistTargetValid(target))
                {
                    EndBeamClientRpc();
                    PlayAnimationClientRpc(AnimAttackEnd);
                    _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value * 0.5f);
                    _attackRoutine = null;
                    yield break;
                }

                float progress = Mathf.Clamp01(beamElapsed / beamDuration);
                target.SetSeraphimExecutionPositionServer(liftStart + Vector3.up * (ExecutionLiftMeters * progress));
                FacePosition(GetCultistAimPoint(target), 240f);
                beamElapsed += Time.deltaTime;
                yield return null;
            }

            if (!IsCultistTargetValid(target))
            {
                EndBeamClientRpc();
                PlayAnimationClientRpc(AnimAttackEnd);
                _nextAttackReadyTime = Time.time + Mathf.Max(2f, ContractsBootstrap.CultSeraphimAttackCooldownSeconds.Value * 0.5f);
                _attackRoutine = null;
                yield break;
            }

            target.SetSeraphimExecutionPositionServer(liftStart + Vector3.up * ExecutionLiftMeters);
            Vector3 impact = GetCultistAimPoint(target);
            PlayExecutionImpactClientRpc(impact);
            yield return new WaitForSeconds(ExecutionImpactLeadSeconds);

            if (!IsCultistTargetValid(target))
            {
                EndBeamClientRpc();
                PlayAnimationClientRpc(AnimAttackEnd);
                _nextAttackReadyTime = Time.time + Mathf.Max(0.5f, CultistExecutionCooldownSeconds);
                _attackRoutine = null;
                yield break;
            }

            ExplodeBeamClientRpc(BeamTargetKindCultist, networkId, impact);
            EndBeamClientRpc();
            KillCultistTarget(target);
            PlayRandomVoiceNetworked();
            PlayAnimationClientRpc(AnimAttackEnd);

            yield return new WaitForSeconds(AttackEndSettleSeconds);

            PlayAnimationClientRpc(UnityEngine.Random.value > 0.35f ? AnimIdleFast : AnimIdle);
            _nextAttackReadyTime = Time.time + Mathf.Max(0.5f, CultistExecutionCooldownSeconds);
            _targetCultist = null;
            _attackRoutine = null;
        }

        private PlayerControllerB FindBestTarget()
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
                return null;

            PlayerControllerB best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (!IsTargetValid(player))
                    continue;

                float distance = HorizontalDistance(transform.position, player.transform.position);
                float score = distance;
                if (player.isInHangarShipRoom)
                    score += 45f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = player;
                }
            }

            return best;
        }

        private CongregantAI FindBestCultistTarget()
        {
            if (!CongregationEscalationState.TryGetNextSeraphimCultistTarget(out CongregantAI cultist))
                return null;
            return IsCultistTargetValid(cultist) ? cultist : null;
        }

        private CongregantAI ResolveCurrentCultistTarget()
        {
            if (IsCultistTargetValid(_targetCultist))
                return _targetCultist;

            CongregantAI best = FindBestCultistTarget();
            _targetCultist = best;
            return best;
        }

        private bool IsCultistTargetValid(CongregantAI cultist)
        {
            return cultist != null
                && !cultist.isEnemyDead
                && cultist.gameObject != null;
        }

        private bool CanAttackCultist(CongregantAI cultist)
        {
            return IsCultistTargetValid(cultist)
                && HorizontalDistance(transform.position, cultist.transform.position) <= ResolveAttackRange();
        }

        private bool TryResolveCurrentTargetPoint(out Vector3 point)
        {
            CongregantAI cultist = ResolveCurrentCultistTarget();
            if (cultist != null)
            {
                point = GetCultistAimPoint(cultist);
                return true;
            }

            PlayerControllerB player = ResolveCurrentTarget();
            if (player != null)
            {
                point = GetPlayerAimPoint(player);
                return true;
            }

            point = Vector3.zero;
            return false;
        }

        private PlayerControllerB ResolveCurrentTarget()
        {
            if (IsTargetValid(_targetPlayer))
                return _targetPlayer;

            if (!_hasTargetClientId)
                return null;

            PlayerControllerB byId = FindPlayerByClientId(_targetClientId);
            if (IsTargetValid(byId))
            {
                _targetPlayer = byId;
                return byId;
            }

            return null;
        }

        private bool IsTargetValid(PlayerControllerB player)
        {
            if (player == null || !player.isPlayerControlled || player.isPlayerDead)
                return false;
            if (IsExecutionPending(player))
                return false;
            if (player.isInsideFactory)
                return false;

            return true;
        }

        private bool IsExecutionPending(PlayerControllerB player)
        {
            if (!_hasPendingExecution || player == null)
                return false;

            if (Time.time >= _pendingExecutionExpiry)
            {
                _hasPendingExecution = false;
                return false;
            }

            return player.actualClientId == _pendingExecutionClientId;
        }

        private bool CanAttackTarget(PlayerControllerB player)
        {
            if (!IsTargetValid(player))
                return false;

            return HorizontalDistance(transform.position, player.transform.position) <= ResolvePlayerAttackStartRange();
        }

        private bool CanContinueAttackTarget(PlayerControllerB player)
        {
            if (!IsTargetValid(player))
                return false;

            return HorizontalDistance(transform.position, player.transform.position) <= ResolvePlayerAttackContinueRange();
        }

        private Vector3 BuildTargetHoverPosition(Vector3 targetGround)
        {
            Vector3 currentGround = transform.position;
            currentGround.y = targetGround.y;

            Vector3 awayFromTarget = currentGround - targetGround;
            awayFromTarget.y = 0f;
            if (awayFromTarget.sqrMagnitude < 0.01f)
            {
                awayFromTarget = -transform.forward;
                awayFromTarget.y = 0f;
            }

            float attackRange = ResolveAttackRange();
            float standOff = Mathf.Clamp(
                attackRange * 0.42f,
                Mathf.Min(6f, attackRange * 0.35f),
                Mathf.Max(6f, attackRange * 0.6f));
            Vector3 desired = targetGround + awayFromTarget.normalized * standOff;
            desired.y = targetGround.y + _hoverHeight + GetHoverBob();
            return ApplyFlightClearance(desired);
        }

        private Vector3 BuildIdleHoverPosition()
        {
            float time = Time.time + _hoverSeed;
            Vector3 drift = new Vector3(
                Mathf.Sin(time * 0.18f) * IdleDriftRadius,
                0f,
                Mathf.Cos(time * 0.16f) * IdleDriftRadius);
            Vector3 desired = _ritualPoint + drift;
            desired.y = _ritualPoint.y + _hoverHeight + GetHoverBob();
            return ApplyFlightClearance(desired);
        }

        private void MoveFlyingToward(Vector3 desired, float speed)
        {
            desired = ApplyFlightClearance(desired);
            float step = Mathf.Max(0.1f, speed) * Time.deltaTime;
            Vector3 next = Vector3.MoveTowards(transform.position, desired, step);
            transform.position = ApplyFlightClearance(next);
        }

        private Vector3 ApplyFlightClearance(Vector3 position)
        {
            if (TrySampleGroundHeight(position, out float groundY))
                position.y = Mathf.Max(position.y, groundY + ResolveTerrainClearance());
            return position;
        }

        private float ResolveTerrainClearance()
        {
            return Mathf.Clamp(Mathf.Max(_hoverHeight, _scale * 2.05f), 14f, 55f);
        }

        private static bool TrySampleGroundHeight(Vector3 position, out float groundY)
        {
            Vector3 origin = position + Vector3.up * FlightGroundProbeHeight;
            int mask = BuildGroundProbeMask();
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, FlightGroundProbeDistance, mask, QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y;
                return true;
            }

            groundY = 0f;
            return false;
        }

        private static int BuildGroundProbeMask()
        {
            int mask = ~0;
            ExcludeLayer(ref mask, "Enemies");
            ExcludeLayer(ref mask, "Player");
            ExcludeLayer(ref mask, "ScanNode");
            ExcludeLayer(ref mask, "Ignore Raycast");
            return mask;
        }

        private static void ExcludeLayer(ref int mask, string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0)
                mask &= ~(1 << layer);
        }

        private float GetHoverBob()
        {
            return Mathf.Sin((Time.time + _hoverSeed) * 0.31f) * HoverBobMeters;
        }

        private void StopAgentMotion()
        {
            if (_agent == null || !_agent.enabled)
                return;

            try
            {
                if (_agent.isOnNavMesh)
                    _agent.ResetPath();
                _agent.isStopped = true;
                _agent.enabled = false;
            }
            catch
            {
            }
        }

        private static Vector3 GetPlayerGroundPosition(PlayerControllerB player)
        {
            return player != null ? player.transform.position : Vector3.zero;
        }

        private static Vector3 GetCultistGroundPosition(CongregantAI cultist)
        {
            return cultist != null ? cultist.transform.position : Vector3.zero;
        }

        private static Vector3 GetCultistAimPoint(CongregantAI cultist)
        {
            return cultist != null ? cultist.transform.position + Vector3.up * 1.35f : Vector3.zero;
        }

        private static ulong GetNetworkObjectId(NetworkBehaviour behaviour)
        {
            return behaviour != null && behaviour.NetworkObject != null ? behaviour.NetworkObject.NetworkObjectId : 0UL;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void KillTarget(PlayerControllerB target)
        {
            if (target == null || target.isPlayerDead)
                return;

            // The death force is rolled once on the authority so every machine agrees on the ragdoll.
            Vector3 bodyVelocity = Vector3.up * 24f + UnityEngine.Random.insideUnitSphere * 6f;
            Vector3 positionOffset = Vector3.up * 1.2f;

            // PlayerControllerB.KillPlayer only runs for the victim's owner (it is gated on IsOwner),
            // so the server announces the execution and the owning client performs the vanilla kill.
            if (NetworkObject == null || !NetworkObject.IsSpawned || !IsServerAuthority())
            {
                if (target.IsOwner)
                    ExecutePlayerLocal(target, bodyVelocity, positionOffset);
                return;
            }

            // The kill now completes on the victim's machine, so the server cannot observe
            // isPlayerDead this frame. Suppress re-targeting until the death replicates back.
            _pendingExecutionClientId = target.actualClientId;
            _hasPendingExecution = true;
            _pendingExecutionExpiry = Time.time + PendingExecutionSuppressSeconds;

            ExecutePlayerClientRpc(
                target.actualClientId,
                bodyVelocity,
                positionOffset,
                ++_playerKillSerial);

            // The routed kill only takes effect on the victim's owner, so nothing applies it if that
            // owner lags out or leaves between this decision and the RPC landing — while the execution
            // VFX have already played on every client. Watch the replicated death flag through to a
            // server-visible outcome instead of assuming it (issue #439).
            StartCoroutine(ConfirmExecutionKill(target, target.actualClientId, bodyVelocity, positionOffset));
        }

        // #419 keeps the kill on the victim's machine so vanilla KillPlayer runs where it is allowed
        // to; this only supervises that decision. A plain delivery miss re-issues the RPC once. If the
        // owner left the session the sequence is aborted rather than completed, because vanilla
        // OnPlayerDC already takes that player out of the round (isPlayerControlled=false,
        // isPlayerDead=false, livingPlayers--, items dropped, body teleported to notSpawnedPosition)
        // — a late kill there would decrement livingPlayers a second time and can falsely trip
        // allPlayersDead/ShipLeaveAutomatically.
        private IEnumerator ConfirmExecutionKill(PlayerControllerB victim, ulong victimClientId, Vector3 bodyVelocity, Vector3 positionOffset)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                float deadline = Time.time + ExecutionConfirmSeconds;
                while (Time.time < deadline)
                {
                    if (victim == null)
                    {
                        ClearPendingExecution(victimClientId);
                        yield break;
                    }

                    if (victim.isPlayerDead)
                    {
                        ClearPendingExecution(victimClientId);
                        yield break;
                    }

                    if (!IsExecutionOwnerPresent(victim, victimClientId))
                    {
                        AbortExecution(victimClientId, "victim owner left the session");
                        yield break;
                    }

                    yield return null;
                }

                if (attempt != 0)
                    continue;

                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Cult] Seraphim execution unconfirmed for client {victimClientId} after {ExecutionConfirmSeconds:F2}s; re-issuing the kill.");
                if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                    ExecutePlayerClientRpc(victimClientId, bodyVelocity, positionOffset, ++_playerKillSerial);
            }

            // Still unconfirmed. If ownership already reverted to this machine the owner-gated vanilla
            // path can run right here; otherwise abandon the execution so the seraphim re-acquires a
            // living target instead of leaving it executed-but-alive.
            if (victim != null && !victim.isPlayerDead && victim.isPlayerControlled && victim.IsOwner)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Cult] Seraphim execution still unconfirmed for client {victimClientId}; completing it locally as the current owner.");
                ExecutePlayerLocal(victim, bodyVelocity, positionOffset);
                ClearPendingExecution(victimClientId);
                yield break;
            }

            AbortExecution(victimClientId, "kill never confirmed");
        }

        private static bool IsExecutionOwnerPresent(PlayerControllerB victim, ulong victimClientId)
        {
            if (victim == null)
                return false;
            if (victim.isPlayerDead)
                return true;

            // Vanilla OnPlayerDC flips these before it removes ownership, so they are the earliest
            // server-visible signal that no machine will ever run the routed kill.
            if (!victim.isPlayerControlled || victim.disconnectedMidGame)
                return false;

            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening || !manager.IsServer)
                return true;

            return victimClientId == manager.LocalClientId || manager.ConnectedClients.ContainsKey(victimClientId);
        }

        private void AbortExecution(ulong victimClientId, string reason)
        {
            ClearPendingExecution(victimClientId);
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                ClearExecutionEffectsClientRpc();
            else
                ClearExecutionEffectsLocal();

            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts.Cult] Seraphim execution aborted for client {victimClientId} ({reason}); cleared execution effects and released the target lock.");
        }

        private void ClearPendingExecution(ulong victimClientId)
        {
            if (_hasPendingExecution && _pendingExecutionClientId == victimClientId)
                _hasPendingExecution = false;
        }

        private void ClearExecutionEffectsLocal()
        {
            StopBeamLocal();
            if (_lastExplosionEffect != null)
            {
                Destroy(_lastExplosionEffect);
                _lastExplosionEffect = null;
            }

            if (_lastBloodEffect != null)
            {
                Destroy(_lastBloodEffect);
                _lastBloodEffect = null;
            }
        }

        [ClientRpc]
        private void ExecutePlayerClientRpc(ulong victimClientId, Vector3 bodyVelocity, Vector3 positionOffset, int serial)
        {
            if (serial <= _lastAppliedPlayerKillSerial)
                return;
            _lastAppliedPlayerKillSerial = serial;

            PlayerControllerB victim = FindPlayerByClientId(victimClientId);
            if (victim == null || victim.isPlayerDead || !victim.IsOwner)
                return;

            ExecutePlayerLocal(victim, bodyVelocity, positionOffset);
        }

        private static void ExecutePlayerLocal(PlayerControllerB victim, Vector3 bodyVelocity, Vector3 positionOffset)
        {
            try
            {
                victim.KillPlayer(bodyVelocity, true, CauseOfDeath.Blast, 0, positionOffset);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim KillPlayer skipped, falling back to blast damage: {e.Message}");
                try
                {
                    victim.DamagePlayer(500, hasDamageSFX: true, callRPC: true, CauseOfDeath.Blast);
                }
                catch (Exception damageError)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim blast damage skipped: {damageError.Message}");
                }
            }
        }

        private void KillCultistTarget(CongregantAI target)
        {
            if (target == null || target.isEnemyDead)
                return;

            NetworkObject networkObject = target.NetworkObject;
            GameObject targetObject = target.gameObject;
            try
            {
                target.KillEnemy(destroy: false);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim cultist execution skipped: {e.Message}");
            }

            HideExecutedCultist(targetObject);
            try
            {
                if (networkObject != null && networkObject.IsSpawned)
                    networkObject.Despawn(destroy: true);
                else if (targetObject != null)
                    Destroy(targetObject);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim cultist despawn skipped: {e.Message}");
                if (targetObject != null)
                    Destroy(targetObject);
            }
        }

        private static void HideExecutedCultist(GameObject targetObject)
        {
            if (targetObject == null)
                return;

            foreach (Renderer renderer in targetObject.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null)
                    renderer.enabled = false;
            }

            foreach (Collider collider in targetObject.GetComponentsInChildren<Collider>(true))
            {
                if (collider != null)
                    collider.enabled = false;
            }
        }

        private void EnsureRuntimeComponentsSafe()
        {
            try
            {
                EnsureRuntimeComponents();
            }
            catch (Exception e)
            {
                if (_runtimeComponentFailureLogged)
                    return;

                _runtimeComponentFailureLogged = true;
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Cult] Seraphim runtime component setup failed; summon AI will continue without blocking on visuals: {e}");
            }
        }

        private void EnsureRuntimeComponents()
        {
            EnsureBehaviourStates();
            if (enemyType == null && ContractAssetLoader.SeraphimEnemyType != null)
                enemyType = ContractAssetLoader.SeraphimEnemyType;

            if (_agent == null)
            {
                _agent = GetComponent<NavMeshAgent>();
                if (_agent != null)
                {
                    agent = _agent;
                    _agent.updateRotation = false;
                    _agent.baseOffset = Mathf.Max(0f, _hoverHeight);
                }
            }

            EnsureCompositeVisual();

            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>(true);
                if (_animator != null)
                {
                    if (_animator.runtimeAnimatorController == null && ContractAssetLoader.SeraphimController != null)
                        _animator.runtimeAnimatorController = ContractAssetLoader.SeraphimController;
                    _animator.applyRootMotion = false;
                    _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
            }
            if (creatureAnimator == null)
                creatureAnimator = _animator;

            EnsureRendererVisibility();
            EnsureVisibilityAura();
            EnsureScanNode();
            EnsureFlightCollisionMode();
            EnsureSeraphimLights();

            if (_voiceSource == null)
                _voiceSource = EnsureAudioSource("SeraphimVoiceSource", new Vector3(0f, 2.5f, 0f), spatialBlend: 1f, volume: 0.92f, minDistance: 18f, maxDistance: 170f, priority: 68);

            if (_beamSource == null)
                _beamSource = EnsureAudioSource("SeraphimBeamSource", new Vector3(0f, 2.5f, 0f), spatialBlend: 1f, volume: 0.88f, minDistance: 16f, maxDistance: 150f, priority: 66);

            if (_chantSource == null)
                _chantSource = EnsureAudioSource("SeraphimGlobalChantSource", Vector3.zero, spatialBlend: 0f, volume: 0.92f, minDistance: 1f, maxDistance: 500f, priority: 42);

            if (_executionImpactSource == null)
                _executionImpactSource = EnsureAudioSource("SeraphimExecutionImpactSource", new Vector3(0f, 2.5f, 0f), spatialBlend: 1f, volume: 1f, minDistance: 14f, maxDistance: 170f, priority: 58);

            if (creatureVoice == null)
                creatureVoice = _voiceSource;
            if (creatureSFX == null)
                creatureSFX = _beamSource;
        }

        private void EnsureCompositeVisual()
        {
            if (_compositeVisualPrepared)
                return;

            Animator[] existingAnimators = GetComponentsInChildren<Animator>(true);
            Renderer[] existingRenderers = GetModelRenderers(transform);
            if (existingAnimators.Length > 0 && existingRenderers.Length > 0)
            {
                EnsureVisualHierarchyActive(existingRenderers, existingAnimators);
                _compositeVisualPrepared = true;
                _supplementalVisualPrepared = true;
                _supplementalVisualRoot = null;
                _visualAnimators = existingAnimators;
                ConfigureVisualAnimators(_visualAnimators);
                _animator = _visualAnimators.Length > 0 ? _visualAnimators[0] : existingAnimators[0];
                creatureAnimator = _animator;
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Using animated Seraphim fullmesh visual without duplicate supplemental parts; baseRenderers={existingRenderers.Length}, animators={_visualAnimators.Length}.");
                return;
            }

            GameObject[] partPrefabs =
            {
                ContractAssetLoader.SeraphimFeathersPartPrefab,
                ContractAssetLoader.SeraphimFirstRingPartPrefab,
                ContractAssetLoader.SeraphimSecondRingPartPrefab,
                ContractAssetLoader.SeraphimThirdRingPartPrefab,
                ContractAssetLoader.SeraphimEyePartPrefab,
            };

            bool hasAnyPart = false;
            for (int i = 0; i < partPrefabs.Length; i++)
            {
                if (partPrefabs[i] != null)
                {
                    hasAnyPart = true;
                    break;
                }
            }

            if (!hasAnyPart)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Cult] Seraphim composite visual parts are not loaded yet; will retry before showing the enemy.");
                return;
            }

            _compositeVisualPrepared = true;

            GameObject visualRoot = new GameObject("SeraphimCompositeOphanimVisual");
            visualRoot.transform.SetParent(transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;
            visualRoot.transform.localScale = Vector3.one;
            _compositeVisualRoot = visualRoot.transform;

            int createdParts = 0;
            for (int i = 0; i < partPrefabs.Length; i++)
            {
                GameObject partPrefab = partPrefabs[i];
                if (partPrefab == null)
                    continue;

                GameObject part = Instantiate(partPrefab, _compositeVisualRoot);
                part.name = "SeraphimVisual_" + partPrefab.name;
                part.transform.localPosition = Vector3.zero;
                part.transform.localRotation = Quaternion.identity;
                part.transform.localScale = Vector3.one;
                SetActiveRecursively(part, true);
                SetLayerRecursively(part, gameObject.layer);
                createdParts++;
            }

            _visualAnimators = _compositeVisualRoot.GetComponentsInChildren<Animator>(true);
            ConfigureVisualAnimators(_visualAnimators);

            if (_visualAnimators.Length > 0)
            {
                _animator = _visualAnimators[0];
                creatureAnimator = _animator;
            }

            Renderer[] compositeRenderers = _compositeVisualRoot.GetComponentsInChildren<Renderer>(true);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Built Seraphim composite visual from {createdParts} Ophanim part prefabs; renderers={compositeRenderers.Length}, animators={_visualAnimators.Length}.");
        }

        private void EnsureSupplementalVisualParts()
        {
            if (_supplementalVisualPrepared)
                return;

            GameObject[] partPrefabs =
            {
                ContractAssetLoader.SeraphimFeathersPartPrefab,
                ContractAssetLoader.SeraphimFirstRingPartPrefab,
                ContractAssetLoader.SeraphimSecondRingPartPrefab,
                ContractAssetLoader.SeraphimThirdRingPartPrefab,
                ContractAssetLoader.SeraphimEyePartPrefab,
            };

            bool hasAnyPart = false;
            for (int i = 0; i < partPrefabs.Length; i++)
            {
                if (partPrefabs[i] != null)
                {
                    hasAnyPart = true;
                    break;
                }
            }

            _supplementalVisualPrepared = true;
            if (!hasAnyPart)
                return;

            Transform existing = transform.Find("SeraphimSupplementalOphanimParts");
            GameObject visualRoot = existing != null ? existing.gameObject : new GameObject("SeraphimSupplementalOphanimParts");
            visualRoot.transform.SetParent(transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;
            visualRoot.transform.localScale = Vector3.one * 1.012f;
            _supplementalVisualRoot = visualRoot.transform;

            if (_supplementalVisualRoot.childCount == 0)
            {
                for (int i = 0; i < partPrefabs.Length; i++)
                {
                    GameObject partPrefab = partPrefabs[i];
                    if (partPrefab == null)
                        continue;

                    GameObject part = Instantiate(partPrefab, _supplementalVisualRoot);
                    part.name = "SeraphimSupplement_" + partPrefab.name;
                    part.transform.localPosition = Vector3.zero;
                    part.transform.localRotation = Quaternion.identity;
                    part.transform.localScale = Vector3.one;
                    SetActiveRecursively(part, true);
                    SetLayerRecursively(part, gameObject.layer);
                }
            }

            ConfigureVisualAnimators(_supplementalVisualRoot.GetComponentsInChildren<Animator>(true));
        }

        private static Animator[] MergeAnimators(Animator[] primary, Animator[] secondary)
        {
            var merged = new List<Animator>();
            AddUniqueAnimators(merged, primary);
            AddUniqueAnimators(merged, secondary);
            return merged.ToArray();
        }

        private static void AddUniqueAnimators(List<Animator> target, Animator[] animators)
        {
            if (target == null || animators == null)
                return;

            for (int i = 0; i < animators.Length; i++)
            {
                Animator animator = animators[i];
                if (animator == null || target.Contains(animator))
                    continue;
                target.Add(animator);
            }
        }

        private static Renderer[] GetModelRenderers(Transform root)
        {
            if (root == null)
                return Array.Empty<Renderer>();

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
                return Array.Empty<Renderer>();

            int count = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.GetComponentInParent<ScanNodeProperties>() != null)
                    continue;
                if (renderer is LineRenderer || renderer is ParticleSystemRenderer)
                    continue;
                count++;
            }

            if (count == renderers.Length)
                return renderers;

            Renderer[] filtered = new Renderer[count];
            int index = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.GetComponentInParent<ScanNodeProperties>() != null)
                    continue;
                if (renderer is LineRenderer || renderer is ParticleSystemRenderer)
                    continue;
                filtered[index++] = renderer;
            }

            return filtered;
        }

        private void ConfigureVisualAnimators(Animator[] animators)
        {
            if (animators == null)
                return;

            for (int i = 0; i < animators.Length; i++)
            {
                Animator animator = animators[i];
                if (animator == null)
                    continue;

                animator.enabled = true;
                if (animator.runtimeAnimatorController == null && ContractAssetLoader.SeraphimController != null)
                    animator.runtimeAnimatorController = ContractAssetLoader.SeraphimController;
                ConfigureLoopingSeraphimAnimationClips(animator.runtimeAnimatorController);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.updateMode = AnimatorUpdateMode.Normal;

                try
                {
                    animator.Rebind();
                    animator.Update(0f);
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim animator rebind skipped: {e.Message}");
                }
            }
        }

        private void EnsureBehaviourStates()
        {
            if (enemyBehaviourStates != null && enemyBehaviourStates.Length >= 4)
                return;

            enemyBehaviourStates = new[]
            {
                new EnemyBehaviourState { name = "Rising", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Chasing", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Attacking", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Dead", IsAnimTrigger = false, parameterString = string.Empty },
            };
        }

        private AudioSource EnsureAudioSource(string childName, Vector3 localPosition, float spatialBlend, float volume, float minDistance, float maxDistance, int priority)
        {
            Transform child = transform.Find(childName);
            GameObject obj;
            if (child == null)
            {
                obj = new GameObject(childName);
                obj.transform.SetParent(transform, false);
                obj.transform.localPosition = localPosition;
            }
            else
            {
                obj = child.gameObject;
            }

            var source = obj.GetComponent<AudioSource>();
            if (source == null)
                source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatialBlend;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = volume;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.priority = priority;
            source.loop = false;
            return source;
        }

        private void EnsureSeraphimLights()
        {
            if (_passiveLight == null)
            {
                _passiveLight = EnsurePointLight(
                    "SeraphimPassiveLight",
                    Vector3.zero,
                    new Color(1f, 0.88f, 0.58f, 1f),
                    48f,
                    3.2f);
            }

            if (_riseLight == null)
            {
                _riseLight = EnsurePointLight(
                    "SeraphimRisingLight",
                    Vector3.down * 0.15f,
                    new Color(0.92f, 0.98f, 1f, 1f),
                    64f,
                    0f);
            }
        }

        private Light EnsurePointLight(string childName, Vector3 localPosition, Color color, float range, float intensity)
        {
            Transform child = transform.Find(childName);
            GameObject obj;
            if (child == null)
            {
                obj = new GameObject(childName);
                obj.transform.SetParent(transform, false);
                obj.transform.localPosition = localPosition;
            }
            else
            {
                obj = child.gameObject;
            }

            Light light = obj.GetComponent<Light>();
            if (light == null)
                light = obj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.enabled = true;
            return light;
        }

        private void UpdateSeraphimLights()
        {
            if (_passiveLight == null && _riseLight == null)
                return;

            bool active = !isEnemyDead && gameObject.activeInHierarchy;
            float pulse = Mathf.Sin((Time.time + _hoverSeed) * 2.1f) * 0.35f;
            if (_passiveLight != null)
            {
                _passiveLight.enabled = active;
                _passiveLight.intensity = active
                    ? (_rising ? 5.4f : _beamActive ? 4.8f : 2.7f) + pulse
                    : 0f;
                _passiveLight.range = _rising ? 58f : 42f;
            }

            if (_riseLight != null)
            {
                _riseLight.enabled = active && _rising;
                _riseLight.intensity = active && _rising
                    ? 8.5f + Mathf.Abs(Mathf.Sin((Time.time + _hoverSeed) * 4.8f)) * 3.5f
                    : 0f;
                _riseLight.range = 66f + Mathf.Abs(Mathf.Sin(Time.time * 3.2f)) * 12f;
            }
        }

        private void EnsureRendererVisibility()
        {
            if (_rendererVisibilityPrepared)
                return;

            int preparedRenderers = 0;
            int preparedMaterials = 0;
            int preparedEyeSlots = 0;
            string firstEyeShader = null;
            string firstTintedShader = null;
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || renderer.GetComponentInParent<ScanNodeProperties>() != null)
                    continue;

                if (_compositeVisualRoot != null && !renderer.transform.IsChildOf(_compositeVisualRoot))
                {
                    renderer.enabled = false;
                    continue;
                }

                SetActiveUpToRoot(renderer.transform, transform);
                renderer.enabled = true;
                renderer.forceRenderingOff = false;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.allowOcclusionWhenDynamic = false;

                if (renderer is SkinnedMeshRenderer skinned)
                {
                    skinned.updateWhenOffscreen = true;
                    skinned.localBounds = new Bounds(Vector3.zero, Vector3.one * 240f);
                }
                else
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.mesh != null)
                        filter.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 240f);
                }

                Material[] materials = renderer.materials;
                if (materials == null || materials.Length == 0)
                {
                    Material fallbackMaterial = CreateRuntimeVisibleMaterial(null, 0);
                    if (fallbackMaterial != null)
                    {
                        renderer.material = fallbackMaterial;
                        materials = renderer.materials;
                    }
                }

                Material[] runtimeMaterials = CreateRuntimeVisibleMaterials(materials);
                if (runtimeMaterials.Length > 0)
                {
                    renderer.materials = runtimeMaterials;
                    materials = runtimeMaterials;
                }

                for (int i = 0; i < materials.Length; i++)
                {
                    BoostMaterialVisibility(materials[i]);
                    if (IsEyeMaterial(materials[i]) || IsTransparentEyeOverlayMaterial(materials[i]))
                    {
                        ApplyEyeTexturePropertyBlock(renderer, i, materials[i]);
                        if (string.IsNullOrWhiteSpace(firstEyeShader))
                            firstEyeShader = materials[i].shader != null ? materials[i].shader.name : "none";
                        preparedEyeSlots++;
                    }
                    else if (IsTintedSeraphimMaterial(materials[i]) && string.IsNullOrWhiteSpace(firstTintedShader))
                    {
                        firstTintedShader = materials[i].shader != null ? materials[i].shader.name : "none";
                    }
                    preparedMaterials++;
                }

                preparedRenderers++;
            }

            if (preparedRenderers == 0)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Cult] Seraphim spectacle spawned without a model renderer; only the scripted aura/scan node will be visible.");
            }
            else
            {
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Prepared Seraphim renderers={preparedRenderers}, materials={preparedMaterials}, eyeSlots={preparedEyeSlots}.");
            }

            if (!_eyeMaterialRepairLogged)
            {
                _eyeMaterialRepairLogged = true;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Cult] Seraphim eye material repair: eyeSlots={preparedEyeSlots}, " +
                    $"eyeShader={(string.IsNullOrWhiteSpace(firstEyeShader) ? "none" : firstEyeShader)}, " +
                    $"bodyShader={(string.IsNullOrWhiteSpace(firstTintedShader) ? "none" : firstTintedShader)}, " +
                    $"eyeAlbedo={(ContractAssetLoader.SeraphimEyeAlbedoTexture != null ? ContractAssetLoader.SeraphimEyeAlbedoTexture.name : "none")}, " +
                    $"eyeEmission={(ContractAssetLoader.SeraphimEyeEmissionTexture != null ? ContractAssetLoader.SeraphimEyeEmissionTexture.name : "none")}, " +
                    $"eyeNormal={(ContractAssetLoader.SeraphimEyeNormalTexture != null ? ContractAssetLoader.SeraphimEyeNormalTexture.name : "none")}.");
            }

            _rendererVisibilityPrepared = true;
        }

        private void EnsureVisualHierarchyActive(Renderer[] renderers, Animator[] animators)
        {
            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                        SetActiveUpToRoot(renderers[i].transform, transform);
                }
            }

            if (animators != null)
            {
                for (int i = 0; i < animators.Length; i++)
                {
                    if (animators[i] != null)
                        SetActiveUpToRoot(animators[i].transform, transform);
                }
            }
        }

        private static void SetActiveUpToRoot(Transform leaf, Transform root)
        {
            Transform current = leaf;
            while (current != null)
            {
                current.gameObject.SetActive(true);
                if (current == root)
                    return;
                current = current.parent;
            }
        }

        private static void SetActiveRecursively(GameObject root, bool active)
        {
            if (root == null)
                return;

            root.SetActive(active);
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child != null)
                    child.gameObject.SetActive(active);
            }
        }

        private static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null)
                return;

            root.layer = layer;
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child != null)
                    child.gameObject.layer = layer;
            }
        }

        private void EnsureFlightCollisionMode()
        {
            if (_collisionPrepared)
                return;

            int keptTriggerColliders = 0;
            int disabledModelColliders = 0;
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null)
                    continue;

                if (collider.GetComponentInParent<ScanNodeProperties>() != null)
                {
                    collider.enabled = true;
                    collider.isTrigger = true;
                    keptTriggerColliders++;
                    continue;
                }

                if (ShouldKeepFlightTrigger(collider))
                {
                    ConfigureFlightTrigger(collider);
                    keptTriggerColliders++;
                    continue;
                }

                collider.enabled = false;
                disabledModelColliders++;
            }

            Rigidbody body = GetComponent<Rigidbody>();
            if (body == null)
                body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            _collisionPrepared = true;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Seraphim flight collision prepared: triggers={keptTriggerColliders}, disabledModelColliders={disabledModelColliders}.");
        }

        private static bool ShouldKeepFlightTrigger(Collider collider)
        {
            if (collider == null)
                return false;

            if (collider.GetComponent<EnemyAICollisionDetect>() != null)
                return true;

            Transform current = collider.transform;
            while (current != null)
            {
                if (string.Equals(current.name, "SeraphimEnemyHitProxy", StringComparison.OrdinalIgnoreCase))
                    return true;
                current = current.parent;
            }

            return false;
        }

        private void ConfigureFlightTrigger(Collider collider)
        {
            collider.enabled = true;
            collider.isTrigger = true;

            if (collider is CapsuleCollider capsule)
            {
                capsule.center = Vector3.zero;
                capsule.radius = Mathf.Clamp(0.12f * _scale, 0.35f, 1.35f);
                capsule.height = Mathf.Clamp(0.32f * _scale, 0.8f, 3.25f);
            }
            else if (collider is SphereCollider sphere)
            {
                sphere.center = Vector3.zero;
                sphere.radius = Mathf.Clamp(0.14f * _scale, 0.4f, 1.65f);
            }
            else if (collider is BoxCollider box)
            {
                box.center = Vector3.zero;
                float size = Mathf.Clamp(0.28f * _scale, 0.8f, 3.5f);
                box.size = Vector3.one * size;
            }

            Rigidbody body = collider.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.isKinematic = true;
                body.useGravity = false;
            }
        }

        private static void BoostMaterialVisibility(Material material)
        {
            if (material == null)
                return;

            if (!ShouldReplaceSeraphimRuntimeMaterial(material))
                return;

            Texture albedo = FindSeraphimAlbedoTexture(material);
            Texture normal = FindSeraphimNormalTexture(material);
            bool eyeMaterial = IsEyeMaterial(material);
            bool featherMaterial = IsNamedMaterial(material, "feather") || IsNamedMaterial(material, "eyelash");
            bool transparentOverlayMaterial = IsTransparentEyeOverlayMaterial(material);

            Shader fallback = ResolveSeraphimRuntimeShader(material);
            if (fallback != null && ShouldUseSeraphimRuntimeShader(material))
                material.shader = fallback;

            if (transparentOverlayMaterial)
                ConfigureTransparentOverlayMaterial(material, ResolveMaterialAlpha(material, 0.16f));
            else
                ForceOpaqueMaterial(material, featherMaterial);
            EnsureAlbedoTextureBindings(material, albedo);
            EnsureNormalTextureBindings(material, normal);
            if (!transparentOverlayMaterial)
            {
                EnsureOpaqueColorAlpha(material, "_BaseColor");
                EnsureOpaqueColorAlpha(material, "_Color");
            }
            if (eyeMaterial)
                ApplyEyeMaterialVisibility(material);
            else
                DisableBodyEmission(material);
        }

        private static Material[] CreateRuntimeVisibleMaterials(Material[] sourceMaterials)
        {
            if (sourceMaterials == null || sourceMaterials.Length == 0)
                return Array.Empty<Material>();

            var runtimeMaterials = new Material[sourceMaterials.Length];
            for (int i = 0; i < sourceMaterials.Length; i++)
            {
                Material runtimeMaterial = CreateRuntimeVisibleMaterial(sourceMaterials[i], i);
                runtimeMaterials[i] = runtimeMaterial ?? sourceMaterials[i];
            }

            return runtimeMaterials;
        }

        private static Material CreateRuntimeVisibleMaterial(Material source, int slot)
        {
            if (source != null && !ShouldReplaceSeraphimRuntimeMaterial(source))
                return source;

            Shader shader = ResolveSeraphimRuntimeShader(source);
            if (shader == null)
                return null;

            string sourceName = source != null ? source.name ?? string.Empty : string.Empty;
            var material = new Material(shader)
            {
                name = $"SeraphimRuntime_{slot}_{sourceName}"
            };

            Texture albedo = source != null ? FindSeraphimAlbedoTexture(source) : null;
            Texture normal = source != null ? FindSeraphimNormalTexture(source) : null;
            bool eyeMaterial = source != null && IsEyeMaterial(source);
            bool eyelashMaterial = source != null && IsNamedMaterial(source, "eyelash");
            bool featherMaterial = source != null && IsNamedMaterial(source, "feather");
            bool transparentOverlayMaterial = source != null && IsTransparentEyeOverlayMaterial(source);
            bool cutoutMaterial = eyelashMaterial || featherMaterial;

            Color tint = ResolveSeraphimMaterialTint(source);
            if (transparentOverlayMaterial)
                tint.a = ResolveMaterialAlpha(source, 0.16f);
            SetColorIfPresent(material, "_BaseColor", tint);
            SetColorIfPresent(material, "_Color", tint);
            SetColorIfPresent(material, "_UnlitColor", tint);
            SetColorIfPresent(material, "_SpecColor", Color.black);
            SetFloatIfPresent(material, "_Metallic", 0f);
            SetFloatIfPresent(material, "_Glossiness", eyeMaterial ? 0.82f : 0.34f);
            SetFloatIfPresent(material, "_Smoothness", eyeMaterial ? 0.82f : 0.34f);
            SetFloatIfPresent(material, "_SmoothnessRemapMax", eyeMaterial ? 0.82f : 0.34f);
            SetFloatIfPresent(material, "_SmoothnessRemapMin", 0f);

            if (transparentOverlayMaterial)
                ConfigureTransparentOverlayMaterial(material, tint.a);
            else
                ForceOpaqueMaterial(material, cutoutMaterial);
            if (cutoutMaterial)
                SetFloatIfPresent(material, "_Cutoff", 0.06f);

            EnsureAlbedoTextureBindings(material, albedo);
            EnsureNormalTextureBindings(material, normal);
            if (eyeMaterial)
                ApplyEyeMaterialVisibility(material);
            else
                DisableBodyEmission(material);

            return material;
        }

        private static bool ShouldReplaceSeraphimRuntimeMaterial(Material material)
        {
            return IsSeraphimVisualMaterial(material);
        }

        private static Shader ResolveSeraphimRuntimeShader(Material source)
        {
            if (source != null && IsTransparentEyeOverlayMaterial(source))
            {
                return FindFirstSupportedShader(
                    "Unlit/Transparent",
                    "Particles/Standard Unlit",
                    "Sprites/Default",
                    "Unlit/Texture",
                    "Standard",
                    "HDRP/Unlit",
                    "Universal Render Pipeline/Unlit",
                    "Universal Render Pipeline/Lit",
                    "HDRP/Lit",
                    "HDRenderPipeline/Lit",
                    "Unlit/Color");
            }

            if (source != null && IsEyeMaterial(source))
            {
                return FindFirstSupportedShader(
                    "Unlit/Texture",
                    "Sprites/Default",
                    "Standard",
                    "HDRP/Unlit",
                    "Universal Render Pipeline/Unlit",
                    "Universal Render Pipeline/Lit",
                    "HDRP/Lit",
                    "HDRenderPipeline/Lit",
                    "Unlit/Color");
            }

            if (source != null && IsTintedSeraphimMaterial(source))
            {
                return FindFirstSupportedShader(
                    "Unlit/Texture",
                    "Standard",
                    "Sprites/Default",
                    "HDRP/Unlit",
                    "Universal Render Pipeline/Unlit",
                    "Universal Render Pipeline/Lit",
                    "HDRP/Lit",
                    "HDRenderPipeline/Lit",
                    "Unlit/Color");
            }

            return FindFirstSupportedShader(
                "Unlit/Texture",
                "Sprites/Default",
                "Standard",
                "HDRP/Unlit",
                "Universal Render Pipeline/Unlit",
                "Universal Render Pipeline/Lit",
                "HDRP/Lit",
                "HDRenderPipeline/Lit",
                "Unlit/Color");
        }

        private static Shader FindFirstSupportedShader(params string[] shaderNames)
        {
            Shader firstFound = null;
            if (shaderNames == null)
                return null;

            for (int i = 0; i < shaderNames.Length; i++)
            {
                Shader shader = Shader.Find(shaderNames[i]);
                if (shader == null)
                    continue;

                if (firstFound == null)
                    firstFound = shader;
                if (shader.isSupported)
                    return shader;
            }

            return firstFound;
        }

        private static Color ResolveSeraphimMaterialTint(Material source)
        {
            if (source == null)
                return Color.white;

            if (IsNamedMaterial(source, "eyelash"))
                return new Color(0.18f, 0.13f, 0.13f, 1f);
            if (IsNamedMaterial(source, "eye"))
                return Color.white;
            if (IsNamedMaterial(source, "tear"))
                return new Color(0.75f, 0.9f, 1f, 0.16f);
            if (IsNamedMaterial(source, "ring"))
                return new Color(1f, 0.84f, 0.78f, 1f);
            if (IsNamedMaterial(source, "feather"))
                return new Color(0.88f, 0.84f, 0.82f, 1f);
            if (IsNamedMaterial(source, "body"))
                return new Color(1f, 0.80f, 0.74f, 1f);

            return Color.white;
        }

        private static float ResolveMaterialAlpha(Material source, float fallback)
        {
            if (source == null)
                return fallback;

            float alpha = GetColorAlphaIfPresent(source, "_BaseColor");
            if (alpha < 0f)
                alpha = GetColorAlphaIfPresent(source, "_Color");
            if (alpha < 0f)
                return fallback;

            return Mathf.Clamp(alpha, 0.04f, 0.32f);
        }

        private static float GetColorAlphaIfPresent(Material material, string propertyName)
        {
            if (material == null || !material.HasProperty(propertyName))
                return -1f;

            return material.GetColor(propertyName).a;
        }

        private static void ForceOpaqueMaterial(Material material, bool preserveCutout)
        {
            material.renderQueue = preserveCutout ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            material.SetOverrideTag("RenderType", preserveCutout ? "TransparentCutout" : "Opaque");
            SetFloatIfPresent(material, "_Surface", 0f);
            SetFloatIfPresent(material, "_SurfaceType", 0f);
            SetFloatIfPresent(material, "_Blend", 0f);
            SetFloatIfPresent(material, "_BlendMode", 0f);
            SetFloatIfPresent(material, "_Mode", preserveCutout ? 1f : 0f);
            SetFloatIfPresent(material, "_AlphaClip", preserveCutout ? 1f : 0f);
            SetFloatIfPresent(material, "_Cutoff", preserveCutout ? 0.06f : 0.5f);
            SetFloatIfPresent(material, "_ZWrite", 1f);
            SetFloatIfPresent(material, "_SrcBlend", (float)BlendMode.One);
            SetFloatIfPresent(material, "_DstBlend", (float)BlendMode.Zero);
            SetFloatIfPresent(material, "_Cull", (float)CullMode.Off);
            if (preserveCutout)
                material.EnableKeyword("_ALPHATEST_ON");
            else
                material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }

        private static void ConfigureTransparentOverlayMaterial(Material material, float alpha)
        {
            alpha = Mathf.Clamp(alpha, 0.04f, 0.32f);
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            SetFloatIfPresent(material, "_Surface", 1f);
            SetFloatIfPresent(material, "_SurfaceType", 1f);
            SetFloatIfPresent(material, "_Blend", 0f);
            SetFloatIfPresent(material, "_BlendMode", 0f);
            SetFloatIfPresent(material, "_Mode", 3f);
            SetFloatIfPresent(material, "_AlphaClip", 0f);
            SetFloatIfPresent(material, "_Cutoff", 0f);
            SetFloatIfPresent(material, "_ZWrite", 0f);
            SetFloatIfPresent(material, "_SrcBlend", (float)BlendMode.SrcAlpha);
            SetFloatIfPresent(material, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            SetFloatIfPresent(material, "_Cull", (float)CullMode.Off);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            SetColorAlphaIfPresent(material, "_BaseColor", alpha);
            SetColorAlphaIfPresent(material, "_Color", alpha);
            SetColorAlphaIfPresent(material, "_UnlitColor", alpha);
        }

        private static void SetFloatIfPresent(Material material, string propertyName, float value)
        {
            if (material.HasProperty(propertyName))
                material.SetFloat(propertyName, value);
        }

        private static void SetColorAlphaIfPresent(Material material, string propertyName, float alpha)
        {
            if (!material.HasProperty(propertyName))
                return;

            Color color = material.GetColor(propertyName);
            color.a = alpha;
            material.SetColor(propertyName, color);
        }

        private static void EnsureAlbedoTextureBindings(Material material, Texture albedo)
        {
            if (albedo == null)
                return;

            try { material.mainTexture = albedo; } catch { }
            SetTextureIfPresent(material, "_BaseMap", albedo);
            SetTextureIfPresent(material, "_BaseColorMap", albedo);
            SetTextureIfPresent(material, "_MainTex", albedo);
            SetTextureIfPresent(material, "_ColorMap", albedo);
            SetTextureIfPresent(material, "_UnlitColorMap", albedo);
        }

        private static void EnsureNormalTextureBindings(Material material, Texture normal)
        {
            if (normal == null)
                return;

            SetTextureIfPresent(material, "_BumpMap", normal);
            SetTextureIfPresent(material, "_NormalMap", normal);
            material.EnableKeyword("_NORMALMAP");
        }

        private static Texture FindSeraphimAlbedoTexture(Material material)
        {
            Texture namedFallback = ResolveNamedAlbedoTexture(material);
            if (namedFallback != null)
                return namedFallback;

            Texture existing = GetTextureIfPresent(material, "_BaseMap")
                ?? GetTextureIfPresent(material, "_BaseColorMap")
                ?? GetTextureIfPresent(material, "_MainTex")
                ?? GetTextureIfPresent(material, "_ColorMap")
                ?? GetTextureIfPresent(material, "_UnlitColorMap")
                ?? FindTextureByPropertyName(material, "albedo", "base", "color");
            return existing;
        }

        private static Texture FindSeraphimNormalTexture(Material material)
        {
            Texture namedFallback = ResolveNamedNormalTexture(material);
            if (namedFallback != null)
                return namedFallback;

            Texture existing = GetTextureIfPresent(material, "_BumpMap")
                ?? GetTextureIfPresent(material, "_NormalMap")
                ?? FindTextureByPropertyName(material, "normal");
            return existing;
        }

        private static Texture ResolveNamedAlbedoTexture(Material material)
        {
            if (IsNamedMaterial(material, "feather"))
                return ContractAssetLoader.SeraphimFeatherAlbedoTexture;
            if (IsNamedMaterial(material, "eyelash"))
                return ContractAssetLoader.SeraphimEyelashAlbedoTexture;
            if (IsNamedMaterial(material, "body"))
                return ContractAssetLoader.SeraphimBodyAlbedoTexture
                    ?? ContractAssetLoader.SeraphimBodyVar2AlbedoTexture;
            if (IsNamedMaterial(material, "ring"))
                return ContractAssetLoader.SeraphimRingAlbedoTexture
                    ?? ContractAssetLoader.SeraphimRingVar2AlbedoTexture;
            if (IsTransparentEyeOverlayMaterial(material))
                return ContractAssetLoader.SeraphimEyeAlbedoTexture
                    ?? ContractAssetLoader.SeraphimEyeVar2AlbedoTexture;
            if (IsEyeMaterial(material))
                return ContractAssetLoader.SeraphimEyeAlbedoTexture
                    ?? ContractAssetLoader.SeraphimEyeVar2AlbedoTexture;
            return null;
        }

        private static Texture ResolveNamedNormalTexture(Material material)
        {
            if (IsNamedMaterial(material, "feather"))
                return ContractAssetLoader.SeraphimFeatherNormalTexture;
            if (IsNamedMaterial(material, "body"))
                return ContractAssetLoader.SeraphimBodyVar2NormalTexture
                    ?? ContractAssetLoader.SeraphimBodyNormalTexture;
            if (IsNamedMaterial(material, "ring"))
                return ContractAssetLoader.SeraphimRingNormalTexture;
            if (IsTransparentEyeOverlayMaterial(material))
                return ContractAssetLoader.SeraphimEyeNormalTexture
                    ?? ContractAssetLoader.SeraphimEyeVar2NormalTexture;
            if (IsEyeMaterial(material))
                return ContractAssetLoader.SeraphimEyeNormalTexture
                    ?? ContractAssetLoader.SeraphimEyeVar2NormalTexture;
            return null;
        }

        private static Texture FindTextureByPropertyName(Material material, params string[] preferredNameTokens)
        {
            if (material == null)
                return null;

            string[] names;
            try
            {
                names = material.GetTexturePropertyNames();
            }
            catch
            {
                return null;
            }

            if (names == null || names.Length == 0)
                return null;

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    string property = names[i];
                    if (string.IsNullOrWhiteSpace(property))
                        continue;

                    if (pass == 0 && !PropertyNameContainsAny(property, preferredNameTokens))
                        continue;

                    Texture texture = GetTextureIfPresent(material, property);
                    if (texture != null)
                        return texture;
                }
            }

            return null;
        }

        private static bool PropertyNameContainsAny(string propertyName, string[] tokens)
        {
            if (string.IsNullOrWhiteSpace(propertyName) || tokens == null || tokens.Length == 0)
                return true;

            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (!string.IsNullOrWhiteSpace(token) &&
                    propertyName.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsNamedMaterial(Material material, string token)
        {
            return material != null &&
                   !string.IsNullOrWhiteSpace(token) &&
                   (material.name ?? string.Empty).IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsEyeMaterial(Material material)
        {
            if (material == null || IsNamedMaterial(material, "eyelash") || IsTransparentEyeOverlayMaterial(material))
                return false;

            return IsNamedMaterial(material, "eye")
                || IsNamedMaterial(material, "iris")
                || IsNamedMaterial(material, "pupil")
                || IsNamedMaterial(material, "sclera")
                || IsNamedMaterial(material, "cornea");
        }

        private static bool IsTransparentEyeOverlayMaterial(Material material)
        {
            return IsNamedMaterial(material, "tear")
                || IsNamedMaterial(material, "cornea")
                || IsNamedMaterial(material, "lens");
        }

        private static bool IsSeraphimVisualMaterial(Material material)
        {
            return IsNamedMaterial(material, "body")
                || IsNamedMaterial(material, "ring")
                || IsEyeMaterial(material)
                || IsNamedMaterial(material, "eyelash")
                || IsNamedMaterial(material, "feather")
                || IsNamedMaterial(material, "tear");
        }

        private static bool IsTintedSeraphimMaterial(Material material)
        {
            return IsNamedMaterial(material, "body")
                || IsNamedMaterial(material, "ring")
                || IsNamedMaterial(material, "eyelash")
                || IsNamedMaterial(material, "feather");
        }

        private static bool ShouldUseSeraphimRuntimeShader(Material material)
        {
            bool shaderMissing = material.shader == null || !material.shader.isSupported;
            if (shaderMissing)
                return true;

            if (IsSeraphimVisualMaterial(material))
                return true;

            Texture albedo = GetTextureIfPresent(material, "_BaseMap")
                ?? GetTextureIfPresent(material, "_MainTex")
                ?? GetTextureIfPresent(material, "_ColorMap");
            if (albedo == null)
                return false;

            string materialName = material.name ?? string.Empty;
            bool seraphimMaterial = materialName.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0
                || materialName.IndexOf("ring", StringComparison.OrdinalIgnoreCase) >= 0
                || IsEyeMaterial(material)
                || materialName.IndexOf("feather", StringComparison.OrdinalIgnoreCase) >= 0
                || materialName.IndexOf("tear", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!seraphimMaterial)
                return false;

            string shaderName = material.shader.name ?? string.Empty;
            return shaderName.IndexOf("HDRP/Lit", StringComparison.OrdinalIgnoreCase) < 0
                && shaderName.IndexOf("HDRenderPipeline/Lit", StringComparison.OrdinalIgnoreCase) < 0
                && shaderName.IndexOf("Standard", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static Texture GetTextureIfPresent(Material material, string propertyName)
        {
            return material.HasProperty(propertyName) ? material.GetTexture(propertyName) : null;
        }

        private static void SetTextureIfPresent(Material material, string propertyName, Texture texture)
        {
            if (texture != null && material.HasProperty(propertyName))
                material.SetTexture(propertyName, texture);
        }

        private static void EnsureOpaqueColorAlpha(Material material, string propertyName)
        {
            if (!material.HasProperty(propertyName))
                return;

            Color color = material.GetColor(propertyName);
            color.a = 1f;
            material.SetColor(propertyName, color);
        }

        private static void DisableBodyEmission(Material material)
        {
            bool eyeMaterial = IsEyeMaterial(material);
            if (!eyeMaterial)
            {
                if (material.HasProperty("_EmissionColor"))
                    material.SetColor("_EmissionColor", Color.black);
                if (material.HasProperty("_EmissiveColor"))
                    material.SetColor("_EmissiveColor", Color.black);
                material.DisableKeyword("_EMISSION");
                return;
            }

            Color gentleEyeGlow = new Color(0.72f, 0.88f, 1f, 1f) * 0.45f;
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", gentleEyeGlow);
            if (material.HasProperty("_EmissiveColor"))
                material.SetColor("_EmissiveColor", gentleEyeGlow);
            material.EnableKeyword("_EMISSION");
        }

        private static void ApplyEyeMaterialVisibility(Material material)
        {
            Texture eyeAlbedo = ContractAssetLoader.SeraphimEyeAlbedoTexture
                                ?? ContractAssetLoader.SeraphimEyeVar2AlbedoTexture;
            Texture eyeEmission = ContractAssetLoader.SeraphimEyeEmissionTexture
                                  ?? ContractAssetLoader.SeraphimEyeVar2EmissionTexture
                                  ?? eyeAlbedo;
            Texture eyeNormal = ContractAssetLoader.SeraphimEyeNormalTexture
                                ?? ContractAssetLoader.SeraphimEyeVar2NormalTexture;
            EnsureAlbedoTextureBindings(material, eyeAlbedo);
            EnsureNormalTextureBindings(material, eyeNormal);
            SetTextureIfPresent(material, "_EmissionMap", eyeEmission);
            SetTextureIfPresent(material, "_EmissiveColorMap", eyeEmission);

            SetColorIfPresent(material, "_BaseColor", Color.white);
            SetColorIfPresent(material, "_Color", Color.white);

            Color eyeGlow = new Color(0.68f, 0.86f, 1f, 1f) * 0.75f;
            SetColorIfPresent(material, "_EmissionColor", eyeGlow);
            SetColorIfPresent(material, "_EmissiveColor", eyeGlow);
            SetFloatIfPresent(material, "_Metallic", 0f);
            SetFloatIfPresent(material, "_Glossiness", 0.78f);
            SetFloatIfPresent(material, "_Smoothness", 0.82f);
            material.EnableKeyword("_EMISSION");
        }

        private static void ApplyEyeTexturePropertyBlock(Renderer renderer, int materialIndex, Material material)
        {
            if (renderer == null || material == null || materialIndex < 0 || (!IsEyeMaterial(material) && !IsTransparentEyeOverlayMaterial(material)))
                return;

            Texture eyeAlbedo = ContractAssetLoader.SeraphimEyeAlbedoTexture
                                ?? ContractAssetLoader.SeraphimEyeVar2AlbedoTexture;
            if (eyeAlbedo == null)
                return;

            Texture eyeEmission = ContractAssetLoader.SeraphimEyeEmissionTexture
                                  ?? ContractAssetLoader.SeraphimEyeVar2EmissionTexture
                                  ?? eyeAlbedo;
            Texture eyeNormal = ContractAssetLoader.SeraphimEyeNormalTexture
                                ?? ContractAssetLoader.SeraphimEyeVar2NormalTexture;

            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, materialIndex);
            block.SetTexture("_BaseMap", eyeAlbedo);
            block.SetTexture("_BaseColorMap", eyeAlbedo);
            block.SetTexture("_MainTex", eyeAlbedo);
            block.SetTexture("_ColorMap", eyeAlbedo);
            block.SetTexture("_UnlitColorMap", eyeAlbedo);
            if (eyeEmission != null)
            {
                block.SetTexture("_EmissionMap", eyeEmission);
                block.SetTexture("_EmissiveColorMap", eyeEmission);
            }
            if (eyeNormal != null)
            {
                block.SetTexture("_BumpMap", eyeNormal);
                block.SetTexture("_NormalMap", eyeNormal);
            }

            block.SetColor("_BaseColor", Color.white);
            block.SetColor("_Color", Color.white);
            Color eyeGlow = new Color(0.68f, 0.86f, 1f, 1f) * 0.75f;
            block.SetColor("_EmissionColor", eyeGlow);
            block.SetColor("_EmissiveColor", eyeGlow);
            renderer.SetPropertyBlock(block, materialIndex);
        }

        private static void SetColorIfPresent(Material material, string propertyName, Color value)
        {
            if (material.HasProperty(propertyName))
                material.SetColor(propertyName, value);
        }

        private void EnsureVisibilityAura()
        {
            if (_visibilityAuraRoot != null)
                return;

            GameObject aura = new GameObject("SeraphimVisibilityAura");
            aura.transform.SetParent(transform, false);
            aura.transform.localPosition = Vector3.zero;
            aura.transform.localRotation = Quaternion.identity;
            aura.transform.localScale = Vector3.one;
            _visibilityAuraRoot = aura.transform;

            _auraMaterial = CreateAuraMaterial();
            CreateAuraRing("AuraRingXY", Vector3.forward, 1.16f);
            CreateAuraRing("AuraRingXZ", Vector3.up, 1.02f);
            CreateAuraRing("AuraRingYZ", Vector3.right, 0.88f);
        }

        private void CreateAuraRing(string name, Vector3 normalAxis, float radius)
        {
            if (_visibilityAuraRoot == null)
                return;

            GameObject ring = new GameObject(name);
            ring.transform.SetParent(_visibilityAuraRoot, false);
            var line = ring.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 96;
            line.numCapVertices = 4;
            line.numCornerVertices = 4;
            line.widthMultiplier = 0.085f;
            line.alignment = LineAlignment.View;
            line.colorGradient = CreateAuraGradient();
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.allowOcclusionWhenDynamic = false;
            if (_auraMaterial != null)
                line.material = _auraMaterial;

            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = (i / (float)line.positionCount) * Mathf.PI * 2f;
                Vector3 position;
                if (normalAxis == Vector3.up)
                    position = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                else if (normalAxis == Vector3.right)
                    position = new Vector3(0f, Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                else
                    position = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
                line.SetPosition(i, position);
            }
        }

        private static Material CreateAuraMaterial()
        {
            Shader shader = Shader.Find("HDRP/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
            if (shader == null)
                return null;

            var material = new Material(shader) { name = "SeraphimVisibilityAuraMaterial" };
            Color color = new Color(1f, 0.88f, 0.28f, 0.72f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", color * 2.8f);
            if (material.HasProperty("_EmissiveColor"))
                material.SetColor("_EmissiveColor", color * 2.8f);
            material.EnableKeyword("_EMISSION");
            return material;
        }

        private static Gradient CreateAuraGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.98f, 0.62f, 1f), 0f),
                    new GradientColorKey(new Color(1f, 0.75f, 0.2f, 1f), 0.5f),
                    new GradientColorKey(new Color(0.85f, 1f, 1f, 1f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0.42f, 0f),
                    new GradientAlphaKey(0.86f, 0.48f),
                    new GradientAlphaKey(0.42f, 1f),
                });
            return gradient;
        }

        private void UpdateVisibilityAura()
        {
            if (_visibilityAuraRoot == null)
                return;

            float time = Time.time + _hoverSeed;
            _visibilityAuraRoot.localRotation = Quaternion.Euler(time * 10.5f, time * 16.5f, time * 7.5f);
        }

        private void EnsureScanNode()
        {
            if (_scanNode != null)
            {
                ConfigureSeraphimScanCollider(_scanNode.gameObject);
                ConfigureSeraphimScanNode(_scanNode, preserveHeader: true);
                return;
            }

            Transform existing = transform.Find("ScanNode") ?? transform.Find("SeraphimScanNode");
            GameObject scanObject = existing != null
                ? existing.gameObject
                : new GameObject("ScanNode");
            scanObject.name = "ScanNode";
            scanObject.transform.SetParent(transform, false);
            scanObject.transform.localPosition = Vector3.up * Mathf.Clamp(_scale * 0.05f, 0.25f, 1.25f);
            scanObject.transform.localRotation = Quaternion.identity;
            scanObject.transform.localScale = Vector3.one;
            scanObject.layer = ResolveLayer("ScanNode", ScanNodeLayer);
            try
            {
                scanObject.tag = "DoNotSet";
            }
            catch
            {
            }

            ConfigureSeraphimScanCollider(scanObject);

            _scanNode = scanObject.GetComponent<ScanNodeProperties>();
            if (_scanNode == null)
                _scanNode = scanObject.AddComponent<ScanNodeProperties>();

            ConfigureSeraphimScanNode(_scanNode, preserveHeader: false);
        }

        private void ConfigureSeraphimScanCollider(GameObject scanObject)
        {
            if (scanObject == null)
                return;

            scanObject.transform.localPosition = Vector3.up * Mathf.Clamp(_scale * 0.05f, 0.25f, 1.25f);

            BoxCollider boxCollider = scanObject.GetComponent<BoxCollider>();
            if (boxCollider != null)
                boxCollider.enabled = false;

            SphereCollider collider = scanObject.GetComponent<SphereCollider>();
            if (collider == null)
                collider = scanObject.AddComponent<SphereCollider>();
            collider.enabled = true;
            collider.isTrigger = true;
            collider.center = Vector3.zero;
            collider.radius = Mathf.Clamp(_scale * 0.36f, 3.5f, 8f);
        }

        private static void ConfigureSeraphimScanNode(ScanNodeProperties scanNode, bool preserveHeader)
        {
            if (scanNode == null)
                return;

            scanNode.gameObject.name = "ScanNode";
            scanNode.gameObject.layer = ResolveLayer("ScanNode", ScanNodeLayer);
            if (!preserveHeader || string.IsNullOrWhiteSpace(scanNode.headerText) || string.Equals(scanNode.headerText, "Ophanim", StringComparison.OrdinalIgnoreCase))
                scanNode.headerText = BuildGlitchScanHeader();
            scanNode.subText = "SIGNAL CORRUPT";
            scanNode.maxRange = 220;
            scanNode.minRange = 1;
            scanNode.requiresLineOfSight = false;
            scanNode.nodeType = 1;
            scanNode.creatureScanID = -1;
            scanNode.scrapValue = 0;
        }

        private void UpdateScanNodeGlitch()
        {
            if (_scanNode == null || Time.time < _nextScanGlitchTime)
                return;

            ConfigureSeraphimScanNode(_scanNode, preserveHeader: true);
            _scanNode.headerText = BuildGlitchScanHeader();
            _nextScanGlitchTime = Time.time + UnityEngine.Random.Range(0.12f, 0.24f);
        }

        private static string BuildGlitchScanHeader()
        {
            char[] chars = new char[8];
            for (int i = 0; i < chars.Length; i++)
                chars[i] = ScanGlitchCharacters[UnityEngine.Random.Range(0, ScanGlitchCharacters.Length)];
            return new string(chars);
        }

        private void EnsureBeamLine()
        {
            if (_beamLine != null)
                return;

            GameObject obj = new GameObject("SeraphimBeamLine");
            obj.transform.SetParent(transform, false);
            _beamLine = obj.AddComponent<LineRenderer>();
            _beamLine.useWorldSpace = true;
            _beamLine.positionCount = 2;
            _beamLine.enabled = false;
            _beamLine.numCapVertices = 8;
            _beamLine.numCornerVertices = 4;
            _beamLine.textureMode = LineTextureMode.Tile;
            _beamLine.alignment = LineAlignment.View;
            _beamLine.widthMultiplier = BeamWidth;
            _beamLine.colorGradient = CreateBeamGradient();
            _beamMaterial = CreateBeamMaterial();
            if (_beamMaterial != null)
                _beamLine.material = _beamMaterial;
        }

        private static Gradient CreateBeamGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.96f, 0.58f, 1f), 0f),
                    new GradientColorKey(new Color(0.92f, 1f, 1f, 1f), 0.48f),
                    new GradientColorKey(new Color(1f, 0.83f, 0.24f, 1f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0.82f, 0f),
                    new GradientAlphaKey(1f, 0.5f),
                    new GradientAlphaKey(0.86f, 1f),
                });
            return gradient;
        }

        private static Material CreateBeamMaterial()
        {
            Shader shader = Shader.Find("HDRP/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
            if (shader == null)
                return null;

            var material = new Material(shader) { name = "SeraphimHolyBeamMaterial" };
            Color color = new Color(1f, 0.94f, 0.42f, 0.94f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            if (material.HasProperty("_EmissiveColor"))
                material.SetColor("_EmissiveColor", color * 2.4f);
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", color * 2.4f);
            material.EnableKeyword("_EMISSION");
            return material;
        }

        private void UpdateBeamVisual()
        {
            if (!_beamActive)
                return;

            EnsureBeamLine();
            Vector3 start = GetBeamOrigin();
            Vector3 end = ResolveBeamTargetPoint(start);
            if (_beamLine != null)
            {
                _beamLine.enabled = true;
                _beamLine.SetPosition(0, start);
                _beamLine.SetPosition(1, end);
                _beamLine.widthMultiplier = BeamWidth + Mathf.Sin(Time.time * 22f) * BeamPulseWidth;
            }

            if (_beamImpactEffect != null)
            {
                _beamImpactEffect.transform.position = end;
                Vector3 direction = (start - end).normalized;
                if (direction.sqrMagnitude > 0.01f)
                    _beamImpactEffect.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            }

            ApplyLocalBeamLift();
        }

        private void ApplyLocalBeamLift()
        {
            if (_beamTargetKind != BeamTargetKindPlayer)
                return;

            PlayerControllerB target = FindPlayerByClientId(_beamTargetId);
            PlayerControllerB localPlayer = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
            if (target == null || localPlayer == null || target != localPlayer || localPlayer.isPlayerDead)
                return;

            Vector3 lift = Vector3.up * (ExecutionLiftMeters / ExecutionHoldSeconds) * Time.deltaTime;
            try
            {
                if (localPlayer.thisController != null && localPlayer.thisController.enabled)
                    localPlayer.thisController.Move(lift);
                else
                    localPlayer.transform.position += lift;
            }
            catch
            {
                localPlayer.transform.position += lift;
            }
        }

        private void StartBeamLocal(int targetKind, ulong targetId, float duration)
        {
            _beamTargetKind = targetKind;
            _beamTargetId = targetId;
            _beamActive = true;
            EnsureBeamLine();
            if (_beamLine != null)
                _beamLine.enabled = true;

            GameObject effectPrefab = ContractAssetLoader.SeraphimExecutionEffectPrefab
                                      ?? ContractAssetLoader.SeraphimHolyEffectPrefab;
            if (_beamImpactEffect == null && effectPrefab != null)
            {
                Vector3 position = ResolveBeamTargetPoint(transform.position + transform.forward * 20f);
                _beamImpactEffect = Instantiate(effectPrefab, position, Quaternion.identity);
                _beamImpactEffect.name = "SeraphimHolyExecutionCross";
                _beamImpactEffect.transform.localScale = Vector3.one * 1.55f;
                DisableHeavyEffectLights(_beamImpactEffect, rangeMultiplier: 0.45f, intensityMultiplier: 0.45f);
            }

            PlayBeamCueLocal(GetBeamOrigin());
            StartCoroutine(StopBeamAfter(duration + 0.35f));
        }

        private IEnumerator StopBeamAfter(float seconds)
        {
            yield return new WaitForSeconds(Mathf.Max(0.1f, seconds));
            StopBeamLocal();
        }

        private void StopBeamLocal()
        {
            _beamActive = false;
            _beamTargetId = 0UL;
            _beamTargetKind = BeamTargetKindPlayer;
            if (_beamLine != null)
                _beamLine.enabled = false;
            if (_beamSource != null && _beamSource.isPlaying)
                _beamSource.Stop();
            if (_beamImpactEffect != null)
            {
                Destroy(_beamImpactEffect);
                _beamImpactEffect = null;
            }
        }

        private Vector3 ResolveBeamTargetPoint(Vector3 fallback)
        {
            if (_beamTargetKind == BeamTargetKindCultist)
            {
                CongregantAI cultist = FindCultistByNetworkObjectId(_beamTargetId);
                return cultist != null ? GetCultistAimPoint(cultist) : fallback;
            }

            PlayerControllerB player = FindPlayerByClientId(_beamTargetId);
            return player != null ? GetPlayerAimPoint(player) : fallback;
        }

        private void PlayGlobalChantLocal()
        {
            EnsureRuntimeComponentsSafe();
            AudioClip clip = ContractAssetLoader.SeraphimHolyChantClip;
            if (clip == null || _chantSource == null)
                return;

            _chantSource.Stop();
            _chantSource.clip = clip;
            _chantSource.spatialBlend = 0f;
            _chantSource.loop = false;
            _chantSource.volume = 0.92f;
            _chantSource.Play();
        }

        private void PlayVoiceLocal(int clipIndex)
        {
            EnsureRuntimeComponentsSafe();
            AudioClip[] clips = ContractAssetLoader.SeraphimVoiceClips;
            if (clips == null || clips.Length == 0 || _voiceSource == null)
                return;

            int index = Mathf.Clamp(clipIndex, 0, clips.Length - 1);
            AudioClip clip = clips[index];
            if (clip == null)
                return;

            _voiceSource.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
            _voiceSource.PlayOneShot(clip, UnityEngine.Random.Range(0.78f, 0.96f));
            _voiceSource.pitch = 1f;
        }

        private void PlayBeamCueLocal(Vector3 worldPosition)
        {
            EnsureRuntimeComponentsSafe();
            AudioClip clip = ContractAssetLoader.SeraphimBeamCueClip;
            if (clip == null || _beamSource == null)
                return;

            _beamSource.transform.position = worldPosition;
            _beamSource.pitch = UnityEngine.Random.Range(0.92f, 1.04f);
            _beamSource.PlayOneShot(clip, 0.82f);
            _beamSource.pitch = 1f;
        }

        private void PlayExecutionImpactLocal(Vector3 worldPosition)
        {
            EnsureRuntimeComponentsSafe();
            AudioClip clip = ContractAssetLoader.SeraphimExecutionImpactClip;
            AudioSource source = _executionImpactSource != null ? _executionImpactSource : _beamSource;
            if (clip == null || source == null)
                return;

            source.transform.position = worldPosition;
            source.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
            source.PlayOneShot(clip, 1f);
            source.pitch = 1f;
        }

        private void PlayExplosionLocal(Vector3 impact)
        {
            StopBeamLocal();
            GameObject holyPrefab = ContractAssetLoader.SeraphimExecutionEffectPrefab
                                    ?? ContractAssetLoader.SeraphimHolyEffectPrefab;
            if (holyPrefab != null)
            {
                _lastExplosionEffect = Instantiate(holyPrefab, impact, Quaternion.identity);
                _lastExplosionEffect.name = "SeraphimHolyExecutionExplosion";
                _lastExplosionEffect.transform.localScale = Vector3.one * 2.75f;
                DisableHeavyEffectLights(_lastExplosionEffect, rangeMultiplier: 0.75f, intensityMultiplier: 0.65f);
                Destroy(_lastExplosionEffect, HolyEffectLifetimeSeconds);
            }

            if (ContractAssetLoader.SeraphimBloodEffectPrefab != null)
            {
                _lastBloodEffect = Instantiate(ContractAssetLoader.SeraphimBloodEffectPrefab, impact, Quaternion.identity);
                _lastBloodEffect.name = "SeraphimBloodExecutionBurst";
                _lastBloodEffect.transform.localScale = Vector3.one * 1.85f;
                DisableHeavyEffectLights(_lastBloodEffect, rangeMultiplier: 0.45f, intensityMultiplier: 0.35f);
                Destroy(_lastBloodEffect, BloodEffectLifetimeSeconds);
            }

            PlayBeamCueLocal(impact);
            CreateTimedPointLight(
                "SeraphimExecutionBlastLight",
                impact + Vector3.up * 1.2f,
                new Color(1f, 0.86f, 0.48f, 1f),
                28f,
                10.5f,
                1.25f);
        }

        private void PlayRiseEffectsLocal()
        {
            GameObject effectPrefab = ContractAssetLoader.SeraphimHolyEffectPrefab
                                      ?? ContractAssetLoader.SeraphimExecutionEffectPrefab;
            Vector3 effectPosition = _ritualPoint + Vector3.up * 1.35f;
            if (effectPrefab != null)
            {
                if (_riseEffectObject != null)
                    Destroy(_riseEffectObject);

                _riseEffectObject = Instantiate(effectPrefab, effectPosition, Quaternion.identity);
                _riseEffectObject.name = "SeraphimRisingHolyEffect";
                _riseEffectObject.transform.localScale = Vector3.one * Mathf.Clamp(_scale * 0.38f, 2.4f, 7.5f);
                DisableHeavyEffectLights(_riseEffectObject, rangeMultiplier: 0.82f, intensityMultiplier: 0.85f);
                Destroy(_riseEffectObject, _riseDuration + 2.25f);
            }

            CreateTimedPointLight(
                "SeraphimRisingBurstLight",
                effectPosition + Vector3.up * 2.5f,
                new Color(1f, 0.9f, 0.58f, 1f),
                34f,
                9.5f,
                _riseDuration + 0.9f);
        }

        private void CreateTimedPointLight(string name, Vector3 position, Color color, float range, float intensity, float lifetime)
        {
            GameObject lightObject = new GameObject(name);
            lightObject.transform.position = position;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = Mathf.Max(1f, range);
            light.intensity = Mathf.Max(0f, intensity);
            light.shadows = LightShadows.None;
            StartCoroutine(FadeAndDestroyLight(light, Mathf.Max(0.1f, lifetime)));
        }

        private IEnumerator FadeAndDestroyLight(Light light, float lifetime)
        {
            if (light == null)
                yield break;

            float startIntensity = light.intensity;
            float elapsed = 0f;
            while (elapsed < lifetime && light != null)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / lifetime);
                light.intensity = Mathf.Lerp(startIntensity, 0f, t * t);
                yield return null;
            }

            if (light != null)
                Destroy(light.gameObject);
        }

        private static void DisableHeavyEffectLights(GameObject root, float rangeMultiplier, float intensityMultiplier)
        {
            if (root == null)
                return;

            foreach (Light light in root.GetComponentsInChildren<Light>(true))
            {
                if (light == null)
                    continue;
                light.shadows = LightShadows.None;
                light.range *= Mathf.Clamp01(rangeMultiplier);
                light.intensity *= Mathf.Clamp01(intensityMultiplier);
            }
        }

        private void PlayAnimationLocal(int animationId)
        {
            EnsureRuntimeComponentsSafe();
            string state = GetAnimationState(animationId);
            if (string.IsNullOrWhiteSpace(state))
                return;

            bool loops = IsLoopingSeraphimAnimation(animationId);
            bool preserveLoopTime = false;
            if (_lockedAnimationLoops && string.Equals(_lockedAnimationState, state, StringComparison.Ordinal))
                preserveLoopTime = loops;

            if (!preserveLoopTime)
                _lockedAnimationStartedAt = Time.time;
            _lockedAnimationState = state;
            _lockedAnimationLoops = loops;
            bool playedAny = false;
            if (_visualAnimators != null && _visualAnimators.Length > 0)
            {
                for (int i = 0; i < _visualAnimators.Length; i++)
                {
                    Animator animator = _visualAnimators[i];
                    if (animator == null)
                        continue;

                    try
                    {
                        PlayAnimatorState(animator, state, restart: !preserveLoopTime, loopStartedAt: _lockedAnimationStartedAt, forceClockLoop: preserveLoopTime);
                        playedAny = true;
                    }
                    catch (Exception e)
                    {
                        ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim part animation '{state}' skipped: {e.Message}");
                    }
                }
            }

            if (playedAny || _animator == null)
                return;

            try
            {
                PlayAnimatorState(_animator, state, restart: !preserveLoopTime, loopStartedAt: _lockedAnimationStartedAt, forceClockLoop: preserveLoopTime);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim animation '{state}' skipped: {e.Message}");
            }
        }

        private void MaintainLockedAnimationState()
        {
            if (string.IsNullOrWhiteSpace(_lockedAnimationState))
                return;

            bool maintainedAny = false;
            if (_visualAnimators != null && _visualAnimators.Length > 0)
            {
                for (int i = 0; i < _visualAnimators.Length; i++)
                {
                    Animator animator = _visualAnimators[i];
                    if (animator == null)
                        continue;

                    EnsureAnimatorState(animator, _lockedAnimationState);
                    maintainedAny = true;
                }
            }

            if (!maintainedAny && _animator != null)
                EnsureAnimatorState(_animator, _lockedAnimationState);
        }

        private void EnsureAnimatorState(Animator animator, string state)
        {
            if (animator == null || string.IsNullOrWhiteSpace(state) || animator.runtimeAnimatorController == null)
                return;

            try
            {
                if (_lockedAnimationLoops)
                {
                    PlayAnimatorState(animator, state, restart: false, loopStartedAt: _lockedAnimationStartedAt, forceClockLoop: true);
                    return;
                }

                if (IsAnimatorInState(animator, state) && !animator.IsInTransition(0))
                    return;

                PlayAnimatorState(animator, state, restart: false);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim animation lock '{state}' skipped: {e.Message}");
            }
        }

        private static void PlayAnimatorState(Animator animator, string state, bool restart, float loopStartedAt = 0f, bool forceClockLoop = false)
        {
            if (animator == null || string.IsNullOrWhiteSpace(state) || animator.runtimeAnimatorController == null)
                return;

            animator.enabled = true;
            animator.speed = 1f;
            float normalizedTime = forceClockLoop
                ? GetClockDrivenLoopNormalizedTime(animator, state, loopStartedAt)
                : restart ? 0f : GetLoopingNormalizedTime(animator);
            animator.Play(state, 0, normalizedTime);
            animator.Update(0f);
        }

        private static void ConfigureLoopingSeraphimAnimationClips(RuntimeAnimatorController controller)
        {
            if (controller == null)
                return;

            try
            {
                AnimationClip[] clips = controller.animationClips;
                if (clips == null || clips.Length == 0)
                    return;

                int configured = 0;
                for (int i = 0; i < clips.Length; i++)
                {
                    AnimationClip clip = clips[i];
                    if (clip == null || !IsLoopingSeraphimAnimation(clip.name))
                        continue;

                    if (clip.wrapMode != WrapMode.Loop)
                    {
                        clip.wrapMode = WrapMode.Loop;
                        configured++;
                    }
                }

                if (configured > 0)
                    ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Seraphim animation clips forced to loop: {configured}.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Seraphim loop clip configuration skipped: {e.Message}");
            }
        }

        private static float GetClockDrivenLoopNormalizedTime(Animator animator, string state, float loopStartedAt)
        {
            float clipLength = FindAnimatorClipLength(animator, state);
            if (clipLength <= 0.01f)
                return GetLoopingNormalizedTime(animator);

            float elapsed = Mathf.Max(0f, Time.time - loopStartedAt);
            return Mathf.Repeat(elapsed / clipLength, 1f);
        }

        private static float FindAnimatorClipLength(Animator animator, string state)
        {
            RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
            if (controller == null || string.IsNullOrWhiteSpace(state))
                return 0f;

            try
            {
                AnimationClip[] clips = controller.animationClips;
                if (clips == null)
                    return 0f;

                for (int i = 0; i < clips.Length; i++)
                {
                    AnimationClip clip = clips[i];
                    if (clip != null && string.Equals(clip.name, state, StringComparison.OrdinalIgnoreCase))
                        return Mathf.Max(0f, clip.length);
                }
            }
            catch
            {
            }

            return 0f;
        }

        private static float GetLoopingNormalizedTime(Animator animator)
        {
            try
            {
                AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
                if (float.IsNaN(info.normalizedTime) || float.IsInfinity(info.normalizedTime))
                    return 0f;
                return Mathf.Repeat(info.normalizedTime, 1f);
            }
            catch
            {
                return 0f;
            }
        }

        private static bool IsAnimatorInState(Animator animator, string state)
        {
            if (animator == null || string.IsNullOrWhiteSpace(state))
                return false;

            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            if (info.IsName(state))
                return true;

            int shortHash = Animator.StringToHash(state);
            int fullHash = Animator.StringToHash("Base Layer." + state);
            return info.shortNameHash == shortHash || info.fullPathHash == fullHash;
        }

        private static bool IsLoopingSeraphimAnimation(int animationId)
        {
            return animationId == AnimIdle ||
                   animationId == AnimIdleFast ||
                   animationId == AnimAttackLoop;
        }

        private static bool IsLoopingSeraphimAnimation(string state)
        {
            return string.Equals(state, GetAnimationState(AnimIdle), StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(state, GetAnimationState(AnimIdleFast), StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(state, GetAnimationState(AnimAttackLoop), StringComparison.OrdinalIgnoreCase);
        }

        private static string GetAnimationState(int animationId)
        {
            switch (animationId)
            {
                case AnimAwakening:
                    return "Ophanim|awakening_2";
                case AnimIdle:
                    return "Ophanim|idle_rotation_2";
                case AnimIdleFast:
                    return "Ophanim|idle_fast_rotation_2";
                case AnimAttackStart:
                    return "Ophanim|atack_wheel_start_2";
                case AnimAttackLoop:
                    return "Ophanim|atack_wheel_2";
                case AnimAttackEnd:
                    return "Ophanim|atack_wheel_end_2";
                default:
                    return string.Empty;
            }
        }

        private void PlayRandomVoiceNetworked()
        {
            AudioClip[] clips = ContractAssetLoader.SeraphimVoiceClips;
            if (clips == null || clips.Length == 0)
                return;

            int index = UnityEngine.Random.Range(0, clips.Length);
            PlayVoiceClientRpc(index);
        }

        private void FacePosition(Vector3 target, float degreesPerSecond)
        {
            Vector3 direction = (target - transform.position).normalized;
            if (direction.sqrMagnitude < 0.01f)
                return;

            Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, Mathf.Max(1f, degreesPerSecond) * Time.deltaTime);
        }

        private Vector3 GetBeamOrigin()
        {
            return transform.position + transform.up * Mathf.Clamp(_scale * 0.28f, 2f, 6f);
        }

        private static PlayerControllerB FindPlayerByClientId(ulong clientId)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player != null && player.actualClientId == clientId)
                    return player;
            }

            return null;
        }

        private static CongregantAI FindCultistByNetworkObjectId(ulong networkObjectId)
        {
            if (networkObjectId == 0UL)
                return null;

            try
            {
                var spawned = NetworkManager.Singleton?.SpawnManager?.SpawnedObjects;
                if (spawned != null &&
                    spawned.TryGetValue(networkObjectId, out NetworkObject networkObject) &&
                    networkObject != null)
                {
                    CongregantAI cultist = networkObject.GetComponent<CongregantAI>();
                    if (cultist != null)
                        return cultist;
                }
            }
            catch
            {
            }

            CongregantAI[] cultists = FindObjectsOfType<CongregantAI>();
            for (int i = 0; i < cultists.Length; i++)
            {
                CongregantAI cultist = cultists[i];
                if (cultist != null && GetNetworkObjectId(cultist) == networkObjectId)
                    return cultist;
            }

            return null;
        }

        private static Vector3 GetPlayerAimPoint(PlayerControllerB player)
        {
            if (player == null)
                return Vector3.zero;
            if (player.gameplayCamera != null && player == (GameNetworkManager.Instance?.localPlayerController ?? StartOfRound.Instance?.localPlayerController))
                return player.gameplayCamera.transform.position;
            return player.transform.position + Vector3.up * 1.45f;
        }

        private static double GetNetworkTime()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null && manager.IsListening)
                return manager.ServerTime.Time;
            return Time.time;
        }

        private bool IsServerAuthority()
        {
            if (NetworkManager.Singleton == null)
                return true;
            return NetworkManager.Singleton.IsServer || IsServer;
        }

        [ClientRpc]
        private void InitializeClientRpc(Vector3 ritualPoint, Quaternion ritualRotation, float scale, float hoverHeight, float riseDuration, double riseStartNetworkTime)
        {
            _ritualPoint = ritualPoint;
            _ritualRotation = ritualRotation;
            _scale = Mathf.Clamp(scale, 1f, 24f);
            _hoverHeight = Mathf.Clamp(hoverHeight, 6f, 90f);
            _riseDuration = Mathf.Clamp(riseDuration, 1f, 12f);
            _riseStartPosition = ritualPoint - Vector3.up * Mathf.Max(7f, _scale * 1.05f);
            _hoverBasePosition = ritualPoint + Vector3.up * _hoverHeight;
            _riseStartNetworkTime = riseStartNetworkTime;
            _initialized = true;
            _rising = true;
            float progress = Mathf.Clamp01((float)(GetNetworkTime() - _riseStartNetworkTime) / Mathf.Max(0.1f, _riseDuration));
            float eased = progress * progress * (3f - 2f * progress);
            transform.position = GetRisePosition(eased);
            transform.rotation = ritualRotation;
            transform.localScale = Vector3.one * _scale;
            EnsureRuntimeComponentsSafe();
            PlayGlobalChantLocal();
            PlayAnimationLocal(AnimAwakening);
            PlayRiseEffectsLocal();
        }

        private static int ResolveLayer(string layerName, int fallback)
        {
            int layer = LayerMask.NameToLayer(layerName);
            return layer >= 0 ? layer : fallback;
        }

        [ClientRpc]
        private void PlayAnimationClientRpc(int animationId)
        {
            PlayAnimationLocal(animationId);
        }

        [ClientRpc]
        private void PlayVoiceClientRpc(int clipIndex)
        {
            PlayVoiceLocal(clipIndex);
        }

        [ClientRpc]
        private void PlayBeamCueClientRpc(Vector3 worldPosition)
        {
            PlayBeamCueLocal(worldPosition);
        }

        [ClientRpc]
        private void PlayExecutionImpactClientRpc(Vector3 worldPosition)
        {
            PlayExecutionImpactLocal(worldPosition);
        }

        [ClientRpc]
        private void BeginBeamClientRpc(int targetKind, ulong targetId, float duration)
        {
            StartBeamLocal(targetKind, targetId, duration);
        }

        [ClientRpc]
        private void EndBeamClientRpc()
        {
            StopBeamLocal();
        }

        // Broadcast cleanup for an execution that was announced everywhere but never resolved into a
        // real death (issue #439): the beam is stopped and the one-shot execution effects are torn
        // down early instead of being left over a victim that is still standing.
        [ClientRpc]
        private void ClearExecutionEffectsClientRpc()
        {
            ClearExecutionEffectsLocal();
        }

        [ClientRpc]
        private void ExplodeBeamClientRpc(int targetKind, ulong targetId, Vector3 impact)
        {
            _beamTargetKind = targetKind;
            _beamTargetId = targetId;
            PlayExplosionLocal(impact);
        }
    }
}
