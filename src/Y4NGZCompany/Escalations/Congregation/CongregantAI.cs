using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.Congregation
{
    internal enum CultistRole
    {
        Red,
        Black,
        White
    }

    internal enum CultistRitualPhase
    {
        Traveling,
        Phase1Idle,
        Phase2RedPray,
        Phase3AllPray,
        Stare,
        Aggro,
        Phase4Demon,
        Ruined,
        Fleeing
    }

    public sealed class CongregantAI : EnemyAI
    {
        private const string MoveSpeedParameter = "MoveSpeed";
        private const string PrayingParameter = "Praying";
        private const string StabParameter = "Stab";
        private const string HitParameter = "Hit";
        private const string DeadParameter = "Dead";
        private const float TravelMoveSpeed = 1.65f;
        private const float VisualWalkFullBlendSpeed = 1.35f;
        private const float MaxAnimationMatchedAggroMoveSpeed = 2.25f;
        private const float SeraphimFleeMoveSpeed = 4.6f;
        private const float AnimatorWalkReferenceSpeed = 1.65f;
        private const float FootstepMoveThreshold = 0.45f;
        private const float FootstepPhaseA = 0.06f;
        private const float FootstepPhaseB = 0.56f;
        private const float FootstepVolume = 0.68f;
        private const float StabVolume = 0.82f;
        private const float VisualGroundAnchorOffset = -0.08f;
        private const int ScanNodeLayer = 22;

        private NavMeshAgent _agent;
        private Animator _animator;
        private AudioSource _audioSource;
        private AudioSource _sfxAudioSource;
        private ScanNodeProperties _scanNode;
        private CultistRole _role;
        private CultistRitualPhase _phase = CultistRitualPhase.Traveling;
        private Vector3 _ritualPoint;
        private Vector3 _ritualSpot;
        private int _index;
        private bool _initialized;
        private bool _runtimeReady;
        private bool _aggroed;
        private bool _deadHandled;
        private PlayerControllerB _targetPlayer;
        private ulong _targetClientId;
        private Vector3 _fleeFromPoint;
        private Vector3 _forcedFleeDirection;
        private float _nextDestinationTime;
        private float _nextAttackTime;
        private int _playerDamageSerial;
        private int _lastAppliedPlayerDamageSerial;
        private float _nextFleeDestinationTime;
        private float _nextVisualTickTime;
        private float _lastSyncTime;
        private Vector3 _lastAnimationSamplePosition;
        private float _lastAnimationSampleTime;
        private bool _hasAnimationMovementSample;
        private bool _locomotionOffsetApplied;
        private float _walkCycleOffset;
        private float _lastWalkCycle = -1f;
        private int[] _footstepBag = Array.Empty<int>();
        private int _footstepBagCursor;
        private int _lastFootstepClipIndex = -1;
        private RuntimeAnimatorController _baseAnimatorController;
        private AnimatorOverrideController _fleeAnimatorController;
        private bool _fleeAnimationOverrideActive;
        private bool _hasForcedFleeDirection;
        private bool _seraphimExecutionLocked;
        private bool _visualGroundAnchorApplied;
        private readonly NavMeshPath _navPath = new NavMeshPath();

        internal CultistRole Role => _role;
        internal bool IsWhiteCultist => _role == CultistRole.White;
        internal bool IsAggroed => _aggroed;
        internal bool IsFleeingFromSeraphim => _phase == CultistRitualPhase.Fleeing;
        internal bool IsSeraphimExecutionLocked => _seraphimExecutionLocked;
        internal bool HasReachedRitualSpot => ReachedDestination(1.35f) || HorizontalDistance(transform.position, _ritualSpot) <= 1.45f;

        private static float AnimationMatchedAggroMoveSpeed => Mathf.Clamp(
            ContractsBootstrap.CultistAggroMoveSpeed.Value,
            1f,
            MaxAnimationMatchedAggroMoveSpeed);

        internal void InitializeServer(CultistRole role, Vector3 ritualPoint, Vector3 ritualSpot, int index)
        {
            _role = role;
            _ritualPoint = ritualPoint;
            _ritualSpot = ritualSpot;
            _index = index;
            _phase = CultistRitualPhase.Traveling;
            _initialized = true;
            _aggroed = false;
            _targetPlayer = null;
            _targetClientId = 0UL;
            _fleeFromPoint = ritualPoint;
            _forcedFleeDirection = Vector3.zero;
            _hasForcedFleeDirection = false;
            _seraphimExecutionLocked = false;
            _nextFleeDestinationTime = 0f;
            ConfigureAnimationPhaseOffset();
            enemyHP = Mathf.Max(1, ContractsBootstrap.CultistHealth.Value);
            isEnemyDead = false;
            isOutside = true;
            ventAnimationFinished = true;
            EnsureRuntimeComponents();
            SnapToNavMesh(transform.position, 6f);
            SetDestinationThrottled(_ritualSpot, 0f, validatePath: true);
            ApplyAnimationState(forceIdlePose: false);
            ApplyLocomotionCycleOffset(force: true);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Cultist {_index} initialized role={_role} spawn={transform.position}, ritualSpot={_ritualSpot}, ritual={_ritualPoint}.");
        }

        internal void SyncInitialState()
        {
            if (!IsServerAuthority() || NetworkObject == null || !NetworkObject.IsSpawned)
                return;

            SyncStateClientRpc((int)_role, (int)_phase, _ritualPoint, _ritualSpot, _index, _aggroed, _targetClientId);
        }

        public override void Start()
        {
            EnsureBehaviourStates();
            base.Start();
            EnsureRuntimeComponents();
            enemyHP = Mathf.Max(enemyHP, Mathf.Max(1, ContractsBootstrap.CultistHealth.Value));
            ventAnimationFinished = true;
            if (!_initialized)
            {
                _ritualPoint = transform.position;
                _ritualSpot = transform.position;
            }
            ConfigureAnimationPhaseOffset();
            ApplyAnimationState(forceIdlePose: false);
            ApplyLocomotionCycleOffset(force: false);
        }

        public override void Update()
        {
            base.Update();

            if (!_runtimeReady)
                EnsureRuntimeComponents();

            if (Time.time >= _nextVisualTickTime)
            {
                _nextVisualTickTime = Time.time + 0.04f;
                UpdateAnimationMoveSpeed();
            }

            if (isEnemyDead)
            {
                HandleDeadState();
                return;
            }

            if (!IsServerAuthority())
                return;

            if (_agent == null || !_agent.enabled)
                return;

            EnsureOnNavMesh();

            switch (_phase)
            {
                case CultistRitualPhase.Traveling:
                    UpdateTravel();
                    break;
                case CultistRitualPhase.Stare:
                    UpdateStare();
                    break;
                case CultistRitualPhase.Aggro:
                    UpdateAggro();
                    break;
                case CultistRitualPhase.Fleeing:
                    UpdateFlee();
                    break;
                case CultistRitualPhase.Phase1Idle:
                case CultistRitualPhase.Phase2RedPray:
                case CultistRitualPhase.Phase3AllPray:
                case CultistRitualPhase.Phase4Demon:
                    UpdateRitualPose();
                    break;
            }

            if (NetworkObject != null && NetworkObject.IsSpawned && Time.time - _lastSyncTime > 4f)
            {
                _lastSyncTime = Time.time;
                SyncInitialState();
            }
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

            TriggerHitLocal();
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                TriggerHitClientRpc();

            try
            {
                base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Cultist base HitEnemy skipped: {e.Message}");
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
            try
            {
                SwitchToBehaviourState(4);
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
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Cultist base KillEnemy skipped: {e.Message}");
            }

            isEnemyDead = true;
            _seraphimExecutionLocked = false;
            StopAgentMotion();
            HandleDeadState();
            if (IsServerAuthority())
                CongregationEscalationState.NotifyCultistKilled(this);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Cultist {_index} killed role={_role}.");
        }

        internal void SetRitualPhaseServer(CultistRitualPhase phase)
        {
            if (isEnemyDead || _aggroed)
                return;

            _phase = phase;
            _targetPlayer = null;
            _targetClientId = 0UL;
            StopAgentMotion();
            ApplyAnimationState(forceIdlePose: false);
            SyncPhaseClientRpc((int)_phase, false, 0UL);
        }

        internal void BeginFleeServer(Vector3 fleeFromPoint)
        {
            BeginFleeServer(fleeFromPoint, Vector3.zero);
        }

        internal void BeginFleeServer(Vector3 fleeFromPoint, Vector3 preferredDirection)
        {
            if (isEnemyDead)
                return;

            _phase = CultistRitualPhase.Fleeing;
            _aggroed = false;
            _seraphimExecutionLocked = false;
            _targetPlayer = null;
            _targetClientId = 0UL;
            _fleeFromPoint = fleeFromPoint;
            preferredDirection.y = 0f;
            _hasForcedFleeDirection = preferredDirection.sqrMagnitude > 0.25f;
            _forcedFleeDirection = _hasForcedFleeDirection ? preferredDirection.normalized : Vector3.zero;
            EnsureAgentReadyForFlee();
            if (_agent != null)
            {
                _agent.speed = Mathf.Max(SeraphimFleeMoveSpeed, AnimationMatchedAggroMoveSpeed);
                _agent.stoppingDistance = 0.55f;
                _agent.autoBraking = false;
                _agent.isStopped = false;
            }

            ApplyAnimationState(forceIdlePose: false);
            ApplyLocomotionCycleOffset(force: true);
            _nextDestinationTime = 0f;
            PickFleeDestination(force: true);
            SyncPhaseClientRpc((int)_phase, false, 0UL);
        }

        internal void BeginSeraphimExecutionServer()
        {
            if (isEnemyDead)
                return;

            _phase = CultistRitualPhase.Phase4Demon;
            _aggroed = false;
            _seraphimExecutionLocked = true;
            _targetPlayer = null;
            _targetClientId = 0UL;
            _hasForcedFleeDirection = false;
            _forcedFleeDirection = Vector3.zero;
            StopAgentMotion();
            if (_agent != null)
                _agent.enabled = false;
            ApplyAnimationState(forceIdlePose: true);
            SyncPhaseClientRpc((int)_phase, false, 0UL);
        }

        internal void SetSeraphimExecutionPositionServer(Vector3 position)
        {
            if (isEnemyDead)
                return;

            if (_agent != null && _agent.enabled)
                _agent.enabled = false;
            transform.position = position;
            FacePosition(_ritualPoint, instant: false);
        }

        internal void BeginStareServer(PlayerControllerB target)
        {
            if (isEnemyDead)
                return;

            _phase = CultistRitualPhase.Stare;
            _targetPlayer = target;
            _targetClientId = target != null ? target.actualClientId : 0UL;
            _hasForcedFleeDirection = false;
            StopAgentMotion();
            FaceTargetInstant(target);
            ApplyAnimationState(forceIdlePose: true);
            SyncPhaseClientRpc((int)_phase, false, _targetClientId);
        }

        internal void BeginAggroServer(PlayerControllerB target)
        {
            if (isEnemyDead || IsWhiteCultist)
                return;

            _phase = CultistRitualPhase.Aggro;
            _aggroed = true;
            _targetPlayer = target;
            _targetClientId = target != null ? target.actualClientId : 0UL;
            _hasForcedFleeDirection = false;
            if (_agent != null)
            {
                _agent.speed = AnimationMatchedAggroMoveSpeed;
                _agent.stoppingDistance = Mathf.Max(0.35f, ContractsBootstrap.CultistAttackRange.Value * 0.75f);
                _agent.autoBraking = false;
            }
            ApplyAnimationState(forceIdlePose: false);
            ApplyLocomotionCycleOffset(force: true);
            SyncPhaseClientRpc((int)_phase, true, _targetClientId);
        }

        internal void ResumeRitualAfterStareServer(CultistRitualPhase phase)
        {
            if (isEnemyDead)
                return;

            _aggroed = false;
            _phase = phase;
            _targetPlayer = null;
            _targetClientId = 0UL;
            _hasForcedFleeDirection = false;
            StopAgentMotion();
            ApplyAnimationState(forceIdlePose: false);
            if (_phase == CultistRitualPhase.Traveling || _phase == CultistRitualPhase.Aggro)
                ApplyLocomotionCycleOffset(force: true);
            SyncPhaseClientRpc((int)_phase, false, 0UL);
        }

        private void UpdateTravel()
        {
            if (!HasReachedRitualSpot)
                SetDestinationThrottled(_ritualSpot, 0.4f, validatePath: true);
            else
            {
                StopAgentMotion();
                FacePosition(_ritualPoint, instant: false);
            }
        }

        private void UpdateRitualPose()
        {
            StopAgentMotion();
            FacePosition(_ritualPoint, instant: false);
        }

        private void UpdateStare()
        {
            StopAgentMotion();
            if (_targetPlayer == null || _targetPlayer.isPlayerDead)
                _targetPlayer = FindPlayerByClientId(_targetClientId);
            FaceTargetInstant(_targetPlayer);
        }

        private void UpdateAggro()
        {
            if (IsWhiteCultist)
            {
                ResumeRitualAfterStareServer(CultistRitualPhase.Phase3AllPray);
                return;
            }

            PlayerControllerB target = ResolveAggroTarget();
            if (target == null)
            {
                StopAgentMotion();
                return;
            }

            _targetPlayer = target;
            _targetClientId = target.actualClientId;
            float distance = Vector3.Distance(transform.position, target.transform.position);
            FacePosition(GetPlayerAimPoint(target), instant: distance <= 3f);
            SetDestinationThrottled(target.transform.position, 0.16f, validatePath: false);

            if (distance > Mathf.Max(0.5f, ContractsBootstrap.CultistAttackRange.Value) || Time.time < _nextAttackTime)
                return;

            _nextAttackTime = Time.time + Mathf.Max(0.25f, ContractsBootstrap.CultistAttackCooldownSeconds.Value);
            TriggerStabNetworked();
            try
            {
                ApplyAuthoritativePlayerDamage(
                    target,
                    Mathf.Max(1, ContractsBootstrap.CultistAttackDamage.Value),
                    CauseOfDeath.Stabbing);
                PlayStabHitNetworked();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Cultist stab damage skipped: {e.Message}");
            }
        }

        private void UpdateFlee()
        {
            EnsureAgentReadyForFlee();
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            if (Time.time >= _nextFleeDestinationTime || ReachedDestination(1.4f))
                PickFleeDestination(force: false);
        }

        private void EnsureAgentReadyForFlee()
        {
            if (_agent == null)
                _agent = agent != null ? agent : GetComponent<NavMeshAgent>();
            if (_agent == null)
                return;

            if (!_agent.enabled)
            {
                // NavMeshAgent.OnEnable logs "Failed to create agent because it is not close enough
                // to the NavMesh" when the transform sits off-mesh, so project first and enable second.
                transform.position = ResolveNavMeshPosition(transform.position, 14f);
                try
                {
                    _agent.enabled = true;
                }
                catch
                {
                    return;
                }
            }

            if (!_agent.isOnNavMesh)
                SnapToNavMesh(transform.position, 14f);

            if (_agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                _agent.speed = Mathf.Max(SeraphimFleeMoveSpeed, AnimationMatchedAggroMoveSpeed);
                _agent.stoppingDistance = 0.55f;
                _agent.autoBraking = false;
            }
        }

        private void PickFleeDestination(bool force)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            Vector3 away = _hasForcedFleeDirection
                ? _forcedFleeDirection.WithCultY(0f)
                : (transform.position - _fleeFromPoint).WithCultY(0f);
            if (away.sqrMagnitude < 0.25f)
                away = UnityEngine.Random.insideUnitSphere.WithCultY(0f);
            if (away.sqrMagnitude < 0.25f)
                away = transform.forward.WithCultY(0f);
            away.Normalize();

            Vector3 best = Vector3.zero;
            bool found = false;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = _hasForcedFleeDirection
                    ? UnityEngine.Random.Range(-28f, 28f)
                    : UnityEngine.Random.Range(-58f, 58f);
                float distance = _hasForcedFleeDirection
                    ? UnityEngine.Random.Range(42f, 78f)
                    : UnityEngine.Random.Range(22f, 46f);
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * away;
                Vector3 candidate = transform.position + direction * distance;
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 12f, NavMesh.AllAreas))
                    continue;

                _navPath.ClearCorners();
                if (!NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, _navPath) || _navPath.status == NavMeshPathStatus.PathInvalid)
                    continue;

                best = hit.position;
                found = true;
                break;
            }

            if (!found)
                best = ResolveNavMeshPosition(transform.position + away * (_hasForcedFleeDirection ? 58f : 28f), 22f);

            if (force)
                _nextDestinationTime = 0f;
            SetDestinationThrottled(best, 0.05f, validatePath: false);
            _nextFleeDestinationTime = Time.time + UnityEngine.Random.Range(2.2f, 4.1f);
        }

        private PlayerControllerB ResolveAggroTarget()
        {
            if (_targetPlayer != null && _targetPlayer.isPlayerControlled && !_targetPlayer.isPlayerDead)
                return _targetPlayer;

            PlayerControllerB byId = FindPlayerByClientId(_targetClientId);
            if (byId != null && byId.isPlayerControlled && !byId.isPlayerDead)
                return byId;

            PlayerControllerB best = null;
            float bestDistance = float.MaxValue;
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            foreach (PlayerControllerB player in players)
            {
                if (player == null || !player.isPlayerControlled || player.isPlayerDead)
                    continue;
                float distance = Vector3.Distance(transform.position, player.transform.position);
                if (distance < bestDistance)
                {
                    best = player;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private void EnsureRuntimeComponents()
        {
            if (_agent == null)
                _agent = agent != null ? agent : GetComponent<NavMeshAgent>();
            if (agent == null && _agent != null)
                agent = _agent;

            if (_animator == null)
                _animator = creatureAnimator != null ? creatureAnimator : GetComponentInChildren<Animator>(true);
            if (creatureAnimator == null && _animator != null)
                creatureAnimator = _animator;

            if (_audioSource == null)
            {
                _audioSource = creatureSFX != null ? creatureSFX : GetComponent<AudioSource>();
                if (_audioSource == null)
                    _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.spatialBlend = 1f;
                _audioSource.rolloffMode = AudioRolloffMode.Linear;
                _audioSource.minDistance = 3f;
                _audioSource.maxDistance = 35f;
                _audioSource.volume = 0f;
                _audioSource.mute = true;
                _audioSource.clip = null;
                _audioSource.Stop();
                _audioSource.priority = 78;
                if (creatureSFX == null)
                    creatureSFX = _audioSource;
            }

            if (_sfxAudioSource == null)
                _sfxAudioSource = EnsureLocalSfxSource();

            EnsureHitDetectionWired();
            EnsureScanNode();

            if (_agent != null)
            {
                _agent.speed = _phase == CultistRitualPhase.Aggro
                    ? AnimationMatchedAggroMoveSpeed
                    : _phase == CultistRitualPhase.Fleeing
                        ? Mathf.Max(SeraphimFleeMoveSpeed, AnimationMatchedAggroMoveSpeed)
                        : TravelMoveSpeed;
                _agent.angularSpeed = 720f;
                _agent.acceleration = 12f;
                _agent.stoppingDistance = _phase == CultistRitualPhase.Aggro
                    ? Mathf.Max(0.35f, ContractsBootstrap.CultistAttackRange.Value * 0.75f)
                    : _phase == CultistRitualPhase.Fleeing
                        ? 0.55f
                        : 0.8f;
                _agent.radius = 0.42f;
                _agent.height = 2.35f;
                _agent.baseOffset = 0f;
                _agent.autoBraking = _phase != CultistRitualPhase.Aggro && _phase != CultistRitualPhase.Fleeing;
                _agent.updateRotation = true;
                _agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
                _agent.avoidancePriority = Mathf.Clamp(45 + _index, 0, 99);
            }

            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                ApplyVisualGroundAnchor();
            }

            _runtimeReady = _agent != null && _animator != null;
        }

        private void ApplyVisualGroundAnchor()
        {
            if (_visualGroundAnchorApplied || _animator == null || _animator.transform == null || _animator.transform == transform)
                return;

            Transform visualRoot = _animator.transform;
            Vector3 localPosition = visualRoot.localPosition;
            if (localPosition.y > -0.25f && localPosition.y < 0.25f)
            {
                localPosition.y += VisualGroundAnchorOffset;
                visualRoot.localPosition = localPosition;
            }

            _visualGroundAnchorApplied = true;
        }

        private void EnsureScanNode()
        {
            if (_scanNode != null)
            {
                ConfigureScanNode(_scanNode);
                return;
            }

            Transform existing = transform.Find("ScanNode") ?? transform.Find("CultistScanNode");
            GameObject scanObject = existing != null
                ? existing.gameObject
                : new GameObject("ScanNode");
            scanObject.name = "ScanNode";
            scanObject.transform.SetParent(transform, false);
            scanObject.transform.localPosition = new Vector3(0f, 1.2f, 0f);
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

            BoxCollider box = scanObject.GetComponent<BoxCollider>();
            if (box == null)
                box = scanObject.AddComponent<BoxCollider>();
            box.enabled = true;
            box.isTrigger = true;
            box.center = Vector3.zero;
            box.size = new Vector3(1.15f, 2.15f, 1.15f);

            _scanNode = scanObject.GetComponent<ScanNodeProperties>();
            if (_scanNode == null)
                _scanNode = scanObject.AddComponent<ScanNodeProperties>();

            ConfigureScanNode(_scanNode);
        }

        private void ConfigureScanNode(ScanNodeProperties scanNode)
        {
            if (scanNode == null)
                return;

            scanNode.gameObject.name = "ScanNode";
            scanNode.gameObject.layer = ResolveLayer("ScanNode", ScanNodeLayer);
            scanNode.headerText = _role == CultistRole.White ? "Cult Leader" : "Cultist";
            scanNode.subText = "The Congregation";
            scanNode.maxRange = 32;
            scanNode.minRange = 1;
            scanNode.requiresLineOfSight = false;
            scanNode.nodeType = 1;
            scanNode.creatureScanID = -1;
            scanNode.scrapValue = 0;
        }

        private static int ResolveLayer(string layerName, int fallback)
        {
            int layer = LayerMask.NameToLayer(layerName);
            return layer >= 0 ? layer : fallback;
        }

        private AudioSource EnsureLocalSfxSource()
        {
            Transform child = transform.Find("CultistRuntimeSFX");
            GameObject audioObject;
            if (child == null)
            {
                audioObject = new GameObject("CultistRuntimeSFX");
                audioObject.transform.SetParent(transform, false);
                audioObject.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            }
            else
            {
                audioObject = child.gameObject;
            }

            var source = audioObject.GetComponent<AudioSource>();
            if (source == null)
                source = audioObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2.25f;
            source.maxDistance = 42f;
            source.priority = 72;
            source.volume = 1f;
            source.mute = false;
            return source;
        }

        private void ConfigureAnimationPhaseOffset()
        {
            _walkCycleOffset = Mathf.Repeat((_index * 0.173f) + ((int)_role * 0.131f), 1f);
            _locomotionOffsetApplied = false;
            _lastWalkCycle = -1f;
        }

        private void ApplyLocomotionCycleOffset(bool force)
        {
            if (_animator == null || (!force && _locomotionOffsetApplied))
                return;

            try
            {
                _animator.Play("Idle", 0, _walkCycleOffset);
                _animator.Update(0f);
                _locomotionOffsetApplied = true;
                _lastWalkCycle = -1f;
            }
            catch
            {
            }
        }

        private void EnsureBehaviourStates()
        {
            if (enemyBehaviourStates != null && enemyBehaviourStates.Length > 0)
                return;

            enemyBehaviourStates = new[]
            {
                new EnemyBehaviourState { name = "Traveling", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Ritual", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Stare", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Aggro", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Dead", IsAnimTrigger = false, parameterString = DeadParameter, boolValue = true },
            };
        }

        private void ApplyAnimationState(bool forceIdlePose)
        {
            if (_animator == null)
                return;

            bool praying = ShouldPrayInCurrentPhase() && !_aggroed && !isEnemyDead && !forceIdlePose;
            if (_phase == CultistRitualPhase.Fleeing && !isEnemyDead && !forceIdlePose)
                ApplyFleeAnimationOverride();
            else
                RestoreBaseAnimationControllerIfNeeded();

            TrySetBool(PrayingParameter, praying);
            TrySetBool(DeadParameter, isEnemyDead);
            if (forceIdlePose)
                SnapToIdlePose();
        }

        private void ApplyFleeAnimationOverride()
        {
            if (_animator == null || _fleeAnimationOverrideActive)
                return;

            AnimationClip fleeClip = ResolveFleeAnimationClip();
            if (fleeClip == null)
                return;

            RuntimeAnimatorController current = _animator.runtimeAnimatorController;
            if (current == null)
                return;

            if (_baseAnimatorController == null)
            {
                var currentOverride = current as AnimatorOverrideController;
                _baseAnimatorController = currentOverride != null ? currentOverride.runtimeAnimatorController : current;
            }

            if (_baseAnimatorController == null)
                return;

            var overrideController = new AnimatorOverrideController(_baseAnimatorController);
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            overrideController.GetOverrides(overrides);

            bool replaced = false;
            for (int i = 0; i < overrides.Count; i++)
            {
                AnimationClip original = overrides[i].Key;
                if (!ShouldReplaceWithFleeClip(original))
                    continue;

                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(original, fleeClip);
                replaced = true;
            }

            if (!replaced)
                return;

            overrideController.ApplyOverrides(overrides);
            _fleeAnimatorController = overrideController;
            _animator.runtimeAnimatorController = _fleeAnimatorController;
            _fleeAnimationOverrideActive = true;
            _locomotionOffsetApplied = false;
            TrySetFloat(MoveSpeedParameter, 1f);
        }

        private void RestoreBaseAnimationControllerIfNeeded()
        {
            if (!_fleeAnimationOverrideActive)
                return;

            if (_animator != null && _baseAnimatorController != null)
                _animator.runtimeAnimatorController = _baseAnimatorController;

            _fleeAnimatorController = null;
            _fleeAnimationOverrideActive = false;
            _locomotionOffsetApplied = false;
            if (_animator != null)
                _animator.speed = 1f;
        }

        private AnimationClip ResolveFleeAnimationClip()
        {
            switch (_role)
            {
                case CultistRole.Red:
                    return ContractAssetLoader.CultistRedStumbleRunClip;
                case CultistRole.Black:
                    return ContractAssetLoader.CultistBlackStumbleRunClip;
                default:
                    return null;
            }
        }

        private static bool ShouldReplaceWithFleeClip(AnimationClip clip)
        {
            if (clip == null || string.IsNullOrWhiteSpace(clip.name))
                return false;

            string name = clip.name.ToLowerInvariant();
            if (name.Contains("idle") || name.Contains("pray") || name.Contains("stab") || name.Contains("death") || name.Contains("hit"))
                return false;

            return name.Contains("attackwalk") || name.Contains("walk") || name.Contains("run") || name.Contains("locomotion");
        }

        private bool ShouldPrayInCurrentPhase()
        {
            if (_phase == CultistRitualPhase.Phase3AllPray)
                return true;
            return _phase == CultistRitualPhase.Phase2RedPray && _role == CultistRole.Red;
        }

        private void SnapToIdlePose()
        {
            if (_animator == null)
                return;

            TrySetBool(PrayingParameter, false);
            TrySetFloat(MoveSpeedParameter, 0f);
            try
            {
                _animator.Play("Idle", 0, 0f);
                _animator.Update(0f);
            }
            catch
            {
            }
        }

        private void UpdateAnimationMoveSpeed()
        {
            if (_animator == null)
                return;

            float speed = 0f;
            bool movingPhase = _phase == CultistRitualPhase.Traveling || _phase == CultistRitualPhase.Aggro || _phase == CultistRitualPhase.Fleeing;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh && !_agent.isStopped)
                speed = _agent.velocity.WithCultY(0f).magnitude;
            if (movingPhase)
                speed = Mathf.Max(speed, SampleNetworkTransformMoveSpeed());

            float normalizedMoveSpeed = 0f;
            if (speed > 0.05f)
            {
                normalizedMoveSpeed = Mathf.Clamp01(speed / VisualWalkFullBlendSpeed);
                if (speed > 0.25f)
                    normalizedMoveSpeed = Mathf.Max(normalizedMoveSpeed, 0.78f);
            }

            TrySetFloat(MoveSpeedParameter, normalizedMoveSpeed);
            TrySetBool(DeadParameter, isEnemyDead);
            UpdateAnimatorPlaybackSpeed(speed, normalizedMoveSpeed);
            UpdateFootstepAudio(normalizedMoveSpeed);
        }

        private float SampleNetworkTransformMoveSpeed()
        {
            Vector3 currentPosition = transform.position;
            float now = Time.time;
            if (!_hasAnimationMovementSample || now <= _lastAnimationSampleTime)
            {
                _lastAnimationSamplePosition = currentPosition;
                _lastAnimationSampleTime = now;
                _hasAnimationMovementSample = true;
                return 0f;
            }

            float deltaTime = Mathf.Max(0.001f, now - _lastAnimationSampleTime);
            float speed = HorizontalDistance(currentPosition, _lastAnimationSamplePosition) / deltaTime;
            _lastAnimationSamplePosition = currentPosition;
            _lastAnimationSampleTime = now;
            float maxSampleSpeed = _phase == CultistRitualPhase.Fleeing
                ? SeraphimFleeMoveSpeed + 1.25f
                : AnimationMatchedAggroMoveSpeed + 1f;
            return Mathf.Clamp(speed, 0f, maxSampleSpeed);
        }

        private void UpdateAnimatorPlaybackSpeed(float worldSpeed, float normalizedMoveSpeed)
        {
            if (_animator == null)
                return;

            if (isEnemyDead)
            {
                _animator.speed = 1f;
                return;
            }

            bool locomotionState = true;
            try
            {
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
                locomotionState = state.IsName("Idle");
            }
            catch
            {
            }

            if (!locomotionState || normalizedMoveSpeed <= 0.01f || _phase == CultistRitualPhase.Stare)
            {
                _animator.speed = 1f;
                return;
            }

            float maxPlayback = _phase == CultistRitualPhase.Fleeing ? 1.85f : 1.45f;
            _animator.speed = Mathf.Clamp(worldSpeed / AnimatorWalkReferenceSpeed, 0.85f, maxPlayback);
        }

        private void UpdateFootstepAudio(float normalizedMoveSpeed)
        {
            if (_animator == null || _sfxAudioSource == null || isEnemyDead)
                return;
            if (normalizedMoveSpeed < FootstepMoveThreshold
                || (_phase != CultistRitualPhase.Traveling && _phase != CultistRitualPhase.Aggro && _phase != CultistRitualPhase.Fleeing))
            {
                _lastWalkCycle = -1f;
                return;
            }

            try
            {
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
                if (!state.IsName("Idle"))
                {
                    _lastWalkCycle = -1f;
                    return;
                }

                float cycle = Mathf.Repeat(state.normalizedTime, 1f);
                if (_lastWalkCycle >= 0f)
                {
                    if (CrossedFootstepPhase(_lastWalkCycle, cycle, FootstepPhaseA)
                        || CrossedFootstepPhase(_lastWalkCycle, cycle, FootstepPhaseB))
                    {
                        PlayFootstepLocal();
                    }
                }

                _lastWalkCycle = cycle;
            }
            catch
            {
                _lastWalkCycle = -1f;
            }
        }

        private static bool CrossedFootstepPhase(float previous, float current, float phase)
        {
            if (previous <= current)
                return previous < phase && current >= phase;
            return previous < phase || current >= phase;
        }

        private void PlayFootstepLocal()
        {
            AudioClip[] clips = ContractAssetLoader.CultistFootstepClips;
            if (clips == null || clips.Length == 0 || _sfxAudioSource == null)
                return;

            int index = NextFootstepClipIndex(clips.Length);
            AudioClip clip = index >= 0 && index < clips.Length ? clips[index] : null;
            if (clip == null)
                return;

            _sfxAudioSource.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
            _sfxAudioSource.PlayOneShot(clip, FootstepVolume * UnityEngine.Random.Range(0.82f, 1f));
            _sfxAudioSource.pitch = 1f;
        }

        private int NextFootstepClipIndex(int clipCount)
        {
            if (clipCount <= 0)
                return -1;

            if (_footstepBag == null || _footstepBag.Length != clipCount || _footstepBagCursor >= _footstepBag.Length)
                RefillFootstepBag(clipCount);

            int index = _footstepBag[Mathf.Clamp(_footstepBagCursor, 0, _footstepBag.Length - 1)];
            _footstepBagCursor++;
            _lastFootstepClipIndex = index;
            return index;
        }

        private void RefillFootstepBag(int clipCount)
        {
            _footstepBag = new int[clipCount];
            for (int i = 0; i < clipCount; i++)
                _footstepBag[i] = i;

            for (int i = 0; i < clipCount; i++)
            {
                int swap = UnityEngine.Random.Range(i, clipCount);
                int value = _footstepBag[i];
                _footstepBag[i] = _footstepBag[swap];
                _footstepBag[swap] = value;
            }

            if (clipCount > 1 && _footstepBag[0] == _lastFootstepClipIndex)
            {
                int value = _footstepBag[0];
                _footstepBag[0] = _footstepBag[1];
                _footstepBag[1] = value;
            }

            _footstepBagCursor = 0;
        }

        private void TriggerStabNetworked()
        {
            TriggerStabLocal();
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                TriggerStabClientRpc();
        }

        private void PlayStabHitNetworked()
        {
            PlayStabHitLocal();
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                PlayStabHitClientRpc();
        }

        private void PlayStabHitLocal()
        {
            if (_sfxAudioSource == null)
                _sfxAudioSource = EnsureLocalSfxSource();

            AudioClip clip = ContractAssetLoader.CultistStabClip;
            if (clip == null || _sfxAudioSource == null)
                return;

            _sfxAudioSource.pitch = UnityEngine.Random.Range(0.97f, 1.04f);
            _sfxAudioSource.PlayOneShot(clip, StabVolume);
            _sfxAudioSource.pitch = 1f;
        }

        private void TriggerStabLocal()
        {
            if (_animator == null)
                return;

            TrySetBool(PrayingParameter, false);
            _animator.speed = 1f;
            TrySetFloat(MoveSpeedParameter, 0f);
            TrySetTrigger(StabParameter);
        }

        private void TriggerHitLocal()
        {
            if (_animator == null)
                return;
            TrySetTrigger(HitParameter);
        }

        private void HandleDeadState()
        {
            StopAgentMotion();
            RestoreBaseAnimationControllerIfNeeded();
            TrySetBool(DeadParameter, true);
        }

        private void SetDestinationThrottled(Vector3 destination, float interval, bool validatePath)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || Time.time < _nextDestinationTime)
                return;

            _nextDestinationTime = Time.time + Mathf.Max(0.02f, interval);
            Vector3 resolved = ResolveNavMeshPosition(destination, 8f);
            if (validatePath)
            {
                _navPath.ClearCorners();
                if (!NavMesh.CalculatePath(transform.position, resolved, NavMesh.AllAreas, _navPath) || _navPath.status == NavMeshPathStatus.PathInvalid)
                    return;
            }

            try
            {
                _agent.isStopped = false;
                _agent.SetDestination(resolved);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Cultist destination skipped: {e.Message}");
            }
        }

        private bool ReachedDestination(float distance)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;
            if (_agent.pathPending)
                return false;
            return _agent.remainingDistance <= distance;
        }

        private void StopAgentMotion()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            try
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
            catch
            {
            }
        }

        private void EnsureOnNavMesh()
        {
            if (_agent == null || !_agent.enabled || _agent.isOnNavMesh)
                return;
            SnapToNavMesh(transform.position, 8f);
        }

        private void SnapToNavMesh(Vector3 origin, float maxDistance)
        {
            if (_agent == null || !_agent.enabled)
                return;

            Vector3 target = ResolveNavMeshPosition(origin, maxDistance);
            try
            {
                _agent.Warp(target);
            }
            catch
            {
                transform.position = target;
            }
        }

        private static Vector3 ResolveNavMeshPosition(Vector3 origin, float maxDistance)
        {
            if (NavMesh.SamplePosition(origin, out NavMeshHit hit, maxDistance, NavMesh.AllAreas))
                return hit.position;
            return origin;
        }

        private void FaceTargetInstant(PlayerControllerB target)
        {
            if (target != null)
                FacePosition(GetPlayerAimPoint(target), instant: true);
        }

        private void FacePosition(Vector3 target, bool instant)
        {
            Vector3 flat = (target - transform.position).WithCultY(0f);
            if (flat.sqrMagnitude < 0.01f)
                return;

            Quaternion look = Quaternion.LookRotation(flat.normalized, Vector3.up);
            transform.rotation = instant
                ? look
                : Quaternion.RotateTowards(transform.rotation, look, 360f * Time.deltaTime);
        }

        private void EnsureHitDetectionWired()
        {
            if (GetComponentInChildren<EnemyAICollisionDetect>(true) != null)
                return;

            var rootCollider = GetComponent<CapsuleCollider>();
            if (rootCollider == null)
                rootCollider = gameObject.AddComponent<CapsuleCollider>();
            rootCollider.height = 2.35f;
            rootCollider.radius = 0.45f;
            rootCollider.center = new Vector3(0f, 1.17f, 0f);
            rootCollider.isTrigger = true;
            WireEnemyCollision(gameObject);

            var hitbox = new GameObject("CultistCollision");
            hitbox.transform.SetParent(transform, false);
            hitbox.transform.localPosition = new Vector3(0f, 1.17f, 0f);
            hitbox.layer = gameObject.layer;
            try
            {
                hitbox.tag = "Enemy";
            }
            catch
            {
            }

            var collider = hitbox.AddComponent<CapsuleCollider>();
            collider.isTrigger = true;
            collider.radius = 0.52f;
            collider.height = 2.35f;
            collider.center = Vector3.zero;

            var rb = hitbox.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            WireEnemyCollision(hitbox);
        }

        private void WireEnemyCollision(GameObject host)
        {
            var detect = host.GetComponent<EnemyAICollisionDetect>();
            if (detect == null)
                detect = host.AddComponent<EnemyAICollisionDetect>();
            detect.mainScript = this;
            detect.onlyCollideWhenGrounded = false;
        }

        private void TrySetBool(string parameter, bool value)
        {
            if (_animator == null || string.IsNullOrWhiteSpace(parameter))
                return;
            try
            {
                _animator.SetBool(parameter, value);
            }
            catch
            {
            }
        }

        private void TrySetFloat(string parameter, float value)
        {
            if (_animator == null || string.IsNullOrWhiteSpace(parameter))
                return;
            try
            {
                _animator.SetFloat(parameter, value);
            }
            catch
            {
            }
        }

        private void TrySetTrigger(string parameter)
        {
            if (_animator == null || string.IsNullOrWhiteSpace(parameter))
                return;
            try
            {
                _animator.ResetTrigger(parameter);
                _animator.SetTrigger(parameter);
            }
            catch
            {
            }
        }

        private bool IsServerAuthority()
        {
            if (NetworkManager.Singleton == null)
                return true;
            return NetworkManager.Singleton.IsServer || IsServer;
        }

        private void ApplyAuthoritativePlayerDamage(PlayerControllerB victim, int damage, CauseOfDeath causeOfDeath)
        {
            if (victim == null || damage <= 0 || victim.isPlayerDead || !victim.isPlayerControlled)
                return;

            // PlayerControllerB.DamagePlayer is victim-owner-only (it early-returns unless IsOwner),
            // so the server announces the hit and only the owning client invokes vanilla damage.
            if (!IsServerAuthority())
                return;

            if (NetworkObject == null || !NetworkObject.IsSpawned)
            {
                if (victim.IsOwner)
                    victim.DamagePlayer(damage, hasDamageSFX: true, callRPC: true, causeOfDeath);
                return;
            }

            ApplyAuthoritativePlayerDamageClientRpc(
                victim.actualClientId,
                damage,
                (int)causeOfDeath,
                ++_playerDamageSerial);
        }

        [ClientRpc]
        private void ApplyAuthoritativePlayerDamageClientRpc(ulong victimClientId, int damage, int causeOfDeath, int serial)
        {
            if (serial <= _lastAppliedPlayerDamageSerial)
                return;
            _lastAppliedPlayerDamageSerial = serial;

            PlayerControllerB victim = FindPlayerByClientId(victimClientId);
            if (victim == null || victim.isPlayerDead || !victim.isPlayerControlled || !victim.IsOwner)
                return;

            victim.DamagePlayer(damage, hasDamageSFX: true, callRPC: true, (CauseOfDeath)causeOfDeath);
        }

        private static PlayerControllerB FindPlayerByClientId(ulong clientId)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            foreach (PlayerControllerB player in players)
            {
                if (player != null && player.actualClientId == clientId)
                    return player;
            }
            return null;
        }

        private static Vector3 GetPlayerAimPoint(PlayerControllerB player)
        {
            if (player?.gameplayCamera != null)
                return player.gameplayCamera.transform.position;
            return player != null ? player.transform.position + Vector3.up * 1.5f : Vector3.zero;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        [ClientRpc]
        private void SyncStateClientRpc(int role, int phase, Vector3 ritualPoint, Vector3 ritualSpot, int index, bool aggroed, ulong targetClientId)
        {
            if (IsServerAuthority())
                return;

            bool identityChanged = _index != index || _role != (CultistRole)role;
            _role = (CultistRole)role;
            _phase = (CultistRitualPhase)phase;
            _ritualPoint = ritualPoint;
            _ritualSpot = ritualSpot;
            _index = index;
            _aggroed = aggroed;
            _targetClientId = targetClientId;
            _targetPlayer = FindPlayerByClientId(targetClientId);
            if (identityChanged)
                ConfigureAnimationPhaseOffset();
            EnsureRuntimeComponents();
            ApplyAnimationState(forceIdlePose: _phase == CultistRitualPhase.Stare);
            if (_phase == CultistRitualPhase.Traveling || _phase == CultistRitualPhase.Aggro || _phase == CultistRitualPhase.Fleeing)
                ApplyLocomotionCycleOffset(force: false);
        }

        [ClientRpc]
        private void SyncPhaseClientRpc(int phase, bool aggroed, ulong targetClientId)
        {
            if (IsServerAuthority())
                return;

            _phase = (CultistRitualPhase)phase;
            _aggroed = aggroed;
            _targetClientId = targetClientId;
            _targetPlayer = FindPlayerByClientId(targetClientId);
            EnsureRuntimeComponents();
            ApplyAnimationState(forceIdlePose: _phase == CultistRitualPhase.Stare);
            ApplyLocomotionCycleOffset(force: _phase == CultistRitualPhase.Traveling || _phase == CultistRitualPhase.Aggro || _phase == CultistRitualPhase.Fleeing);
        }

        [ClientRpc]
        private void TriggerStabClientRpc()
        {
            if (!IsServerAuthority())
                TriggerStabLocal();
        }

        [ClientRpc]
        private void PlayStabHitClientRpc()
        {
            if (!IsServerAuthority())
                PlayStabHitLocal();
        }

        [ClientRpc]
        private void TriggerHitClientRpc()
        {
            if (!IsServerAuthority())
                TriggerHitLocal();
        }
    }

    internal static class CultistVectorExtensions
    {
        internal static Vector3 WithCultY(this Vector3 value, float y)
        {
            value.y = y;
            return value;
        }
    }
}
