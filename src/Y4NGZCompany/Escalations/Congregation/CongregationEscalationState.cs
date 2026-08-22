using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.Congregation
{
    internal static class CongregationEscalationState
    {
        private const string MsgState = "lgu.contracts.escalation.cult.state";
        private const float ArrivalTimeoutSeconds = 65f;
        private const float DetectionSuspenseHoldSeconds = 6f;
        private const float DetectionSuspenseFadeSeconds = 1.35f;
        private const float RitualLoopVolume = 0.62f;
        private const float DetectionSuspenseVolume = 0.78f;
        private const float SeraphimCultistCleanupIntervalSeconds = 1.15f;
        private const float RitualFireLightBaseIntensity = 9.5f;
        private const float RitualFireLightFlickerIntensity = 2.8f;
        private const float RitualFireLightBaseRange = 26f;
        private const float RitualFireLightFlickerRange = 6f;

        private static readonly List<GameObject> SpawnedObjects = new List<GameObject>();
        private static readonly List<CongregantAI> Cultists = new List<CongregantAI>();
        private static readonly Dictionary<ulong, Vector3> LastPlayerPositions = new Dictionary<ulong, Vector3>();
        // #435: keyed on the CustomMessagingManager because NGO builds a new one for every
        // StartHost/StartClient while NetworkManager.Singleton survives the process; a
        // NetworkManager-keyed latch never re-registers in a session's second lobby.
        private static CustomMessagingManager _registeredMessaging;
        private static bool _networkHandlersRegistered;
        private static bool _scheduled;
        private static bool _rollFailed;
        private static bool _active;
        private static bool _complete;
        private static bool _ruined;
        private static bool _ceremonyStarted;
        private static bool _detectionTriggered;
        private static bool _aggroReleased;
        private static float _triggerTime;
        private static float _phaseStartTime;
        private static float _travelStartTime;
        private static float _stareStartTime;
        private static float _stareEndTime;
        private static float _nextThinkTime;
        private static float _nextSeraphimCultistKillTime;
        private static int _cultistsTotal;
        private static int _cultistsKilled;
        private static bool _seraphimCultistCleanupActive;
        /// <summary>Ship-leave left the ceremony standing; the drain is owed (#540).</summary>
        private static bool _departureTeardownPending;
        private static bool _seraphimWhiteCultistsCleared;
        private static bool _seraphimFleeReleased;
        private static Vector3 _ritualPoint;
        private static Quaternion _ritualRotation = Quaternion.identity;
        private static CultistRitualPhase _phase = CultistRitualPhase.Traveling;
        private static CultistRitualPhase _pausedRitualPhase = CultistRitualPhase.Phase1Idle;
        private static PlayerControllerB _detectedPlayer;
        private static ulong _detectedClientId;
        private static SeraphimEnemyAI _spawnedSeraphim;
        private static GameObject _localFireObject;
        private static AudioSource _ritualAudioSource;
        private static AudioSource _detectionSuspenseSource;
        private static float _detectionSuspenseFadeStartTime;
        private static float _detectionSuspenseStopTime;
        private static FieldInfo _voicePlayerStateField;

        internal static bool IsActive => _active || (_complete && !_ruined);
        internal static bool IsActiveOrScheduled => _active || _scheduled;
        internal static bool HasRolledOrActive => _scheduled || _rollFailed || _active || _complete || _ruined;
        internal static string ActiveTitle => IsActive ? "THE CONGREGATION" : string.Empty;

        /// <summary>
        /// True from the summon until Seraphim dies or despawns. Uses the same
        /// null-or-dead test <c>UpdateSeraphimCultistCleanup</c> already treats
        /// as "gone", rather than a second definition that could drift from it.
        /// The monitor row's scramble belt runs for exactly this window.
        /// </summary>
        internal static bool HasSpawnedSeraphim =>
            _spawnedSeraphim != null && !_spawnedSeraphim.isEnemyDead;

        internal static bool ScheduleRuntimeSelection()
        {
            if (_scheduled || _active)
                return true;
            if (_complete || _ruined || _rollFailed)
                return false;
            if (!ContractsBootstrap.CultEscalationEnabled.Value)
            {
                _rollFailed = true;
                return false;
            }

            ScheduleCultEscalation(skipChance: true);
            return _scheduled;
        }

        /// <summary>Resets the ceremony. <paramref name="deferEntityTeardown"/> leaves the cultists,
        /// the Seraphim and the ritual fire standing for <see cref="CompleteDeferredTeardown"/> to
        /// retire at vanilla's end-of-round sweep (#540).</summary>
        internal static void ResetRunState(bool deferEntityTeardown = false)
        {
            if (deferEntityTeardown)
            {
                _departureTeardownPending = true;
            }
            else
            {
                _departureTeardownPending = false;
                DespawnSpawnedObjects();
                DestroyLocalFire();
                Cultists.Clear();
            }
            StopDetectionSuspense();
            LastPlayerPositions.Clear();
            _scheduled = false;
            _rollFailed = false;
            _active = false;
            _complete = false;
            _ruined = false;
            _ceremonyStarted = false;
            _detectionTriggered = false;
            _aggroReleased = false;
            _triggerTime = 0f;
            _phaseStartTime = 0f;
            _travelStartTime = 0f;
            _stareStartTime = 0f;
            _stareEndTime = 0f;
            _nextThinkTime = 0f;
            _nextSeraphimCultistKillTime = 0f;
            _cultistsTotal = 0;
            _cultistsKilled = 0;
            _seraphimCultistCleanupActive = false;
            _seraphimWhiteCultistsCleared = false;
            _seraphimFleeReleased = false;
            _spawnedSeraphim = null;
            _ritualPoint = Vector3.zero;
            _ritualRotation = Quaternion.identity;
            _phase = CultistRitualPhase.Traveling;
            _pausedRitualPhase = CultistRitualPhase.Phase1Idle;
            _detectedPlayer = null;
            _detectedClientId = 0UL;
        }

        /// <summary>Retires whatever the ship-leave reset left standing (#540). Idempotent, and
        /// null-safe against the cultists vanilla's sweep has already despawned.</summary>
        internal static void CompleteDeferredTeardown(string reason)
        {
            if (!_departureTeardownPending)
                return;

            _departureTeardownPending = false;
            DespawnSpawnedObjects();
            DestroyLocalFire();
            Cultists.Clear();
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Cult] Deferred departure teardown ran ({reason}).");
        }

        internal static void UpdateRuntime(bool canSchedule)
        {
            EnsureNetworkHandlers();

            if (!IsRoundRuntimeActive())
            {
                StopLocalCeremonyAudio();
                return;
            }

            UpdateLocalCeremonyAudio();

            if (!IsServer())
                return;

            UpdateSeraphimCultistCleanup();

            if (_active)
            {
                UpdateActiveCeremony();
                return;
            }

            if (!canSchedule || _complete || _ruined || _rollFailed)
                return;

            if (!ContractsBootstrap.CultEscalationEnabled.Value)
                return;

            if (!_scheduled)
                ScheduleCultEscalation(skipChance: false);

            if (_scheduled && Time.time >= _triggerTime)
                TryStartCultEscalation();
        }

        internal static List<MoonContractObjective> GetActiveObjectives()
        {
            if (_complete && !_ruined)
            {
                return new List<MoonContractObjective>
                {
                    new MoonContractObjective("Disrupt the ceremony", 0, 1, failed: true, key: "cult.disrupt"),
                    new MoonContractObjective(
                        "SERAPHIM ACTIVE · SURVIVE THE ASCENSION",
                        0,
                        1,
                        kind: MoonContractObjectiveKind.Status,
                        key: "cult.seraphim",
                        lethal: true)
                };
            }

            if (!_active)
                return new List<MoonContractObjective>();

            int total = Mathf.Max(1, _cultistsTotal);
            int killed = Mathf.Clamp(_cultistsKilled, 0, total);
            string text = _ceremonyStarted ? "Disrupt the ceremony" : "Locate the gathering";
            // Default (text) key: the locate -> disrupt change is semantic on purpose (#520).
            return new List<MoonContractObjective>
            {
                new MoonContractObjective(text, killed, total)
            };
        }

        internal static void NotifyCultistKilled(CongregantAI cultist)
        {
            if (!_active || cultist == null || !IsServer())
                return;

            _cultistsKilled = Mathf.Clamp(_cultistsKilled + 1, 0, Mathf.Max(1, _cultistsTotal));
            if (!_complete && cultist.IsWhiteCultist)
            {
                RuinCeremony("white ritual leader killed before ritual completion");
                return;
            }

            PruneCultists();
            if (!_complete && Cultists.Count == 0)
            {
                RuinCeremony("all cultists killed before ritual completion");
                return;
            }

            SendStateToAll();
        }

        private static void ScheduleCultEscalation(bool skipChance)
        {
            if (!CanCurrentLevelReceiveEscalation())
            {
                _rollFailed = true;
                return;
            }

            bool force = ContractsBootstrap.CultEscalationForce.Value;
            float chance = Mathf.Clamp01(ContractsBootstrap.CultEscalationChance.Value);
            if (!skipChance && !force && UnityEngine.Random.value > chance)
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogDebug("[MoonContracts.Cult] The Congregation roll failed for this moon.");
                return;
            }

            float minDelay = Mathf.Max(10f, ContractsBootstrap.CultEscalationMinDelaySeconds.Value);
            float maxDelay = Mathf.Max(minDelay, ContractsBootstrap.CultEscalationMaxDelaySeconds.Value);
            float delay = force ? Mathf.Clamp(minDelay, 20f, 45f) : UnityEngine.Random.Range(minDelay, maxDelay);
            _triggerTime = Time.time + delay;
            _scheduled = true;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] The Congregation scheduled in {Mathf.Max(0f, _triggerTime - Time.time):0}s.");
        }

        private static void TryStartCultEscalation()
        {
            _scheduled = false;

            if (!ContractAssetLoader.CultistAssetsReady)
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Cult] Missing one or more cultist prefabs; escalation skipped.");
                return;
            }

            List<CultistRole> roles = BuildRoleList();
            if (roles.Count == 0)
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Cult] No cultists configured; escalation skipped.");
                return;
            }

            if (!TryGetRitualPlacement(out _ritualPoint, out _ritualRotation))
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Cult] Could not find a flat open ritual site; escalation skipped.");
                return;
            }

            Cultists.Clear();
            SpawnedObjects.Clear();
            _active = true;
            _complete = false;
            _ruined = false;
            _ceremonyStarted = false;
            _detectionTriggered = false;
            _aggroReleased = false;
            _phase = CultistRitualPhase.Traveling;
            _pausedRitualPhase = CultistRitualPhase.Phase1Idle;
            _travelStartTime = Time.time;
            _phaseStartTime = Time.time;
            _cultistsTotal = roles.Count;
            _cultistsKilled = 0;
            _detectedPlayer = null;
            _detectedClientId = 0UL;

            SpawnCultists(roles);
            SendStateToAll();
            HUDManager.Instance?.DisplayTip("ESCALATION", "The Congregation: figures are gathering outside.", isWarning: true);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] The Congregation started. Ritual={_ritualPoint}, cultists={roles.Count}.");
        }

        private static List<CultistRole> BuildRoleList()
        {
            var roles = new List<CultistRole>();
            for (int i = 0; i < Mathf.Clamp(ContractsBootstrap.CultEscalationRedCount.Value, 0, 8); i++)
                roles.Add(CultistRole.Red);
            for (int i = 0; i < Mathf.Clamp(ContractsBootstrap.CultEscalationBlackCount.Value, 0, 8); i++)
                roles.Add(CultistRole.Black);
            for (int i = 0; i < Mathf.Clamp(ContractsBootstrap.CultEscalationWhiteCount.Value, 0, 3); i++)
                roles.Add(CultistRole.White);
            return roles;
        }

        private static void SpawnCultists(List<CultistRole> roles)
        {
            var spawnPositions = ResolveCultistSpawnPositions(_ritualPoint, _ritualRotation, roles.Count);
            for (int i = 0; i < roles.Count; i++)
            {
                CultistRole role = roles[i];
                Vector3 spawn = spawnPositions[i];
                Vector3 ritualSpot = ResolveNavMeshPosition(_ritualPoint + GetRitualSpotOffset(_ritualRotation, i, roles.Count, role), 6f);
                Quaternion rotation = LookRotationToward(spawn, _ritualPoint);
                GameObject prefab = ContractAssetLoader.GetCultistPrefab(role);
                GameObject obj = UnityEngine.Object.Instantiate(prefab, spawn, rotation);
                obj.name = $"TheCongregation_{role}_Cultist_{i + 1}";
                ContractAssetLoader.TryActivateAgentOnNavMesh(obj, 6f);
                var ai = obj.GetComponent<CongregantAI>();
                if (ai != null)
                {
                    ai.InitializeServer(role, _ritualPoint, ritualSpot, i);
                    Cultists.Add(ai);
                    RegisterSpawnedEnemy(ai);
                }

                RegisterSpawnedObject(obj);
                SpawnNetworkObject(obj);
                ai?.SyncInitialState();
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Spawned {role} cultist {i + 1}/{roles.Count} at {spawn}; ritualSpot={ritualSpot}.");
            }
        }

        private static void UpdateActiveCeremony()
        {
            if (Time.time < _nextThinkTime)
                return;

            _nextThinkTime = Time.time + 0.2f;
            PruneCultists();

            if (!_complete && Cultists.Count == 0)
            {
                RuinCeremony("all cultists killed before ritual completion");
                return;
            }

            if (_phase == CultistRitualPhase.Traveling)
            {
                bool allArrived = Cultists.Count > 0 && Cultists.All(cultist => cultist == null || cultist.isEnemyDead || cultist.HasReachedRitualSpot);
                if (allArrived || Time.time - _travelStartTime >= ArrivalTimeoutSeconds)
                    StartCeremony();
                return;
            }

            if (_phase == CultistRitualPhase.Stare)
            {
                if (Time.time >= _stareEndTime)
                    ReleaseAggroAfterStare();
                return;
            }

            if (IsRitualPhase(_phase) && !_detectionTriggered && TryDetectPlayer(out PlayerControllerB detected))
            {
                BeginDetectedStare(detected);
                return;
            }

            if (!IsRitualPhase(_phase))
                return;

            float phaseDuration = Mathf.Max(1f, ContractsBootstrap.CultEscalationPhaseDurationSeconds.Value);
            if (Time.time - _phaseStartTime < phaseDuration)
                return;

            AdvanceRitualPhase();
        }

        private static void StartCeremony()
        {
            _ceremonyStarted = true;
            CreateLocalFire(_ritualPoint);
            SetRitualPhase(CultistRitualPhase.Phase1Idle);
            UpdateLocalCeremonyAudio();
            SendStateToAll();
            HUDManager.Instance?.DisplayTip("ESCALATION", "The Congregation: the ritual fire has started.", isWarning: true);
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Cult] Phase 1 started.");
        }

        private static void AdvanceRitualPhase()
        {
            switch (_phase)
            {
                case CultistRitualPhase.Phase1Idle:
                    SetRitualPhase(CultistRitualPhase.Phase2RedPray);
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts.Cult] Phase 2 started.");
                    break;
                case CultistRitualPhase.Phase2RedPray:
                    SetRitualPhase(CultistRitualPhase.Phase3AllPray);
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts.Cult] Phase 3 started.");
                    break;
                case CultistRitualPhase.Phase3AllPray:
                    CompleteCeremony();
                    break;
            }
        }

        private static void SetRitualPhase(CultistRitualPhase phase)
        {
            _phase = phase;
            _phaseStartTime = Time.time;
            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist == null || cultist.isEnemyDead || cultist.IsAggroed)
                    continue;
                cultist.SetRitualPhaseServer(phase);
            }
            SendStateToAll();
        }

        private static void BeginDetectedStare(PlayerControllerB detected)
        {
            _detectionTriggered = true;
            _aggroReleased = false;
            _pausedRitualPhase = _phase;
            _phase = CultistRitualPhase.Stare;
            _stareStartTime = Time.time;
            _stareEndTime = Time.time + Mathf.Max(0.1f, ContractsBootstrap.CultEscalationStareSeconds.Value);
            _detectedPlayer = detected;
            _detectedClientId = detected != null ? detected.actualClientId : 0UL;
            StopRitualLoop();
            PlayDetectionSuspense();

            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist != null && !cultist.isEnemyDead)
                    cultist.BeginStareServer(detected);
            }

            SendStateToAll();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Player detected by ritual cultists: {detected?.playerUsername ?? _detectedClientId.ToString()}.");
        }

        private static void ReleaseAggroAfterStare()
        {
            if (_aggroReleased)
                return;

            _aggroReleased = true;
            float starePause = Mathf.Max(0f, Time.time - _stareStartTime);
            _phase = _pausedRitualPhase;
            _phaseStartTime += starePause;
            PlayerControllerB target = ResolveDetectedPlayer();

            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist == null || cultist.isEnemyDead)
                    continue;

                if (cultist.IsWhiteCultist)
                    cultist.ResumeRitualAfterStareServer(_phase);
                else
                    cultist.BeginAggroServer(target);
            }

            SendStateToAll();
            UpdateLocalCeremonyAudio();
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Cult] Red and black cultists released into aggro; white cultist resumed ritual.");
        }

        private static void CompleteCeremony()
        {
            _complete = true;
            _active = false;
            _phase = CultistRitualPhase.Phase4Demon;
            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist != null && !cultist.isEnemyDead && !cultist.IsAggroed)
                    cultist.SetRitualPhaseServer(CultistRitualPhase.Phase4Demon);
            }

            SpawnSeraphimSpectacle();
            BeginSeraphimCultistCleanup();

            SendStateToAll();
            StopLocalCeremonyAudio();
            DestroyLocalFire();
            HUDManager.Instance?.DisplayTip("ESCALATION", "The Congregation: the ceremony is complete.", isWarning: true);
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Cult] Phase 4 reached. Seraphim enemy summoned.");
        }

        private static void SpawnSeraphimSpectacle()
        {
            if (!ContractAssetLoader.SeraphimAssetsReady)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Cult] Seraphim assets missing; ceremony completed without the enemy summon.");
                return;
            }

            GameObject prefab = ContractAssetLoader.SeraphimPrefab;
            if (prefab == null)
                return;

            float scale = SeraphimEnemyAI.ResolveVisualScale();
            float groundDepth = Mathf.Max(7f, scale * 1.05f);
            Vector3 start = _ritualPoint - Vector3.up * groundDepth;
            GameObject obj = null;
            bool spawnedThroughRoundManager = false;
            try
            {
                if (ContractAssetLoader.SeraphimEnemyType != null && RoundManager.Instance != null)
                {
                    try
                    {
                        var spawned = RoundManager.Instance.SpawnEnemyGameObject(start, _ritualRotation.eulerAngles.y, -1, ContractAssetLoader.SeraphimEnemyType);
                        if (spawned.TryGet(out NetworkObject networkObject) && networkObject != null)
                        {
                            obj = networkObject.gameObject;
                            spawnedThroughRoundManager = true;
                        }
                        else
                        {
                            ContractsBootstrap.Log?.LogWarning("[MoonContracts.Cult] RoundManager Seraphim spawn returned no NetworkObject; falling back to direct network spawn.");
                        }
                    }
                    catch (Exception e)
                    {
                        ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Cult] RoundManager Seraphim spawn failed; falling back to direct network spawn: {e.Message}");
                    }
                }

                if (obj == null)
                    obj = UnityEngine.Object.Instantiate(prefab, start, _ritualRotation);

                obj.name = "TheCongregation_Seraphim_Ophanim";
                obj.transform.localScale = Vector3.one * scale;

                var seraphim = obj.GetComponent<SeraphimEnemyAI>();
                if (seraphim == null)
                    seraphim = obj.AddComponent<SeraphimEnemyAI>();

                if (seraphim.enemyType == null && ContractAssetLoader.SeraphimEnemyType != null)
                    seraphim.enemyType = ContractAssetLoader.SeraphimEnemyType;
                if (seraphim.agent == null)
                    seraphim.agent = obj.GetComponent<NavMeshAgent>();
                if (seraphim.creatureAnimator == null)
                    seraphim.creatureAnimator = obj.GetComponentInChildren<Animator>(true);

                seraphim.InitializeServer(_ritualPoint, _ritualRotation);
                _spawnedSeraphim = seraphim;
                RegisterSpawnedEnemy(seraphim);

                RegisterSpawnedObject(obj);
                if (!spawnedThroughRoundManager)
                    SpawnNetworkObject(obj);
                seraphim.SyncInitialState();
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Spawned Seraphim enemy at {start}; ritualPoint={_ritualPoint}; scale={scale}; roundManager={spawnedThroughRoundManager}.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Cult] Seraphim summon failed after ceremony completion: {e}");
                if (obj != null)
                {
                    try
                    {
                        UnityEngine.Object.Destroy(obj);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static void BeginSeraphimCultistCleanup()
        {
            _seraphimCultistCleanupActive = false;
            _seraphimWhiteCultistsCleared = false;
            _seraphimFleeReleased = false;
            _nextSeraphimCultistKillTime = 0f;
            if (!ContractsBootstrap.CultSeraphimCullCultistsOnSpawn.Value)
                return;

            bool hasLivingCultist = false;
            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist != null && !cultist.isEnemyDead)
                {
                    hasLivingCultist = true;
                }
            }

            if (!hasLivingCultist)
                return;

            _seraphimCultistCleanupActive = true;
            _nextSeraphimCultistKillTime = Time.time;
        }

        internal static bool TryGetNextSeraphimCultistTarget(out CongregantAI cultist)
        {
            cultist = null;
            if (!_seraphimCultistCleanupActive || !ContractsBootstrap.CultSeraphimCullCultistsOnSpawn.Value)
                return false;

            PruneCultists();
            CongregantAI whiteCultist = FindLivingWhiteCultist();
            if (!_seraphimWhiteCultistsCleared)
            {
                if (whiteCultist != null)
                {
                    cultist = whiteCultist;
                    return true;
                }

                _seraphimWhiteCultistsCleared = true;
                ReleaseSeraphimFleeingCultists();
            }

            if (!_seraphimFleeReleased)
                ReleaseSeraphimFleeingCultists();
            else
                RetrySeraphimFleeingCultists();

            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI candidate = Cultists[i];
                if (candidate == null || candidate.isEnemyDead)
                    continue;

                cultist = candidate;
                return true;
            }

            _seraphimCultistCleanupActive = false;
            return false;
        }

        private static CongregantAI FindLivingWhiteCultist()
        {
            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist != null && !cultist.isEnemyDead && cultist.IsWhiteCultist)
                    return cultist;
            }

            return null;
        }

        private static void ReleaseSeraphimFleeingCultists()
        {
            if (_seraphimFleeReleased)
                return;

            _seraphimFleeReleased = true;
            var fleeingCultists = new List<CongregantAI>();
            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist != null && !cultist.isEnemyDead && !cultist.IsWhiteCultist)
                    fleeingCultists.Add(cultist);
            }

            if (fleeingCultists.Count == 0)
                return;

            for (int i = 0; i < fleeingCultists.Count; i++)
            {
                CongregantAI cultist = fleeingCultists[i];
                Vector3 direction = ResolveSeraphimFleeDirection(cultist, i, fleeingCultists.Count);
                cultist.BeginFleeServer(_ritualPoint, direction);
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Seraphim killed the white cultist; released {fleeingCultists.Count} cultists to flee in separate directions.");
        }

        private static void RetrySeraphimFleeingCultists()
        {
            for (int i = 0; i < Cultists.Count; i++)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist == null || cultist.isEnemyDead || cultist.IsWhiteCultist || cultist.IsSeraphimExecutionLocked || cultist.IsFleeingFromSeraphim)
                    continue;

                Vector3 direction = ResolveSeraphimFleeDirection(cultist, i, Mathf.Max(1, Cultists.Count));
                cultist.BeginFleeServer(_ritualPoint, direction);
            }
        }

        private static Vector3 ResolveSeraphimFleeDirection(CongregantAI cultist, int index, int count)
        {
            float angleStep = count > 0 ? 360f / count : 360f;
            float angle = index * angleStep + UnityEngine.Random.Range(-18f, 18f);
            Vector3 spread = _ritualRotation * (Quaternion.Euler(0f, angle, 0f) * Vector3.forward);
            spread.y = 0f;

            Vector3 outward = cultist != null ? (cultist.transform.position - _ritualPoint).WithCultY(0f) : Vector3.zero;
            if (outward.sqrMagnitude < 0.25f)
                outward = spread;
            if (spread.sqrMagnitude < 0.25f)
                spread = UnityEngine.Random.insideUnitSphere.WithCultY(0f);

            Vector3 blended = Vector3.Slerp(outward.normalized, spread.normalized, 0.8f).WithCultY(0f);
            if (blended.sqrMagnitude < 0.25f)
                blended = spread.WithCultY(0f);
            return blended.sqrMagnitude > 0.25f ? blended.normalized : Vector3.forward;
        }

        private static void UpdateSeraphimCultistCleanup()
        {
            if (!_seraphimCultistCleanupActive)
                return;

            if (_spawnedSeraphim == null || _spawnedSeraphim.isEnemyDead)
            {
                _seraphimCultistCleanupActive = false;
                return;
            }

            if (Time.time < _nextSeraphimCultistKillTime)
                return;

            PruneCultists();
            if (Cultists.Count == 0)
            {
                _seraphimCultistCleanupActive = false;
                return;
            }

            _nextSeraphimCultistKillTime = Time.time + SeraphimCultistCleanupIntervalSeconds;
        }

        private static void RuinCeremony(string reason)
        {
            _ruined = true;
            _active = false;
            _phase = CultistRitualPhase.Ruined;
            SendStateToAll();
            StopLocalCeremonyAudio();
            DestroyLocalFire();
            HUDManager.Instance?.DisplayTip("ESCALATION", "The Congregation: ceremony ruined.", isWarning: false);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Cult] Ceremony ruined: {reason}.");
        }

        private static bool TryDetectPlayer(out PlayerControllerB detected)
        {
            detected = null;
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
                return false;

            float closeRadius = Mathf.Max(0.5f, ContractsBootstrap.CultEscalationCloseDetectionRadius.Value);
            float soundRadius = Mathf.Max(closeRadius, ContractsBootstrap.CultEscalationSoundDetectionRadius.Value);

            foreach (PlayerControllerB player in players)
            {
                if (player == null || !player.isPlayerControlled || player.isPlayerDead || player.isInsideFactory)
                    continue;

                for (int i = 0; i < Cultists.Count; i++)
                {
                    CongregantAI cultist = Cultists[i];
                    if (cultist == null || cultist.isEnemyDead)
                        continue;

                    float distance = Vector3.Distance(cultist.transform.position, player.transform.position);
                    if (distance <= closeRadius)
                    {
                        detected = player;
                        return true;
                    }

                    if (distance <= soundRadius && PlayerIsMakingDetectableSound(player, distance, soundRadius))
                    {
                        detected = player;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool PlayerIsMakingDetectableSound(PlayerControllerB player, float distance, float soundRadius)
        {
            if (player == null)
                return false;

            if (PlayerIsSpeaking(player))
                return true;

            float speed = GetPlayerHorizontalSpeed(player);
            if (speed < 0.55f)
                return false;

            if (player.isCrouching)
                return distance <= Mathf.Min(soundRadius, soundRadius * 0.45f) && speed > 1.25f;

            if (player.isSprinting || speed > 4.8f)
                return true;

            return speed > 1.0f;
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
                _voicePlayerStateField = _voicePlayerStateField ?? typeof(PlayerControllerB).GetField("voicePlayerState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                object state = _voicePlayerStateField?.GetValue(player);
                if (state == null)
                    return false;

                Type type = state.GetType();
                foreach (string memberName in new[] { "IsSpeaking", "isSpeaking", "Speaking", "speaking" })
                {
                    PropertyInfo prop = type.GetProperty(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (prop != null && prop.PropertyType == typeof(bool))
                        return (bool)prop.GetValue(state);

                    FieldInfo field = type.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null && field.FieldType == typeof(bool))
                        return (bool)field.GetValue(state);
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private static PlayerControllerB ResolveDetectedPlayer()
        {
            if (_detectedPlayer != null && _detectedPlayer.isPlayerControlled && !_detectedPlayer.isPlayerDead)
                return _detectedPlayer;

            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            foreach (PlayerControllerB player in players)
            {
                if (player != null && player.actualClientId == _detectedClientId && player.isPlayerControlled && !player.isPlayerDead)
                    return player;
            }

            return players.FirstOrDefault(player => player != null && player.isPlayerControlled && !player.isPlayerDead);
        }

        private static bool TryGetRitualPlacement(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;

            Vector3 ship = StartOfRound.Instance?.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.position
                : Vector3.zero;
            Vector3 main = FindOutsideMainEntrancePosition();

            var candidates = new List<Vector3>();
            GameObject[] nodes = RoundManager.Instance?.outsideAINodes;
            if (nodes == null || nodes.Length == 0)
                nodes = GameObject.FindGameObjectsWithTag("OutsideAINode");
            if (nodes != null)
            {
                foreach (GameObject node in nodes)
                {
                    if (node == null)
                        continue;
                    Vector3 resolved = ResolveNavMeshPosition(node.transform.position, 16f);
                    if (candidates.All(existing => HorizontalDistance(existing, resolved) > 6f))
                        candidates.Add(resolved);
                }
            }

            AddRadialRitualCandidates(candidates, main, ship);

            Vector3 best = Vector3.zero;
            float bestScore = float.MinValue;
            foreach (Vector3 candidate in candidates)
            {
                float shipDistance = HorizontalDistance(candidate, ship);
                float mainDistance = HorizontalDistance(candidate, main);
                if (shipDistance < 28f || mainDistance < 35f || mainDistance > 120f)
                    continue;

                Quaternion candidateRotation = GetRitualRotation(candidate, main, ship);
                if (!HasRitualClearance(candidate, candidateRotation, out string blocker))
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Ritual candidate rejected at {candidate}: {blocker}.");
                    continue;
                }

                float desiredMainDistance = 62f;
                float score = 100f
                    - Mathf.Abs(mainDistance - desiredMainDistance) * 1.5f
                    + Mathf.Min(shipDistance, 90f) * 0.18f
                    + UnityEngine.Random.Range(0f, 12f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            if (best == Vector3.zero)
                return false;

            position = best + Vector3.up * 0.05f;
            rotation = GetRitualRotation(position, main, ship);
            return true;
        }

        private static void AddRadialRitualCandidates(List<Vector3> candidates, Vector3 main, Vector3 ship)
        {
            Vector3 baseDirection = (ship - main).WithCultY(0f);
            if (baseDirection.sqrMagnitude < 4f)
                baseDirection = Vector3.forward;
            baseDirection.Normalize();

            float baseAngle = Mathf.Atan2(baseDirection.z, baseDirection.x);
            foreach (float radius in new[] { 42f, 55f, 68f, 82f })
            {
                for (int i = 0; i < 14; i++)
                {
                    float angle = baseAngle + (i * (360f / 14f) * Mathf.Deg2Rad);
                    Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    Vector3 candidate = ResolveNavMeshPosition(main + offset, 28f);
                    if (candidates.All(existing => HorizontalDistance(existing, candidate) > 7f))
                        candidates.Add(candidate);
                }
            }
        }

        private static bool HasRitualClearance(Vector3 position, Quaternion rotation, out string blocker)
        {
            blocker = "navmesh";
            if (!HasStableRitualFootprint(position, rotation))
                return false;

            Collider[] hits = Physics.OverlapSphere(position + Vector3.up * 1.75f, 6.2f, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider collider in hits)
            {
                if (collider == null || collider.isTrigger || collider is TerrainCollider)
                    continue;
                Bounds bounds = collider.bounds;
                if (bounds.max.y <= position.y + 1.15f)
                    continue;

                string name = FormatColliderName(collider).ToLowerInvariant();
                if (name.Contains("terrain") || name.Contains("ground") || name.Contains("floor"))
                    continue;

                if (ColliderNameContains(name, "tree", "branch", "rock", "wall", "house", "facility", "entrance", "building", "fence", "pipe", "stair", "catwalk"))
                {
                    blocker = FormatColliderName(collider);
                    return false;
                }

                if (bounds.size.y > 2.5f || bounds.size.x > 4.2f || bounds.size.z > 4.2f)
                {
                    blocker = FormatColliderName(collider);
                    return false;
                }
            }

            blocker = "none";
            return true;
        }

        private static bool HasStableRitualFootprint(Vector3 position, Quaternion rotation)
        {
            Vector3[] samples =
            {
                Vector3.zero,
                new Vector3(4f, 0f, 0f),
                new Vector3(-4f, 0f, 0f),
                new Vector3(0f, 0f, 4f),
                new Vector3(0f, 0f, -4f),
                new Vector3(6f, 0f, 5f),
                new Vector3(-6f, 0f, 5f),
                new Vector3(6f, 0f, -5f),
                new Vector3(-6f, 0f, -5f),
            };

            int valid = 0;
            foreach (Vector3 sample in samples)
            {
                Vector3 world = position + rotation * sample;
                if (!NavMesh.SamplePosition(world, out NavMeshHit hit, 4.5f, NavMesh.AllAreas))
                    continue;
                if (Mathf.Abs(hit.position.y - position.y) > 1.8f)
                    continue;
                valid++;
            }

            return valid >= 7;
        }

        private static Vector3[] ResolveCultistSpawnPositions(Vector3 ritualPoint, Quaternion rotation, int count)
        {
            var results = new Vector3[count];
            var used = new List<Vector3>();
            float[] angleOffsets = { 18f, 82f, 146f, 214f, 278f, 334f, 48f, 116f, 244f, 306f };

            for (int i = 0; i < count; i++)
            {
                Vector3 resolved = Vector3.zero;
                bool found = false;
                for (int attempt = 0; attempt < 14 && !found; attempt++)
                {
                    float angle = angleOffsets[i % angleOffsets.Length] + attempt * 19f + UnityEngine.Random.Range(-8f, 8f);
                    float radius = UnityEngine.Random.Range(17f, 30f);
                    Vector3 local = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
                    Vector3 candidate = ritualPoint + rotation * local;
                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                        continue;
                    if (HorizontalDistance(hit.position, ritualPoint) < 12f || HorizontalDistance(hit.position, ritualPoint) > 38f)
                        continue;
                    if (used.Any(existing => HorizontalDistance(existing, hit.position) < 7.5f))
                        continue;

                    resolved = hit.position;
                    found = true;
                }

                if (!found)
                    resolved = ResolveNavMeshPosition(ritualPoint + rotation * (Quaternion.Euler(0f, angleOffsets[i % angleOffsets.Length], 0f) * Vector3.forward * (16f + i)), 16f);

                used.Add(resolved);
                results[i] = resolved;
            }

            return results;
        }

        private static Vector3 GetRitualSpotOffset(Quaternion rotation, int index, int total, CultistRole role)
        {
            float radius = role == CultistRole.White ? 2.35f : 3.65f;
            float angle = total <= 0 ? 0f : (index * 360f / total) + (role == CultistRole.White ? 0f : 18f);
            Vector3 local = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
            return rotation * local;
        }

        private static Quaternion GetRitualRotation(Vector3 position, Vector3 main, Vector3 ship)
        {
            Vector3 look = (main - position).WithCultY(0f);
            if (look.sqrMagnitude < 1f)
                look = (ship - position).WithCultY(0f);
            return look.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                : Quaternion.identity;
        }

        private static Quaternion LookRotationToward(Vector3 from, Vector3 to)
        {
            Vector3 look = (to - from).WithCultY(0f);
            return look.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                : Quaternion.identity;
        }

        private static void CreateLocalFire(Vector3 position)
        {
            if (_localFireObject != null)
                return;

            _localFireObject = new GameObject("TheCongregation_RitualFire_Local");
            _localFireObject.transform.position = position;

            CreateFirePrimitive(
                "RitualFireBase",
                PrimitiveType.Cylinder,
                _localFireObject.transform,
                new Vector3(0f, 0.02f, 0f),
                new Vector3(1.45f, 0.08f, 1.45f),
                new Color(0.08f, 0.055f, 0.035f, 1f));

            GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ember.name = "RitualFireEmbers";
            ember.transform.SetParent(_localFireObject.transform, false);
            ember.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            ember.transform.localScale = new Vector3(1.1f, 0.16f, 1.1f);
            DestroyPrimitiveCollider(ember);
            Renderer renderer = ember.GetComponent<Renderer>();
            if (renderer != null)
            {
                Material material = CreateRuntimeMaterial(new Color(1f, 0.28f, 0.06f, 1f));
                if (material != null)
                    renderer.material = material;
            }

            var flames = new List<Transform>();
            Transform authoredFire = CreateAuthoredRitualFire(_localFireObject.transform);
            if (authoredFire != null)
            {
                foreach (ParticleSystem particleSystem in authoredFire.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (particleSystem == null)
                        continue;
                    flames.Add(particleSystem.transform);
                }
            }
            else
            {
                flames.Add(CreateFirePrimitive("RitualFlame_Amber", PrimitiveType.Capsule, _localFireObject.transform, new Vector3(0f, 0.5f, 0f), new Vector3(0.26f, 0.42f, 0.26f), new Color(1f, 0.47f, 0.06f, 1f)).transform);
                flames.Add(CreateFirePrimitive("RitualFlame_Yellow", PrimitiveType.Capsule, _localFireObject.transform, new Vector3(0.16f, 0.62f, -0.05f), new Vector3(0.18f, 0.5f, 0.18f), new Color(1f, 0.88f, 0.18f, 1f)).transform);
                flames.Add(CreateFirePrimitive("RitualFlame_Red", PrimitiveType.Capsule, _localFireObject.transform, new Vector3(-0.18f, 0.42f, 0.08f), new Vector3(0.22f, 0.34f, 0.22f), new Color(0.95f, 0.12f, 0.02f, 1f)).transform);
                flames.Add(CreateFirePrimitive("RitualFlame_SmallA", PrimitiveType.Capsule, _localFireObject.transform, new Vector3(0.08f, 0.38f, 0.22f), new Vector3(0.13f, 0.28f, 0.13f), new Color(1f, 0.58f, 0.08f, 1f)).transform);
                flames.Add(CreateFirePrimitive("RitualFlame_SmallB", PrimitiveType.Capsule, _localFireObject.transform, new Vector3(-0.08f, 0.34f, -0.2f), new Vector3(0.12f, 0.24f, 0.12f), new Color(1f, 0.76f, 0.12f, 1f)).transform);
            }

            Light light = EnsureRitualFireLight(_localFireObject.transform);

            CultRitualFireFlicker flicker = _localFireObject.AddComponent<CultRitualFireFlicker>();
            flicker.Initialize(light, flames.ToArray());
            EnsureRitualAudioSource();
            UpdateLocalCeremonyAudio();
        }

        private static Transform CreateAuthoredRitualFire(Transform parent)
        {
            GameObject prefab = ContractAssetLoader.CultRitualFirePrefab;
            if (parent == null || prefab == null)
                return null;

            GameObject fire = UnityEngine.Object.Instantiate(prefab, parent);
            fire.name = "RitualFullOpaqueFire";
            fire.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            fire.transform.localRotation = Quaternion.identity;
            fire.transform.localScale = Vector3.one * 2.35f;

            foreach (ParticleSystem particleSystem in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (particleSystem == null)
                    continue;
                var main = particleSystem.main;
                main.loop = true;
                main.playOnAwake = true;
                particleSystem.Play(withChildren: true);
            }

            foreach (Light prefabLight in fire.GetComponentsInChildren<Light>(true))
            {
                if (prefabLight == null)
                    continue;
                prefabLight.enabled = true;
                prefabLight.type = LightType.Point;
                prefabLight.color = new Color(1f, 0.42f, 0.12f, 1f);
                prefabLight.intensity = Mathf.Max(prefabLight.intensity, 1.6f);
                prefabLight.range = Mathf.Max(prefabLight.range, 7f);
            }

            return fire.transform;
        }

        private static Light EnsureRitualFireLight(Transform parent)
        {
            Transform lightTransform = parent != null ? parent.Find("RitualFireLight") : null;
            GameObject lightObject = lightTransform != null ? lightTransform.gameObject : new GameObject("RitualFireLight");
            if (parent != null && lightObject.transform.parent != parent)
                lightObject.transform.SetParent(parent, false);
            lightObject.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            lightObject.transform.localRotation = Quaternion.identity;
            lightObject.transform.localScale = Vector3.one;

            Light light = lightObject.GetComponent<Light>();
            if (light == null)
                light = lightObject.AddComponent<Light>();
            light.enabled = true;
            light.type = LightType.Point;
            light.range = RitualFireLightBaseRange;
            light.intensity = RitualFireLightBaseIntensity;
            light.color = new Color(1f, 0.42f, 0.12f, 1f);
            light.shadows = LightShadows.Soft;
            light.renderMode = LightRenderMode.ForcePixel;
            return light;
        }

        private static void DestroyLocalFire()
        {
            if (_localFireObject == null)
                return;
            StopRitualLoop();
            UnityEngine.Object.Destroy(_localFireObject);
            _localFireObject = null;
            _ritualAudioSource = null;
        }

        private static void UpdateLocalCeremonyAudio()
        {
            UpdateDetectionSuspenseFade();

            if (_active && _ceremonyStarted && _localFireObject == null && _ritualPoint != Vector3.zero)
                CreateLocalFire(_ritualPoint);

            bool shouldPlayRitual = _active
                && _ceremonyStarted
                && IsRitualPhase(_phase)
                && !_complete
                && !_ruined;

            if (shouldPlayRitual)
                PlayRitualLoop();
            else
                StopRitualLoop();
        }

        private static void StopLocalCeremonyAudio()
        {
            StopRitualLoop();
            StopDetectionSuspense();
        }

        private static void EnsureRitualAudioSource()
        {
            if (_localFireObject == null || ContractAssetLoader.CultistRitualLoopClip == null)
                return;

            if (_ritualAudioSource == null)
                _ritualAudioSource = _localFireObject.AddComponent<AudioSource>();

            _ritualAudioSource.clip = ContractAssetLoader.CultistRitualLoopClip;
            _ritualAudioSource.playOnAwake = false;
            _ritualAudioSource.loop = true;
            _ritualAudioSource.spatialBlend = 1f;
            _ritualAudioSource.rolloffMode = AudioRolloffMode.Linear;
            _ritualAudioSource.minDistance = 5f;
            _ritualAudioSource.maxDistance = 70f;
            _ritualAudioSource.volume = RitualLoopVolume;
            _ritualAudioSource.priority = 90;
        }

        private static void PlayRitualLoop()
        {
            EnsureRitualAudioSource();
            if (_ritualAudioSource == null || _ritualAudioSource.isPlaying)
                return;

            _ritualAudioSource.volume = RitualLoopVolume;
            _ritualAudioSource.Play();
        }

        private static void StopRitualLoop()
        {
            if (_ritualAudioSource != null && _ritualAudioSource.isPlaying)
                _ritualAudioSource.Stop();
        }

        private static void PlayDetectionSuspense()
        {
            AudioClip clip = ContractAssetLoader.CultistDetectionSuspenseClip;
            if (clip == null)
                return;

            if (_detectionSuspenseSource == null)
            {
                GameObject obj = new GameObject("TheCongregation_DetectionSuspense_Local");
                UnityEngine.Object.DontDestroyOnLoad(obj);
                _detectionSuspenseSource = obj.AddComponent<AudioSource>();
                _detectionSuspenseSource.playOnAwake = false;
                _detectionSuspenseSource.spatialBlend = 0f;
                _detectionSuspenseSource.rolloffMode = AudioRolloffMode.Linear;
                _detectionSuspenseSource.priority = 64;
            }

            _detectionSuspenseSource.Stop();
            _detectionSuspenseSource.clip = clip;
            _detectionSuspenseSource.loop = clip.length < DetectionSuspenseHoldSeconds;
            _detectionSuspenseSource.volume = DetectionSuspenseVolume;
            _detectionSuspenseSource.Play();
            _detectionSuspenseFadeStartTime = Time.time + DetectionSuspenseHoldSeconds;
            _detectionSuspenseStopTime = _detectionSuspenseFadeStartTime + DetectionSuspenseFadeSeconds;
        }

        private static void UpdateDetectionSuspenseFade()
        {
            if (_detectionSuspenseSource == null || !_detectionSuspenseSource.isPlaying || _detectionSuspenseStopTime <= 0f)
                return;

            if (Time.time < _detectionSuspenseFadeStartTime)
                return;

            float fadeProgress = Mathf.InverseLerp(_detectionSuspenseFadeStartTime, _detectionSuspenseStopTime, Time.time);
            _detectionSuspenseSource.volume = Mathf.Lerp(DetectionSuspenseVolume, 0f, fadeProgress);
            if (Time.time >= _detectionSuspenseStopTime)
                StopDetectionSuspense();
        }

        private static void StopDetectionSuspense()
        {
            if (_detectionSuspenseSource != null)
            {
                _detectionSuspenseSource.Stop();
                _detectionSuspenseSource.clip = null;
                _detectionSuspenseSource.volume = 0f;
            }

            _detectionSuspenseFadeStartTime = 0f;
            _detectionSuspenseStopTime = 0f;
        }

        private static Material CreateRuntimeMaterial(Color color)
        {
            Shader shader = Shader.Find("HDRP/Lit")
                ?? Shader.Find("HDRP/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Sprites/Default");
            if (shader == null)
                return null;

            var material = new Material(shader) { name = "CultRitualFireMaterial" };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            if (material.HasProperty("_EmissiveColor"))
                material.SetColor("_EmissiveColor", color * 1.7f);
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", color * 1.7f);
            material.EnableKeyword("_EMISSION");
            return material;
        }

        private static GameObject CreateFirePrimitive(string name, PrimitiveType primitiveType, Transform parent, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject obj = GameObject.CreatePrimitive(primitiveType);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPosition;
            obj.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            obj.transform.localScale = localScale;
            DestroyPrimitiveCollider(obj);

            Renderer renderer = obj.GetComponent<Renderer>();
            if (renderer != null)
            {
                Material material = CreateRuntimeMaterial(color);
                if (material != null)
                    renderer.material = material;
            }

            return obj;
        }

        private static void DestroyPrimitiveCollider(GameObject obj)
        {
            Collider collider = obj != null ? obj.GetComponent<Collider>() : null;
            if (collider != null)
                UnityEngine.Object.Destroy(collider);
        }

        private sealed class CultRitualFireFlicker : MonoBehaviour
        {
            private Light _light;
            private Transform[] _flames;
            private Vector3[] _baseScales;
            private float _seed;

            internal void Initialize(Light light, Transform[] flames)
            {
                _light = light;
                _flames = flames ?? Array.Empty<Transform>();
                _baseScales = new Vector3[_flames.Length];
                for (int i = 0; i < _flames.Length; i++)
                    _baseScales[i] = _flames[i] != null ? _flames[i].localScale : Vector3.one;
                _seed = UnityEngine.Random.Range(0f, 100f);
            }

            private void Update()
            {
                float time = Time.time + _seed;
                if (_light != null)
                {
                    float noise = Mathf.PerlinNoise(_seed, Time.time * 4.25f);
                    _light.intensity = RitualFireLightBaseIntensity
                        + noise * RitualFireLightFlickerIntensity
                        + Mathf.Sin(time * 8.5f) * 0.45f;
                    _light.range = RitualFireLightBaseRange + noise * RitualFireLightFlickerRange;
                }

                if (_flames == null || _baseScales == null)
                    return;

                for (int i = 0; i < _flames.Length; i++)
                {
                    Transform flame = _flames[i];
                    if (flame == null)
                        continue;

                    float sway = Mathf.Sin(time * (3.7f + i * 0.43f) + i) * 0.06f;
                    float pulse = 0.88f + Mathf.PerlinNoise(_seed + i * 3.1f, Time.time * 5.2f) * 0.3f;
                    flame.localScale = _baseScales[i] * pulse;
                    flame.localRotation = Quaternion.Euler(sway * 18f, time * (34f + i * 7f), -sway * 22f);
                }
            }
        }

        private static void SpawnNetworkObject(GameObject obj)
        {
            if (obj == null || !IsServer())
                return;

            NetworkObject networkObject = obj.GetComponent<NetworkObject>();
            if (networkObject == null || networkObject.IsSpawned)
                return;

            try
            {
                networkObject.Spawn();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Cult] Network spawn failed for {obj.name}: {e.Message}");
            }
        }

        private static void RegisterSpawnedObject(GameObject obj)
        {
            if (obj != null && !SpawnedObjects.Contains(obj))
                SpawnedObjects.Add(obj);
        }

        private static void RegisterSpawnedEnemy(EnemyAI enemy)
        {
            if (enemy == null || RoundManager.Instance == null || RoundManager.Instance.SpawnedEnemies == null)
                return;

            if (!RoundManager.Instance.SpawnedEnemies.Contains(enemy))
                RoundManager.Instance.SpawnedEnemies.Add(enemy);
        }

        /// <summary>Retires one spawned object. A live <see cref="NetworkObject"/> may only be
        /// retired by the server; destroying one on a client desyncs Netcode, and the server's
        /// despawn already removes it there.</summary>
        private static void RetireSpawnedObject(GameObject obj)
        {
            if (obj == null)
                return;

            NetworkObject networkObject = obj.GetComponent<NetworkObject>();
            bool networkOwned = networkObject != null && networkObject.IsSpawned;
            if (networkOwned && !IsServer())
                return;

            try
            {
                if (networkOwned)
                    networkObject.Despawn(destroy: true);
                else
                    UnityEngine.Object.Destroy(obj);
            }
            catch
            {
                UnityEngine.Object.Destroy(obj);
            }
        }

        private static void DespawnSpawnedObjects()
        {
            for (int i = SpawnedObjects.Count - 1; i >= 0; i--)
            {
                GameObject obj = SpawnedObjects[i];
                if (obj == null)
                    continue;

                UnregisterSpawnedEnemy(obj);
                RetireSpawnedObject(obj);
            }

            SpawnedObjects.Clear();
        }

        private static void UnregisterSpawnedEnemy(GameObject obj)
        {
            if (obj == null || RoundManager.Instance == null || RoundManager.Instance.SpawnedEnemies == null)
                return;

            EnemyAI enemy = obj.GetComponent<EnemyAI>() ?? obj.GetComponentInChildren<EnemyAI>();
            if (enemy != null)
                RoundManager.Instance.SpawnedEnemies.Remove(enemy);
        }

        private static void PruneCultists()
        {
            for (int i = Cultists.Count - 1; i >= 0; i--)
            {
                CongregantAI cultist = Cultists[i];
                if (cultist == null)
                {
                    Cultists.RemoveAt(i);
                    continue;
                }
                if (cultist.isEnemyDead)
                    Cultists.RemoveAt(i);
            }
        }

        private static void EnsureNetworkHandlers()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || manager.CustomMessagingManager == null || !manager.IsListening)
                return;

            CustomMessagingManager messaging = manager.CustomMessagingManager;
            if (_networkHandlersRegistered && ReferenceEquals(_registeredMessaging, messaging))
                return;

            if (_networkHandlersRegistered && _registeredMessaging != null)
            {
                try
                {
                    _registeredMessaging.UnregisterNamedMessageHandler(MsgState);
                }
                catch
                {
                }
            }

            try
            {
                messaging.RegisterNamedMessageHandler(MsgState, OnReceiveState);
                _registeredMessaging = messaging;
                _networkHandlersRegistered = true;
                ContractsBootstrap.Log?.LogDebug("[MoonContracts.Cult] Network message handlers registered.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Network handler registration skipped: {e.Message}");
            }
        }

        private static void SendStateToAll()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager?.CustomMessagingManager == null || !manager.IsServer)
                return;

            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteValueSafe(_active);
                writer.WriteValueSafe(_complete);
                writer.WriteValueSafe(_ruined);
                writer.WriteValueSafe(_ceremonyStarted);
                writer.WriteValueSafe(_detectionTriggered);
                writer.WriteValueSafe((int)_phase);
                writer.WriteValueSafe(_cultistsKilled);
                writer.WriteValueSafe(_cultistsTotal);
                writer.WriteValueSafe(_ritualPoint);
                manager.CustomMessagingManager.SendNamedMessageToAll(MsgState, writer);
            }
        }

        private static void OnReceiveState(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId))
                return;

            try
            {
                bool wasActive = _active;
                bool wasCeremonyStarted = _ceremonyStarted;
                CultistRitualPhase previousPhase = _phase;
                reader.ReadValueSafe(out _active);
                reader.ReadValueSafe(out _complete);
                reader.ReadValueSafe(out _ruined);
                reader.ReadValueSafe(out _ceremonyStarted);
                reader.ReadValueSafe(out _detectionTriggered);
                reader.ReadValueSafe(out int phase);
                reader.ReadValueSafe(out _cultistsKilled);
                reader.ReadValueSafe(out _cultistsTotal);
                reader.ReadValueSafe(out _ritualPoint);
                _phase = (CultistRitualPhase)phase;

                if (_active && !wasActive)
                    HUDManager.Instance?.DisplayTip("ESCALATION", "The Congregation: figures are gathering outside.", isWarning: true);
                if (_active && _ceremonyStarted && !wasCeremonyStarted)
                {
                    CreateLocalFire(_ritualPoint);
                    HUDManager.Instance?.DisplayTip("ESCALATION", "The Congregation: the ritual fire has started.", isWarning: true);
                }
                if (_active && _phase == CultistRitualPhase.Stare && previousPhase != CultistRitualPhase.Stare)
                {
                    StopRitualLoop();
                    PlayDetectionSuspense();
                }
                if (!_active)
                    DestroyLocalFire();
                UpdateLocalCeremonyAudio();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Cult] Failed reading state message: {e.Message}");
            }
        }

        private static bool IsRitualPhase(CultistRitualPhase phase)
        {
            return phase == CultistRitualPhase.Phase1Idle
                || phase == CultistRitualPhase.Phase2RedPray
                || phase == CultistRitualPhase.Phase3AllPray;
        }

        private static Vector3 ResolveNavMeshPosition(Vector3 origin, float maxDistance)
        {
            if (NavMesh.SamplePosition(origin, out NavMeshHit hit, maxDistance, NavMesh.AllAreas))
                return hit.position;
            return origin;
        }

        private static Vector3 FindOutsideMainEntrancePosition()
        {
            EntranceTeleport best = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>()
                .Where(entrance => entrance != null)
                .Where(entrance => entrance.entranceId == 0 && entrance.isEntranceToBuilding)
                .OrderBy(entrance => entrance.entranceId)
                .FirstOrDefault();
            if (best != null)
                return best.entrancePoint != null ? best.entrancePoint.position : best.transform.position;

            try
            {
                return RoundManager.FindMainEntrancePosition();
            }
            catch
            {
                return StartOfRound.Instance?.elevatorTransform != null ? StartOfRound.Instance.elevatorTransform.position : Vector3.zero;
            }
        }

        private static bool CanCurrentLevelReceiveEscalation()
        {
            var level = StartOfRound.Instance?.currentLevel;
            if (level == null || !level.spawnEnemiesAndScrap)
                return false;

            string name = level.PlanetName ?? string.Empty;
            return name.IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) < 0
                && name.IndexOf("Company", StringComparison.OrdinalIgnoreCase) < 0
                && name.IndexOf("Shutter", StringComparison.OrdinalIgnoreCase) < 0
                && name.IndexOf("Liquidation", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool IsRoundRuntimeActive()
        {
            var start = StartOfRound.Instance;
            return start != null
                && !start.inShipPhase
                && !start.shipIsLeaving
                && start.shipHasLanded;
        }

        private static bool IsServer()
        {
            return RoundManager.Instance != null && RoundManager.Instance.IsServer;
        }

        private static bool IsServerMessage(ulong senderClientId)
        {
            return senderClientId == NetworkManager.ServerClientId;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static bool ColliderNameContains(string name, params string[] tokens)
        {
            foreach (string token in tokens)
            {
                if (name.Contains(token))
                    return true;
            }
            return false;
        }

        private static string FormatColliderName(Collider collider)
        {
            if (collider == null)
                return "unknown";
            string objectName = collider.gameObject != null ? collider.gameObject.name : collider.name;
            string parentName = collider.transform != null && collider.transform.parent != null ? collider.transform.parent.name : string.Empty;
            return string.IsNullOrWhiteSpace(parentName) ? objectName : $"{parentName}/{objectName}";
        }
    }
}
