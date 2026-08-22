using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteSoldierRole
    {
        SquadMember = 0
    }

    internal enum BlacksiteAudioCue
    {
        SingleShot,
        BurstShot,
        Grenade,
        Footstep,
        VoiceAffirmative,
        VoiceContact,
        VoiceCommand,
        VoiceDeploy,
        VoiceHit,
        VoiceRetreat
    }

    public sealed class BlacksiteSoldierAI : EnemyAI, IVisibleThreat
    {
        private const float VisionRange = 15f;
        private const float VisionDotThreshold = 0.64f;
        private const float AlertedVisionDotThreshold = 0.35f;
        private const float ProximitySenseRange = 2.5f;
        private const float FootstepHearingDotThreshold = 0.22f;
        private const float VoiceHearingDotThreshold = -0.05f;
        private const float TargetMemorySeconds = 14f;
        private const float MaxAggroRange = 22f;
        private const float SprintNoiseRange = 15f;
        private const float WalkNoiseRange = 8f;
        private const float CrouchNoiseRange = 5f;
        private const float VoiceNoiseRange = 15f;
        private const float EnemyVisionRange = 15f;
        private const float SquadStimulusRadius = 20f;
        private const float MaxStimulusOffset = 24f;
        private const float StimulusInvestigationSeconds = 3.25f;
        private const float StimulusDebounceSeconds = 1f;
        private const float BurstFireChance = 0.45f;
        private const float SupportBurstFireChance = 0.7f;
        private const int SoldierHealth = 4;
        private const float IdleThinkInterval = 0.24f;
        private const float CombatThinkInterval = 0.14f;
        private const float VisualTickInterval = 0.10f;
        private const float DestinationUpdateInterval = 0.45f;
        private const float CombatDestinationUpdateInterval = 0.24f;
        private const float PathValidationInterval = 1.25f;
        private const float EntranceThresholdPauseSeconds = 0.7f;
        private const float EntranceThresholdFallbackSeconds = 2.5f;
        private const float EntranceThresholdCloseDistance = 3f;
        private const float EntranceThresholdApproachRefreshSeconds = 0.25f;
        private const float EntrancePostTeleportSettleSeconds = 0.75f;
        private const float VanillaDoorOpenSpeedMultiplier = 1.5f;
        private const float FootstepAudioMinInterval = 0.14f;
        private const float HitReactionCooldownSeconds = 0.65f;
        private const float FootstepCyclePointA = 0.18f;
        private const float FootstepCyclePointB = 0.68f;
        private const float AnimationFloatDampTime = 0.12f;
        private const float TurnSignalSmoothingSeconds = 0.3f;
        private const float TurnSignalDeadzoneDegreesPerSecond = 10f;
        private const float TurnSignalMaximumDegreesPerSecond = 180f;
        private const float CrouchEnterSpeedThreshold = 1.2f;
        private const float CrouchMinimumHoldSeconds = 4.5f;
        private const float CrouchExitSpeedThreshold = 2f;
        private const float CrouchFastMoveExitDelaySeconds = 0.8f;
        private const float CrouchReentryCooldownSeconds = 2f;
        private const float CrouchedMoveSpeedMultiplier = 0.55f;
        private const float ApproachSlowdownDistance = 6f;
        private const float ApproachWalkDistance = 2f;
        private const float WalkApproachSpeed = 1.7f;
        private const byte AimingPoseFlag = 1 << 0;
        private const byte CrouchedPoseFlag = 1 << 1;
        private const byte StancePoseMask = 3 << 2;
        private const int StancePoseShift = 2;
        private const byte BoardedPoseFlag = 1 << 4;
        private const float FacingTurnDegreesPerSecond = 240f;
        private const float FacingRequestHoldSeconds = 0.5f;
        private const float RigBindRetryInterval = 1f;
        private const int MaximumRigBindAttempts = 5;

        // #316: how far back along the tracer a peer starts its impact-surface probe. Long enough to
        // clear the contact point's own geometry, short enough that it cannot find a different wall.
        private const float HostedImpactProbeBack = 0.4f;
        private const float ClientVelocitySmoothingSeconds = 0.2f;
        private const float AgentSyncMovementSpeed = 0.13f;
        private const float AgentUpdatePositionThreshold = 0.35f;
        private const int ScanNodeLayer = 22;
        private const string MoveSpeedParameter = "MoveSpeed";
        private const string PlanarVelocityXParameter = "PlanarVelocityX";
        private const string PlanarVelocityYParameter = "PlanarVelocityY";
        private const string TurnRateParameter = "TurnRate";
        private const string GroundedParameter = "Grounded";
        private const string StanceParameter = "Stance";
        private const string IdentitySeedParameter = "IdentitySeed";
        private const string AnimationPhaseParameter = "AnimationPhase";
        private const string FireParameter = "Fire";
        private const string HitParameter = "Hit";
        private const string ReloadParameter = "Reload";
        private const string RadioParameter = "Radio";
        private const string SignalParameter = "Signal";
        private const string GrenadeParameter = "Grenade";
        private const string DeadParameter = "Dead";
        private const string MoveXParameter = "MoveX";
        private const string MoveZParameter = "MoveZ";
        private const string SpeedParameter = "Speed";
        private const string AimingParameter = "Aiming";
        private const string CrouchedParameter = "Crouched";
        private const string TurnAngleParameter = "TurnAngle";
        private const string DeathVariantParameter = "DeathVariant";

        private static readonly int MoveSpeedHash = Animator.StringToHash(MoveSpeedParameter);
        private static readonly int PlanarVelocityXHash = Animator.StringToHash(PlanarVelocityXParameter);
        private static readonly int PlanarVelocityYHash = Animator.StringToHash(PlanarVelocityYParameter);
        private static readonly int TurnRateHash = Animator.StringToHash(TurnRateParameter);
        private static readonly int GroundedHash = Animator.StringToHash(GroundedParameter);
        private static readonly int StanceHash = Animator.StringToHash(StanceParameter);
        private static readonly int IdentitySeedHash = Animator.StringToHash(IdentitySeedParameter);
        private static readonly int AnimationPhaseHash = Animator.StringToHash(AnimationPhaseParameter);
        private static readonly int FireHash = Animator.StringToHash(FireParameter);
        private static readonly int HitHash = Animator.StringToHash(HitParameter);
        private static readonly int ReloadHash = Animator.StringToHash(ReloadParameter);
        private static readonly int SignalHash = Animator.StringToHash(SignalParameter);
        private static readonly int GrenadeHash = Animator.StringToHash(GrenadeParameter);
        private static readonly int DeadHash = Animator.StringToHash(DeadParameter);
        private static readonly int MoveXHash = Animator.StringToHash(MoveXParameter);
        private static readonly int MoveZHash = Animator.StringToHash(MoveZParameter);
        private static readonly int SpeedHash = Animator.StringToHash(SpeedParameter);
        private static readonly int AimingHash = Animator.StringToHash(AimingParameter);
        private static readonly int CrouchedHash = Animator.StringToHash(CrouchedParameter);
        private static readonly int TurnAngleHash = Animator.StringToHash(TurnAngleParameter);
        private static readonly int DeathVariantHash = Animator.StringToHash(DeathVariantParameter);
        private static readonly int StandingPatrolStateHash = Animator.StringToHash("StandingPatrol");
        private static readonly int LocomotionStateHash = Animator.StringToHash("Locomotion");

        private readonly NetworkVariable<BlacksiteSoldierSpawnState> _spawnState =
            new NetworkVariable<BlacksiteSoldierSpawnState>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<BlacksiteWeaponSnapshot> _weaponState =
            new NetworkVariable<BlacksiteWeaponSnapshot>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<byte> _poseFlags =
            new NetworkVariable<byte>(
                0,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        private enum PendingEntranceTransitionKind
        {
            None,
            MainEntranceEntry,
            FireExitEgress,
            FireExitTimeoutEgress
        }

        private NavMeshAgent _agent;
        private Animator _animator;
        private AudioSource _audioSource;
        private AudioSource _voiceSource;
        private AudioSource _footstepSource;
        private AudioLowPassFilter _footstepLowPass;
        private BlacksiteSoldierRigBinding _rigBinding;
        private BlacksiteInteractionCoordinator _interactionCoordinator;
        private BlacksiteDriveCarrier _driveCarrier;
        private BlacksiteCombatController _combatController;
        private BlacksiteSquadDirector _squadDirector;
        private BlacksiteSoldierWeaponVisual _weaponVisual;
        private float _nextHostedWeaponAttachTime;
        private Light _muzzleLight;
        private Light _helmetLight;
        private Renderer _muzzleFlashRenderer;
        private Transform _muzzleAnchor;
        private Transform _headAnchor;
        private Transform _driveCarryAnchor;
        private Transform _magazineVisual;
        private ScanNodeProperties _scanNode;
        private BlacksiteSoldierRole _role = BlacksiteSoldierRole.SquadMember;
        private BlacksiteSoldierTacticalRole _tacticalRole = BlacksiteSoldierTacticalRole.Rifleman;
        private Vector3 _shipPosition;
        private Vector3 _outsideMainEntrance;
        private Vector3 _insideMainEntrance;
        private Vector3 _insideFireExit;
        private Vector3 _outsideFireExit;
        private Vector3 _lastPosition;
        private Vector3 _lastKnownTargetPosition;
        private int _index;
        private float _nextThinkTime;
        private float _nextDestinationTime;
        private float _nextFootstepTime;
        private float _deploymentHoldUntil;
        private float _holdPositionUntil;
        private float _nextRoleCueTime;
        private PendingEntranceTransitionKind _pendingEntranceTransitionKind = PendingEntranceTransitionKind.None;
        private Vector3 _pendingEntrancePoint;
        private Vector3 _pendingEntranceApproachPoint;
        private string _pendingEntranceReason;
        private float _pendingEntranceStartedAt;
        private float _pendingEntrancePauseUntil;
        private float _pendingEntranceDeadline;
        private float _nextPendingEntranceApproachTime;
        private bool _pendingEntranceHoldingAtThreshold;
        private float _entranceSettleUntil;
        private bool _entranceSettleLogPending;
        private float _muzzleLightOffTime;
        private float _muzzleVisualOffTime;
        private float _lastFootstepCycle = -1f;
        private float _lastFootstepAudioAt;
        private float _nextHitReactionAt;
        private float _targetMemoryUntil;
        private float _targetLastSeenTime;
        private int _lastFootstepClipIndex = -1;
        private int _lastGearClipIndex = -1;
        private bool _initialized;
        private bool _sceneComponentsDisabled;
        private bool _runtimeComponentsReady;
        private bool _attachmentsResolved;
        private bool _rigFailureLogged;
        private int _rigBindFailureCount;
        private bool _animationLogged;
        private bool _animatorKickstarted;
        private bool _footstepEventsEnabled;
        private bool _nextLegacyStepIsLeft = true;
        private bool _serverCrouched;
        private bool _extractingToHelicopter;
        private bool _boardedHelicopter;
        private bool _boardedVisualsApplied;
        private bool _enteredFacility;
        private bool _deployCuePlayed;
        private bool _deadHandled;
        private bool _deadStateApplied;
        private bool _networkStateSubscribed;
        private bool _weaponStateSubscribed;
        private bool _poseFlagsSubscribed;
        private bool _teardownFailureLogged;
        private int _playerDamageSerial;
        private int _lastAppliedPlayerDamageSerial;
        private float _currentMoveSpeed;
        private float _lastAnimationSampleTime;
        private float _lastAnimationYaw;
        private float _smoothedTurnSignal;
        private Vector3 _smoothedPlanarVelocity;
        private Vector3 _facingTarget;
        private bool _hasFacingTarget;
        private float _facingTargetExpiry;
        private bool _motionHeld;
        private float _nextRigBindAttemptTime;
        private bool _rigContractFailedHard;
        private readonly Dictionary<int, AnimatorControllerParameterType> _animatorParameters =
            new Dictionary<int, AnimatorControllerParameterType>();
        private RuntimeAnimatorController _cachedParameterController;
        private bool _parameterCacheValid;
        private float _crouchEnteredAt;
        private float _crouchFastMoveStartedAt = float.NegativeInfinity;
        private float _crouchReentryAllowedAt;
        private float _movementAcceleration = 18f;
        private float _lookCadenceMultiplier = 1f;
        private float _animationPhaseOffset;
        private int _animationSeed;
        private ushort _lastAppliedReactionSequence;
        private float _lastStimulusTime = float.NegativeInfinity;
        private BlacksiteSoldierReactionKind _lastStimulusKind;
        private PlayerControllerB _rememberedPlayerTarget;
        private EnemyAI _rememberedEnemyTarget;
        private float _burstCadenceCommittedUntil = float.NegativeInfinity;
        private bool _burstCadenceCommitment;
        private readonly BlacksiteSoldierAwareness _awareness = new BlacksiteSoldierAwareness();
        private readonly NavMeshPath _navPath = new NavMeshPath();
        private Vector3 _lastDestination;
        private bool _hasLastDestination;
        private float _nextVisualTickTime;
        private float _nextPathValidationTime;
        private bool _worldInteractionStoppingDistanceOverridden;
        private float _worldInteractionHoldUntil;
        private bool _combatInterruptLatched;
        private bool _diagnosticOrderInitialized;
        private BlacksiteSquadOrderKind _lastDiagnosticOrderKind;
        private BlacksiteFormationKind _lastDiagnosticFormation;
        private bool _lastDiagnosticInteractionOperator;

        private static AudioClip _shotClip;
        private static FieldInfo _voicePlayerStateField;
        private static bool _voicePlayerStateFieldResolved;
        private static Type _voiceSpeakingStateType;
        private static Func<object, bool> _voiceSpeakingAccessor;
        private static PropertyInfo _voiceSpeakingProperty;
        private static FieldInfo _voiceSpeakingField;
        private static readonly string[] VoiceSpeakingMemberNames =
        {
            "IsSpeaking",
            "isSpeaking",
            "Speaking",
            "speaking"
        };
        private static readonly Dictionary<ulong, Vector3> LastPlayerPositions = new Dictionary<ulong, Vector3>();
        private static readonly HashSet<int> FootstepEventClipIds = new HashSet<int>();
        private static readonly HashSet<int> CombatEventClipIds = new HashSet<int>();

        internal bool InitializeServer(
            BlacksiteRetrievalMissionController mission,
            Vector3 shipPosition,
            Vector3 outsideMainEntrance,
            Vector3 insideMainEntrance,
            Vector3 insideFireExit,
            Vector3 outsideFireExit,
            int index,
            int formationSlot,
            Vector3 formationOffset,
            Vector3[] interiorClearRoute = null)
        {
            if (!IsServerAuthority()
                || NetworkObject == null
                || !NetworkObject.IsSpawned
                || mission == null
                || mission.NetworkObject == null
                || !mission.NetworkObject.IsSpawned
                || !mission.IsInitialized
                || mission.IsTerminal
                || !BlacksiteRetrievalRules.IsContractEligible(mission.Contract))
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Blacksite] Soldier initialization rejected without an eligible active mission and native network spawn.");
                return false;
            }

            _role = BlacksiteSoldierRole.SquadMember;

            _shipPosition = shipPosition;
            _outsideMainEntrance = outsideMainEntrance;
            _insideMainEntrance = insideMainEntrance;
            _insideFireExit = insideFireExit;
            _outsideFireExit = outsideFireExit;
            _index = index;
            _squadDirector = mission.SquadDirector;
            _tacticalRole = _squadDirector.GetRoleForMember(index);
            _animationSeed = BlacksiteRetrievalTuning.CreateAnimationSeed(mission.MissionNetworkId, index);
            _movementAcceleration = BlacksiteRetrievalTuning.GetMovementAcceleration(_animationSeed);
            _lookCadenceMultiplier = BlacksiteRetrievalTuning.GetLookCadenceMultiplier(_animationSeed);
            _animationPhaseOffset = BlacksiteRetrievalTuning.GetAnimationPhase(_animationSeed);
            _deadHandled = false;
            _deadStateApplied = false;
            _serverCrouched = false;
            _crouchEnteredAt = 0f;
            _crouchFastMoveStartedAt = float.NegativeInfinity;
            _crouchReentryAllowedAt = 0f;
            if (_poseFlags.Value != 0)
                _poseFlags.Value = 0;
            isEnemyDead = false;
            isOutside = true;
            _deploymentHoldUntil = Time.time + GetDeploymentStaggerSeconds();
            _nextRoleCueTime = Time.time + UnityEngine.Random.Range(1f, 3f);
            _nextThinkTime = Time.time + GetInitialThinkDelay();
            _nextVisualTickTime = Time.time + GetInitialThinkDelay();

            _spawnState.Value = BlacksiteSoldierSpawnState.Create(
                mission.MissionNetworkId,
                index,
                _role,
                _tacticalRole,
                formationSlot,
                formationOffset,
                _animationSeed,
                new NetworkObjectReference(mission.NetworkObject),
                SoldierHealth);
            ApplySpawnState(_spawnState.Value, applyReaction: false);

            EnsureRuntimeComponents();
            EnsureCombatController();
            _combatController.ConfigureServerLoadout();
            SnapToNavMesh(transform.position, 5f);
            mission.SquadDirector.RegisterMember(this);
            PlayDeployCue();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} initialized squad={mission.MissionNetworkId}, role={_tacticalRole}, formation={formationSlot}, seed={_animationSeed}, health={enemyHP}, start={transform.position}, helicopter={_shipPosition}, outsideMain={_outsideMainEntrance}, insideMain={_insideMainEntrance}.");
            return true;
        }

        internal ulong SquadId => _spawnState.Value.SquadId;
        internal int MemberIndex => _spawnState.Value.MemberIndex;
        internal int FormationSlot => _spawnState.Value.FormationSlot;
        internal Vector3 FormationOffset => _spawnState.Value.FormationOffset;
        internal int AnimationSeed => _spawnState.Value.AnimationSeed;
        internal int ReplicatedHealth => _spawnState.Value.Health;
        internal bool ReplicatedDead => _spawnState.Value.IsDead;
        internal bool ReplicatedStunned => _spawnState.Value.IsStunned;
        internal BlacksiteWeaponSnapshot WeaponSnapshot => _weaponState.Value;
        internal BlacksiteSoldierRole Role => _role;
        internal BlacksiteSoldierTacticalRole TacticalRole => _tacticalRole;
        internal ulong MissionNetworkId => _spawnState.Value.IsConfigured
            ? _spawnState.Value.MissionReference.NetworkObjectId
            : 0UL;
        internal bool HasReplicatedIdentity => _spawnState.Value.IsConfigured;
        internal BlacksiteSoldierReactionKind LatestReaction => _spawnState.Value.Reaction;
        internal bool HasBoardedHelicopter => isEnemyDead || _boardedHelicopter;
        internal bool ShouldUseInteriorInteractionHelpers => _initialized && !_extractingToHelicopter;
        internal bool IsWorldInteractionInterrupted => !IsServerAuthority()
            || isEnemyDead
            || ReplicatedDead
            || ReplicatedStunned
            || stunNormalizedTimer > 0f;
        // Server-side only: awareness drives decisions and reaches clients solely through the
        // stance and orders that are already replicated.
        internal BlacksiteSoldierAwareness Awareness => _awareness;
        internal bool IsCombatEngaged => _rememberedPlayerTarget != null
            || _rememberedEnemyTarget != null
            || Time.time < _targetMemoryUntil;
        internal bool IsMissionDriveCarrier => TryGetMission(out BlacksiteRetrievalMissionController mission)
            && mission.CarrierNetworkId != 0UL
            && NetworkObject != null
            && NetworkObject.IsSpawned
            && mission.CarrierNetworkId == NetworkObject.NetworkObjectId;
        internal bool HasActiveWorldInteraction => _interactionCoordinator != null
            && _interactionCoordinator.HasActiveTask;
        internal bool IsEligibleForSquadVoice => _spawnState.Value.IsConfigured
            && !isEnemyDead
            && !ReplicatedDead
            && !ReplicatedStunned
            && !HasActiveWorldInteraction
            && WeaponSnapshot.State != BlacksiteWeaponState.FiringBurst
            && WeaponSnapshot.State != BlacksiteWeaponState.GrenadeCommitted
            && !_boardedHelicopter;
        internal bool IsServerAuthorityForSquad => IsServerAuthority();
        internal Vector3 CombatMuzzlePosition
        {
            get
            {
                ResolveAttachmentAnchors();
                return _muzzleAnchor != null
                    ? _muzzleAnchor.position
                    : GetEyePosition() + transform.forward * 0.45f;
            }
        }
        internal Transform DriveCarryAnchor
        {
            get
            {
                ResolveAttachmentAnchors();
                return _driveCarryAnchor != null ? _driveCarryAnchor : transform;
            }
        }

        internal void ApplyRigBinding(BlacksiteSoldierRigBinding binding)
        {
            if (binding == null || !binding.IsValid)
                return;

            _rigBinding = binding;
            _animator = binding.Animator;
            InvalidateAnimatorParameterCache();
            _audioSource = binding.WeaponSource;
            _voiceSource = binding.VoiceSource;
            _footstepSource = binding.FootstepSource;
            _headAnchor = binding.Head;
            _muzzleAnchor = binding.Muzzle;
            _driveCarryAnchor = binding.CarryAnchor;
            _magazineVisual = binding.Magazine;
            _helmetLight = binding.HelmetLight;
            _muzzleLight = binding.MuzzleLight;
            _muzzleFlashRenderer = binding.MuzzleFlash;
            _footstepLowPass = _footstepSource != null
                ? _footstepSource.GetComponent<AudioLowPassFilter>()
                : null;
            creatureAnimator = _animator;
            creatureSFX = _audioSource;
            creatureVoice = _voiceSource;
            _attachmentsResolved = true;

            // #316: the hosted MX16A4 is built on every peer from local data the moment the rig is
            // known, and it re-seats the muzzle anchor onto the model's real barrel - so this has to
            // run before the muzzle light and flash renderer are parented to that anchor.
            //
            // A corpse never gets one. HandleDeadState destroys the model exactly once (it is latched
            // behind _deadStateApplied), so a rig that binds late - a late-joiner, or a retry that
            // lands after death - would arm a body that nothing will ever disarm.
            TryAttachHostedWeapon();
        }

        /// <summary>
        /// #316: give the hosted MX16A4 a chance to attach. Called on every rig bind and once per
        /// runtime-component pass afterwards, because the first attempt can legitimately miss - the
        /// bridge throttles its type lookup and Y4NGZUpgrades may still be loading. The visual latches
        /// itself once the answer is definitive, so this stops costing anything the moment the weapon
        /// is on or the pack is established as absent.
        /// </summary>
        private void TryAttachHostedWeapon()
        {
            if (_rigBinding == null || !_rigBinding.IsValid)
                return;
            if (isEnemyDead || _deadHandled)
                return;
            if (_weaponVisual != null && _weaponVisual.HasModel)
                return;
            if (Time.time < _nextHostedWeaponAttachTime)
                return;
            _nextHostedWeaponAttachTime = Time.time + RigBindRetryInterval;

            _weaponVisual = _weaponVisual ?? new BlacksiteSoldierWeaponVisual(this);
            _weaponVisual.TryAttach(_rigBinding);
        }

        internal bool TryGetMission(out BlacksiteRetrievalMissionController mission)
        {
            mission = null;
            if (NetworkManager.Singleton == null
                || NetworkObject == null
                || !NetworkObject.IsSpawned
                || !_spawnState.Value.IsConfigured
                || !_spawnState.Value.MissionReference.TryGet(out NetworkObject missionObject)
                || missionObject == null
                || !missionObject.IsSpawned)
            {
                return false;
            }

            mission = missionObject.GetComponent<BlacksiteRetrievalMissionController>();
            return mission != null;
        }

        internal bool TryGetSquadDirector(out BlacksiteSquadDirector director)
        {
            director = _squadDirector;
            if (director != null)
                return true;
            if (!TryGetMission(out BlacksiteRetrievalMissionController mission))
                return false;
            director = mission.SquadDirector;
            _squadDirector = director;
            return director != null;
        }

        internal void BeginExtractionToHelicopter(Vector3 helicopterPosition)
        {
            _interactionCoordinator?.Interrupt("mission ordered extraction");
            _shipPosition = ResolveNavMeshPosition(helicopterPosition, 5f);
            _extractingToHelicopter = true;
            _boardedHelicopter = false;
            _nextDestinationTime = 0f;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} returning to helicopter at {_shipPosition}.");
        }

        internal void CancelExtractionToRecoverDrive()
        {
            _extractingToHelicopter = false;
            _boardedHelicopter = false;
            RequestImmediateDestinationRefresh();
        }

        internal bool TryPickupDriveServer(BreachHardDriveItem drive)
        {
            _driveCarrier = _driveCarrier ?? new BlacksiteDriveCarrier(this);
            return _driveCarrier.TryPickupServer(drive);
        }

        internal void DropCarriedDriveServer(string reason)
        {
            _driveCarrier = _driveCarrier ?? new BlacksiteDriveCarrier(this);
            _driveCarrier.DropServer(reason);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!_networkStateSubscribed)
            {
                _spawnState.OnValueChanged += OnSpawnStateChanged;
                _networkStateSubscribed = true;
            }
            if (!_weaponStateSubscribed)
            {
                _weaponState.OnValueChanged += OnWeaponStateChanged;
                _weaponStateSubscribed = true;
            }
            if (!_poseFlagsSubscribed)
            {
                _poseFlags.OnValueChanged += OnPoseFlagsChanged;
                _poseFlagsSubscribed = true;
            }

            EnsureBehaviourStates();
            EnsureRuntimeComponents();
            EnsureCombatController();
            _lastAppliedReactionSequence = _spawnState.Value.ReactionSequence;
            ApplySpawnState(_spawnState.Value, applyReaction: false);
            ApplyWeaponStateVisual(_weaponState.Value);
            ApplyBoardedVisualState((_poseFlags.Value & BoardedPoseFlag) != 0);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServerAuthority())
            {
                DropCarriedDriveServer("carrier network despawn");
                if (TryGetSquadDirector(out BlacksiteSquadDirector director))
                    director.UnregisterMember(this);
            }
            if (_networkStateSubscribed)
            {
                _spawnState.OnValueChanged -= OnSpawnStateChanged;
                _networkStateSubscribed = false;
            }
            if (_weaponStateSubscribed)
            {
                _weaponState.OnValueChanged -= OnWeaponStateChanged;
                _weaponStateSubscribed = false;
            }
            if (_poseFlagsSubscribed)
            {
                _poseFlags.OnValueChanged -= OnPoseFlagsChanged;
                _poseFlagsSubscribed = false;
            }
            _interactionCoordinator?.Dispose();
            _interactionCoordinator = null;
            _awareness.Reset();
            _combatController?.Reset();
            _combatController = null;
            base.OnNetworkDespawn();
        }

        public override void Start()
        {
            EnsureBehaviourStates();
            base.Start();
            EnsureRuntimeComponents();
            EnsureCombatController();
            ApplySpawnState(_spawnState.Value, applyReaction: false);
            ventAnimationFinished = true;
            _lastPosition = transform.position;
            _lastAnimationSampleTime = Time.time;
            _lastAnimationYaw = transform.eulerAngles.y;
            _smoothedTurnSignal = 0f;
            if (!_initialized)
                _shipPosition = transform.position;
            _nextThinkTime = Time.time + GetInitialThinkDelay();
            _nextVisualTickTime = Time.time + GetInitialThinkDelay();
        }

        private void OnSpawnStateChanged(BlacksiteSoldierSpawnState previous, BlacksiteSoldierSpawnState current)
        {
            ApplySpawnState(current, current.ReactionSequence != previous.ReactionSequence);
        }

        private void OnWeaponStateChanged(BlacksiteWeaponSnapshot previous, BlacksiteWeaponSnapshot current)
        {
            // Live transitions already carry reliable presentation RPCs. Replicated
            // state is applied here only where it must immediately suppress effects;
            // OnNetworkSpawn applies the full snapshot for late joiners.
            if (previous.State != current.State && current.State == BlacksiteWeaponState.Disabled)
                ApplyWeaponStateVisual(current);
        }

        private void OnPoseFlagsChanged(byte previous, byte current)
        {
            ApplyBoardedVisualState((current & BoardedPoseFlag) != 0);
        }

        private void ApplyBoardedVisualState(bool boarded)
        {
            if (_boardedVisualsApplied == boarded)
                return;

            _boardedVisualsApplied = boarded;
            // Un-boarding blanket-enables every renderer and collider, which would resurrect the
            // visuals HandleDeadState switched off; a real un-board path must restore a snapshot
            // captured at board time instead.
            if (!boarded && (isEnemyDead || ReplicatedDead))
                return;

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null)
                    renderer.enabled = !boarded;
            }
            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            {
                if (collider != null)
                    collider.enabled = !boarded;
            }
            if (_scanNode != null)
                _scanNode.gameObject.SetActive(!boarded);
        }

        private void ApplyWeaponStateVisual(BlacksiteWeaponSnapshot state)
        {
            switch (state.State)
            {
                case BlacksiteWeaponState.FiringBurst:
                    TryTrigger(FireHash);
                    break;
                case BlacksiteWeaponState.Reloading:
                    TryTrigger(ReloadHash);
                    break;
                case BlacksiteWeaponState.GrenadeCommitted:
                    TryTrigger(GrenadeHash);
                    break;
                case BlacksiteWeaponState.Disabled:
                    if (_muzzleLight != null)
                        _muzzleLight.intensity = 0f;
                    if (_muzzleFlashRenderer != null)
                        _muzzleFlashRenderer.enabled = false;
                    break;
            }
        }

        private void ApplySpawnState(BlacksiteSoldierSpawnState state, bool applyReaction)
        {
            if (!state.IsConfigured)
                return;

            bool identityChanged = !_initialized
                || _index != state.MemberIndex
                || _animationSeed != state.AnimationSeed;

            _initialized = true;
            _index = state.MemberIndex;
            _role = state.Role;
            _tacticalRole = state.TacticalRole;
            _animationSeed = state.AnimationSeed;
            _movementAcceleration = BlacksiteRetrievalTuning.GetMovementAcceleration(_animationSeed);
            _lookCadenceMultiplier = BlacksiteRetrievalTuning.GetLookCadenceMultiplier(_animationSeed);
            _animationPhaseOffset = BlacksiteRetrievalTuning.GetAnimationPhase(_animationSeed);
            enemyHP = Mathf.Max(0, state.Health);
            gameObject.name = $"BlacksiteRetrieval_{_tacticalRole}_{_index + 1}";

            if (_agent != null)
            {
                ApplyAgentMoveSpeed();
                _agent.acceleration = _movementAcceleration;
                _agent.stoppingDistance = 1.1f;
                _agent.avoidancePriority = Mathf.Clamp(35 + _index, 0, 99);
            }

            if (_scanNode != null)
                _scanNode.subText = GetScanSubText();

            TrySetInteger(IdentitySeedHash, _animationSeed & int.MaxValue);
            TrySetFloat(AnimationPhaseHash, _animationPhaseOffset);
            TrySetInteger(DeathVariantHash, (int)((uint)_animationSeed % 4u));
            ApplyReplicatedStun(state);

            if (identityChanged && _animator != null)
            {
                _animatorKickstarted = false;
                KickstartAnimator();
            }
            if (identityChanged)
            {
                _diagnosticOrderInitialized = false;
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "Member",
                        $"identity index={_index}, role={_tacticalRole}, slot={state.FormationSlot}, seed={_animationSeed}, health={enemyHP}, network={NetworkObjectId}.");
                }
            }

            if (applyReaction && state.ReactionSequence != _lastAppliedReactionSequence)
                ApplyReactionVisual(state);
            _lastAppliedReactionSequence = state.ReactionSequence;

            if (state.IsDead && !_deadHandled)
                KillEnemy(destroy: false);
        }

        private void ApplyReplicatedStun(BlacksiteSoldierSpawnState state)
        {
            if (!state.IsStunned)
            {
                if (stunNormalizedTimer > 0f)
                    base.SetEnemyStunned(false);
                return;
            }

            float remaining = Mathf.Max(0.05f, (float)(state.StunEndServerTime - GetServerTime()));
            base.SetEnemyStunned(true, remaining);
            stunNormalizedTimer = Mathf.Max(stunNormalizedTimer, remaining);
        }

        private void ApplyReactionVisual(BlacksiteSoldierSpawnState state)
        {
            switch (state.Reaction)
            {
                case BlacksiteSoldierReactionKind.DirectDamage:
                case BlacksiteSoldierReactionKind.Explosion:
                case BlacksiteSoldierReactionKind.EnemyCollision:
                case BlacksiteSoldierReactionKind.Stun:
                    TryTrigger(HitHash);
                    break;
                case BlacksiteSoldierReactionKind.Noise:
                case BlacksiteSoldierReactionKind.LoudNoise:
                    TryTrigger(SignalHash);
                    break;
            }

            if (state.Reaction != BlacksiteSoldierReactionKind.DirectDamage)
                return;

            if (Time.time < _nextHitReactionAt)
                return;
            AudioClip[] clips = ContractAssetLoader.BlacksiteHitReactionClips;
            if (clips == null || clips.Length == 0)
                return;
            int index = (int)(((uint)_animationSeed + state.ReactionSequence) % (uint)clips.Length);
            _nextHitReactionAt = Time.time + HitReactionCooldownSeconds;
            PlayReactionClipLocal(clips[index], 0.62f, 1f);
        }

        private double GetServerTime()
        {
            return NetworkManager != null && NetworkManager.IsListening
                ? NetworkManager.ServerTime.Time
                : Time.timeAsDouble;
        }

        public override void Update()
        {
            if (NetworkObject == null || !NetworkObject.IsSpawned)
                return;

            base.Update();

            if (!_runtimeComponentsReady || _agent == null || _animator == null || _audioSource == null)
                EnsureRuntimeComponents();

            UpdateMuzzleLight();
            UpdateHelmetLightPose();
            UpdateAnimation();

            bool hasServerAuthority = IsServerAuthority();
            if (hasServerAuthority && Time.time >= _nextVisualTickTime)
            {
                _nextVisualTickTime = Time.time + VisualTickInterval;
                UpdateRoleCues();
            }

            if (hasServerAuthority && !_initialized)
            {
                StopAgentMotion();
                return;
            }

            if (isEnemyDead)
            {
                if (hasServerAuthority)
                {
                    _combatController?.TickServer(disabled: true);
                    UpdatePoseFlagsServer(forceInactive: true);
                }
                HandleDeadState();
                return;
            }

            if (!hasServerAuthority)
                return;

            RefreshStunStateServer();
            _awareness.Tick(Time.time);
            EnsureCombatController();
            _combatController.TickServer(
                disabled: !_initialized
                    || _spawnState.Value.IsStunned
                    || stunNormalizedTimer > 0f);
            UpdatePoseFlagsServer(forceInactive: false);
            if (!_initialized || _spawnState.Value.IsStunned)
            {
                if (_spawnState.Value.IsStunned)
                    _interactionCoordinator?.Interrupt("replicated stun");
                StopAgentMotion();
                return;
            }

            MaybeLogEntranceSettleComplete();
            if (_motionHeld
                && Time.time >= _holdPositionUntil
                && Time.time >= _deploymentHoldUntil)
            {
                ResumeAgentMotion();
            }
            UpdateFacing();

            // #312 P0.1: a boarding/riding elevator task carries the soldier by hand every tick
            // (CarryActorWithElevator applies the car's per-frame delta). Ticked only through the
            // destination throttle below, that carry arrives in 0.45s chunks and reads as teleporting.
            // A ride owns him outright, so it ticks at frame rate and pre-empts the throttled think.
            if (_interactionCoordinator != null
                && _interactionCoordinator.IsElevatorRideActive
                && _agent != null
                && _agent.enabled)
            {
                _interactionCoordinator.TickActiveInteraction();
                // Only a committed ride pre-empts the rest of the think: while he is still walking
                // into the car he is an ordinary soldier who can be interrupted.
                if (_interactionCoordinator.IsCommittedTraversal)
                    return;
            }

            if (Time.time < _nextThinkTime)
                return;

            _nextThinkTime = Time.time + GetThinkInterval();
            if (_agent == null || !_agent.enabled)
                return;

            EnsureOnNavMesh();
            ApplyAgentMoveSpeed();
            _interactionCoordinator?.TickNavigation(IsCombatEngaged);
            if (_interactionCoordinator != null
                && _interactionCoordinator.IsEntranceTraversalActive)
            {
                _interactionCoordinator.TickActiveInteraction();
                return;
            }

            if (HasPendingEntranceTransition())
            {
                ContinuePendingEntranceTransition();
                return;
            }

            UpdateDrivePerceptionServer();

            // #312 P0.4: a committed ride owns the soldier's transform, so aborting it on contact
            // restored the agent wherever the cabin happened to be -- mid-shaft. He rides it out and
            // re-acquires on exit. The interrupt is edge-triggered because target memory keeps a
            // target alive for seconds, and re-issuing it every think re-Restarted the smart path
            // task each tick, which is what killed routing for the whole of a firefight.
            bool committedTraversal = _interactionCoordinator != null
                && _interactionCoordinator.IsCommittedTraversal;
            if (TryFindCombatTarget(out PlayerControllerB playerTarget, out EnemyAI enemyTarget))
            {
                if (!committedTraversal)
                {
                    if (!_combatInterruptLatched)
                    {
                        _combatInterruptLatched = true;
                        _interactionCoordinator?.Interrupt("combat contact");
                    }
                    PublishCombatFormationSlot();
                    if (playerTarget != null)
                        EngagePlayerTarget(playerTarget);
                    else if (enemyTarget != null)
                        EngageEnemyTarget(enemyTarget);
                    return;
                }
            }
            else
            {
                _combatInterruptLatched = false;
                _combatController.ClearFormationSlot();
            }

            if (committedTraversal)
                return;

            if (TryGetSquadDirector(out BlacksiteSquadDirector director)
                && director.TryGetMemberOrder(this, out BlacksiteMemberOrder order))
            {
                ExecuteSquadOrder(director, order);
                return;
            }

            _combatController.NotifyNoContact();
            if (_combatController.HasCombatIntent)
                return;

            StopAgentMotion();
        }

        public override void DoAIInterval()
        {
            base.DoAIInterval();
        }

        public override void OnCollideWithPlayer(Collider other)
        {
        }

        public override void OnCollideWithEnemy(Collider other, EnemyAI collidedEnemy = null)
        {
            base.OnCollideWithEnemy(other, collidedEnemy);
            EnemyAI enemy = collidedEnemy ?? (other != null ? other.GetComponentInParent<EnemyAI>() : null);
            if (!IsServerAuthority()
                || enemy == null
                || enemy == this
                || enemy is BlacksiteSoldierAI
                || enemy.isEnemyDead)
                return;

            NotifyAttackedByEnemy(enemy);
            ReactToStimulusServer(
                BlacksiteSoldierReactionKind.EnemyCollision,
                enemy.transform.position,
                ulong.MaxValue,
                broadcastToSquad: true);
            BlacksiteMonsterTargeting.TryHandleEnemyCollision(enemy, this);
            BlacksiteMonsterTargeting.ForceAggro(enemy, this, 7f);
        }

        public override void HitEnemy(int force = 1, PlayerControllerB playerWhoHit = null, bool playHitSFX = false, int hitID = -1)
        {
            if (isEnemyDead)
                return;

            base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);
            if (IsServerAuthority())
                ApplyDamageServer(force, playerWhoHit);
        }

        public override void SetEnemyStunned(
            bool setToStunned,
            float setToStunTime = 1f,
            PlayerControllerB setStunnedByPlayer = null)
        {
            base.SetEnemyStunned(setToStunned, setToStunTime, setStunnedByPlayer);
            if (!IsServerAuthority() || isEnemyDead || !_spawnState.Value.IsConfigured)
                return;

            BlacksiteSoldierSpawnState state = _spawnState.Value;
            state.IsStunned = setToStunned;
            state.StunEndServerTime = setToStunned
                ? GetServerTime() + Mathf.Max(0.1f, setToStunTime) * Mathf.Max(0.1f, enemyType.stunTimeMultiplier)
                : 0d;

            if (setToStunned)
            {
                Vector3 stimulus = setStunnedByPlayer != null
                    ? setStunnedByPlayer.transform.position
                    : transform.position - transform.forward * 2f;
                StampReaction(
                    ref state,
                    BlacksiteSoldierReactionKind.Stun,
                    stimulus,
                    setStunnedByPlayer != null ? setStunnedByPlayer.playerClientId : ulong.MaxValue);
            }

            _spawnState.Value = state;
            EnsureCombatController();
            _combatController.TickServer(disabled: setToStunned);
            if (setToStunned)
            {
                _interactionCoordinator?.Interrupt("stunned");
                if (setToStunTime >= BlacksiteDriveCarrier.QualifyingHeavyStunSeconds)
                    DropCarriedDriveServer("qualifying heavy stun");
                InterruptForStimulusServer(state.StimulusPosition);
                BroadcastSquadStimulusServer(
                    BlacksiteSoldierReactionKind.Stun,
                    state.StimulusPosition,
                    this);
            }
        }

        public override void DetectNoise(
            Vector3 noisePosition,
            float noiseLoudness,
            int timesPlayedInOneSpot = 0,
            int noiseID = 0)
        {
            base.DetectNoise(noisePosition, noiseLoudness, timesPlayedInOneSpot, noiseID);
            if (!IsServerAuthority() || noiseLoudness <= 0.05f)
                return;

            float hearingRadius = Mathf.Lerp(6f, MaxStimulusOffset, Mathf.Clamp01(noiseLoudness));
            if (Vector3.Distance(transform.position, noisePosition) > hearingRadius)
                return;

            ReactToStimulusServer(
                BlacksiteSoldierReactionKind.Noise,
                noisePosition,
                ulong.MaxValue,
                broadcastToSquad: true);
        }

        public override void ReceiveLoudNoiseBlast(Vector3 position, float angle)
        {
            if (!IsServerAuthority() || Vector3.Distance(transform.position, position) > 60f)
                return;

            ReactToStimulusServer(
                BlacksiteSoldierReactionKind.LoudNoise,
                position,
                ulong.MaxValue,
                broadcastToSquad: true);
        }

        public override void HitFromExplosion(float distance)
        {
            base.HitFromExplosion(distance);
            if (!IsServerAuthority())
                return;

            Vector3 stimulus = _lastKnownTargetPosition != Vector3.zero
                ? _lastKnownTargetPosition
                : transform.position - transform.forward * Mathf.Clamp(distance, 1f, MaxStimulusOffset);
            ReactToStimulusServer(
                BlacksiteSoldierReactionKind.Explosion,
                stimulus,
                ulong.MaxValue,
                broadcastToSquad: true);
        }

        public override void KillEnemy(bool destroy = false)
        {
            if (_deadHandled)
                return;

            _deadHandled = true;
            _interactionCoordinator?.Interrupt("soldier died");
            if (IsServerAuthority())
            {
                EnsureCombatController();
                _combatController.TickServer(disabled: true);
                UpdatePoseFlagsServer(forceInactive: true);
            }
            if (IsServerAuthority())
                DropCarriedDriveServer("carrier death");
            // #316: the corpse leaves a real, pickable MX16A4 with the rounds he had left. Server
            // only, and a no-op when Y4NGZUpgrades is absent - then this is exactly today's death.
            if (IsServerAuthority() && _weaponVisual != null && _weaponVisual.HasModel)
                BlacksiteSoldierWeaponVisual.TrySpawnDeathDropServer(this);
            if (IsServerAuthority() && _spawnState.Value.IsConfigured && !_spawnState.Value.IsDead)
            {
                BlacksiteSoldierSpawnState state = _spawnState.Value;
                state.Health = 0;
                state.IsDead = true;
                state.IsStunned = false;
                state.StunEndServerTime = 0d;
                _spawnState.Value = state;
            }

            base.KillEnemy(destroy);
            isEnemyDead = true;
            HandleDeadState();
            if (IsServerAuthority() && TryGetSquadDirector(out BlacksiteSquadDirector director))
                director.ReportCasualty(this);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} killed.");
        }

        private void ApplyDamageServer(int force, PlayerControllerB attacker)
        {
            if (!_spawnState.Value.IsConfigured || _spawnState.Value.IsDead)
                return;

            BlacksiteSoldierSpawnState state = _spawnState.Value;
            state.Health = Mathf.Max(0, state.Health - Mathf.Max(1, force));
            state.IsDead = state.Health <= 0;
            if (state.IsDead)
            {
                state.IsStunned = false;
                state.StunEndServerTime = 0d;
            }

            Vector3 stimulus = attacker != null
                ? attacker.transform.position
                : (_lastKnownTargetPosition != Vector3.zero
                    ? _lastKnownTargetPosition
                    : transform.position - transform.forward * 2f);
            StampReaction(
                ref state,
                BlacksiteSoldierReactionKind.DirectDamage,
                stimulus,
                attacker != null ? attacker.playerClientId : ulong.MaxValue);
            _spawnState.Value = state;

            if (attacker != null
                && CanConsiderPlayer(attacker)
                && Vector3.Distance(transform.position, attacker.transform.position) <= MaxAggroRange
                && HasLineOfSight(attacker))
            {
                _rememberedPlayerTarget = attacker;
                _rememberedEnemyTarget = null;
                _targetLastSeenTime = Time.time;
                if (TryGetSquadDirector(out BlacksiteSquadDirector director))
                    director.ReportVisualContact(this, attacker);
            }

            if (attacker != null && CanConsiderPlayer(attacker))
            {
                // Being shot is a first-hand sense: he knows exactly who hit him even without a
                // clean line of sight back.
                _awareness.ReportExact(
                    BlacksiteThreatKind.Player,
                    attacker.transform.position);
                EnsureCombatController();
                _combatController.NotifyImmediateAttacker(attacker);
            }

            InterruptForStimulusServer(state.StimulusPosition);
            BroadcastSquadStimulusServer(
                BlacksiteSoldierReactionKind.DirectDamage,
                state.StimulusPosition,
                this);
        }

        private void ReactToStimulusServer(
            BlacksiteSoldierReactionKind reaction,
            Vector3 stimulusPosition,
            ulong attackerClientId,
            bool broadcastToSquad)
        {
            if (!IsServerAuthority()
                || !_spawnState.Value.IsConfigured
                || _spawnState.Value.IsDead
                || isEnemyDead)
            {
                return;
            }

            Vector3 boundedPosition = ClampStimulusPosition(stimulusPosition);
            if (reaction == _lastStimulusKind
                && Time.time - _lastStimulusTime < StimulusDebounceSeconds)
            {
                return;
            }

            _lastStimulusKind = reaction;
            _lastStimulusTime = Time.time;

            BlacksiteSoldierSpawnState state = _spawnState.Value;
            StampReaction(ref state, reaction, boundedPosition, attackerClientId);
            _spawnState.Value = state;
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Reaction",
                    $"member={_index}, role={_tacticalRole}, reaction={reaction}, sequence={state.ReactionSequence}, point={state.StimulusPosition}, attacker={attackerClientId}.");
            }
            InterruptForStimulusServer(state.StimulusPosition);

            if (broadcastToSquad)
                BroadcastSquadStimulusServer(reaction, state.StimulusPosition, this);
        }

        private void StampReaction(
            ref BlacksiteSoldierSpawnState state,
            BlacksiteSoldierReactionKind reaction,
            Vector3 stimulusPosition,
            ulong attackerClientId)
        {
            state.ReactionValue = (byte)reaction;
            unchecked
            {
                state.ReactionSequence++;
            }
            state.StimulusPosition = ClampStimulusPosition(stimulusPosition);
            state.LastAttackerClientId = attackerClientId;
        }

        private Vector3 ClampStimulusPosition(Vector3 stimulusPosition)
        {
            Vector3 offset = stimulusPosition - transform.position;
            if (offset.sqrMagnitude > MaxStimulusOffset * MaxStimulusOffset)
                offset = offset.normalized * MaxStimulusOffset;
            return transform.position + offset;
        }

        private void InterruptForStimulusServer(Vector3 stimulusPosition)
        {
            if (!IsServerAuthority() || isEnemyDead)
                return;

            if (HasPendingEntranceTransition())
                ClearPendingEntranceTransition();
            _interactionCoordinator?.Interrupt("damage, noise, or forced reaction");

            Vector3 investigationPoint = ResolveNavMeshPosition(stimulusPosition, 6f);
            _lastKnownTargetPosition = investigationPoint;
            _targetMemoryUntil = Time.time + StimulusInvestigationSeconds;
            _holdPositionUntil = Time.time + 0.18f;
            _nextDestinationTime = 0f;
            _nextThinkTime = 0f;
            // The brief hold is enough to sell the reaction; wiping the path here made a
            // whole squad stutter every time a player walked past.
            FacePoint(investigationPoint);
        }

        private void BroadcastSquadStimulusServer(
            BlacksiteSoldierReactionKind reaction,
            Vector3 stimulusPosition,
            BlacksiteSoldierAI source)
        {
            if (IsServerAuthority()
                && _spawnState.Value.IsConfigured
                && TryGetSquadDirector(out BlacksiteSquadDirector director))
                director.ReportStimulus(source ?? this, reaction, stimulusPosition);
        }

        internal void ReceiveSquadStimulusFromDirector(
            BlacksiteSoldierReactionKind sourceReaction,
            Vector3 stimulusPosition)
        {
            BlacksiteSoldierReactionKind reaction = sourceReaction == BlacksiteSoldierReactionKind.Explosion
                || sourceReaction == BlacksiteSoldierReactionKind.LoudNoise
                    ? sourceReaction
                    : BlacksiteSoldierReactionKind.Noise;
            ReactToStimulusServer(
                reaction,
                stimulusPosition,
                ulong.MaxValue,
                broadcastToSquad: false);
        }

        private void RefreshStunStateServer()
        {
            if (!_spawnState.Value.IsConfigured
                || !_spawnState.Value.IsStunned
                || stunnedIndefinitely > 0
                || GetServerTime() < _spawnState.Value.StunEndServerTime)
            {
                return;
            }

            BlacksiteSoldierSpawnState state = _spawnState.Value;
            state.IsStunned = false;
            state.StunEndServerTime = 0d;
            _spawnState.Value = state;
        }

        public override void OnDestroy()
        {
            if (IsServerAuthority())
            {
                try
                {
                    DropCarriedDriveServer("carrier destroyed");
                    if (TryGetSquadDirector(out BlacksiteSquadDirector director))
                        director.UnregisterMember(this);
                }
                catch (Exception e)
                {
                    if (!_teardownFailureLogged)
                    {
                        _teardownFailureLogged = true;
                        ContractsBootstrap.Log?.LogDebug(
                            $"[MoonContracts.Blacksite] Soldier {_index} teardown cleanup skipped: {e.Message}");
                    }
                }
            }
            _squadDirector = null;
            _interactionCoordinator?.Dispose();
            _interactionCoordinator = null;
            base.OnDestroy();
        }

        private void EnsureRuntimeComponents()
        {
            if (_rigBinding == null || !_rigBinding.IsValid)
            {
                if (_rigContractFailedHard || Time.time < _nextRigBindAttemptTime)
                {
                    _runtimeComponentsReady = false;
                    return;
                }

                _nextRigBindAttemptTime = Time.time + RigBindRetryInterval;
                if (!BlacksiteSoldierRigBinding.TryBind(gameObject, out BlacksiteSoldierRigBinding binding, out string failure))
                {
                    // A duplicate binding name is an authoring fault that never resolves itself.
                    // A missing binding can still be a spawn-order race (the prefab is assembled
                    // over several frames), so retry a bounded number of times before giving up.
                    if (failure != null && failure.Contains("appears more than once"))
                    {
                        _rigContractFailedHard = true;
                    }
                    else if (++_rigBindFailureCount >= MaximumRigBindAttempts)
                    {
                        _rigContractFailedHard = true;
                    }
                    if (!_rigFailureLogged)
                    {
                        _rigFailureLogged = true;
                        ContractsBootstrap.Log?.LogError(
                            $"[MoonContracts.Blacksite] Soldier {_index} disabled because its rig contract is invalid: {failure}.");
                    }
                    _runtimeComponentsReady = false;
                    return;
                }
                ApplyRigBinding(binding);
            }

            TryAttachHostedWeapon();

            if (_agent == null)
                _agent = agent != null ? agent : GetComponent<NavMeshAgent>();
            if (agent == null && _agent != null)
                agent = _agent;
            if (creatureAnimator == null && _animator != null)
                creatureAnimator = _animator;
            if (creatureSFX == null)
                creatureSFX = _audioSource;
            if (creatureVoice == null)
                creatureVoice = _voiceSource;

            if (!_sceneComponentsDisabled)
                DisableImportedSceneComponents();

            openDoorSpeedMultiplier = VanillaDoorOpenSpeedMultiplier;
            // Vanilla defaults leave clients guessing the interpolation rate, which the
            // animator then reads back as stuttering locomotion.
            syncMovementSpeed = AgentSyncMovementSpeed;
            updatePositionThreshold = AgentUpdatePositionThreshold;

            ResolveAttachmentAnchors();
            AttachMuzzleEffects();

            EnsureScanNode();

            if (_agent != null)
            {
                ApplyAgentMoveSpeed();
                _agent.angularSpeed = 270f;
                _agent.acceleration = _movementAcceleration;
                _agent.stoppingDistance = 1.1f;
                _agent.radius = 0.45f;
                _agent.height = 2.65f;
                _agent.autoBraking = true;
                _agent.updateRotation = true;
                _agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
                _agent.avoidancePriority = Mathf.Clamp(35 + _index, 0, 99);
                BlacksiteSmartPathingBridge.TryRegisterSmartAgent(_agent);
            }

            if (_animator != null)
            {
                _animator.enabled = true;
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                LogAnimatorStateOnce();
                try
                {
                    if (!_animator.isInitialized)
                    {
                        _animator.Rebind();
                        InvalidateAnimatorParameterCache();
                    }
                    EnsureAnimationEventFootsteps();
                    KickstartAnimator();
                }
                catch
                {
                    // Some imported controllers report initialization late; normal Update will recover.
                }
            }

            if (_interactionCoordinator == null && _agent != null)
                _interactionCoordinator = new BlacksiteInteractionCoordinator(this, _agent);
            EnsureHitDetectionWired();
            _runtimeComponentsReady = _agent != null
                && _animator != null
                && _audioSource != null
                && _voiceSource != null
                && _footstepSource != null
                && _rigBinding != null
                && _rigBinding.IsValid;
        }

        private void UpdateAnimation()
        {
            if (_animator == null)
                return;

            float now = Time.time;
            float delta = Mathf.Max(now - _lastAnimationSampleTime, 0.001f);
            Vector3 worldVelocity = (transform.position - _lastPosition) / delta;
            Vector3 planarVelocity = Vector3.ProjectOnPlane(worldVelocity, Vector3.up);
            if (IsServerAuthority())
            {
                _smoothedPlanarVelocity = planarVelocity;
            }
            else
            {
                // Replicated transforms arrive as catch-up bursts; without smoothing the
                // run/idle blend snaps between the bursts and the idle frames after them.
                float velocitySmoothing = 1f - Mathf.Exp(-delta / ClientVelocitySmoothingSeconds);
                _smoothedPlanarVelocity = Vector3.Lerp(
                    _smoothedPlanarVelocity,
                    planarVelocity,
                    velocitySmoothing);
                planarVelocity = _smoothedPlanarVelocity;
            }
            float speed = planarVelocity.magnitude;
            _currentMoveSpeed = speed;
            _lastPosition = transform.position;
            _lastAnimationSampleTime = now;

            float maxSpeed = Mathf.Max(0.1f, GetRoleMoveSpeed());
            Vector3 localVelocity = transform.InverseTransformDirection(planarVelocity) / maxSpeed;
            float normalizedSpeed = Mathf.Clamp01(planarVelocity.magnitude / maxSpeed);
            float currentYaw = transform.eulerAngles.y;
            float turnAngle = Mathf.DeltaAngle(_lastAnimationYaw, currentYaw);
            float yawRate = turnAngle / delta;
            float turnSmoothing = 1f - Mathf.Exp(-delta / TurnSignalSmoothingSeconds);
            _smoothedTurnSignal = Mathf.Lerp(_smoothedTurnSignal, yawRate, turnSmoothing);
            float turnSignal = Mathf.Abs(_smoothedTurnSignal) <= TurnSignalDeadzoneDegreesPerSecond
                ? 0f
                : Mathf.Clamp(
                    _smoothedTurnSignal / TurnSignalMaximumDegreesPerSecond,
                    -1f,
                    1f);
            float normalizedTurnRate = Mathf.Clamp(
                yawRate / 360f,
                -1f,
                1f);
            _lastAnimationYaw = currentYaw;

            bool grounded = false;
            try
            {
                grounded = _agent != null && _agent.enabled && _agent.isOnNavMesh;
            }
            catch
            {
                grounded = false;
            }

            TrySetFloatDamped(MoveSpeedHash, normalizedSpeed, AnimationFloatDampTime, delta);
            TrySetFloatDamped(
                PlanarVelocityXHash,
                Mathf.Clamp(localVelocity.x, -1f, 1f),
                AnimationFloatDampTime,
                delta);
            TrySetFloatDamped(
                PlanarVelocityYHash,
                Mathf.Clamp(localVelocity.z, -1f, 1f),
                AnimationFloatDampTime,
                delta);
            TrySetFloatDamped(TurnRateHash, normalizedTurnRate, AnimationFloatDampTime, delta);
            TrySetBool(GroundedHash, grounded);
            TrySetInteger(StanceHash, ResolveAnimationStance());
            TrySetInteger(IdentitySeedHash, _animationSeed & int.MaxValue);
            TrySetFloat(AnimationPhaseHash, Mathf.Repeat(_animationPhaseOffset + now * 0.01f, 1f));
            byte poseFlags = _poseFlags.Value;
            bool aiming = (poseFlags & AimingPoseFlag) != 0;
            bool crouched = (poseFlags & CrouchedPoseFlag) != 0;
            ApplyBoardedVisualState((poseFlags & BoardedPoseFlag) != 0);

            TrySetFloatDamped(
                MoveXHash,
                Mathf.Clamp(localVelocity.x, -1f, 1f),
                AnimationFloatDampTime,
                delta);
            TrySetFloatDamped(
                MoveZHash,
                Mathf.Clamp(localVelocity.z, -1f, 1f),
                AnimationFloatDampTime,
                delta);
            TrySetFloatDamped(SpeedHash, normalizedSpeed, AnimationFloatDampTime, delta);
            TrySetBool(AimingHash, aiming);
            TrySetBool(CrouchedHash, crouched);
            TrySetFloatDamped(TurnAngleHash, turnSignal, AnimationFloatDampTime, delta);
            TrySetInteger(DeathVariantHash, (int)((uint)_animationSeed % 4u));
            TrySetBool(DeadHash, isEnemyDead);
            TickFootstepAudio(speed);
        }

        private void UpdatePoseFlagsServer(bool forceInactive)
        {
            if (!IsServerAuthority())
                return;

            bool dead = forceInactive || isEnemyDead || _spawnState.Value.IsDead;
            bool stunned = _spawnState.Value.IsStunned || stunNormalizedTimer > 0f;
            bool aiming = !dead && _combatController != null && _combatController.HasCombatIntent;
            bool crouchEligible = _tacticalRole == BlacksiteSoldierTacticalRole.Support
                || _tacticalRole == BlacksiteSoldierTacticalRole.RearGuard;
            float planarSpeed = GetServerPlanarSpeed();
            bool crouched = _serverCrouched;

            if (dead || stunned || !crouchEligible)
            {
                crouched = false;
            }
            else if (crouched)
            {
                if (planarSpeed > CrouchExitSpeedThreshold)
                {
                    if (float.IsNegativeInfinity(_crouchFastMoveStartedAt))
                        _crouchFastMoveStartedAt = Time.time;
                }
                else
                {
                    _crouchFastMoveStartedAt = float.NegativeInfinity;
                }

                bool minimumHoldComplete = Time.time - _crouchEnteredAt >= CrouchMinimumHoldSeconds;
                bool fastMoveSustained = !float.IsNegativeInfinity(_crouchFastMoveStartedAt)
                    && Time.time - _crouchFastMoveStartedAt >= CrouchFastMoveExitDelaySeconds;
                if (minimumHoldComplete && (!aiming || fastMoveSustained))
                    crouched = false;
            }
            else
            {
                _crouchFastMoveStartedAt = float.NegativeInfinity;
                if (aiming
                    && Time.time >= _crouchReentryAllowedAt
                    && planarSpeed < CrouchEnterSpeedThreshold)
                {
                    crouched = true;
                }
            }

            if (crouched != _serverCrouched)
            {
                _serverCrouched = crouched;
                if (crouched)
                {
                    _crouchEnteredAt = Time.time;
                    _crouchFastMoveStartedAt = float.NegativeInfinity;
                }
                else
                {
                    _crouchReentryAllowedAt = Time.time + CrouchReentryCooldownSeconds;
                    _crouchFastMoveStartedAt = float.NegativeInfinity;
                }
                ApplyAgentMoveSpeed();
            }

            byte poseFlags = 0;
            if (aiming)
                poseFlags |= AimingPoseFlag;
            if (_serverCrouched)
                poseFlags |= CrouchedPoseFlag;
            poseFlags |= (byte)((ResolveServerAnimationStance(dead, stunned) << StancePoseShift) & StancePoseMask);
            if (_boardedHelicopter)
                poseFlags |= BoardedPoseFlag;
            if (_poseFlags.Value != poseFlags)
                _poseFlags.Value = poseFlags;
        }

        private float GetServerPlanarSpeed()
        {
            try
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                {
                    Vector3 velocity = _agent.velocity;
                    velocity.y = 0f;
                    return velocity.magnitude;
                }
            }
            catch
            {
                // A NavMeshAgent can become invalid during authored traversal.
            }
            return Mathf.Max(0f, _currentMoveSpeed);
        }

        private void ApplyAgentMoveSpeed()
        {
            if (_agent != null)
                _agent.speed = GetAgentMoveSpeed();
        }

        private int ResolveAnimationStance()
        {
            // The target fields exist on the server only, so remote peers read the
            // stance the server folded into the replicated pose flags.
            if (!IsServerAuthority())
                return (_poseFlags.Value & StancePoseMask) >> StancePoseShift;

            return ResolveServerAnimationStance(
                isEnemyDead || _spawnState.Value.IsDead,
                _spawnState.Value.IsStunned || stunNormalizedTimer > 0f);
        }

        private int ResolveServerAnimationStance(bool dead, bool stunned)
        {
            if (dead)
                return 3;
            if (stunned)
                return 2;
            if (_rememberedPlayerTarget != null || _rememberedEnemyTarget != null || _awareness.IsAware)
                return 1;
            return 0;
        }

        private bool IsActivelyMoving(float speed)
        {
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                if (_agent.isStopped)
                    return false;
                if (_agent.hasPath && !_agent.pathPending && _agent.remainingDistance > Mathf.Max(_agent.stoppingDistance + 0.25f, 0.8f))
                    return true;
            }

            return speed > 0.18f;
        }

        private void UpdateMuzzleLight()
        {
            if (_muzzleLight != null && _muzzleLight.intensity > 0f && Time.time >= _muzzleLightOffTime)
                _muzzleLight.intensity = 0f;

            if (_muzzleFlashRenderer != null && _muzzleFlashRenderer.enabled && Time.time >= _muzzleVisualOffTime)
                _muzzleFlashRenderer.enabled = false;
        }

        private void ResolveAttachmentAnchors()
        {
            if (_attachmentsResolved)
                return;

            if (_rigBinding == null || !_rigBinding.IsValid)
                return;
            _headAnchor = _rigBinding.Head;
            _muzzleAnchor = _rigBinding.Muzzle;
            _driveCarryAnchor = _rigBinding.CarryAnchor;
            _magazineVisual = _rigBinding.Magazine;
            _attachmentsResolved = true;
        }

        private void AttachMuzzleEffects()
        {
            if (_muzzleAnchor == null)
                return;

            Vector3 localOffset = Vector3.zero;
            if (_muzzleLight != null)
            {
                _muzzleLight.transform.SetParent(_muzzleAnchor, false);
                _muzzleLight.transform.localPosition = localOffset;
                _muzzleLight.transform.localRotation = Quaternion.identity;
            }

            if (_muzzleFlashRenderer != null)
            {
                _muzzleFlashRenderer.transform.SetParent(_muzzleAnchor, false);
                _muzzleFlashRenderer.transform.localPosition = localOffset;
                _muzzleFlashRenderer.transform.localRotation = Quaternion.identity;
            }
        }

        private void UpdateHelmetLightPose()
        {
            if (_helmetLight == null)
                return;

            _helmetLight.enabled = !isEnemyDead;
        }

        private void EnsureScanNode()
        {
            Transform existing = transform.Find("BlacksiteSoldierScanNode");
            GameObject scanObject = existing != null
                ? existing.gameObject
                : new GameObject("BlacksiteSoldierScanNode");
            scanObject.transform.SetParent(transform, false);
            scanObject.transform.localPosition = new Vector3(0f, 1.45f, 0f);
            scanObject.layer = ScanNodeLayer;

            SphereCollider collider = scanObject.GetComponent<SphereCollider>();
            if (collider == null)
                collider = scanObject.AddComponent<SphereCollider>();
            collider.radius = 0.95f;
            collider.isTrigger = true;

            _scanNode = scanObject.GetComponent<ScanNodeProperties>();
            if (_scanNode == null)
                _scanNode = scanObject.AddComponent<ScanNodeProperties>();

            _scanNode.headerText = "BLACKSITE SOLDIER";
            _scanNode.subText = GetScanSubText();
            _scanNode.maxRange = 32;
            _scanNode.minRange = 1;
            _scanNode.requiresLineOfSight = true;
            _scanNode.nodeType = 1;
            _scanNode.scrapValue = 0;
        }

        private string GetScanSubText()
        {
            switch (_tacticalRole)
            {
                case BlacksiteSoldierTacticalRole.Pointman:
                    return "pointman";
                case BlacksiteSoldierTacticalRole.Leader:
                    return "squad lead";
                case BlacksiteSoldierTacticalRole.Support:
                    return "support";
                case BlacksiteSoldierTacticalRole.RearGuard:
                    return "rear guard";
                case BlacksiteSoldierTacticalRole.Rifleman:
                    return "rifleman";
                default:
                    return "squad member";
            }
        }

        private void UpdateDrivePerceptionServer()
        {
            if (!TryGetMission(out BlacksiteRetrievalMissionController mission)
                || !TryGetSquadDirector(out BlacksiteSquadDirector director)
                || !BlacksiteHardDriveObjectiveService.TryGetDrive(
                    mission,
                    out BreachHardDriveItem drive))
            {
                return;
            }

            if (CanSeeDriveForSquad(drive))
                director.ReportDriveVisual(this, drive);
        }

        private void ExecuteSquadOrder(
            BlacksiteSquadDirector director,
            BlacksiteMemberOrder memberOrder)
        {
            BlacksiteSquadOrderKind kind = memberOrder.SquadOrder.Kind;
            if (BlacksiteDiagnostics.Enabled
                && (!_diagnosticOrderInitialized
                    || _lastDiagnosticOrderKind != kind
                    || _lastDiagnosticFormation != memberOrder.SquadOrder.Formation
                    || _lastDiagnosticInteractionOperator != memberOrder.IsInteractionOperator))
            {
                _diagnosticOrderInitialized = true;
                _lastDiagnosticOrderKind = kind;
                _lastDiagnosticFormation = memberOrder.SquadOrder.Formation;
                _lastDiagnosticInteractionOperator = memberOrder.IsInteractionOperator;
                BlacksiteDiagnostics.Log(
                    "Member",
                    $"member={_index}, role={_tacticalRole}, slot={FormationSlot}, order={kind}, formation={memberOrder.SquadOrder.Formation}, operator={memberOrder.IsInteractionOperator}, destination={memberOrder.Destination}.");
            }
            if (kind == BlacksiteSquadOrderKind.Extract
                || kind == BlacksiteSquadOrderKind.Board)
            {
                UpdateExtractionRoute(director, memberOrder);
                return;
            }

            if (Time.time < _deploymentHoldUntil || Time.time < _holdPositionUntil)
            {
                StopAgentMotion();
                FacePoint(memberOrder.PreferredFacing);
                return;
            }

            if (director.MemberRequiresInteriorTraversal(this))
            {
                float entranceDistance = HorizontalDistance(transform.position, _outsideMainEntrance);
                if (entranceDistance <= 4.5f || ReachedDestination(2.8f))
                {
                    StartPendingEntranceTransition(
                        PendingEntranceTransitionKind.MainEntranceEntry,
                        _outsideMainEntrance,
                        $"squad order {kind}");
                    return;
                }

                SetDestinationThrottled(memberOrder.Destination);
                return;
            }

            if ((kind == BlacksiteSquadOrderKind.OverrideObjective
                    || kind == BlacksiteSquadOrderKind.InspectObjective
                    || kind == BlacksiteSquadOrderKind.ApproachObjective)
                && memberOrder.IsInteractionOperator
                && TryGetMission(out BlacksiteRetrievalMissionController mission)
                && _interactionCoordinator != null
                && _interactionCoordinator.TryGetMissionObjectiveDestination(
                    mission,
                    out Vector3 objectiveDestination))
            {
                SetDestinationThrottled(objectiveDestination);
                return;
            }

            SetDestinationThrottled(memberOrder.Destination);
            if (HorizontalDistance(transform.position, memberOrder.Destination)
                <= memberOrder.ArrivalTolerance)
            {
                FacePoint(memberOrder.PreferredFacing);
            }
        }

        private void UpdateExtractionRoute(
            BlacksiteSquadDirector director,
            BlacksiteMemberOrder memberOrder)
        {
            if (_boardedHelicopter)
                return;

            _extractingToHelicopter = true;
            Vector3 destination = IsMissionDriveCarrier
                ? director.ShipPosition
                : memberOrder.Destination;
            SetDestinationThrottled(destination);
            if (!director.CanMemberBoard(this))
            {
                if (HorizontalDistance(transform.position, destination)
                    <= memberOrder.ArrivalTolerance)
                {
                    StopAgentMotion();
                    FacePoint(director.ShipPosition);
                }
                return;
            }

            if (HorizontalDistance(transform.position, director.ShipPosition) > 7.5f
                && !ReachedDestination(5.5f))
            {
                return;
            }

            if (!director.NotifyMemberBoarded(this))
                return;

            _boardedHelicopter = true;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                _agent.ResetPath();
            // Boarding is only tracked server-side, so the replicated pose flags carry it to
            // every peer; the local apply keeps the host frame-accurate.
            if (_poseFlags.Value != (byte)(_poseFlags.Value | BoardedPoseFlag))
                _poseFlags.Value |= BoardedPoseFlag;
            ApplyBoardedVisualState(true);
        }

        private bool HasPendingEntranceTransition()
        {
            return _pendingEntranceTransitionKind != PendingEntranceTransitionKind.None;
        }

        private bool IsEntranceTransitionActive()
        {
            return HasPendingEntranceTransition()
                || (_interactionCoordinator != null
                    && (_interactionCoordinator.ActiveKind == BlacksiteInteractionKind.Entrance
                        || _interactionCoordinator.ActiveKind == BlacksiteInteractionKind.InternalTeleport))
                || (_entranceSettleLogPending && Time.time < _entranceSettleUntil);
        }

        private bool StartPendingEntranceTransition(PendingEntranceTransitionKind kind, Vector3 entrancePoint, string reason)
        {
            if (kind == PendingEntranceTransitionKind.None)
                return false;

            if (_pendingEntranceTransitionKind == kind)
                return true;

            float distance = HorizontalDistance(transform.position, entrancePoint);
            _pendingEntranceTransitionKind = kind;
            _pendingEntrancePoint = entrancePoint;
            _pendingEntranceApproachPoint = entrancePoint;
            _pendingEntranceReason = reason ?? "entrance transition";
            _pendingEntranceStartedAt = Time.time;
            _pendingEntrancePauseUntil = 0f;
            _pendingEntranceDeadline = Time.time + EntranceThresholdFallbackSeconds;
            _nextPendingEntranceApproachTime = 0f;
            _pendingEntranceHoldingAtThreshold = false;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} threshold-pause start for {kind}. reason={_pendingEntranceReason}, distance={distance:0.0}, entrance={entrancePoint}, fallback={EntranceThresholdFallbackSeconds:0.0}s.");
            return true;
        }

        private bool ContinuePendingEntranceTransition()
        {
            if (!HasPendingEntranceTransition())
                return false;

            float distance = HorizontalDistance(transform.position, _pendingEntrancePoint);
            bool deadlineReached = Time.time >= _pendingEntranceDeadline;
            if (!_pendingEntranceHoldingAtThreshold && !deadlineReached)
            {
                if (distance > EntranceThresholdCloseDistance)
                {
                    if (Time.time >= _nextPendingEntranceApproachTime)
                    {
                        _nextPendingEntranceApproachTime = Time.time + EntranceThresholdApproachRefreshSeconds;
                        if (TryResolveEntranceThresholdApproach(_pendingEntrancePoint, out Vector3 approachPoint))
                        {
                            _pendingEntranceApproachPoint = approachPoint;
                            IssueRawAgentDestination(approachPoint);
                            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} closing to entrance threshold. kind={_pendingEntranceTransitionKind}, distance={distance:0.0}, approach={approachPoint}.");
                            return true;
                        }

                        BeginEntranceThresholdHold(distance, "no reachable close approach");
                        return true;
                    }

                    return true;
                }

                BeginEntranceThresholdHold(distance, "threshold reached");
                return true;
            }

            if (_pendingEntranceHoldingAtThreshold && !deadlineReached && Time.time < _pendingEntrancePauseUntil)
            {
                StopAgentMotion();
                FacePoint(_pendingEntrancePoint);
                return true;
            }

            FirePendingEntranceTransition(deadlineReached);
            return true;
        }

        private bool TryResolveEntranceThresholdApproach(Vector3 entrancePoint, out Vector3 approachPoint)
        {
            approachPoint = ResolveNavMeshPosition(entrancePoint, isOutside ? 8f : 6f);
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;

            try
            {
                _navPath.ClearCorners();
                return NavMesh.CalculatePath(transform.position, approachPoint, NavMesh.AllAreas, _navPath) &&
                    _navPath.status == NavMeshPathStatus.PathComplete;
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Soldier {_index} entrance threshold path check skipped: {e.Message}");
                return false;
            }
        }

        private void BeginEntranceThresholdHold(float distance, string mode)
        {
            _pendingEntranceHoldingAtThreshold = true;
            _pendingEntrancePauseUntil = Time.time + EntranceThresholdPauseSeconds;
            StopAgentMotion();
            FacePoint(_pendingEntrancePoint);
            PauseForDoorInteraction(EntranceThresholdPauseSeconds);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} holding entrance threshold. kind={_pendingEntranceTransitionKind}, mode={mode}, distance={distance:0.0}, hold={EntranceThresholdPauseSeconds:0.00}s.");
        }

        private void FirePendingEntranceTransition(bool deadlineReached)
        {
            PendingEntranceTransitionKind kind = _pendingEntranceTransitionKind;
            string reason = _pendingEntranceReason ?? "entrance transition";
            Vector3 approachPoint = _pendingEntranceApproachPoint;
            float elapsed = Time.time - _pendingEntranceStartedAt;
            ClearPendingEntranceTransition();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} teleport fire for {kind}. reason={reason}, elapsed={elapsed:0.00}s, deadlineReached={deadlineReached}, approach={approachPoint}.");

            switch (kind)
            {
                case PendingEntranceTransitionKind.MainEntranceEntry:
                    EnterFacilityFromMainEntrance(reason, skipThresholdPause: true);
                    break;
                case PendingEntranceTransitionKind.FireExitEgress:
                    if (!TryUseBestEntranceTeleport(
                            _insideFireExit,
                            isEntranceToBuilding: false,
                            entranceId: -1,
                            "fire-exit egress"))
                    {
                        ContractsBootstrap.Log?.LogWarning(
                            $"[MoonContracts.Blacksite] Soldier {_index} found no paired fire-exit traversal; " +
                            "remaining inside and requesting a bounded route retry.");
                    }
                    break;
                case PendingEntranceTransitionKind.FireExitTimeoutEgress:
                    if (!TryUseBestEntranceTeleport(
                            _insideFireExit,
                            isEntranceToBuilding: false,
                            entranceId: -1,
                            "fire-exit timeout egress"))
                    {
                        ContractsBootstrap.Log?.LogWarning(
                            $"[MoonContracts.Blacksite] Soldier {_index} refused a fire-exit fallback warp; " +
                            "no paired EntranceTeleport was available.");
                    }
                    break;
            }
        }

        private void ClearPendingEntranceTransition()
        {
            _pendingEntranceTransitionKind = PendingEntranceTransitionKind.None;
            _pendingEntrancePoint = Vector3.zero;
            _pendingEntranceApproachPoint = Vector3.zero;
            _pendingEntranceReason = null;
            _pendingEntranceStartedAt = 0f;
            _pendingEntrancePauseUntil = 0f;
            _pendingEntranceDeadline = 0f;
            _nextPendingEntranceApproachTime = 0f;
            _pendingEntranceHoldingAtThreshold = false;
        }

        private void BeginEntranceSettlePause(string reason)
        {
            PauseForDoorInteraction(EntrancePostTeleportSettleSeconds);
            _entranceSettleUntil = Time.time + EntrancePostTeleportSettleSeconds;
            _entranceSettleLogPending = true;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} entrance settle start. reason={reason}, hold={EntrancePostTeleportSettleSeconds:0.00}s, position={transform.position}.");
        }

        private void MaybeLogEntranceSettleComplete()
        {
            if (!_entranceSettleLogPending || Time.time < _entranceSettleUntil)
                return;

            _entranceSettleLogPending = false;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} entrance settle end. position={transform.position}.");
        }

        private void FacePoint(Vector3 point)
        {
            Vector3 direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
                return;

            // Facing is a request, not an assignment: UpdateFacing turns towards it at a
            // bounded rate so think-rate callers cannot snap the soldier around.
            _facingTarget = point;
            _hasFacingTarget = true;
            _facingTargetExpiry = Time.time + FacingRequestHoldSeconds;
        }

        private void UpdateFacing()
        {
            if (_combatController != null && _combatController.HasCombatIntent)
            {
                // Combat aim owns rotation while engaged; drop the stimulus request so a
                // stale facing target cannot resume once the engagement ends.
                _hasFacingTarget = false;
                return;
            }

            if (!_hasFacingTarget)
                return;

            if (Time.time >= _facingTargetExpiry
                || (!_motionHeld && IsActivelyMoving(_currentMoveSpeed)))
            {
                _hasFacingTarget = false;
                return;
            }

            FaceCombatPoint(_facingTarget, FacingTurnDegreesPerSecond);
        }

        private void EnterFacilityFromMainEntrance(string reason, bool skipThresholdPause = false)
        {
            if (_enteredFacility)
                return;

            if (!skipThresholdPause &&
                StartPendingEntranceTransition(
                    PendingEntranceTransitionKind.MainEntranceEntry,
                    _outsideMainEntrance,
                    reason))
            {
                return;
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} entering main entrance. reason={reason}, outsidePosition={transform.position}, outsideMain={_outsideMainEntrance}, insideMain={_insideMainEntrance}.");
            if (_tacticalRole == BlacksiteSoldierTacticalRole.Leader)
            {
                TriggerAnimationNetworked(SignalParameter);
                RequestSquadVoice(
                    BlacksiteVoiceEvent.InitialEntry,
                    critical: false,
                    transition: true,
                    transitionToken: 1,
                    volume: 0.86f);
            }
            if (!TryUseBestEntranceTeleport(
                    _outsideMainEntrance,
                    isEntranceToBuilding: true,
                    entranceId: 0,
                    "main entrance entry"))
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Blacksite] Soldier {_index} found no paired facility entrance. " +
                    "The soldier will retry a real entrance instead of warping to the outside-main fallback.");
            }
        }

        private void BeginInteriorSweepAfterEntrance(string reason)
        {
            _enteredFacility = true;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier {_index} joined the squad interior route after entrance use. reason={reason}, position={transform.position}.");
        }

        private void WarpAgentTo(Vector3 target)
        {
            bool warped = false;
            if (_agent != null && _agent.enabled)
            {
                try
                {
                    if (_agent.isOnNavMesh)
                    {
                        _agent.ResetPath();
                        _agent.isStopped = false;
                        warped = _agent.Warp(target);
                    }
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Soldier warp skipped: {e.Message}");
                }
            }

            transform.position = target;
            if (!warped && _agent != null && _agent.enabled)
                SnapToNavMesh(target, 6f);
            serverPosition = transform.position;
            NotifyTeleported();
        }

        internal void NotifyTeleported()
        {
            // A position jump is not motion: without this the sampled velocity spikes and
            // the locomotion blend sprints in place for a moment after every teleport.
            if (_motionHeld
                && _agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.isStopped)
            {
                _agent.isStopped = false;
            }
            _motionHeld = false;
            _hasFacingTarget = false;
            _lastPosition = transform.position;
            _lastAnimationSampleTime = Time.time;
            _lastAnimationYaw = transform.eulerAngles.y;
            _smoothedTurnSignal = 0f;
            _smoothedPlanarVelocity = Vector3.zero;
            _currentMoveSpeed = 0f;
            TrySetFloat(MoveSpeedHash, 0f);
            TrySetFloat(SpeedHash, 0f);
            TrySetFloat(PlanarVelocityXHash, 0f);
            TrySetFloat(PlanarVelocityYHash, 0f);
            TrySetFloat(MoveXHash, 0f);
            TrySetFloat(MoveZHash, 0f);
            TrySetFloat(TurnRateHash, 0f);
            TrySetFloat(TurnAngleHash, 0f);
        }

        private bool TryUseBestEntranceTeleport(Vector3 reference, bool isEntranceToBuilding, int entranceId, string reason)
        {
            EntranceTeleport best = BlacksiteEntranceInteraction.FindBestEntrance(
                reference,
                isEntranceToBuilding,
                entranceId,
                allowAnyId: entranceId >= 0);
            return TryUseSmartEntranceTeleport(best, reason);
        }

        internal bool TryUseSmartEntranceTeleport(EntranceTeleport entrance, string reason)
        {
            if (entrance == null || _interactionCoordinator == null)
                return false;
            Vector3 finalDestination = entrance.isEntranceToBuilding
                ? _insideMainEntrance
                : _outsideFireExit;
            return _interactionCoordinator.TryBeginEntrance(
                entrance,
                finalDestination,
                reason);
        }

        internal bool TryUseSmartInternalTeleport(Transform target)
        {
            return TransferThroughInternalTeleportServer(
                target,
                "internal smart teleport");
        }

        internal bool TransferThroughEntranceServer(EntranceTeleport entrance, string reason)
        {
            if (!IsServerAuthority() || entrance == null || entrance.exitScript == null)
                return false;

            try
            {
                EntranceTeleport exit = entrance.exitScript;
                Vector3 exitPosition = GetEntrancePoint(exit);
                Vector3 forward = exit.entrancePoint != null
                    ? exit.entrancePoint.forward
                    : exit.transform.forward;
                int formationSlot = Mathf.Max(0, FormationSlot);
                float sideSign = ((formationSlot + _index) & 1) == 0 ? 1f : -1f;
                float lateralSpacing = 0.65f + (formationSlot / 2) * 0.5f;
                float forwardSpacing = 0.9f + (formationSlot % 3) * 0.35f;
                Vector3 side = Vector3.Cross(Vector3.up, forward)
                    * sideSign
                    * lateralSpacing;
                Vector3 target = ResolveNavMeshPosition(
                    exitPosition + forward * forwardSpacing + side,
                    8f);
                bool outsideAfterUse = !entrance.isEntranceToBuilding;
                SetOutsideState(outsideAfterUse);
                WarpAgentTo(target);
                _nextDestinationTime = 0f;
                _hasLastDestination = false;
                _lastDestination = Vector3.zero;
                BeginEntranceSettlePause(reason);
                if (!outsideAfterUse)
                {
                    BeginInteriorSweepAfterEntrance(reason);
                }
                else
                {
                    RequestSquadVoice(BlacksiteVoiceEvent.TacticalAction, volume: 0.7f);
                }
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Soldier {_index} traversed paired entrance " +
                    $"{entrance.entranceId} one-at-a-time for {reason}; " +
                    $"outside={outsideAfterUse}, endpoint={target}.");
                return _agent != null && _agent.enabled && _agent.isOnNavMesh;
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Blacksite] Paired entrance traversal failed for {reason}: {e.Message}");
                return false;
            }
        }

        internal bool TransferThroughInternalTeleportServer(Transform target, string reason)
        {
            if (!IsServerAuthority() || target == null)
                return false;

            int formationSlot = Mathf.Max(0, FormationSlot);
            float sideSign = ((formationSlot + _index) & 1) == 0 ? 1f : -1f;
            Vector3 side = Vector3.Cross(Vector3.up, target.forward)
                * sideSign
                * (0.55f + (formationSlot / 2) * 0.45f);
            Vector3 position = ResolveNavMeshPosition(
                target.position + target.forward * (formationSlot % 3) * 0.3f + side,
                8f);
            WarpAgentTo(position);
            _nextDestinationTime = 0f;
            _hasLastDestination = false;
            _lastDestination = Vector3.zero;
            BeginEntranceSettlePause(reason);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Soldier {_index} traversed authored internal teleport to {position}.");
            return _agent != null && _agent.enabled && _agent.isOnNavMesh;
        }

        private void SetOutsideState(bool outside)
        {
            try
            {
                SetEnemyOutside(outside);
            }
            catch
            {
                isOutside = outside;
            }

            isOutside = outside;
            if (RoundManager.Instance != null)
            {
                GameObject[] nodes = outside ? RoundManager.Instance.outsideAINodes : RoundManager.Instance.insideAINodes;
                if (nodes != null && nodes.Length > 0)
                    allAINodes = nodes;
            }
        }

        private static Vector3 GetEntrancePoint(EntranceTeleport entrance)
        {
            if (entrance == null)
                return Vector3.zero;
            return entrance.entrancePoint != null ? entrance.entrancePoint.position : entrance.transform.position;
        }

        private void EngagePlayerTarget(PlayerControllerB target)
        {
            if (target == null || target.isPlayerDead || !target.isPlayerControlled)
                return;
            Vector3 targetPosition = GetPlayerAimPoint(target);
            _rememberedPlayerTarget = target;
            _rememberedEnemyTarget = null;
            _lastKnownTargetPosition = targetPosition;
            _targetMemoryUntil = Time.time + TargetMemorySeconds;
            _targetLastSeenTime = Time.time;
            EnsureCombatController();
            _combatController.EngagePlayer(target);
        }

        private void EngageEnemyTarget(EnemyAI target)
        {
            if (target == null || target.isEnemyDead)
                return;

            Vector3 targetPosition = target.transform.position + Vector3.up * 1.1f;
            _rememberedEnemyTarget = target;
            _rememberedPlayerTarget = null;
            _lastKnownTargetPosition = targetPosition;
            _targetMemoryUntil = Time.time + TargetMemorySeconds;
            _targetLastSeenTime = Time.time;
            EnsureCombatController();
            _combatController.EngageEnemy(target);
        }

        private void HoldStillForCombatAction(float seconds)
        {
            _holdPositionUntil = Mathf.Max(_holdPositionUntil, Time.time + Mathf.Max(0.1f, seconds));
            StopAgentMotion();
        }

        internal void PauseForDoorInteraction(float seconds)
        {
            float holdSeconds = Mathf.Max(0.2f, seconds);
            _holdPositionUntil = Mathf.Max(_holdPositionUntil, Time.time + holdSeconds);
            _nextDestinationTime = Mathf.Max(_nextDestinationTime, Time.time + holdSeconds);
            StopAgentMotion();
        }

        internal void HoldForCombatAction(float seconds)
        {
            HoldStillForCombatAction(seconds);
        }

        internal void SetCombatDestination(Vector3 destination)
        {
            SetDestinationThrottled(
                destination,
                Mathf.Min(CombatDestinationUpdateInterval, 0.18f),
                validatePath: false);
        }

        internal void FaceCombatPoint(Vector3 point, float degreesPerSecond)
        {
            Vector3 flat = point - transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude <= 0.01f)
                return;
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                Quaternion.LookRotation(flat.normalized, Vector3.up),
                Mathf.Max(30f, degreesPerSecond) * Time.deltaTime);
        }

        // #314 suggestion 1: combat positioning is bound to the member order the awareness gate
        // produced -- never the raw squad order -- so an unaware member fighting alone keeps his
        // objective slot while aware members cluster around the Contact formation.
        private void PublishCombatFormationSlot()
        {
            if (TryGetSquadDirector(out BlacksiteSquadDirector director)
                && director.TryGetMemberOrder(this, out BlacksiteMemberOrder order)
                && (order.SquadOrder.Kind == BlacksiteSquadOrderKind.Contact
                    || order.SquadOrder.Kind == BlacksiteSquadOrderKind.SearchLastKnown))
            {
                _combatController.SetFormationSlot(order.Destination);
                return;
            }

            _combatController.ClearFormationSlot();
        }

        internal void StopForWorldInteraction(float seconds)
        {
            PauseForDoorInteraction(seconds);
        }

        internal void FaceWorldInteraction(Vector3 point)
        {
            FacePoint(point);
        }

        internal void PlayWorldInteractionGesture()
        {
            TriggerAnimationNetworked(SignalParameter);
        }

        internal void OverrideWorldInteractionStoppingDistance(float distance)
        {
            if (_agent == null)
                return;

            _agent.stoppingDistance = Mathf.Max(0.1f, distance);
            _worldInteractionStoppingDistanceOverridden = true;
        }

        internal void ApplyWorldInteractionNavigationPriority(bool isOperator)
        {
            if (_agent == null)
                return;

            if (IsMissionDriveCarrier)
                _agent.avoidancePriority = 5;
            else if (isOperator)
                _agent.avoidancePriority = Mathf.Clamp(15 + FormationSlot, 0, 99);
            else
                _agent.avoidancePriority = Mathf.Clamp(65 + FormationSlot, 0, 99);
        }

        // #312 P1.5: structural hold, mirroring BundyAIBase.Navigation.cs:1195. An interaction that
        // legitimately parks the soldier -- queued behind an elevator operator, waiting on a car,
        // boarding -- owns his movement for that window, and the navigation watchdog must not read a
        // deliberate stand-still as a routing failure.
        internal bool IsWorldInteractionHoldActive => Time.time < _worldInteractionHoldUntil;

        internal void HoldWorldInteractionNavigation(float seconds)
        {
            _worldInteractionHoldUntil = Mathf.Max(
                _worldInteractionHoldUntil,
                Time.time + Mathf.Max(0f, seconds));
        }

        internal void ReleaseWorldInteractionHold()
        {
            _worldInteractionHoldUntil = 0f;
        }

        internal void RestoreWorldInteractionNavigation()
        {
            if (_agent == null)
                return;

            if (_worldInteractionStoppingDistanceOverridden)
            {
                _agent.stoppingDistance = 1.1f;
                _worldInteractionStoppingDistanceOverridden = false;
            }

            _agent.avoidancePriority = IsMissionDriveCarrier
                ? 10
                : Mathf.Clamp(35 + _index, 0, 99);
        }

        internal void RequestImmediateDestinationRefresh()
        {
            _nextDestinationTime = 0f;
            _nextPathValidationTime = 0f;
            _hasLastDestination = false;
            _lastDestination = Vector3.zero;
        }

        internal void NotifyAttackedByEnemy(EnemyAI enemy)
        {
            if (!IsServerAuthority()
                || enemy == null
                || enemy == this
                || enemy is BlacksiteSoldierAI
                || enemy.isEnemyDead
                || isEnemyDead)
                return;

            _rememberedEnemyTarget = enemy;
            _rememberedPlayerTarget = null;
            _lastKnownTargetPosition = enemy.transform.position + Vector3.up * 1.1f;
            _targetLastSeenTime = Time.time;
            _targetMemoryUntil = Time.time + TargetMemorySeconds;
            _nextThinkTime = 0f;
            _awareness.ReportExact(BlacksiteThreatKind.Monster, enemy.transform.position);
            EnsureCombatController();
            _combatController.NotifyImmediateAttacker(enemy);
            if (HasLineOfSight(enemy)
                && TryGetSquadDirector(out BlacksiteSquadDirector director))
            {
                director.ReportVisualContact(this, enemy);
            }
        }

        private bool TryFindCombatTarget(out PlayerControllerB playerTarget, out EnemyAI enemyTarget)
        {
            playerTarget = null;
            enemyTarget = null;

            var players = StartOfRound.Instance?.allPlayerScripts;
            PlayerControllerB bestPlayer = null;
            EnemyAI bestEnemy = null;
            float bestDistance = float.MaxValue;

            if (players != null)
            {
                foreach (PlayerControllerB player in players)
                {
                    if (!CanConsiderPlayer(player))
                        continue;

                    float distance = Vector3.Distance(transform.position, player.transform.position);
                    if (distance > MaxAggroRange)
                        continue;
                    if (!CanSeePlayer(player, distance))
                    {
                        if (CanHearPlayer(player, distance)
                            && Time.time - _lastStimulusTime >= 0.8f)
                        {
                            ReactToStimulusServer(
                                BlacksiteSoldierReactionKind.Noise,
                                player.transform.position,
                                ulong.MaxValue,
                                broadcastToSquad: true);
                        }
                        continue;
                    }

                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestPlayer = player;
                        _targetLastSeenTime = Time.time;
                        if (TryGetSquadDirector(out BlacksiteSquadDirector director))
                            director.ReportVisualContact(this, player);
                    }
                }
            }

            EnemyAI enemy = FindVisibleEnemy(float.MaxValue);
            if (enemy != null)
            {
                bestEnemy = enemy;
                _targetLastSeenTime = Time.time;
                if (TryGetSquadDirector(out BlacksiteSquadDirector director))
                    director.ReportVisualContact(this, enemy);
            }

            bool confirmedDriveCarrier = bestPlayer != null && IsConfirmedDriveCarrier(bestPlayer);
            bool closeLethalMonster = bestEnemy != null
                && Vector3.Distance(transform.position, bestEnemy.transform.position)
                    <= BlacksiteSoldierAwareness.MonsterPriorityRange;
            if (confirmedDriveCarrier || bestPlayer != null && !closeLethalMonster)
                playerTarget = bestPlayer;
            else
                enemyTarget = bestEnemy;
            if (playerTarget != null || enemyTarget != null)
                return true;

            if (TryGetSquadDirector(out BlacksiteSquadDirector squadDirector)
                && squadDirector.TryGetExactCombatContact(this, out playerTarget, out enemyTarget))
            {
                return playerTarget != null || enemyTarget != null;
            }

            ClearRememberedTarget();
            return false;
        }

        private bool TryUseRememberedTarget(out PlayerControllerB playerTarget, out EnemyAI enemyTarget)
        {
            playerTarget = null;
            enemyTarget = null;
            if (Time.time > _targetMemoryUntil)
            {
                ClearRememberedTarget();
                return false;
            }

            if (_rememberedPlayerTarget != null && CanConsiderPlayer(_rememberedPlayerTarget))
            {
                float distance = Vector3.Distance(transform.position, _rememberedPlayerTarget.transform.position);
                bool visible = distance <= MaxAggroRange && HasLineOfSight(_rememberedPlayerTarget);
                if (visible)
                {
                    _targetLastSeenTime = Time.time;
                    playerTarget = _rememberedPlayerTarget;
                    return true;
                }
            }

            if (_rememberedEnemyTarget != null && !_rememberedEnemyTarget.isEnemyDead && CanConsiderEnemy(_rememberedEnemyTarget))
            {
                float distance = Vector3.Distance(transform.position, _rememberedEnemyTarget.transform.position);
                bool visible = distance <= MaxAggroRange && HasLineOfSight(_rememberedEnemyTarget);
                if (distance <= MaxAggroRange && visible)
                {
                    _targetLastSeenTime = Time.time;
                    enemyTarget = _rememberedEnemyTarget;
                    return true;
                }
            }

            ClearRememberedTarget();
            return false;
        }

        private void ClearRememberedTarget()
        {
            _rememberedPlayerTarget = null;
            _rememberedEnemyTarget = null;
            _targetMemoryUntil = 0f;
            _lastKnownTargetPosition = Vector3.zero;
        }

        private bool CanConsiderPlayer(PlayerControllerB player)
        {
            if (player == null || !player.isPlayerControlled || player.isPlayerDead)
                return false;
            bool playerOutside = !player.isInsideFactory;
            return playerOutside == isOutside
                || HorizontalDistance(player.transform.position, transform.position) <= 6f;
        }

        private bool CanDetectPlayer(PlayerControllerB player, float distance)
        {
            return CanSeePlayer(player, distance);
        }

        private bool CanSeePlayer(PlayerControllerB player, float distance)
        {
            if (distance > VisionRange)
                return false;

            if (!HasLineOfSight(player))
                return false;
            if (distance <= ProximitySenseRange)
                return true;

            Vector3 toPlayer = GetPlayerAimPoint(player) - GetEyePosition();
            float dot = Vector3.Dot(transform.forward, toPlayer.normalized);
            return dot >= GetVisionDotThreshold();
        }

        private float GetVisionDotThreshold()
        {
            // #314: a soldier scans wider because he personally knows something is out there, not
            // because the squad does.
            bool alerted = _awareness.IsAware
                || (_combatController != null && _combatController.HasCombatIntent);
            return alerted ? AlertedVisionDotThreshold : VisionDotThreshold;
        }

        private bool CanHearPlayer(PlayerControllerB player, float distance)
        {
            float range = EstimatePlayerNoiseRange(player, distance);
            if (range <= 0f || distance > range)
                return false;

            return true;
        }

        private float EstimatePlayerNoiseRange(PlayerControllerB player)
        {
            return EstimatePlayerNoiseRange(player, float.MaxValue);
        }

        private float EstimatePlayerNoiseRange(PlayerControllerB player, float distance)
        {
            float speed = GetPlayerHorizontalSpeed(player);
            float range = 0f;
            if (distance <= VoiceNoiseRange && PlayerIsSpeaking(player))
                range = Mathf.Max(range, VoiceNoiseRange);

            if (speed < 0.55f)
                return range;

            if (player.isCrouching)
                return Mathf.Max(range, CrouchNoiseRange);
            if (player.isSprinting || speed > 4.8f)
                return Mathf.Max(range, SprintNoiseRange);
            return Mathf.Max(range, WalkNoiseRange);
        }

        private static float GetPlayerHorizontalSpeed(PlayerControllerB player)
        {
            if (player == null)
                return 0f;

            if (player.thisController != null)
            {
                Vector3 velocity = player.thisController.velocity;
                velocity.y = 0f;
                return velocity.magnitude;
            }

            ulong id = player.actualClientId;
            Vector3 current = player.transform.position;
            if (!LastPlayerPositions.TryGetValue(id, out Vector3 previous))
            {
                LastPlayerPositions[id] = current;
                return 0f;
            }

            LastPlayerPositions[id] = current;
            Vector3 delta = current - previous;
            delta.y = 0f;
            return delta.magnitude / Mathf.Max(Time.deltaTime, 0.001f);
        }

        private static bool PlayerIsSpeaking(PlayerControllerB player)
        {
            if (player == null)
                return false;

            try
            {
                if (!_voicePlayerStateFieldResolved)
                {
                    _voicePlayerStateField = typeof(PlayerControllerB).GetField(
                        "voicePlayerState",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    _voicePlayerStateFieldResolved = true;
                }
                object state = _voicePlayerStateField?.GetValue(player);
                if (state == null)
                    return false;

                Type type = state.GetType();
                if (_voiceSpeakingStateType != type)
                    ResolveVoiceSpeakingAccessor(type);
                if (_voiceSpeakingAccessor != null)
                    return _voiceSpeakingAccessor(state);
                if (_voiceSpeakingProperty != null)
                    return (bool)_voiceSpeakingProperty.GetValue(state);
                if (_voiceSpeakingField != null)
                    return (bool)_voiceSpeakingField.GetValue(state);
                return false;
            }
            catch
            {
                return false;
            }
        }

        private EnemyAI FindVisibleEnemy(float currentBestDistance)
        {
            List<EnemyAI> enemies = RoundManager.Instance?.SpawnedEnemies;
            if (enemies == null || enemies.Count == 0)
                return null;

            EnemyAI best = null;
            float bestDistance = Mathf.Min(currentBestDistance, EnemyVisionRange);
            foreach (EnemyAI enemy in enemies)
            {
                if (!CanConsiderEnemy(enemy))
                    continue;

                float distance = Vector3.Distance(transform.position, enemy.transform.position);
                if (distance >= bestDistance)
                    continue;

                Vector3 toEnemy = (enemy.transform.position + Vector3.up) - GetEyePosition();
                float dot = Vector3.Dot(transform.forward, toEnemy.normalized);
                if (dot < GetVisionDotThreshold())
                    continue;
                if (!HasLineOfSight(enemy))
                    continue;

                best = enemy;
                bestDistance = distance;
            }

            return best;
        }

        private bool CanConsiderEnemy(EnemyAI enemy)
        {
            if (enemy == null || enemy.isEnemyDead)
                return false;
            if (enemy == this || enemy is BlacksiteSoldierAI)
                return false;
            bool enemyOutside = enemy.isOutside;
            return enemyOutside == isOutside
                || HorizontalDistance(enemy.transform.position, transform.position) <= 6f;
        }

        private bool HasLineOfSight(PlayerControllerB player)
        {
            if (player == null)
                return false;

            Vector3 origin = GetEyePosition();
            Vector3 target = GetPlayerAimPoint(player);
            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : ~0;

            if (Physics.Linecast(origin, target, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
            {
                var hitPlayer = hit.collider != null ? hit.collider.GetComponentInParent<PlayerControllerB>() : null;
                return hitPlayer == player;
            }

            return true;
        }

        private bool HasLineOfSight(EnemyAI enemy)
        {
            if (enemy == null)
                return false;

            Vector3 origin = GetEyePosition();
            Vector3 target = enemy.transform.position + Vector3.up * 1.1f;
            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : ~0;

            if (Physics.Linecast(origin, target, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
            {
                EnemyAI hitEnemy = hit.collider != null ? hit.collider.GetComponentInParent<EnemyAI>() : null;
                return hitEnemy == enemy;
            }

            return true;
        }

        internal bool CanSeePlayerForSquad(PlayerControllerB player)
        {
            return player != null
                && CanConsiderPlayer(player)
                && CanSeePlayer(player, Vector3.Distance(transform.position, player.transform.position));
        }

        internal bool CanSeeEnemyForSquad(EnemyAI enemy)
        {
            if (!CanConsiderEnemy(enemy))
                return false;
            float distance = Vector3.Distance(transform.position, enemy.transform.position);
            if (distance > EnemyVisionRange)
                return false;
            Vector3 direction = enemy.transform.position + Vector3.up - GetEyePosition();
            return direction.sqrMagnitude > 0.01f
                && Vector3.Dot(transform.forward, direction.normalized) >= GetVisionDotThreshold()
                && HasLineOfSight(enemy);
        }

        internal bool CanSeeDriveForSquad(BreachHardDriveItem drive)
        {
            if (drive == null
                || drive.Extracted
                || drive.SoldierCarrierNetworkId != 0UL
                || Vector3.Distance(transform.position, drive.transform.position) > VisionRange)
            {
                return false;
            }

            Vector3 origin = GetEyePosition();
            Vector3 target = drive.transform.position + Vector3.up * 0.25f;
            Vector3 direction = target - origin;
            if (direction.sqrMagnitude <= 0.01f
                || Vector3.Dot(transform.forward, direction.normalized) < GetVisionDotThreshold())
            {
                return false;
            }

            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : ~0;
            if (Physics.Linecast(origin, target, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
            {
                BreachHardDriveItem hitDrive = hit.collider != null
                    ? hit.collider.GetComponentInParent<BreachHardDriveItem>()
                    : null;
                return hitDrive == drive;
            }
            return true;
        }

        private Vector3 GetEyePosition()
        {
            return transform.position + Vector3.up * 2.18f + transform.forward * 0.2f;
        }

        private static Vector3 GetPlayerAimPoint(PlayerControllerB player)
        {
            if (player?.gameplayCamera != null)
                return player.gameplayCamera.transform.position;
            return player != null ? player.transform.position + Vector3.up * 1.5f : Vector3.zero;
        }

        private void SetDestinationThrottled(Vector3 destination, float interval = DestinationUpdateInterval, bool validatePath = true)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || Time.time < _nextDestinationTime)
                return;

            _nextDestinationTime = Time.time + Mathf.Max(0.08f, interval);
            float sampleDistance = isOutside ? 8f : 3f;
            Vector3 resolved = ResolveNavMeshPosition(destination, sampleDistance);
            if (TrySetSmartDestination(resolved))
                return;

            if (_interactionCoordinator != null)
                resolved = _interactionCoordinator.ClaimDestination(resolved);

            bool allowPartialProgress = ShouldAllowPartialPathProgress();
            bool requireComplete = !isOutside && !allowPartialProgress;
            if (_hasLastDestination
                && _agent.hasPath
                && Vector3.SqrMagnitude(resolved - _lastDestination) < 1.0f)
                return;

            bool shouldValidatePath = validatePath && (requireComplete || Time.time >= _nextPathValidationTime);
            if (shouldValidatePath)
            {
                _nextPathValidationTime = Time.time + PathValidationInterval;
                _navPath.ClearCorners();
                bool pathReady = NavMesh.CalculatePath(transform.position, resolved, NavMesh.AllAreas, _navPath);
                if (!pathReady || _navPath.status == NavMeshPathStatus.PathInvalid || (requireComplete && _navPath.status != NavMeshPathStatus.PathComplete))
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Soldier {_index} destination path rejected. outside={isOutside}, status={_navPath.status}, destination={destination}, resolved={resolved}.");
                    return;
                }
            }

            try
            {
                _motionHeld = false;
                _agent.isStopped = false;
                movingTowardsTargetPlayer = false;
                moveTowardsDestination = true;
                SetDestinationToPosition(resolved, checkForPath: false);
                if (_agent.hasPath || Vector3.SqrMagnitude(transform.position - resolved) <= 4f)
                {
                    _lastDestination = this.destination != Vector3.zero ? this.destination : resolved;
                    _hasLastDestination = true;
                }
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Soldier destination skipped: {e.Message}");
            }
        }

        private bool TrySetSmartDestination(Vector3 resolved)
        {
            if (_interactionCoordinator == null && _agent != null)
                _interactionCoordinator = new BlacksiteInteractionCoordinator(this, _agent);

            if (_interactionCoordinator != null
                && _interactionCoordinator.TryHandleDestination(
                    resolved,
                    out Vector3 issuedDestination))
            {
                _lastDestination = issuedDestination;
                _hasLastDestination = true;
                return true;
            }

            return false;
        }

        internal void IssueRawAgentDestination(Vector3 resolved)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            _motionHeld = false;
            _agent.isStopped = false;
            movingTowardsTargetPlayer = false;
            moveTowardsDestination = true;
            destination = resolved;
            if (!_agent.SetDestination(resolved))
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Smart path destination rejected: {resolved}");
            else
            {
                _lastDestination = resolved;
                _hasLastDestination = true;
            }
        }

        private bool ShouldAllowPartialPathProgress()
        {
            if (_extractingToHelicopter)
                return false;

            // Partial paths let a member reach an interaction edge so the Phase 3
            // coordinator can operate the blocker and continue the authored route.
            return _interactionCoordinator != null;
        }

        private static BlacksiteSoldierTacticalRole ResolveTacticalRole(BlacksiteSoldierRole role, int index)
        {
            return BlacksiteFormationPlanner.ResolveRole(index, 6);
        }

        private float GetInitialThinkDelay()
        {
            return BlacksiteRetrievalTuning.GetInitialThinkDelay(_index, _animationSeed);
        }

        private float GetThinkInterval()
        {
            bool inCombat = _rememberedPlayerTarget != null || _rememberedEnemyTarget != null;
            float baseInterval = inCombat ? CombatThinkInterval : IdleThinkInterval;
            return (baseInterval + (_index % 5) * 0.012f) * _lookCadenceMultiplier;
        }

        private float GetDeploymentStaggerSeconds()
        {
            return BlacksiteRetrievalTuning.GetDeploymentDelay(
                _tacticalRole,
                _index,
                _animationSeed);
        }

        private float GetRoleMoveSpeed()
        {
            switch (_tacticalRole)
            {
                case BlacksiteSoldierTacticalRole.Pointman:
                    return 3.15f;
                case BlacksiteSoldierTacticalRole.Leader:
                    return 2.95f;
                case BlacksiteSoldierTacticalRole.Support:
                    return 2.8f;
                case BlacksiteSoldierTacticalRole.RearGuard:
                    return 2.65f;
                case BlacksiteSoldierTacticalRole.Rifleman:
                    return 2.85f;
                default:
                    return 2.8f;
            }
        }

        private void UpdateRoleCues()
        {
            // The cue roll is local Random; only the server may roll it, or every peer picks a
            // different gesture at a different time. TriggerAnimationNetworked fans it back out.
            if (!IsServerAuthority() || !_initialized || isEnemyDead || Time.time < _nextRoleCueTime)
                return;

            _nextRoleCueTime = Time.time + UnityEngine.Random.Range(28f, 45f);
            if (_tacticalRole == BlacksiteSoldierTacticalRole.Leader)
            {
                TriggerAnimationNetworked(UnityEngine.Random.value < 0.55f ? RadioParameter : SignalParameter);
                RequestSquadVoice(BlacksiteVoiceEvent.TacticalAction, volume: 0.58f, ambient: true);
            }
            else if (_tacticalRole == BlacksiteSoldierTacticalRole.Pointman && !isOutside && UnityEngine.Random.value < 0.18f)
            {
                TriggerAnimationNetworked(SignalParameter);
            }
        }

        private void PlayDeployCue()
        {
            if (_deployCuePlayed)
                return;

            _deployCuePlayed = true;
            switch (_tacticalRole)
            {
                case BlacksiteSoldierTacticalRole.Pointman:
                    break;
                case BlacksiteSoldierTacticalRole.Leader:
                    TriggerAnimationNetworked(RadioParameter);
                    if (TryGetSquadDirector(out BlacksiteSquadDirector director))
                        director.ReportInitialEntry(this);
                    break;
            }
        }

        // #314: cadence is a commitment, not a per-trigger coin flip. He picks burst or single for
        // a two-to-three second window so the fire pattern reads as a decision he is holding.
        internal bool ShouldFireBurst(float distance)
        {
            if (distance < 5.5f)
                return false;

            if (Time.time >= _burstCadenceCommittedUntil)
            {
                float chance = _tacticalRole == BlacksiteSoldierTacticalRole.Support
                    ? SupportBurstFireChance
                    : _tacticalRole == BlacksiteSoldierTacticalRole.Rifleman
                        ? BurstFireChance + 0.08f
                        : BurstFireChance;
                _burstCadenceCommitment = UnityEngine.Random.value < chance;
                _burstCadenceCommittedUntil = Time.time
                    + BlacksiteRetrievalTuning.GetBurstCadenceWindowSeconds(_animationSeed);
            }

            return _burstCadenceCommitment;
        }

        [ClientRpc]
        private void PlayGrenadeVisualClientRpc(Vector3 origin, Vector3 targetPosition, float fuseSeconds)
        {
            StartCoroutine(PlayGrenadeVisualLocal(origin, targetPosition, fuseSeconds));
        }

        private IEnumerator PlayGrenadeVisualLocal(Vector3 origin, Vector3 targetPosition, float fuseSeconds)
        {
            GameObject grenade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            grenade.name = "BlacksiteGrenadeVisual";
            grenade.transform.localScale = Vector3.one * 0.18f;
            var collider = grenade.GetComponent<Collider>();
            if (collider != null)
                collider.enabled = false;
            Material material = CreateRuntimeMaterial(new Color(0.05f, 0.055f, 0.045f, 1f));
            var renderer = grenade.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = material;

            float start = Time.time;
            while (Time.time - start < fuseSeconds)
            {
                float t = Mathf.Clamp01((Time.time - start) / Mathf.Max(0.1f, fuseSeconds));
                Vector3 arc = Vector3.Lerp(origin, targetPosition, t);
                arc.y += Mathf.Sin(t * Mathf.PI) * 2.2f;
                if (grenade != null)
                    grenade.transform.position = arc;
                yield return null;
            }

            if (grenade != null)
                Destroy(grenade);
            if (material != null)
                Destroy(material);

            PlayAudioCueLocal(BlacksiteAudioCue.Grenade, 0, 0.95f, 1f);
            SpawnGrenadeFlash(targetPosition);
        }

        private void SpawnGrenadeFlash(Vector3 position)
        {
            var obj = new GameObject("BlacksiteGrenadeFlash");
            obj.transform.position = position + Vector3.up * 0.6f;
            var light = obj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.58f, 0.24f, 1f);
            light.range = 9f;
            light.intensity = 6f;
            Destroy(obj, 0.18f);
        }

        private void StopAgentMotion()
        {
            // Only trust the cached hold when the agent still actually reflects it; other
            // systems (path resets, elevator rides) write isStopped directly.
            if (_motionHeld && _agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.isStopped)
                return;
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            // Combat and interaction holds re-assert themselves several times per second;
            // only the rising edge may touch isStopped or wipe the path.
            _motionHeld = true;
            if (!_agent.isStopped)
                _agent.isStopped = true;
            if (_agent.hasPath)
                _agent.ResetPath();
            _hasLastDestination = false;
        }

        /// <summary>
        /// Keeps <see cref="_motionHeld"/> in sync when another system writes
        /// <c>agent.isStopped</c> directly (path resets, elevator ride save/restore).
        /// </summary>
        internal void SyncMotionHeldFromAgent(bool held)
        {
            _motionHeld = held;
        }

        private void ResumeAgentMotion()
        {
            if (!_motionHeld)
                return;

            _motionHeld = false;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.isStopped)
                _agent.isStopped = false;
        }

        private void HandleDeadState()
        {
            if (_deadStateApplied)
                return;

            _deadStateApplied = true;
            StopAgentMotion();
            AudioClip[] deathClips = ContractAssetLoader.BlacksiteDeathReactionClips;
            if (deathClips != null && deathClips.Length > 0)
            {
                int deathIndex = (int)((uint)_animationSeed % (uint)deathClips.Length);
                PlayReactionClipLocal(deathClips[deathIndex], 0.72f, 1f);
            }
            TrySetBool(DeadHash, true);
            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            {
                if (collider != null)
                    collider.enabled = false;
            }
            if (_muzzleLight != null)
                _muzzleLight.intensity = 0f;
            if (_helmetLight != null)
                _helmetLight.enabled = false;
            if (_muzzleFlashRenderer != null)
                _muzzleFlashRenderer.enabled = false;
            // #316: the cosmetic weapon goes in the same frame the corpse settles, on every peer.
            // The server's drop (if any) already spawned the real item; a client that somehow has no
            // hosted weapon simply has nothing to destroy.
            _weaponVisual?.Destroy();
        }

        private void EnsureBehaviourStates()
        {
            if (enemyBehaviourStates != null && enemyBehaviourStates.Length >= 4)
                return;

            enemyBehaviourStates = new[]
            {
                new EnemyBehaviourState { name = "Deploying", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Moving", IsAnimTrigger = false, parameterString = string.Empty },
                new EnemyBehaviourState { name = "Contact", IsAnimTrigger = true, parameterString = FireParameter },
                new EnemyBehaviourState { name = "Dead", IsAnimTrigger = false, parameterString = DeadParameter, boolValue = true },
            };
        }

        private void EnsureHitDetectionWired()
        {
            EnemyAICollisionDetect existingDetect = GetComponentInChildren<EnemyAICollisionDetect>(true);
            if (existingDetect != null)
            {
                existingDetect.mainScript = this;
                existingDetect.canCollideWithEnemies = true;
                existingDetect.onlyCollideWhenGrounded = false;
                TrySetEnemyTag(existingDetect.gameObject);
                return;
            }
            if (!_rigFailureLogged)
            {
                _rigFailureLogged = true;
                ContractsBootstrap.Log?.LogError(
                    $"[MoonContracts.Blacksite] Soldier {_index} has no authored EnemyAICollisionDetect on its hit capsule.");
            }
        }

        private float GetAgentMoveSpeed()
        {
            float roleSpeed = GetRoleMoveSpeed();
            float moveSpeed = roleSpeed;
            if (IsServerAuthority() && ShouldUseApproachSlowdown())
            {
                float approach = Mathf.InverseLerp(
                    ApproachWalkDistance,
                    ApproachSlowdownDistance,
                    _agent.remainingDistance);
                moveSpeed = Mathf.Lerp(WalkApproachSpeed, roleSpeed, approach);
            }
            return moveSpeed * (_serverCrouched ? CrouchedMoveSpeedMultiplier : 1f);
        }

        private bool ShouldUseApproachSlowdown()
        {
            if (_agent == null
                || !_agent.enabled
                || !_agent.isOnNavMesh
                || !_agent.hasPath
                || _agent.pathPending
                || float.IsNaN(_agent.remainingDistance)
                || float.IsInfinity(_agent.remainingDistance)
                || _agent.remainingDistance >= ApproachSlowdownDistance
                || _extractingToHelicopter)
            {
                return false;
            }

            if (!TryGetSquadDirector(out BlacksiteSquadDirector director))
                return true;
            BlacksiteSquadOrderKind kind = director.CurrentOrderKind;
            return kind != BlacksiteSquadOrderKind.Contact
                && kind != BlacksiteSquadOrderKind.Extract
                && kind != BlacksiteSquadOrderKind.Board;
        }

        private static void TrySetEnemyTag(GameObject target)
        {
            if (target == null)
                return;

            try
            {
                target.tag = "Enemy";
            }
            catch (UnityException e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Tag 'Enemy' was not found; leaving '{target.name}' tag unchanged. {e.Message}");
            }
        }

        private void DisableImportedSceneComponents()
        {
            _sceneComponentsDisabled = true;
            foreach (Camera camera in GetComponentsInChildren<Camera>(true))
            {
                if (camera == null)
                    continue;
                camera.enabled = false;
                camera.gameObject.SetActive(false);
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Disabled imported soldier camera '{camera.name}' to keep the player view active.");
            }

            foreach (AudioListener listener in GetComponentsInChildren<AudioListener>(true))
            {
                if (listener == null)
                    continue;
                listener.enabled = false;
                listener.gameObject.SetActive(false);
            }

            foreach (Light light in GetComponentsInChildren<Light>(true))
            {
                if (light == null
                    || light == _muzzleLight
                    || light == _helmetLight
                    || string.Equals(light.name, BlacksiteSoldierRigBinding.MuzzleLightName, StringComparison.Ordinal)
                    || string.Equals(light.name, BlacksiteSoldierRigBinding.HelmetLightName, StringComparison.Ordinal))
                    continue;
                light.enabled = false;
                light.gameObject.SetActive(false);
            }
        }

        private static Material CreateRuntimeMaterial(Color color)
        {
            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
            var material = new Material(shader) { name = "BlacksiteRuntimeMaterial" };
            SetMaterialColor(material, color);
            ForceOpaque(material);
            return material;
        }

        private static void ForceOpaque(Material material)
        {
            material.renderQueue = 2000;
            material.SetOverrideTag("RenderType", "Opaque");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            TrySetMaterialFloat(material, "_SurfaceType", 0f);
            TrySetMaterialFloat(material, "_BlendMode", 0f);
            TrySetMaterialFloat(material, "_ZWrite", 1f);
            TrySetMaterialFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            TrySetMaterialFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            TrySetMaterialFloat(material, "_AlphaSrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            TrySetMaterialFloat(material, "_AlphaDstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
        }

        private static void TrySetMaterialFloat(Material material, string property, float value)
        {
            if (material != null && material.HasProperty(property))
                material.SetFloat(property, value);
        }

        private bool ReachedDestination(float distance)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;
            if (_agent.pathPending)
                return false;
            return _agent.remainingDistance <= distance;
        }

        private void EnsureOnNavMesh()
        {
            if (_agent == null || !_agent.enabled || _agent.isOnNavMesh)
                return;

            SnapToNavMesh(transform.position, 6f);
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
            _hasLastDestination = false;
        }

        private static Vector3 ResolveNavMeshPosition(Vector3 origin, float maxDistance)
        {
            if (NavMesh.SamplePosition(origin, out NavMeshHit hit, maxDistance, NavMesh.AllAreas))
                return hit.position;
            return origin;
        }

        internal void SetWeaponSnapshotServer(BlacksiteWeaponSnapshot snapshot)
        {
            if (!IsServerAuthority()
                || !_initialized
                || NetworkObject == null
                || !NetworkObject.IsSpawned)
            {
                return;
            }
            _weaponState.Value = snapshot;
        }

        internal Vector3 GetCombatAimPoint(PlayerControllerB player)
        {
            return GetPlayerAimPoint(player);
        }

        internal bool HasCombatLineOfSight(
            Vector3 point,
            PlayerControllerB playerTarget,
            EnemyAI enemyTarget)
        {
            if (playerTarget != null)
                return HasLineOfSight(playerTarget);
            if (enemyTarget != null)
                return HasLineOfSight(enemyTarget);

            Vector3 origin = CombatMuzzlePosition;
            Vector3 delta = point - origin;
            if (delta.sqrMagnitude <= 0.01f)
                return true;
            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : ~0;
            return !Physics.Raycast(
                origin,
                delta.normalized,
                delta.magnitude,
                mask,
                QueryTriggerInteraction.Ignore);
        }

        internal bool IsConfirmedDriveCarrier(PlayerControllerB player)
        {
            if (player == null
                || !TryGetMission(out BlacksiteRetrievalMissionController mission)
                || mission.DriveState != BlacksiteHardDriveState.PlayerHeld
                || !BlacksiteHardDriveObjectiveService.TryGetDrive(mission, out BreachHardDriveItem drive))
            {
                return false;
            }
            PhysicsProp prop = drive.PhysicsProp;
            return prop != null && prop.playerHeldBy == player;
        }

        internal void TriggerCombatFireAnimation()
        {
            TriggerAnimationNetworked(FireParameter);
        }

        internal void TriggerCombatReloadAnimation()
        {
            TriggerAnimationNetworked(ReloadParameter);
        }

        internal void TriggerCombatGrenadeAnimation()
        {
            TriggerAnimationNetworked(GrenadeParameter);
        }

        internal void OnBlacksiteFireEvent()
        {
            if (!IsServerAuthority())
                return;
            EnsureCombatController();
            _combatController.NotifyShotAnimationEvent();
        }

        internal void OnBlacksiteGrenadeRelease()
        {
            if (!IsServerAuthority())
                return;
            EnsureCombatController();
            _combatController.NotifyGrenadeReleaseAnimationEvent();
        }

        internal void OnBlacksiteMagazineRelease()
        {
            SetMagazinePresentation(visible: false);
            if (!IsServerAuthority())
                return;
            EnsureCombatController();
            _combatController.NotifyMagazineReleaseAnimationEvent();
        }

        internal void OnBlacksiteMagazineInsert()
        {
            SetMagazinePresentation(visible: true);
            if (!IsServerAuthority())
                return;
            EnsureCombatController();
            _combatController.NotifyMagazineInsertAnimationEvent();
        }

        internal void OnBlacksiteActionComplete()
        {
            if (!IsServerAuthority())
                return;
            EnsureCombatController();
            _combatController.NotifyActionCompleteAnimationEvent();
        }

        internal void PresentMagazineStateNetworked(bool visible)
        {
            SetMagazinePresentation(visible);
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                SetMagazinePresentationClientRpc(visible);
        }

        [ClientRpc]
        private void SetMagazinePresentationClientRpc(bool visible)
        {
            if (IsServerAuthority())
                return;
            SetMagazinePresentation(visible);
        }

        private void SetMagazinePresentation(bool visible)
        {
            ResolveAttachmentAnchors();
            if (_magazineVisual != null && _magazineVisual.gameObject.activeSelf != visible)
                _magazineVisual.gameObject.SetActive(visible);
        }

        internal void PresentAuthoritativeShot(
            Vector3 origin,
            Vector3 endPoint,
            bool burst,
            bool firstInBurst,
            BlacksiteShotImpactKind impactKind)
        {
            PlayShot(burst, firstInBurst);
            PlayShotTracerLocal(origin, endPoint, impactKind);
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                PlayShotTracerClientRpc(origin, endPoint, (byte)impactKind);
        }

        internal void PresentAuthoritativeGrenade(Vector3 origin, Vector3 targetPosition, float fuseSeconds)
        {
            // The warning already went out at grenade commit; announcing it again at release would
            // land inside the fuse window.
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                PlayGrenadeVisualClientRpc(origin, targetPosition, fuseSeconds);
            else
                StartCoroutine(PlayGrenadeVisualLocal(origin, targetPosition, fuseSeconds));
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Pointman {_index} released its final grenade at {targetPosition}.");
        }

        internal void PresentMonsterAttack(EnemyAI enemy, BlacksiteMonsterAttackPresentation presentation)
        {
            if (enemy == null)
                return;
            PlayMonsterAttackLocal(enemy, presentation);
            if (NetworkObject != null
                && NetworkObject.IsSpawned
                && enemy.NetworkObject != null
                && enemy.NetworkObject.IsSpawned
                && IsServerAuthority())
            {
                PlayMonsterAttackClientRpc(
                    new NetworkObjectReference(enemy.NetworkObject),
                    (byte)presentation);
            }
        }

        private void PlayShot(bool burst, bool firstInBurst)
        {
            int index = 0;
            if (!burst && ContractAssetLoader.BlacksiteGunshotSingleClips.Length > 0)
                index = UnityEngine.Random.Range(0, ContractAssetLoader.BlacksiteGunshotSingleClips.Length);
            // #316: the cue always goes out. Whether it is *heard* is decided per peer inside
            // PlayAudioCueLocal, because only that peer knows whether its own copy of this soldier
            // ended up carrying a hosted MX16A4 with its own fire audio. Deciding it here would use
            // the server's install to silence - or double - the shot for everybody else.
            if (!burst || firstInBurst)
            {
                PlayAudioCueNetworked(
                    burst ? BlacksiteAudioCue.BurstShot : BlacksiteAudioCue.SingleShot,
                    index,
                    burst ? 0.95f : 0.9f,
                    UnityEngine.Random.Range(0.96f, 1.04f));
            }
            PlayMuzzleFlashLocal(burst);
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                PlayMuzzleFlashClientRpc(burst);
        }

        [ClientRpc]
        private void PlayShotTracerClientRpc(Vector3 origin, Vector3 endPoint, byte impactKind)
        {
            if (IsServerAuthority())
                return;
            PlayShotTracerLocal(origin, endPoint, (BlacksiteShotImpactKind)impactKind);
        }

        private void PlayShotTracerLocal(Vector3 origin, Vector3 endPoint, BlacksiteShotImpactKind impactKind)
        {
            var tracer = new GameObject("BlacksiteAuthoritativeTracer");
            var line = tracer.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.SetPosition(0, origin);
            line.SetPosition(1, endPoint);
            line.startWidth = 0.018f;
            line.endWidth = 0.006f;
            Color color = impactKind == BlacksiteShotImpactKind.World
                ? new Color(1f, 0.62f, 0.22f, 0.92f)
                : new Color(1f, 0.92f, 0.62f, 0.95f);
            line.startColor = color;
            line.endColor = new Color(color.r, color.g, color.b, 0.12f);
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                var material = new Material(shader) { color = color };
                line.sharedMaterial = material;
                Destroy(material, 0.2f);
            }
            Destroy(tracer, 0.075f);
            PlayHostedImpactLocal(origin, endPoint, impactKind);
        }

        /// <summary>
        /// #316: the hosted weapon's surface burst, bullet hole and impact clip, on every peer that
        /// saw the tracer. Pure addition - the rig's bound BlacksiteImpactEffect particle was never
        /// played on any path, so nothing here replaces an existing effect.
        ///
        /// The shot resolution is server-side and only its end point is replicated, and the effects
        /// API needs the struck collider to pick a surface family. Rather than widen the RPC for a
        /// cosmetic, each peer re-acquires the contact with one short ray into the end point: the
        /// tracer already costs a GameObject and a material per round, so a single 0.4m raycast is
        /// well inside the budget this path was built with.
        /// </summary>
        private void PlayHostedImpactLocal(Vector3 origin, Vector3 endPoint, BlacksiteShotImpactKind impactKind)
        {
            if (_weaponVisual == null || !_weaponVisual.HasModel)
                return;
            // Only a round that actually struck the world or a monster leaves a mark. A hit on a
            // crewmate - or one the friendly-fire guard suppressed - must not paint a bullet hole and
            // a surface burst on a player.
            if (impactKind != BlacksiteShotImpactKind.World && impactKind != BlacksiteShotImpactKind.Enemy)
                return;

            Vector3 direction = endPoint - origin;
            if (direction.sqrMagnitude < 1e-6f)
                return;
            direction.Normalize();

            Vector3 probeStart = endPoint - direction * HostedImpactProbeBack;
            if (!Physics.Raycast(
                    probeStart,
                    direction,
                    out RaycastHit hit,
                    HostedImpactProbeBack * 2f,
                    GetHostedImpactProbeMask(),
                    QueryTriggerInteraction.Ignore))
            {
                return;
            }

            BlacksiteUpgradesWeaponBridge.PlayImpact(endPoint, hit.normal, hit.collider);
        }

        /// <summary>
        /// Layers the impact probe is allowed to find: the world surfaces every other raycast in this
        /// mod uses, plus Enemies so a monster hit still resolves to the body that took it. Anything
        /// else - players, triggers, scan nodes - is either already excluded by
        /// <see cref="PlayHostedImpactLocal"/>'s kind gate or is not a surface worth marking.
        /// </summary>
        private static int GetHostedImpactProbeMask()
        {
            if (_hostedImpactProbeMask != 0)
                return _hostedImpactProbeMask;

            int world = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : Physics.DefaultRaycastLayers;
            int enemyLayer = LayerMask.NameToLayer("Enemies");
            if (enemyLayer >= 0)
                world |= 1 << enemyLayer;

            _hostedImpactProbeMask = world;
            return world;
        }

        private static int _hostedImpactProbeMask;

        [ClientRpc]
        private void PlayMonsterAttackClientRpc(NetworkObjectReference enemyReference, byte presentation)
        {
            if (IsServerAuthority())
                return;
            if (enemyReference.TryGet(out NetworkObject enemyObject) && enemyObject != null)
            {
                EnemyAI enemy = enemyObject.GetComponent<EnemyAI>();
                if (enemy != null)
                    PlayMonsterAttackLocal(enemy, (BlacksiteMonsterAttackPresentation)presentation);
            }
        }

        private static void PlayMonsterAttackLocal(
            EnemyAI enemy,
            BlacksiteMonsterAttackPresentation presentation)
        {
            if (enemy == null || enemy.creatureAnimator == null)
                return;
            switch (presentation)
            {
                case BlacksiteMonsterAttackPresentation.CrawlerBite:
                    enemy.creatureAnimator.SetTrigger("HitPlayer");
                    if (enemy is CrawlerAI crawler
                        && crawler.bitePlayerSFX != null
                        && crawler.creatureVoice != null)
                    {
                        crawler.creatureVoice.PlayOneShot(crawler.bitePlayerSFX);
                    }
                    break;
                case BlacksiteMonsterAttackPresentation.SandSpiderMaul:
                    enemy.creatureAnimator.SetTrigger("attack");
                    if (enemy is SandSpiderAI spider
                        && spider.attackSFX != null
                        && spider.creatureSFX != null)
                    {
                        spider.creatureSFX.PlayOneShot(spider.attackSFX);
                    }
                    break;
            }
        }

        [ClientRpc]
        private void PlayMuzzleFlashClientRpc(bool burst)
        {
            if (IsServerAuthority())
                return;
            PlayMuzzleFlashLocal(burst);
        }

        private void PlayMuzzleFlashLocal(bool burst)
        {
            AttachMuzzleEffects();
            bool hosted = PlayHostedShotEffectsLocal();

            // The dynamic light stays either way: it is what makes a shot read on the walls and on
            // the soldier himself, which the weapon's own particle burst does not do.
            if (_muzzleLight != null)
            {
                _muzzleLight.range = burst ? 4.2f : 3.2f;
                _muzzleLight.intensity = burst ? 4.2f : 3.1f;
                _muzzleLightOffTime = Time.time + (burst ? 0.14f : 0.055f);
            }

            // The authored quad is the stand-in for a flash the soldier has no model for; a hosted
            // weapon draws its own, and showing both reads as two guns firing.
            if (!hosted && _muzzleFlashRenderer != null)
            {
                Transform flash = _muzzleFlashRenderer.transform;
                SetWorldScale(flash, Vector3.one * (burst ? 0.09f : 0.06f));
                _muzzleFlashRenderer.enabled = true;
                _muzzleVisualOffTime = Time.time + (burst ? 0.12f : 0.05f);
            }
        }

        /// <summary>
        /// #316: draw and play the hosted MX16A4's own shot, locally on this peer. Returns whether it
        /// drew a muzzle flash, which is what suppresses the authored stand-in quad.
        /// </summary>
        private bool PlayHostedShotEffectsLocal()
        {
            if (_weaponVisual == null || !_weaponVisual.HasModel)
                return false;

            // The bore is the aim here: the muzzle anchor sits on the model's real barrel and the body
            // turns to face the target before the shot commits, so muzzle-forward is the shot vector.
            // The shot's own direction is not available on the flash path - the muzzle-flash ClientRpc
            // carries no endpoint and arrives ahead of the tracer one that does.
            Vector3 forward = _muzzleAnchor != null ? _muzzleAnchor.forward : transform.forward;
            bool flashed = _weaponVisual.PlayMuzzleFlash(forward);

            AudioClip fireClip = _weaponVisual.NextFireClip();
            if (fireClip != null && _audioSource != null)
            {
                // The shared weapon source is left detuned by the built-in cue path, which pitches it
                // per shot; the hosted clips are authored at pitch and must not inherit that.
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(fireClip, 0.95f);
            }

            // Only a flash that actually drew suppresses the authored stand-in quad - a bridge call
            // that threw, or a pack that went inert mid-session, must fall back rather than show
            // nothing.
            return flashed;
        }

        private static void SetWorldScale(Transform transform, Vector3 worldScale)
        {
            if (transform == null)
                return;

            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(
                SafeScale(worldScale.x, parentScale.x),
                SafeScale(worldScale.y, parentScale.y),
                SafeScale(worldScale.z, parentScale.z));
        }

        private static float SafeScale(float desired, float parentScale)
        {
            float scale = Mathf.Abs(parentScale);
            return scale > 0.0001f ? desired / scale : desired;
        }

        internal void OnBlacksiteFootstep()
        {
            PlayAnimationStep(_nextLegacyStepIsLeft);
            _nextLegacyStepIsLeft = !_nextLegacyStepIsLeft;
        }

        internal void OnBlacksiteLeftStep()
        {
            PlayAnimationStep(leftFoot: true);
        }

        internal void OnBlacksiteRightStep()
        {
            PlayAnimationStep(leftFoot: false);
        }

        private void PlayAnimationStep(bool leftFoot)
        {
            if (isEnemyDead)
                return;
            if (!IsActivelyMoving(_currentMoveSpeed) && _currentMoveSpeed < 0.35f)
                return;

            PlayFootstepAudio(leftFoot);
        }

        private void TickFootstepAudio(float speed)
        {
            if (speed < 0.35f || isEnemyDead)
            {
                _lastFootstepCycle = -1f;
                return;
            }

            if (_footstepEventsEnabled && Time.time - _lastFootstepAudioAt < 0.7f)
                return;

            if (_animator != null && _animator.isActiveAndEnabled)
            {
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
                if (state.shortNameHash == LocomotionStateHash)
                {
                    float cycle = Mathf.Repeat(state.normalizedTime, 1f);
                    bool step = CrossedAnimationCyclePoint(_lastFootstepCycle, cycle, FootstepCyclePointA)
                        || CrossedAnimationCyclePoint(_lastFootstepCycle, cycle, FootstepCyclePointB);
                    _lastFootstepCycle = cycle;
                    if (!step)
                        return;
                    PlayFootstepAudio(_nextLegacyStepIsLeft);
                    _nextLegacyStepIsLeft = !_nextLegacyStepIsLeft;
                    return;
                }
            }

            if (Time.time < _nextFootstepTime)
                return;

            _nextFootstepTime = Time.time + Mathf.Lerp(0.46f, 0.26f, Mathf.InverseLerp(0.5f, 3.5f, speed));
            PlayFootstepAudio(_nextLegacyStepIsLeft);
            _nextLegacyStepIsLeft = !_nextLegacyStepIsLeft;
        }

        private static bool CrossedAnimationCyclePoint(float previous, float current, float point)
        {
            if (previous < 0f)
                return false;
            if (current >= previous)
                return previous < point && current >= point;
            return previous < point || current >= point;
        }

        private void PlayFootstepAudio(bool leftFoot)
        {
            int count = ContractAssetLoader.BlacksiteFootstepClips.Length;
            if (count <= 0 || _footstepSource == null)
                return;
            if (Time.time < _lastFootstepAudioAt + FootstepAudioMinInterval)
                return;

            int index = UnityEngine.Random.Range(0, count);
            if (count > 1 && index == _lastFootstepClipIndex)
                index = (index + UnityEngine.Random.Range(1, count)) % count;

            _lastFootstepClipIndex = index;
            _lastFootstepAudioAt = Time.time;
            UpdateFootstepOcclusion();
            _footstepSource.pitch = UnityEngine.Random.Range(0.94f, 1.07f) + (leftFoot ? -0.008f : 0.008f);
            _footstepSource.PlayOneShot(
                ContractAssetLoader.BlacksiteFootstepClips[index],
                UnityEngine.Random.Range(0.32f, 0.42f));

            AudioClip[] gear = ContractAssetLoader.BlacksiteGearFoleyClips;
            if (gear == null || gear.Length == 0)
                return;
            int gearIndex = UnityEngine.Random.Range(0, gear.Length);
            if (gear.Length > 1 && gearIndex == _lastGearClipIndex)
                gearIndex = (gearIndex + UnityEngine.Random.Range(1, gear.Length)) % gear.Length;
            _lastGearClipIndex = gearIndex;
            _footstepSource.PlayOneShot(gear[gearIndex], UnityEngine.Random.Range(0.10f, 0.16f));
        }

        private void UpdateFootstepOcclusion()
        {
            if (_footstepLowPass == null || _footstepSource == null)
                return;
            PlayerControllerB listener = GameNetworkManager.Instance?.localPlayerController;
            if (listener == null)
            {
                _footstepLowPass.enabled = false;
                return;
            }

            Vector3 origin = _footstepSource.transform.position + Vector3.up * 0.18f;
            Vector3 target = listener.gameplayCamera != null
                ? listener.gameplayCamera.transform.position
                : listener.transform.position + Vector3.up * 1.5f;
            Vector3 delta = target - origin;
            bool occluded = false;
            if (delta.sqrMagnitude > 0.04f)
            {
                int mask = StartOfRound.Instance != null
                    ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                    : ~0;
                RaycastHit[] hits = Physics.RaycastAll(
                    origin,
                    delta.normalized,
                    delta.magnitude,
                    mask,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider collider = hits[i].collider;
                    if (collider == null
                        || collider.transform.IsChildOf(transform)
                        || collider.GetComponentInParent<PlayerControllerB>() == listener)
                    {
                        continue;
                    }
                    occluded = true;
                    break;
                }
            }
            _footstepLowPass.cutoffFrequency = occluded ? 1800f : 22000f;
            _footstepLowPass.enabled = occluded;
        }

        private void RequestSquadVoice(
            BlacksiteVoiceEvent voiceEvent,
            bool critical = false,
            bool transition = false,
            int transitionToken = 0,
            float volume = 0.76f,
            bool ambient = false,
            bool immediate = false)
        {
            if (!IsServerAuthority() || !TryGetSquadDirector(out BlacksiteSquadDirector director))
                return;
            director.RequestVoice(
                voiceEvent,
                this,
                critical,
                transition,
                transitionToken,
                volume,
                ambient,
                immediate);
        }

        // The one line that is worthless late: it has to beat the fuse, so it bypasses the
        // channel queue. One request per grenade keeps that from being a spam channel.
        internal void RequestGrenadeWarningVoice()
        {
            RequestSquadVoice(
                BlacksiteVoiceEvent.GrenadeWarning,
                critical: true,
                volume: 0.82f,
                immediate: true);
        }

        internal void ReportKillClearToSquad()
        {
            if (IsServerAuthority() && TryGetSquadDirector(out BlacksiteSquadDirector director))
                director.ReportKillClear(this);
        }

        // #314 D9: only the Support gunner suppresses, and the Leader inherits it when Support is
        // dead, so the squad never devolves into six soldiers hosing a remembered point.
        internal bool IsSuppressionFireRole
        {
            get
            {
                if (_tacticalRole == BlacksiteSoldierTacticalRole.Support)
                    return true;
                return _tacticalRole == BlacksiteSoldierTacticalRole.Leader
                    && TryGetSquadDirector(out BlacksiteSquadDirector director)
                    && !director.HasLivingMemberWithRole(BlacksiteSoldierTacticalRole.Support);
            }
        }

        internal static float GetPlanarSpeed(PlayerControllerB player)
        {
            return GetPlayerHorizontalSpeed(player);
        }

        // #314 suggestion 6: roles are re-derived over the survivors on every casualty, so the
        // squad always has a Leader. Formation offsets follow through BuildMemberOrder.
        // Returns whether the soldier is authoritatively in that role afterwards, so the director's
        // MemberRecord is never left claiming a role the soldier refused to take.
        internal bool ApplyReassignedTacticalRoleServer(BlacksiteSoldierTacticalRole role)
        {
            if (!IsServerAuthority()
                || isEnemyDead
                || !_spawnState.Value.IsConfigured
                || _spawnState.Value.IsDead)
            {
                return false;
            }

            // Already there: only the caller's record disagreed, so let it sync.
            if (_tacticalRole == role)
                return true;

            BlacksiteSoldierSpawnState state = _spawnState.Value;
            state.TacticalRoleValue = (byte)role;
            _spawnState.Value = state;
            _tacticalRole = role;
            gameObject.name = $"BlacksiteRetrieval_{_tacticalRole}_{_index + 1}";
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Soldier {_index} reassigned to {role} after a squad casualty.");
            return true;
        }

        // #314 acquisition ramp: he calls the target before he shoots it, using an existing
        // tactical line rather than a dedicated clip.
        internal void RequestAcquisitionVoice()
        {
            RequestSquadVoice(BlacksiteVoiceEvent.TacticalAction, volume: 0.66f);
        }

        internal void ReportGunfireToSquad()
        {
            if (IsServerAuthority() && TryGetSquadDirector(out BlacksiteSquadDirector director))
                director.ReportGunfireServer(this);
        }

        internal void PresentSquadVoiceServer(
            BlacksiteVoiceEvent voiceEvent,
            int clipIndex,
            float volume,
            float pitch)
        {
            if (!IsServerAuthority())
                return;
            PlaySquadVoiceLocal(voiceEvent, clipIndex, volume, pitch);
            if (NetworkObject != null && NetworkObject.IsSpawned)
                PlaySquadVoiceClientRpc((int)voiceEvent, clipIndex, volume, pitch);
        }

        [ClientRpc]
        private void PlaySquadVoiceClientRpc(int voiceEvent, int clipIndex, float volume, float pitch)
        {
            if (IsServerAuthority())
                return;
            PlaySquadVoiceLocal((BlacksiteVoiceEvent)voiceEvent, clipIndex, volume, pitch);
        }

        private void PlaySquadVoiceLocal(
            BlacksiteVoiceEvent voiceEvent,
            int clipIndex,
            float volume,
            float pitch)
        {
            AudioClip[] clips = ContractAssetLoader.GetBlacksiteVoiceClips(voiceEvent);
            if (clips == null || clips.Length == 0 || _voiceSource == null)
                return;
            AudioClip clip = clips[Mathf.Clamp(clipIndex, 0, clips.Length - 1)];
            if (clip == null)
                return;
            _voiceSource.pitch = Mathf.Clamp(pitch, 0.85f, 1.15f);
            _voiceSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private void PlayReactionClipLocal(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || _voiceSource == null)
                return;
            _voiceSource.pitch = Mathf.Clamp(pitch, 0.85f, 1.15f);
            _voiceSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private void PlayAudioCueNetworked(BlacksiteAudioCue cue, int clipIndex, float volume, float pitch)
        {
            PlayAudioCueLocal(cue, clipIndex, volume, pitch);
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                PlayAudioCueClientRpc((int)cue, clipIndex, volume, pitch);
        }

        [ClientRpc]
        private void PlayAudioCueClientRpc(int cue, int clipIndex, float volume, float pitch)
        {
            if (IsServerAuthority())
                return;
            PlayAudioCueLocal((BlacksiteAudioCue)cue, clipIndex, volume, pitch);
        }

        private void PlayAudioCueLocal(BlacksiteAudioCue cue, int clipIndex, float volume, float pitch)
        {
            // #316: this peer's own soldier carries a hosted MX16A4 with its own fire audio, which
            // PlayMuzzleFlashLocal already plays per round. Dropping the shot cue here - rather than
            // at the sender - keeps the decision local, so a peer without the pack still hears the
            // built-in gunshot even when the server has one, and vice versa.
            if ((cue == BlacksiteAudioCue.SingleShot || cue == BlacksiteAudioCue.BurstShot)
                && _weaponVisual != null
                && _weaponVisual.HasFireAudio)
            {
                return;
            }

            AudioClip[] clips = GetCueClips(cue);
            AudioClip clip = null;
            if (clips != null && clips.Length > 0)
                clip = clips[Mathf.Clamp(clipIndex, 0, clips.Length - 1)];
            if (clip == null && cue == BlacksiteAudioCue.SingleShot)
                clip = GetShotClip();
            if (clip == null)
                return;

            AudioSource source = IsVoiceCue(cue) ? (_voiceSource ?? _audioSource) : _audioSource;
            if (source == null)
                return;

            source.pitch = Mathf.Clamp(pitch, 0.75f, 1.25f);
            source.PlayOneShot(clip, volume);
        }

        private static bool IsVoiceCue(BlacksiteAudioCue cue)
        {
            return cue == BlacksiteAudioCue.VoiceAffirmative
                || cue == BlacksiteAudioCue.VoiceContact
                || cue == BlacksiteAudioCue.VoiceCommand
                || cue == BlacksiteAudioCue.VoiceDeploy
                || cue == BlacksiteAudioCue.VoiceHit
                || cue == BlacksiteAudioCue.VoiceRetreat;
        }

        private static AudioClip[] GetCueClips(BlacksiteAudioCue cue)
        {
            switch (cue)
            {
                case BlacksiteAudioCue.SingleShot:
                    return ContractAssetLoader.BlacksiteGunshotSingleClips.Length > 0
                        ? ContractAssetLoader.BlacksiteGunshotSingleClips
                        : new[] { GetShotClip() };
                case BlacksiteAudioCue.BurstShot:
                    return ContractAssetLoader.BlacksiteGunshotBurstClip != null
                        ? new[] { ContractAssetLoader.BlacksiteGunshotBurstClip }
                        : ContractAssetLoader.BlacksiteGunshotSingleClips;
                case BlacksiteAudioCue.Grenade:
                    return ContractAssetLoader.BlacksiteGrenadeClip != null
                        ? new[] { ContractAssetLoader.BlacksiteGrenadeClip }
                        : Array.Empty<AudioClip>();
                case BlacksiteAudioCue.Footstep:
                    return ContractAssetLoader.BlacksiteFootstepClips;
                case BlacksiteAudioCue.VoiceAffirmative:
                    return ContractAssetLoader.BlacksiteVoiceAffirmativeClips;
                case BlacksiteAudioCue.VoiceContact:
                    return ContractAssetLoader.BlacksiteVoiceContactClips;
                case BlacksiteAudioCue.VoiceCommand:
                    return ContractAssetLoader.BlacksiteVoiceCommandClips;
                case BlacksiteAudioCue.VoiceDeploy:
                    return ContractAssetLoader.BlacksiteVoiceDeployClips;
                case BlacksiteAudioCue.VoiceHit:
                    return ContractAssetLoader.BlacksiteVoiceHitClips;
                case BlacksiteAudioCue.VoiceRetreat:
                    return ContractAssetLoader.BlacksiteVoiceRetreatClips;
                default:
                    return Array.Empty<AudioClip>();
            }
        }

        private static AudioClip GetShotClip()
        {
            if (_shotClip != null)
                return _shotClip;

            const int sampleRate = 24000;
            const float duration = 0.18f;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];
            var random = new System.Random(7139);
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Exp(-t * 26f);
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                float crack = Mathf.Sin(2f * Mathf.PI * 96f * t) * 0.45f;
                data[i] = Mathf.Clamp((noise * 0.82f + crack) * envelope, -1f, 1f);
            }

            _shotClip = AudioClip.Create("Blacksite rifle shot", samples, 1, sampleRate, stream: false);
            _shotClip.SetData(data, 0);
            return _shotClip;
        }

        private void TryTrigger(int parameterHash)
        {
            if (!HasParameter(parameterHash, AnimatorControllerParameterType.Trigger))
                return;
            // A trigger left latched from a culled or interrupted transition would fire
            // the moment the state becomes reachable again.
            _animator.ResetTrigger(parameterHash);
            _animator.SetTrigger(parameterHash);
        }

        internal void ApplyAuthoritativePlayerDamage(PlayerControllerB victim, int damage, CauseOfDeath causeOfDeath)
        {
            if (victim == null || damage <= 0 || victim.isPlayerDead || !victim.isPlayerControlled)
                return;

            // PlayerControllerB.DamagePlayer is victim-owner-only (it early-returns unless IsOwner),
            // so the server announces the hit and only the owning client invokes vanilla damage.
            if (!IsServerAuthority())
                return;

            int playerIndex = GetPlayerIndex(victim);
            if (playerIndex < 0)
                return;

            if (NetworkObject == null || !NetworkObject.IsSpawned)
            {
                if (victim.IsOwner)
                    victim.DamagePlayer(damage, hasDamageSFX: true, callRPC: true, causeOfDeath);
                return;
            }

            ApplyAuthoritativePlayerDamageClientRpc(
                playerIndex,
                damage,
                (int)causeOfDeath,
                ++_playerDamageSerial);
        }

        [ClientRpc]
        private void ApplyAuthoritativePlayerDamageClientRpc(int playerIndex, int damage, int causeOfDeath, int serial)
        {
            if (serial <= _lastAppliedPlayerDamageSerial)
                return;
            _lastAppliedPlayerDamageSerial = serial;

            PlayerControllerB victim = ResolvePlayerByIndex(playerIndex);
            if (victim == null || victim.isPlayerDead || !victim.isPlayerControlled || !victim.IsOwner)
                return;

            victim.DamagePlayer(damage, hasDamageSFX: true, callRPC: true, (CauseOfDeath)causeOfDeath);
        }

        private static int GetPlayerIndex(PlayerControllerB player)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || player == null)
                return -1;

            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == player)
                    return i;
            }

            return -1;
        }

        private static PlayerControllerB ResolvePlayerByIndex(int playerIndex)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || playerIndex < 0 || playerIndex >= players.Length)
                return null;
            return players[playerIndex];
        }

        private void TriggerAnimationNetworked(string parameter)
        {
            if (string.IsNullOrWhiteSpace(parameter))
                return;
            TryTrigger(Animator.StringToHash(parameter));
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerAuthority())
                TriggerAnimationClientRpc(parameter);
        }

        [ClientRpc]
        private void TriggerAnimationClientRpc(string parameter)
        {
            if (IsServerAuthority() || string.IsNullOrWhiteSpace(parameter))
                return;
            TryTrigger(Animator.StringToHash(parameter));
        }

        private void TrySetFloat(int parameterHash, float value)
        {
            if (HasParameter(parameterHash, AnimatorControllerParameterType.Float))
                _animator.SetFloat(parameterHash, value);
        }

        private void TrySetFloatDamped(
            int parameterHash,
            float value,
            float dampTime,
            float deltaTime)
        {
            if (HasParameter(parameterHash, AnimatorControllerParameterType.Float))
            {
                _animator.SetFloat(
                    parameterHash,
                    value,
                    Mathf.Max(0f, dampTime),
                    Mathf.Max(0.001f, deltaTime));
            }
        }

        private void TrySetBool(int parameterHash, bool value)
        {
            if (HasParameter(parameterHash, AnimatorControllerParameterType.Bool))
                _animator.SetBool(parameterHash, value);
        }

        private void TrySetInteger(int parameterHash, int value)
        {
            if (HasParameter(parameterHash, AnimatorControllerParameterType.Int))
                _animator.SetInteger(parameterHash, value);
        }

        private bool HasParameter(int parameterHash, AnimatorControllerParameterType type)
        {
            if (_animator == null)
                return false;

            RefreshAnimatorParameterCache();
            return _animatorParameters.TryGetValue(parameterHash, out AnimatorControllerParameterType cached)
                && cached == type;
        }

        private void RefreshAnimatorParameterCache()
        {
            // Animator.parameters allocates a fresh array per read, so the layout is
            // cached until the controller behind it is swapped or re-bound.
            RuntimeAnimatorController controller = _animator.runtimeAnimatorController;
            if (ReferenceEquals(controller, _cachedParameterController) && _parameterCacheValid)
                return;

            _cachedParameterController = controller;
            _parameterCacheValid = true;
            _animatorParameters.Clear();
            if (controller == null)
                return;

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter parameter = parameters[i];
                if (parameter != null)
                    _animatorParameters[parameter.nameHash] = parameter.type;
            }
        }

        private void InvalidateAnimatorParameterCache()
        {
            _cachedParameterController = null;
            _parameterCacheValid = false;
            _animatorParameters.Clear();
        }

        private void LogAnimatorStateOnce()
        {
            if (_animationLogged || _animator == null)
                return;

            _animationLogged = true;
            Avatar avatar = _animator.avatar;
            string controllerName = _animator.runtimeAnimatorController != null ? _animator.runtimeAnimatorController.name : "null";
            string avatarName = avatar != null ? avatar.name : "null";
            bool avatarHuman = avatar != null && avatar.isHuman;
            bool avatarValid = avatar != null && avatar.isValid;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Soldier animator controller={controllerName}, avatar={avatarName}, human={avatarHuman}, valid={avatarValid}, layers={_animator.layerCount}, params={_animator.parameterCount}.");
        }

        private void EnsureCombatController()
        {
            if (_combatController == null)
                _combatController = new BlacksiteCombatController(this);
        }

        private void EnsureAnimationEventFootsteps()
        {
            if (_animator == null || _animator.runtimeAnimatorController == null)
                return;

            var forwarder = _animator.GetComponent<BlacksiteAnimationEventForwarder>();
            if (forwarder == null)
                forwarder = _animator.gameObject.AddComponent<BlacksiteAnimationEventForwarder>();
            forwarder.Init(this);

            int configuredClips = 0;
            foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
            {
                if (!IsLocomotionFootstepClip(clip))
                    continue;

                if (FootstepEventClipIds.Contains(clip.GetInstanceID()) || ClipHasFootstepEvent(clip))
                {
                    configuredClips++;
                    continue;
                }

                try
                {
                    float length = Mathf.Max(clip.length, 0.1f);
                    clip.AddEvent(new AnimationEvent
                    {
                        functionName = nameof(BlacksiteAnimationEventForwarder.OnBlacksiteLeftStep),
                        time = Mathf.Clamp(length * FootstepCyclePointA, 0.01f, Mathf.Max(0.01f, length - 0.01f))
                    });
                    clip.AddEvent(new AnimationEvent
                    {
                        functionName = nameof(BlacksiteAnimationEventForwarder.OnBlacksiteRightStep),
                        time = Mathf.Clamp(length * FootstepCyclePointB, 0.01f, Mathf.Max(0.01f, length - 0.01f))
                    });
                    FootstepEventClipIds.Add(clip.GetInstanceID());
                    configuredClips++;
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Soldier footstep AnimationEvent injection skipped for '{clip.name}': {e.Message}");
                }
            }

            _footstepEventsEnabled = configuredClips > 0;
            EnsureCombatAnimationEvents();
        }

        private void EnsureCombatAnimationEvents()
        {
            if (_animator == null || _animator.runtimeAnimatorController == null)
                return;

            foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
            {
                if (clip == null || CombatEventClipIds.Contains(clip.GetInstanceID()))
                    continue;

                string name = clip.name ?? string.Empty;
                if (name.IndexOf("Fire", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Shoot", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    TryAddAnimationEvent(
                        clip,
                        nameof(BlacksiteAnimationEventForwarder.OnBlacksiteFire),
                        0.32f);
                    TryAddAnimationEvent(
                        clip,
                        nameof(BlacksiteAnimationEventForwarder.OnBlacksiteActionComplete),
                        0.9f);
                }
                else if (name.IndexOf("Grenade", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Throw", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    TryAddAnimationEvent(
                        clip,
                        nameof(BlacksiteAnimationEventForwarder.OnBlacksiteGrenadeRelease),
                        0.38f);
                    TryAddAnimationEvent(
                        clip,
                        nameof(BlacksiteAnimationEventForwarder.OnBlacksiteActionComplete),
                        0.92f);
                }
                else if (name.IndexOf("Reload", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    TryAddAnimationEvent(
                        clip,
                        nameof(BlacksiteAnimationEventForwarder.OnBlacksiteMagazineRelease),
                        0.28f);
                    TryAddAnimationEvent(
                        clip,
                        nameof(BlacksiteAnimationEventForwarder.OnBlacksiteMagazineInsert),
                        0.72f);
                    TryAddAnimationEvent(
                        clip,
                        nameof(BlacksiteAnimationEventForwarder.OnBlacksiteActionComplete),
                        0.94f);
                }
                CombatEventClipIds.Add(clip.GetInstanceID());
            }
        }

        private static void TryAddAnimationEvent(AnimationClip clip, string eventName, float normalizedTime)
        {
            if (clip == null || ClipHasAnimationEvent(clip, eventName))
                return;
            try
            {
                float length = Mathf.Max(clip.length, 0.1f);
                clip.AddEvent(new AnimationEvent
                {
                    functionName = eventName,
                    time = Mathf.Clamp(length * normalizedTime, 0.01f, Mathf.Max(0.01f, length - 0.01f))
                });
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug(
                    $"[MoonContracts.Blacksite] AnimationEvent '{eventName}' injection skipped for '{clip.name}': {e.Message}");
            }
        }

        private static bool IsLocomotionFootstepClip(AnimationClip clip)
        {
            if (clip == null)
                return false;

            string name = clip.name ?? string.Empty;
            return name.IndexOf("CombatWalk", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Locomotion", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Walk", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Run", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ClipHasFootstepEvent(AnimationClip clip)
        {
            try
            {
                AnimationEvent[] events = clip.events;
                if (events == null)
                    return false;

                for (int i = 0; i < events.Length; i++)
                {
                    if (events[i] != null
                        && (events[i].functionName == nameof(BlacksiteAnimationEventForwarder.OnBlacksiteFootstep)
                            || events[i].functionName == nameof(BlacksiteAnimationEventForwarder.OnBlacksiteLeftStep)
                            || events[i].functionName == nameof(BlacksiteAnimationEventForwarder.OnBlacksiteRightStep)))
                        return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private static void ResolveVoiceSpeakingAccessor(Type stateType)
        {
            _voiceSpeakingStateType = stateType;
            _voiceSpeakingAccessor = null;
            _voiceSpeakingProperty = null;
            _voiceSpeakingField = null;
            if (stateType == null)
                return;

            const BindingFlags flags = BindingFlags.Instance
                | BindingFlags.Public
                | BindingFlags.NonPublic;
            try
            {
                var state = System.Linq.Expressions.Expression.Parameter(
                    typeof(object),
                    "state");
                var typedState = System.Linq.Expressions.Expression.Convert(state, stateType);
                for (int i = 0; i < VoiceSpeakingMemberNames.Length; i++)
                {
                    string memberName = VoiceSpeakingMemberNames[i];
                    PropertyInfo property = stateType.GetProperty(memberName, flags);
                    if (property != null
                        && property.PropertyType == typeof(bool)
                        && property.GetIndexParameters().Length == 0)
                    {
                        _voiceSpeakingProperty = property;
                        var read = System.Linq.Expressions.Expression.Property(typedState, property);
                        _voiceSpeakingAccessor = System.Linq.Expressions.Expression
                            .Lambda<Func<object, bool>>(read, state)
                            .Compile();
                        return;
                    }

                    FieldInfo field = stateType.GetField(memberName, flags);
                    if (field != null && field.FieldType == typeof(bool))
                    {
                        _voiceSpeakingField = field;
                        var read = System.Linq.Expressions.Expression.Field(typedState, field);
                        _voiceSpeakingAccessor = System.Linq.Expressions.Expression
                            .Lambda<Func<object, bool>>(read, state)
                            .Compile();
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug(
                    $"[MoonContracts.Blacksite] Voice speaking accessor unavailable for {stateType.FullName}: {e.Message}");
            }
        }

        private static bool ClipHasAnimationEvent(AnimationClip clip, string functionName)
        {
            try
            {
                AnimationEvent[] events = clip.events;
                if (events == null)
                    return false;
                for (int i = 0; i < events.Length; i++)
                {
                    if (events[i] != null && events[i].functionName == functionName)
                        return true;
                }
            }
            catch
            {
                return false;
            }
            return false;
        }

        private void KickstartAnimator()
        {
            if (_animatorKickstarted || _animator == null || _animator.runtimeAnimatorController == null)
                return;

            _animatorKickstarted = true;
            try
            {
                // Rebind resets every parameter, so identity has to be re-stamped after it.
                _animator.Rebind();
                InvalidateAnimatorParameterCache();
                _animator.speed = GetAnimationSpeedMultiplier();
                TrySetInteger(IdentitySeedHash, _animationSeed & int.MaxValue);
                TrySetFloat(AnimationPhaseHash, _animationPhaseOffset);
                TrySetInteger(DeathVariantHash, (int)((uint)_animationSeed % 4u));
                _animator.Update(0.001f);
                // Always attempt the Play: HasState with a bare-name hash is unreliable when the
                // state lives inside a sub-state machine, so it only gates the warning.
                _animator.Play(StandingPatrolStateHash, 0, GetAnimationStartOffset());
                if (!_animator.HasState(0, StandingPatrolStateHash))
                {
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts.Blacksite] Soldier {_index} animator controller has no 'StandingPatrol' state on layer 0; the authored idle entry is missing.");
                }
                _animator.Update(0.001f);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Soldier animator kickstart skipped: {e.Message}");
            }
        }

        public ThreatType type => BlacksiteThreatCompatibility.SoldierThreatType;

        public int GetThreatLevel(Vector3 seenByPosition)
        {
            float distance = Vector3.Distance(seenByPosition, transform.position);
            int weaponThreat = _weaponState.Value.State == BlacksiteWeaponState.FiringBurst ? 3 : 2;
            return Mathf.Clamp(weaponThreat + (distance < 6f ? 1 : 0), 1, 4);
        }

        public int GetInterestLevel()
        {
            return isEnemyDead || ReplicatedDead ? 0 : 2;
        }

        public Transform GetThreatLookTransform()
        {
            ResolveAttachmentAnchors();
            return _headAnchor != null ? _headAnchor : transform;
        }

        public Transform GetThreatTransform()
        {
            return transform;
        }

        public Vector3 GetThreatVelocity()
        {
            return _agent != null && _agent.enabled && _agent.isOnNavMesh
                ? _agent.velocity
                : Vector3.zero;
        }

        public float GetVisibility()
        {
            return isEnemyDead || ReplicatedDead || !gameObject.activeInHierarchy ? 0f : 1f;
        }

        public int SendSpecialBehaviour(int id)
        {
            if (IsServerAuthority() && id > 0)
            {
                ReactToStimulusServer(
                    BlacksiteSoldierReactionKind.LoudNoise,
                    transform.position - transform.forward * 2f,
                    ulong.MaxValue,
                    broadcastToSquad: false);
            }
            return 0;
        }

        public GrabbableObject GetHeldObject()
        {
            return BlacksiteHardDriveObjectiveService.TryGetDriveForCarrier(this, out BreachHardDriveItem drive)
                ? drive.PhysicsProp
                : null;
        }

        public bool IsThreatDead()
        {
            return isEnemyDead || ReplicatedDead;
        }

        private float GetAnimationStartOffset()
        {
            return Mathf.Repeat(_animationPhaseOffset, 1f);
        }

        private float GetAnimationSpeedMultiplier()
        {
            return Mathf.Clamp(
                0.97f + Mathf.Repeat(_animationPhaseOffset, 1f) * 0.08f,
                0.97f,
                1.05f);
        }

        private static bool IsServerAuthority()
        {
            return RoundManager.Instance != null && RoundManager.Instance.IsServer;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
