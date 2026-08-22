using System;
using System.Collections;
using System.IO;
using BepInEx;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Networking;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.Contracts.Whistleblower
{
    public sealed class WhistleblowerEnemyAI : EnemyAI
    {
        private const int HidingState = 0;
        private const int CorneredState = 1;
        private const int EscapeState = 2;
        private const int LastStandState = 3;
        private const int NeutralizedState = 4;

        private const int MaxEscapes = 4;
        private const int PunchDamage = 10;
        private const float DiscoveryDistance = 12f;
        private const float ObservationDistance = 60f;
        private const float CorneredSpeed = 3.55f;
        private const float EscapeSpeed = 6.6f;
        private const float LastStandSpeed = 1.6f;
        private const float CrawlSpeed = 0.72f;
        private const float PunchRange = 2.15f;
        private const float PunchCooldown = 1.55f;
        private const float PunchImpactDelay = 0.24f;

        // Combat is burst-based: he stays planted and only moves in short steps
        // whose speed matches the authored stride of the boxing shuffle clips, so
        // the model never skates. BurstSpeed tracks BoxingReferenceSpeed in
        // WhistleblowerAnimationDriver, and BurstDuration has to outlast the boxing
        // blend-in or the shuffle never reaches full weight before the step ends.
        private const float BurstSpeed = 0.95f;
        private const float BurstDuration = 0.6f;
        private const float BurstCooldownMin = 0.5f;
        private const float BurstCooldownMax = 0.9f;
        private const float ChainedBurstGap = 0.15f;
        private const int MaxBurstChain = 2;
        private const float CloseBurstRange = 6f;
        private const float RetreatBurstRange = 1.2f;
        private const float CircleBurstMinRange = 2f;
        private const float CircleBurstChance = 0.35f;
        private const float DisengageRange = 10f;
        private const float DisengageDelay = 1.5f;

        private const float FleeBaseChance = 0.10f;
        private const float FleeChancePerHit = 0.07f;
        private const float MinEscapeDuration = 4.25f;
        private const float MaxEscapeDuration = 22f;
        private const float MinEscapeDistance = 30f;
        private const float SafeHideDistance = 25f;
        private const float KnockdownCooldown = 3.5f;
        private const float PostKnockdownFleeChance = 0.35f;
        private const float SwingMissLeadTime = 0.12f;
        private const float SwingMissVolume = 0.16f;

        private readonly NetworkVariable<bool> _observed = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<int> _escapesCompleted = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private InteractTrigger _trigger;
        private ScanNodeProperties _scanNode;
        private AudioClip _completeVoice;
        private PlayerControllerB _combatTarget;
        private Vector3 _lastPosition;
        private Vector3 _escapeDestination;
        private Vector3 _escapeStartPosition;
        private float _escapeStartedAt;
        private float _escapeStumbleUntil;
        private float _nextDestinationUpdate;
        private float _nextDiscoveryAllowedAt;
        private float _nextPunchAt;
        private float _movementLockedUntil;
        private float _burstUntil;
        private float _nextBurstAt;
        private int _burstChain;
        private float _disengageSince;
        private bool _quietRetreat;
        private int _hitsSinceEscape;
        private bool _punchLeftNext = true;
        private bool _neutralizedNotified;
        private int _sightingCount;
        private ulong _lastAttackerClientId = ulong.MaxValue;
        private bool _visualRepairComplete;
        private float _nextVisualRepairAttempt;
        private WhistleblowerAnimationDriver _animationDriver;

        private bool _knockdownActive;
        private bool _knockdownHitFromFront;
        private float _knockdownStartedAt;
        private float _knockdownEndsAt;
        private float _knockdownCooldownUntil;
        private float _nextCrawlDestinationAt;

        internal Vector3 MarkerPosition => transform.position + Vector3.up * 1.73f;
        internal int EscapeCount => _escapesCompleted.Value;
        internal bool IsObserved => _observed.Value;
        internal bool LastStand => currentBehaviourStateIndex == LastStandState;
        internal bool Neutralized => currentBehaviourStateIndex >= NeutralizedState || isEnemyDead;
        /// <summary>Client id of the last player to land a hit, or <see cref="ulong.MaxValue"/> when nobody has.</summary>
        internal ulong LastAttackerClientId => _lastAttackerClientId;

        public override void Start()
        {
            EnsureBehaviourStates();
            base.Start();
            if (DespawnIfWrongContract())
                return;

            ResolveRuntimeReferences();
            RepairVisualIfNeeded();
            ConfigureAnimationDriver();
            ConfigureAgent();
            DisableInteractionPrompt();

            enemyHP = ResolveHealthForCurrentRisk();
            ventAnimationFinished = true;
            _lastPosition = transform.position;
            _escapeDestination = transform.position;

            if (creatureAnimator != null)
            {
                creatureAnimator.applyRootMotion = false;
                creatureAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            UpdatePresentationForState();
            StartCoroutine(LoadCompleteVoice());
            WhistleblowerSoundLibrary.EnsureLoaded(this);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Whistleblower initialized with {enemyHP} HP for risk {MoonContractState.GetCurrentRiskTier()}.");
        }

        public override void Update()
        {
            base.Update();
            if (DespawnIfWrongContract())
                return;

            ResolveRuntimeReferences();
            RepairVisualIfNeeded();
            ConfigureAnimationDriver();
            DisableInteractionPrompt();

            if (!isEnemyDead && IsServer)
                UpdateServerBehaviour();

            UpdatePresentationForState();
            UpdateAnimation();
            UpdateContractStateFromBehaviour();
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
        }

        public override void HitEnemy(
            int force = 1,
            PlayerControllerB playerWhoHit = null,
            bool playHitSFX = false,
            int hitID = -1)
        {
            if (isEnemyDead)
                return;

            base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);

            if (playerWhoHit != null)
                _lastAttackerClientId = playerWhoHit.actualClientId;

            int damage = Mathf.Max(1, force);
            enemyHP -= damage;
            PlayDeterministicHitReaction(force, hitID);
            PlayBluntHitSound(force, hitID);

            if (enemyHP <= 0)
            {
                if (!isEnemyDead && (IsOwner || IsServer))
                    KillEnemyOnOwnerClient();
                return;
            }

            if (!IsServer)
                return;

            float fleeChance = FleeChanceForHit(_hitsSinceEscape);
            _hitsSinceEscape++;

            if (currentBehaviourStateIndex == HidingState)
                EnterCorneredServer(playerWhoHit, playEvade: true);

            if (_knockdownActive
                || currentBehaviourStateIndex == EscapeState
                || currentBehaviourStateIndex == LastStandState)
            {
                return;
            }

            // Roll flee before the knockdown branch so weapons that always hit heavy
            // (guns) can still spend his escapes instead of chain-knockdowns forever.
            bool canFlee = _escapesCompleted.Value < MaxEscapes;
            if (canFlee && UnityEngine.Random.value <= fleeChance)
            {
                BeginEscapeServer(playerWhoHit);
                return;
            }

            bool heavyHit = force >= 3;
            if (heavyHit && Time.time >= _knockdownCooldownUntil)
                BeginKnockdownServer(playerWhoHit);
        }

        public override void KillEnemy(bool destroy = false)
        {
            if (isEnemyDead && _neutralizedNotified)
                return;

            if (currentBehaviourStateIndex != NeutralizedState)
                SwitchToBehaviourState(NeutralizedState);

            base.KillEnemy(destroy);
            isEnemyDead = true;
            _knockdownActive = false;
            if (agent != null)
                agent.updateRotation = true;
            StopAgent();
            _animationDriver?.ApplyAction(WhistleblowerAnimationAction.Death);
            SetNeutralizedPresentation();
            PlayCompleteVoice();

            if (!_neutralizedNotified)
            {
                _neutralizedNotified = true;
                MoonContractState.NotifyWhistleblowerNeutralized(this);
                if (IsServer)
                {
                    if (_observed.Value)
                        _observed.Value = false;
                    ShowTipClientRpc("WHISTLEBLOWER", "Target neutralized.", false);
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts] Whistleblower neutralized.");
                }
            }
        }

        private void UpdateServerBehaviour()
        {
            bool anyObserver = TryFindObservingPlayer(out PlayerControllerB observer, out _);
            if (_observed.Value != anyObserver)
                _observed.Value = anyObserver;

            if (_knockdownActive)
            {
                UpdateKnockdownServer();
                return;
            }

            switch (currentBehaviourStateIndex)
            {
                case HidingState:
                    UpdateHidingServer();
                    break;
                case CorneredState:
                    UpdateCombatServer(lastStand: false, observer);
                    break;
                case EscapeState:
                    UpdateEscapeServer();
                    break;
                case LastStandState:
                    UpdateCombatServer(lastStand: true, observer);
                    break;
                case NeutralizedState:
                    StopAgent();
                    break;
            }
        }

        private void UpdateHidingServer()
        {
            StopAgent();
            if (Time.time < _nextDiscoveryAllowedAt)
                return;

            if (TryFindDiscoveringPlayer(out PlayerControllerB player))
                EnterCorneredServer(player, playEvade: _escapesCompleted.Value < MaxEscapes);
        }

        private void EnterCorneredServer(PlayerControllerB player, bool playEvade)
        {
            bool wasHidden = currentBehaviourStateIndex == HidingState;
            _combatTarget = IsLivingInteriorPlayer(player)
                ? player
                : FindClosestLivingInteriorPlayer(transform.position, out _);
            ResetBurstState();

            // Each fresh break out of hiding is one sighting: whoever flushed him out gets the
            // credit, and a crew that only stumbled onto him together shares it.
            if (wasHidden && IsServer)
            {
                _sightingCount++;
                ulong spotterClientId = ContractProgressionEvents.ResolveClientId(_combatTarget);
                if (spotterClientId == ulong.MaxValue)
                    ContractProgressionEvents.PublishWhistleblowerSightedToAll(NetworkObjectId, _sightingCount);
                else
                    ContractProgressionEvents.PublishWhistleblowerSighted(spotterClientId, NetworkObjectId, _sightingCount);
            }

            bool lastStand = _escapesCompleted.Value >= MaxEscapes;
            SwitchToBehaviourState(lastStand ? LastStandState : CorneredState);
            StopAgent();

            if (lastStand)
            {
                ShowTipClientRpc("WHISTLEBLOWER", "No escapes left. Finish him.", true);
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Whistleblower entered his permanent last stand.");
                return;
            }

            if (playEvade)
            {
                _movementLockedUntil = Time.time + 0.75f;
                PlayActionClientRpc((int)WhistleblowerAnimationAction.Evade);
            }

            ShowTipClientRpc("WHISTLEBLOWER", "Target cornered. He will fight back.", true);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Whistleblower cornered with {_escapesCompleted.Value}/{MaxEscapes} escapes spent.");
        }

        private void UpdateCombatServer(bool lastStand, PlayerControllerB observer)
        {
            if (observer != null)
                _combatTarget = observer;
            if (!IsLivingInteriorPlayer(_combatTarget))
                _combatTarget = FindClosestLivingInteriorPlayer(transform.position, out _);

            if (_combatTarget == null)
            {
                StopAgent();
                return;
            }

            float targetDistance = Vector3.Distance(transform.position, _combatTarget.transform.position);

            // He is a counter-puncher, not a pursuer: once the player has stayed far
            // away or out of sight long enough he exploits the gap and leaves.
            // Last stand has nowhere left to run, so it never disengages.
            if (!lastStand)
            {
                if (targetDistance > DisengageRange || !_observed.Value)
                {
                    if (_disengageSince <= 0f)
                    {
                        _disengageSince = Time.time;
                    }
                    else if (Time.time - _disengageSince >= DisengageDelay)
                    {
                        BeginQuietRetreatServer(_combatTarget);
                        return;
                    }
                }
                else
                {
                    _disengageSince = 0f;
                }
            }

            // FaceTarget owns rotation in combat; letting the agent also steer the
            // transform makes the two fight and the model twitch.
            if (agent != null)
                agent.updateRotation = false;
            FaceTarget(_combatTarget);
            if (Time.time < _movementLockedUntil)
            {
                _burstUntil = 0f;
                StopAgent();
                return;
            }

            // A burst runs open-loop: its destination is set once at the start so he
            // covers one short authored step instead of re-homing on the player.
            if (Time.time < _burstUntil)
                return;

            _burstUntil = 0f;
            StopAgent();

            if (targetDistance <= PunchRange && Time.time >= _nextPunchAt)
            {
                BeginPunchServer(_combatTarget);
                return;
            }

            if (Time.time < _nextBurstAt)
                return;

            if (targetDistance < RetreatBurstRange && Time.time < _nextPunchAt)
            {
                BeginRetreatBurstServer(lastStand);
                return;
            }

            if (targetDistance >= CircleBurstMinRange
                && targetDistance <= CloseBurstRange
                && UnityEngine.Random.value <= CircleBurstChance)
            {
                BeginCircleBurstServer(lastStand);
                return;
            }

            if (targetDistance > PunchRange && targetDistance <= CloseBurstRange)
            {
                BeginCloseBurstServer(lastStand);
                return;
            }

            // Nothing worth doing at this range: stay planted until the next expiry.
            _burstChain = 0;
            _nextBurstAt = Time.time + UnityEngine.Random.Range(BurstCooldownMin, BurstCooldownMax);
        }

        private void BeginBurstServer(Vector3 destination, bool lastStand, float cooldown)
        {
            _burstUntil = Time.time + BurstDuration;
            _nextBurstAt = _burstUntil + cooldown;
            if (agent != null)
                agent.updateRotation = false;
            SetAgentSpeed(lastStand ? LastStandSpeed : BurstSpeed, stopped: false, stoppingDistance: 0.1f);
            SetDestinationToPosition(destination, checkForPath: false);
        }

        private void BeginCloseBurstServer(bool lastStand)
        {
            _burstChain++;
            bool chainSpent = _burstChain >= MaxBurstChain;
            float cooldown = chainSpent
                ? UnityEngine.Random.Range(BurstCooldownMin, BurstCooldownMax)
                : ChainedBurstGap;
            if (chainSpent)
                _burstChain = 0;

            BeginBurstServer(_combatTarget.transform.position, lastStand, cooldown);
        }

        private void BeginRetreatBurstServer(bool lastStand)
        {
            _burstChain = 0;
            Vector3 destination = transform.position - transform.forward * 1.6f;
            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                destination = hit.position;

            BeginBurstServer(destination, lastStand, UnityEngine.Random.Range(BurstCooldownMin, BurstCooldownMax));
            PlayActionClientRpc((int)WhistleblowerAnimationAction.StepBack);
        }

        private void BeginCircleBurstServer(bool lastStand)
        {
            _burstChain = 0;
            float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            Vector3 destination = transform.position + transform.right * (1.4f * side);
            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                destination = hit.position;

            BeginBurstServer(destination, lastStand, UnityEngine.Random.Range(BurstCooldownMin, BurstCooldownMax));
        }

        private void ResetBurstState()
        {
            _burstUntil = 0f;
            _nextBurstAt = 0f;
            _burstChain = 0;
            _disengageSince = 0f;
        }

        private void BeginPunchServer(PlayerControllerB target)
        {
            if (!IsLivingInteriorPlayer(target))
                return;

            StopAgent();
            FaceTarget(target);
            _nextPunchAt = Time.time + PunchCooldown;
            _movementLockedUntil = Time.time + 0.55f;

            WhistleblowerAnimationAction action = _punchLeftNext
                ? WhistleblowerAnimationAction.PunchLeft
                : WhistleblowerAnimationAction.PunchRight;
            _punchLeftNext = !_punchLeftNext;
            PlayActionClientRpc((int)action);
            StartCoroutine(ApplyPunchAfterDelay(target));
        }

        private IEnumerator ApplyPunchAfterDelay(PlayerControllerB target)
        {
            // The punch clip plays faster than authored, so the impact frame arrives
            // proportionally earlier. Check for a miss slightly before it so the whoosh
            // can be sent early enough to line up with the swing on every client.
            float impactDelay = PunchImpactDelay / WhistleblowerAnimationDriver.PunchPlaybackRate;
            yield return new WaitForSeconds(Mathf.Max(0.02f, impactDelay - SwingMissLeadTime));
            if (!IsServer || isEnemyDead)
                yield break;

            bool predictedMiss = !IsLivingInteriorPlayer(target)
                || Vector3.Distance(transform.position, target.transform.position) > PunchRange + 0.55f;
            if (predictedMiss)
            {
                PlaySwingMissClientRpc();
                yield break;
            }

            yield return new WaitForSeconds(SwingMissLeadTime);
            if (!IsServer || isEnemyDead || !IsLivingInteriorPlayer(target))
                yield break;
            if (Vector3.Distance(transform.position, target.transform.position) > PunchRange + 0.55f)
            {
                PlaySwingMissClientRpc();
                yield break;
            }

            try
            {
                target.DamagePlayer(
                    PunchDamage,
                    hasDamageSFX: true,
                    callRPC: true,
                    CauseOfDeath.Bludgeoning);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Whistleblower punch damage skipped: {e.Message}");
            }
        }

        private void BeginEscapeServer(PlayerControllerB threat)
        {
            if (_escapesCompleted.Value >= MaxEscapes || currentBehaviourStateIndex == EscapeState)
                return;

            _escapesCompleted.Value++;
            MoonContractState.NotifyWhistleblowerEscaped(this, _escapesCompleted.Value);
            _quietRetreat = false;
            ResetBurstState();
            _hitsSinceEscape = 0;
            _combatTarget = threat;
            _escapeStartPosition = transform.position;
            _escapeStartedAt = Time.time;
            _escapeDestination = FindEscapeDestination(threat);
            _nextDestinationUpdate = Time.time + 1.25f;
            SwitchToBehaviourState(EscapeState);

            StopAgent();
            float stumbleDuration = _animationDriver != null
                ? _animationDriver.StumbleDuration
                : 0.8f;
            _escapeStumbleUntil = Time.time + Mathf.Clamp(stumbleDuration * 0.72f, 0.55f, 1.1f);
            PlayActionClientRpc((int)WhistleblowerAnimationAction.Stumble);
            TriggerFlashbangClientRpc(transform.position - transform.forward * 0.25f);
            ShowTipClientRpc(
                "WHISTLEBLOWER",
                $"He broke contact behind a flashbang ({_escapesCompleted.Value}/{MaxEscapes}).",
                true);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Whistleblower escape {_escapesCompleted.Value}/{MaxEscapes} started toward {FormatVector(_escapeDestination)}.");
        }

        // Disengagement, not a spent escape: no flashbang, no counter, no stumble and
        // no contract notification. It only reuses the Escape state's run/arrive loop.
        private void BeginQuietRetreatServer(PlayerControllerB threat)
        {
            if (currentBehaviourStateIndex == EscapeState)
                return;

            _quietRetreat = true;
            ResetBurstState();
            _combatTarget = threat;
            _escapeStartPosition = transform.position;
            _escapeStartedAt = Time.time;
            _escapeStumbleUntil = 0f;
            _escapeDestination = FindEscapeDestination(threat);
            _nextDestinationUpdate = Time.time + 1.25f;
            SwitchToBehaviourState(EscapeState);

            StopAgent();
            ShowTipClientRpc("WHISTLEBLOWER", "He slipped away.", false);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Whistleblower disengaged quietly toward {FormatVector(_escapeDestination)}.");
        }

        private void UpdateEscapeServer()
        {
            if (Time.time < _escapeStumbleUntil)
            {
                StopAgent();
                return;
            }

            SetAgentSpeed(EscapeSpeed, stopped: false, stoppingDistance: 0.75f);
            if (agent != null)
                agent.updateRotation = true;
            SetDestinationToPosition(_escapeDestination, checkForPath: false);

            if (Time.time >= _nextDestinationUpdate && (NeedsNewDestination() || HasReachedDestination(1.6f)))
            {
                _nextDestinationUpdate = Time.time + 1.25f;
                _escapeDestination = FindEscapeDestination(_combatTarget);
                SetDestinationToPosition(_escapeDestination, checkForPath: false);
            }

            float elapsed = Time.time - _escapeStartedAt;
            float distance = Vector3.Distance(_escapeStartPosition, transform.position);
            bool hasRunEnough = elapsed >= MinEscapeDuration
                && (distance >= MinEscapeDistance || HasReachedDestination(1.6f));
            bool timedOut = elapsed >= MaxEscapeDuration;
            if (!hasRunEnough && !timedOut)
                return;

            // He never settles in a spot a player is already standing on top of, but
            // the escape duration cap still ends the run no matter what.
            if (!timedOut && AnyLivingInteriorPlayerWithin(SafeHideDistance))
            {
                _nextDestinationUpdate = Time.time + 1.25f;
                _escapeDestination = FindEscapeDestination(_combatTarget);
                SetDestinationToPosition(_escapeDestination, checkForPath: false);
                return;
            }

            bool wasQuietRetreat = _quietRetreat;
            _quietRetreat = false;
            SwitchToBehaviourState(HidingState);
            _combatTarget = null;
            _nextDiscoveryAllowedAt = Time.time + 2.25f;
            ResetBurstState();
            StopAgent();
            ContractsBootstrap.Log?.LogInfo(wasQuietRetreat
                ? "[MoonContracts] Whistleblower hid after quietly disengaging."
                : $"[MoonContracts] Whistleblower hid after escape {_escapesCompleted.Value}/{MaxEscapes}.");
        }

        private bool AnyLivingInteriorPlayerWithin(float radius)
        {
            FindClosestLivingInteriorPlayer(transform.position, out float distance);
            return distance <= radius;
        }

        private void BeginKnockdownServer(PlayerControllerB attacker)
        {
            Vector3 toAttacker = attacker != null
                ? attacker.transform.position - transform.position
                : transform.forward;
            toAttacker.y = 0f;
            if (toAttacker.sqrMagnitude < 0.01f)
                toAttacker = transform.forward;

            _knockdownHitFromFront = Vector3.Dot(transform.forward, toAttacker.normalized) >= 0f;
            _knockdownActive = true;
            _knockdownStartedAt = Time.time;
            float duration = WhistleblowerAnimationDriver.KnockdownDuration(_knockdownHitFromFront);
            _knockdownEndsAt = Time.time + duration;
            _nextCrawlDestinationAt = 0f;
            if (currentBehaviourStateIndex == EscapeState)
            {
                _escapeStartedAt += duration;
                _escapeStumbleUntil += duration;
            }

            StopAgent();
            if (agent != null)
                agent.updateRotation = false;
            PlayActionClientRpc((int)(_knockdownHitFromFront
                ? WhistleblowerAnimationAction.KnockdownFront
                : WhistleblowerAnimationAction.KnockdownBack));
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Whistleblower knocked down from {(_knockdownHitFromFront ? "front" : "back")} for {duration:0.00}s.");
        }

        private void UpdateKnockdownServer()
        {
            float now = Time.time;
            if (now >= _knockdownEndsAt)
            {
                _knockdownActive = false;
                _knockdownCooldownUntil = now + KnockdownCooldown;
                if (agent != null)
                    agent.updateRotation = true;

                // Getting back up is his best moment to break contact: give him a
                // strong flee roll so knockdown loops don't pin him in place forever.
                if (_escapesCompleted.Value < MaxEscapes
                    && currentBehaviourStateIndex != EscapeState
                    && currentBehaviourStateIndex != LastStandState
                    && UnityEngine.Random.value <= PostKnockdownFleeChance)
                {
                    BeginEscapeServer(_combatTarget);
                }
                return;
            }

            float elapsed = now - _knockdownStartedAt;
            float crawlStart = WhistleblowerAnimationDriver.CrawlStartTime(_knockdownHitFromFront);
            float crawlEnd = WhistleblowerAnimationDriver.CrawlEndTime(_knockdownHitFromFront);
            if (elapsed < crawlStart || elapsed >= crawlEnd)
            {
                StopAgent();
                return;
            }

            if (now < _nextCrawlDestinationAt)
                return;

            _nextCrawlDestinationAt = now + 0.35f;
            if (agent != null)
                agent.updateRotation = false;
            SetAgentSpeed(CrawlSpeed, stopped: false, stoppingDistance: 0.05f);
            Vector3 crawlDestination = transform.position - transform.forward * 1.35f;
            if (NavMesh.SamplePosition(crawlDestination, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                crawlDestination = hit.position;
            SetDestinationToPosition(crawlDestination, checkForPath: false);
        }

        private bool TryFindDiscoveringPlayer(out PlayerControllerB discoveredBy)
        {
            discoveredBy = null;
            float bestDistance = float.MaxValue;
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return false;

            foreach (PlayerControllerB player in players)
            {
                if (!PlayerObserves(player, DiscoveryDistance, out float distance))
                    continue;
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                discoveredBy = player;
            }

            return discoveredBy != null;
        }

        private bool TryFindObservingPlayer(out PlayerControllerB observer, out float bestDistance)
        {
            observer = null;
            bestDistance = float.MaxValue;
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return false;

            foreach (PlayerControllerB player in players)
            {
                if (!PlayerObserves(player, ObservationDistance, out float distance))
                    continue;
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                observer = player;
            }

            return observer != null;
        }

        private bool PlayerObserves(PlayerControllerB player, float maxDistance, out float distance)
        {
            distance = float.MaxValue;
            if (!IsLivingInteriorPlayer(player))
                return false;

            distance = Vector3.Distance(player.transform.position, transform.position);
            if (distance > maxDistance)
                return false;

            return player.HasLineOfSightToPosition(
                MarkerPosition,
                80f,
                Mathf.CeilToInt(distance + 2f),
                1.5f);
        }

        private Vector3 FindEscapeDestination(PlayerControllerB threat)
        {
            Vector3 threatPosition = IsLivingInteriorPlayer(threat)
                ? threat.transform.position
                : transform.position - transform.forward;
            Vector3 away = transform.position - threatPosition;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = transform.forward;
            away.Normalize();

            Vector3 bestPosition = Vector3.zero;
            float bestScore = float.MinValue;
            GameObject[] nodes = RoundManager.Instance?.insideAINodes;
            if (nodes == null || nodes.Length == 0)
                nodes = GameObject.FindGameObjectsWithTag("AINode");

            if (nodes != null)
            {
                foreach (GameObject node in nodes)
                {
                    if (node == null || !NavMesh.SamplePosition(node.transform.position, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                        continue;

                    Vector3 candidate = hit.position;
                    float selfDistance = Vector3.Distance(transform.position, candidate);
                    if (selfDistance < 20f)
                        continue;

                    if (agent != null && agent.enabled && agent.isOnNavMesh)
                    {
                        var path = new NavMeshPath();
                        if (!agent.CalculatePath(candidate, path) || path.status != NavMeshPathStatus.PathComplete)
                            continue;
                    }

                    Vector3 direction = candidate - transform.position;
                    direction.y = 0f;
                    float awayScore = direction.sqrMagnitude > 0.01f
                        ? Vector3.Dot(direction.normalized, away)
                        : 0f;
                    float threatDistance = Vector3.Distance(threatPosition, candidate);
                    float score = threatDistance * 1.25f
                        + selfDistance * 0.35f
                        + awayScore * 16f
                        - Mathf.Abs(selfDistance - 42f) * 0.08f
                        + UnityEngine.Random.Range(0f, 4f);

                    if (score <= bestScore)
                        continue;
                    bestScore = score;
                    bestPosition = candidate;
                }
            }

            if (bestScore > float.MinValue)
                return bestPosition;

            Vector3 fallback = transform.position + away * 32f;
            if (NavMesh.SamplePosition(fallback, out NavMeshHit fallbackHit, 18f, NavMesh.AllAreas))
                return fallbackHit.position;
            return transform.position + away * 8f;
        }

        private bool NeedsNewDestination()
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.pathPending)
                return false;
            if (agent.pathStatus == NavMeshPathStatus.PathInvalid)
                return true;
            return !agent.hasPath && Vector3.Distance(transform.position, _escapeDestination) > 2f;
        }

        private bool HasReachedDestination(float distance)
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh)
                return Vector3.Distance(transform.position, _escapeDestination) <= distance;
            return !agent.pathPending && agent.remainingDistance <= distance;
        }

        private void FaceTarget(PlayerControllerB target)
        {
            if (target == null)
                return;

            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.01f)
                return;

            Quaternion desired = Quaternion.LookRotation(direction.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, 540f * Time.deltaTime);
        }

        private void ResolveRuntimeReferences()
        {
            if (agent == null)
                agent = GetComponent<NavMeshAgent>();
            if (creatureAnimator == null)
                creatureAnimator = GetComponentInChildren<Animator>(true);
            if (_animationDriver == null)
                _animationDriver = GetComponent<WhistleblowerAnimationDriver>();
            if (creatureVoice == null)
                creatureVoice = GetComponentInChildren<AudioSource>(true);
            if (_trigger == null)
                _trigger = GetComponentInChildren<InteractTrigger>(true);
            if (_scanNode == null)
                _scanNode = GetComponentInChildren<ScanNodeProperties>(true);
        }

        private void ConfigureAnimationDriver()
        {
            if (creatureAnimator == null)
                return;

            if (_animationDriver == null)
                _animationDriver = GetComponent<WhistleblowerAnimationDriver>();
            if (_animationDriver == null)
                _animationDriver = gameObject.AddComponent<WhistleblowerAnimationDriver>();
            _animationDriver.Configure(creatureAnimator);
            _animationDriver.Footstep -= OnDriverFootstep;
            _animationDriver.Footstep += OnDriverFootstep;
        }

        private void ConfigureAgent()
        {
            if (agent == null)
                return;

            agent.speed = CorneredSpeed;
            agent.angularSpeed = 540f;
            agent.acceleration = 18f;
            agent.stoppingDistance = 1.55f;
            agent.radius = 0.44f;
            agent.height = 2.55f;
            agent.baseOffset = 0f;
            agent.autoBraking = true;
            agent.updateRotation = true;

            if (!agent.enabled)
                ContractAssetLoader.TryActivateAgentOnNavMesh(gameObject, 8f);
        }

        private void SetAgentSpeed(float speed, bool stopped, float stoppingDistance = 1.55f)
        {
            if (agent == null)
                return;

            agent.speed = speed;
            agent.stoppingDistance = Mathf.Max(0f, stoppingDistance);
            agent.acceleration = stopped ? 40f : 18f;
            if (agent.enabled && agent.isOnNavMesh)
                agent.isStopped = stopped;
        }

        private void StopAgent()
        {
            if (agent == null)
                return;

            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            agent.speed = 0f;
        }

        private void EnsureBehaviourStates()
        {
            if (enemyBehaviourStates != null && enemyBehaviourStates.Length == 5)
                return;

            enemyBehaviourStates = CreateBehaviourStates();
        }

        internal static EnemyBehaviourState[] CreateBehaviourStates()
        {
            return new[]
            {
                new EnemyBehaviourState { name = "Hiding", IsAnimTrigger = false },
                new EnemyBehaviourState { name = "Cornered", IsAnimTrigger = false },
                new EnemyBehaviourState { name = "Escape", IsAnimTrigger = false },
                new EnemyBehaviourState { name = "LastStand", IsAnimTrigger = false },
                new EnemyBehaviourState { name = "Neutralized", IsAnimTrigger = false },
            };
        }

        private void UpdateContractStateFromBehaviour()
        {
            if (Neutralized && !_neutralizedNotified)
            {
                _neutralizedNotified = true;
                MoonContractState.NotifyWhistleblowerNeutralized(this);
            }
        }

        private void DisableInteractionPrompt()
        {
            if (_trigger == null)
                return;

            _trigger.interactable = false;
            _trigger.hoverTip = string.Empty;
            _trigger.disabledHoverTip = string.Empty;
            Collider collider = _trigger.GetComponent<Collider>();
            if (collider != null)
                collider.enabled = false;
        }

        private void UpdatePresentationForState()
        {
            if (_scanNode == null)
                return;

            if (Neutralized)
                _scanNode.subText = "neutralized";
            else
                _scanNode.subText = _observed.Value ? "kill target" : "locate";
        }

        private void SetNeutralizedPresentation()
        {
            DisableInteractionPrompt();
            if (_scanNode != null)
                _scanNode.subText = "neutralized";
        }

        private void RepairVisualIfNeeded()
        {
            if (_visualRepairComplete || Time.time < _nextVisualRepairAttempt)
                return;

            _nextVisualRepairAttempt = Time.time + 1.5f;
            _visualRepairComplete = WhistleblowerEnemyRegistry.RepairVisualInstance(gameObject) > 0;
        }

        private void UpdateAnimation()
        {
            if (creatureAnimator == null)
                return;

            float delta = Mathf.Max(Time.deltaTime, 0.001f);
            Vector3 worldVelocity = (transform.position - _lastPosition) / delta;
            float speed = worldVelocity.magnitude;
            // Only realised movement drives the locomotion pick and its stride scale.
            // agent.desiredVelocity is what the steering solver asked for and stays
            // large while he is blocked or planted, which made him mime a walk on the
            // spot and jitter between shuffle directions.
            if (agent != null && agent.enabled)
            {
                if (agent.velocity.sqrMagnitude > worldVelocity.sqrMagnitude)
                    worldVelocity = agent.velocity;
                speed = Mathf.Max(speed, agent.velocity.magnitude);
            }

            _lastPosition = transform.position;
            float normalizedSpeed = Mathf.InverseLerp(0.05f, EscapeSpeed, speed);
            WhistleblowerAnimationMode mode = ModeForState(currentBehaviourStateIndex);
            _animationDriver?.SetMovement(normalizedSpeed, worldVelocity, mode, Neutralized);
            WhistleblowerEnemyRegistry.UpdateFallbackPose(
                gameObject,
                mode == WhistleblowerAnimationMode.Hiding,
                Neutralized,
                normalizedSpeed);
        }

        private void PlayDeterministicHitReaction(int force, int hitID)
        {
            int seed = enemyHP * 31 + force * 17 + Mathf.Max(0, hitID);
            int variant = Mathf.Abs(seed) % 3;
            WhistleblowerAnimationAction action = variant == 0
                ? WhistleblowerAnimationAction.HeadHit
                : variant == 1
                    ? WhistleblowerAnimationAction.BodyHit
                    : WhistleblowerAnimationAction.RibHit;
            _animationDriver?.ApplyAction(action);
        }

        [ClientRpc]
        private void PlayActionClientRpc(int action)
        {
            ResolveRuntimeReferences();
            ConfigureAnimationDriver();
            if (Enum.IsDefined(typeof(WhistleblowerAnimationAction), action))
                _animationDriver?.ApplyAction((WhistleblowerAnimationAction)action);
        }

        [ClientRpc]
        private void PlaySwingMissClientRpc()
        {
            ResolveRuntimeReferences();
            AudioClip clip = WhistleblowerSoundLibrary.RandomSwingMiss();
            AudioSource source = creatureSFX != null ? creatureSFX : creatureVoice;
            if (clip == null || source == null)
                return;

            source.pitch = UnityEngine.Random.Range(0.96f, 1.05f);
            source.PlayOneShot(clip, SwingMissVolume);
        }

        private void PlayBluntHitSound(int force, int hitID)
        {
            AudioSource source = creatureSFX != null ? creatureSFX : creatureVoice;
            AudioClip clip = WhistleblowerSoundLibrary.DeterministicBluntHit(enemyHP * 13 + force * 7 + Mathf.Max(0, hitID));
            if (clip == null || source == null)
            {
                PlayLocalChime(enemyHP <= 0 ? 0.55f : 0.85f);
                return;
            }

            source.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
            source.PlayOneShot(clip, 0.85f);
        }

        private void OnDriverFootstep(float intensity)
        {
            if (isEnemyDead)
                return;

            AudioClip clip = WhistleblowerSoundLibrary.RandomFootstep();
            AudioSource source = creatureSFX != null ? creatureSFX : creatureVoice;
            if (clip == null || source == null)
                return;

            source.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
            source.PlayOneShot(clip, 0.55f * Mathf.Clamp01(intensity));
        }

        [ClientRpc]
        private void TriggerFlashbangClientRpc(Vector3 position)
        {
            StartCoroutine(TriggerFlashbangAfterDrop(position));
        }

        private IEnumerator TriggerFlashbangAfterDrop(Vector3 position)
        {
            yield return new WaitForSeconds(0.16f);
            if (GameNetworkManager.Instance?.localPlayerController == null)
                yield break;

            StunGrenadeItem.StunExplosion(
                position,
                affectAudio: true,
                flashSeverityMultiplier: 1f,
                enemyStunTime: 7.5f,
                flashSeverityDistanceRolloff: 1f);
            PlayLocalChime(0.72f);
        }

        [ClientRpc]
        private void ShowTipClientRpc(string title, string body, bool warning)
        {
            HUDManager.Instance?.DisplayTip(title, body, warning);
        }

        private void PlayCompleteVoice()
        {
            AudioSource source = creatureVoice != null ? creatureVoice : creatureSFX;
            if (source != null && _completeVoice != null)
            {
                source.pitch = 1f;
                source.PlayOneShot(_completeVoice, 1f);
                return;
            }

            PlayLocalChime(1.25f);
        }

        private IEnumerator LoadCompleteVoice()
        {
            string path = ResolveCompleteVoicePath();
            if (string.IsNullOrWhiteSpace(path))
                yield break;

            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.WAV))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Failed loading Whistleblower voice '{path}': {request.error}");
                    yield break;
                }

                _completeVoice = DownloadHandlerAudioClip.GetContent(request);
                if (_completeVoice != null)
                    _completeVoice.name = "Whistleblower complete";
            }
        }

        private static int ResolveHealthForCurrentRisk()
        {
            WhistleblowerBalanceConfig balance = ContractsBootstrap.WhistleblowerBalance;
            return balance != null
                ? Mathf.Max(1, balance.ForRisk(MoonContractState.GetCurrentRiskTier()).Health.Value)
                : 20;
        }

        private static float FleeChanceForHit(int previousHits)
        {
            return Mathf.Clamp01(FleeBaseChance + Mathf.Max(0, previousHits) * FleeChancePerHit);
        }

        private static WhistleblowerAnimationMode ModeForState(int state)
        {
            switch (state)
            {
                case CorneredState:
                    return WhistleblowerAnimationMode.Cornered;
                case EscapeState:
                    return WhistleblowerAnimationMode.Escape;
                case LastStandState:
                case NeutralizedState:
                    return WhistleblowerAnimationMode.LastStand;
                default:
                    return WhistleblowerAnimationMode.Hiding;
            }
        }

        private static bool IsLivingInteriorPlayer(PlayerControllerB player)
        {
            return player != null
                && player.isPlayerControlled
                && !player.isPlayerDead
                && player.isInsideFactory;
        }

        private static PlayerControllerB FindClosestLivingInteriorPlayer(Vector3 origin, out float distance)
        {
            PlayerControllerB best = null;
            distance = float.MaxValue;
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            foreach (PlayerControllerB player in players)
            {
                if (!IsLivingInteriorPlayer(player))
                    continue;

                float candidateDistance = Vector3.Distance(origin, player.transform.position);
                if (candidateDistance >= distance)
                    continue;
                distance = candidateDistance;
                best = player;
            }

            return best;
        }

        private bool DespawnIfWrongContract()
        {
            if (!IsServer)
                return false;
            if (MoonContractState.GetCurrentContract() == MoonContractType.Whistleblower)
                return false;

            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts] Despawning Whistleblower because current contract is {MoonContractState.GetCurrentContract()}.");
            NetworkObject networkObject = NetworkObject;
            if (networkObject != null && networkObject.IsSpawned)
                networkObject.Despawn(destroy: true);
            else
                Destroy(gameObject);
            return true;
        }

        private static string ResolveCompleteVoicePath()
        {
            const string fileName = "Whistleblower complete.wav";
            string assemblyDir = Path.GetDirectoryName(typeof(ContractsBootstrap).Assembly.Location) ?? string.Empty;
            string[] candidates =
            {
                Path.Combine(assemblyDir, "ContractAudio", "Whistleblower", fileName),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZCompany", "ContractAudio", "Whistleblower", fileName),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZUpgrades", "ContractAudio", "Whistleblower", fileName),
                Path.Combine(Paths.PluginPath, "ContractAudio", "Whistleblower", fileName),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ContractAudio", "Whistleblower", fileName),
            };

            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        private void PlayLocalChime(float pitch)
        {
            AudioSource source = creatureSFX != null ? creatureSFX : creatureVoice;
            if (source == null)
                return;

            AudioClip clip = GetChimeClip();
            if (clip == null)
                return;

            source.pitch = Mathf.Clamp(pitch, 0.65f, 1.55f);
            source.PlayOneShot(clip, 0.75f);
        }

        private static string FormatVector(Vector3 value)
        {
            return $"{value.x:0.0},{value.y:0.0},{value.z:0.0}";
        }

        private static AudioClip _chimeClip;
        private static AudioClip GetChimeClip()
        {
            if (_chimeClip != null)
                return _chimeClip;

            const int sampleRate = 22050;
            const float duration = 0.24f;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Clamp01(1f - i / (float)samples);
                float toneA = Mathf.Sin(2f * Mathf.PI * 660f * t);
                float toneB = Mathf.Sin(2f * Mathf.PI * 990f * t) * 0.45f;
                data[i] = (toneA + toneB) * envelope * 0.28f;
            }

            _chimeClip = AudioClip.Create("LGU Whistleblower Chime", samples, 1, sampleRate, false);
            _chimeClip.SetData(data, 0);
            return _chimeClip;
        }
    }
}
