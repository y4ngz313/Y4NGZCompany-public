using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Escalations.Congregation;
using Y4NGZCompany.Escalations.Bundy.AI;
namespace Y4NGZCompany.Escalations._Shared
{
    internal enum RuntimeEscalationKind
    {
        Unrolled = 0,
        None = 1,
        Stranger = 2,
        Congregation = 3,
        BlacksiteRetrieval = 4
    }

    internal static class MoonEscalationState
    {
        private const string MsgState = "lgu.contracts.escalation.blacksite.state";
        private const string MsgCrateOpenRequest = "lgu.contracts.escalation.blacksite.crate.request";
        private const string MsgCrateOpened = "lgu.contracts.escalation.blacksite.crate.opened";
        private const string BundyPluginTypeName = "Y4NGZCompany.Bootstrap.BundyPlugin, Y4NGZCompany";
        private const string BundyStandalonePluginTypeName = "Bundy.BundyPlugin, Bundy";
        private const string BundyChainsawEnemyTypeFieldName = "ChainsawEnemyType";
        private const double StrangerSpawnCacheFrameBudgetMilliseconds = 2.0;

        private static readonly List<GameObject> SpawnedObjects = new List<GameObject>();

        /// <summary>Set when the round's reset ran at ship-leave and deliberately left the
        /// escalation's entities standing (#540). Cleared by whichever teardown runs first:
        /// <see cref="CompleteDeferredTeardown"/> at vanilla's end-of-round sweep, or a plain
        /// <see cref="ResetRunState"/> from the end-of-game RPC if the sweep never ran.</summary>
        private static bool _departureTeardownPending;
        private static NetworkManager _registeredNetworkManager;
        private static bool _networkHandlersRegistered;
        private static RuntimeEscalationKind _runtimeEscalation = RuntimeEscalationKind.Unrolled;
        private static bool _scheduled;
        private static bool _rollFailed;
        private static bool _active;
        private static bool _strangerScheduled;
        private static bool _strangerActive;
        private static bool _strangerComplete;
        private static bool _strangerFailed;
        private static float _strangerTriggerTime;
        private static float _strangerActiveStartTime;
        private static EnemyAI _strangerEnemy;
        private static PlayerControllerB _strangerTarget;
        private static Coroutine _strangerSpawnRoutine;
        private static AsyncInstantiateOperation<GameObject> _strangerInstantiateOperation;
        private static bool _strangerSpawnInProgress;
        private static StrangerSpawnPlacementCache _strangerSpawnPlacementCache;
        private static Coroutine _strangerSpawnPlacementCacheRoutine;
        private static bool _strangerBundyPrefabPrewarmed;
        private static bool _landingInProgress;
        private static bool _announcementShown;
        private static bool _complete;
        private static float _triggerTime;
        private static float _landingStartTime;
        private static float _blacksiteActiveStartTime;
        private static int _cratesTotal;
        private static int _cratesOpened;
        private static Vector3 _pendingLandingPosition;
        private static Quaternion _pendingLandingRotation = Quaternion.identity;
        private static Vector3 _pendingOutsideMain;
        private static Vector3 _pendingInsideMain;
        private static Vector3 _pendingInsideFireExit;
        private static Vector3 _pendingOutsideFireExit;
        private static Vector3[] _pendingInteriorClearRoute = Array.Empty<Vector3>();
        private static BlacksiteHelicopterController _blacksiteHelicopter;
        private static BlacksiteRetrievalMissionController _blacksiteMission;
        private static readonly List<BlacksiteSoldierAI> BlacksiteSoldiers = new List<BlacksiteSoldierAI>();
        private static bool _extractionStarted;
        private static float _extractionStartTime;
        private static float _nextExtractionCheckTime;

        internal static bool IsBlacksiteActive =>
            _active || BlacksiteHardDriveObjectiveService.ActiveMission != null;
        internal static bool HasActiveEscalation =>
            _strangerActive || IsBlacksiteActive || CongregationEscalationState.IsActive;
        internal static string ActiveTitle =>
            _strangerActive
                ? "THE STRANGER"
                : IsBlacksiteActive ? "BLACKSITE RETRIEVAL" : CongregationEscalationState.ActiveTitle;

        /// <summary>Resets the run. <paramref name="deferEntityTeardown"/> keeps the escalation's
        /// spawned entities and props alive instead of retiring them here (#540): the ship-leave
        /// reset used to despawn Bundy, the Congregation and the Blacksite squad on the frame the
        /// lever's RPC landed, which is several seconds before vanilla itself clears the moon.
        /// Everything else - flags, timers, pending spawns - still resets immediately, and the
        /// round's outcome has already been captured by the caller either way.</summary>
        internal static void ResetRunState(bool deferEntityTeardown = false)
        {
            CancelStrangerSpawn("run reset");
            StopStrangerSpawnPlacementCache("run reset");
            if (deferEntityTeardown)
            {
                _departureTeardownPending = true;
            }
            else
            {
                _departureTeardownPending = false;
                BlacksiteHardDriveObjectiveService.ResetRunState();
                DespawnSpawnedObjects();
            }
            CongregationEscalationState.ResetRunState(deferEntityTeardown);
            _runtimeEscalation = RuntimeEscalationKind.Unrolled;
            _scheduled = false;
            _rollFailed = false;
            _active = false;
            _strangerScheduled = false;
            _strangerActive = false;
            _strangerComplete = false;
            _strangerFailed = false;
            _strangerTriggerTime = 0f;
            _strangerActiveStartTime = 0f;
            _strangerEnemy = null;
            _strangerTarget = null;
            _strangerSpawnRoutine = null;
            _strangerInstantiateOperation = null;
            _strangerSpawnInProgress = false;
            _strangerSpawnPlacementCache = null;
            _strangerBundyPrefabPrewarmed = false;
            _landingInProgress = false;
            _announcementShown = false;
            _complete = false;
            _triggerTime = 0f;
            _landingStartTime = 0f;
            _blacksiteActiveStartTime = 0f;
            _cratesTotal = 0;
            _cratesOpened = 0;
            _pendingLandingPosition = Vector3.zero;
            _pendingLandingRotation = Quaternion.identity;
            _pendingOutsideMain = Vector3.zero;
            _pendingInsideMain = Vector3.zero;
            _pendingInsideFireExit = Vector3.zero;
            _pendingOutsideFireExit = Vector3.zero;
            _pendingInteriorClearRoute = Array.Empty<Vector3>();
            _blacksiteHelicopter = null;
            _blacksiteMission = null;
            BlacksiteSoldiers.Clear();
            _extractionStarted = false;
            _extractionStartTime = 0f;
            _nextExtractionCheckTime = 0f;
        }

        /// <summary>Retires whatever the ship-leave reset left standing. Called from vanilla's own
        /// end-of-round sweep, so escalation entities live exactly as long as vanilla enemies do.
        /// Idempotent: the sweep already despawned every <c>EnemyAI</c> before this runs, so most of
        /// what remains is null, and only the props vanilla ignores - the Blacksite helicopter, the
        /// mission drive, the ritual fire - are still standing.</summary>
        internal static void CompleteDeferredTeardown(string reason)
        {
            if (!_departureTeardownPending)
                return;

            _departureTeardownPending = false;
            int standing = 0;
            for (int i = 0; i < SpawnedObjects.Count; i++)
            {
                if (SpawnedObjects[i] != null)
                    standing++;
            }

            BlacksiteHardDriveObjectiveService.ResetRunState();
            DespawnSpawnedObjects();
            CongregationEscalationState.CompleteDeferredTeardown(reason);
            BlacksiteMonsterTargeting.Reset();
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Escalation] Deferred departure teardown ran ({reason}); " +
                $"{standing} object(s) still standing when it did.");
        }

        /// <summary>Branch timing for the 2026-07-31 regression hunt. UpdateRuntime has been measured
        /// at 120.51ms in a single call (20:52:59, inside a 170ms hitch) and at 77.41ms in the 11:59
        /// session, but the method total cannot say which branch owns it. The steady-state path is
        /// cheap; the cost is almost certainly one of the one-shot roll/schedule/start branches, all of
        /// which spawn or instantiate. Name it before amortizing it - guessing has a poor record on this
        /// investigation (y4ngz313/Y4NGZCompany#198).
        ///
        /// Cost of the instrumentation: one QPC read per branch taken, and a write into preallocated
        /// arrays. Nothing allocates unless a call actually breaches the threshold.</summary>
        private const double SlowUpdateRuntimeThresholdMilliseconds = 25.0;
        private const int MaxTimedRuntimeSteps = 10;
        private static readonly string[] _runtimeStepNames = new string[MaxTimedRuntimeSteps];
        private static readonly double[] _runtimeStepMilliseconds = new double[MaxTimedRuntimeSteps];
        private static int _runtimeStepCount;

        internal static void UpdateRuntime()
        {
            _runtimeStepCount = 0;
            long passStart = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                UpdateRuntimeCore();
            }
            finally
            {
                ReportSlowUpdateRuntime(ElapsedMilliseconds(passStart));
            }
        }

        private static void UpdateRuntimeCore()
        {
            long stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            EnsureNetworkHandlers();
            RecordRuntimeStep("EnsureNetworkHandlers", stepStart);

            stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            CongregationEscalationState.UpdateRuntime(canSchedule: false);
            RecordRuntimeStep("Congregation.UpdateRuntime(idle)", stepStart);

            if (!IsRoundRuntimeActive())
                return;

            if (!IsServer())
                return;

            stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateStrangerReference();
            RecordRuntimeStep("UpdateStrangerReference", stepStart);

            if (_runtimeEscalation == RuntimeEscalationKind.Unrolled)
            {
                stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                RollRuntimeEscalation();
                RecordRuntimeStep("RollRuntimeEscalation", stepStart);
            }

            switch (_runtimeEscalation)
            {
                case RuntimeEscalationKind.None:
                    return;
                case RuntimeEscalationKind.Stranger:
                    stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    UpdateStrangerEscalation();
                    RecordRuntimeStep("UpdateStrangerEscalation", stepStart);
                    return;
                case RuntimeEscalationKind.Congregation:
                    if (!CongregationEscalationState.IsActiveOrScheduled && !CongregationEscalationState.HasRolledOrActive)
                    {
                        stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                        CongregationEscalationState.ScheduleRuntimeSelection();
                        RecordRuntimeStep("Congregation.ScheduleRuntimeSelection", stepStart);
                    }

                    stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    CongregationEscalationState.UpdateRuntime(canSchedule: true);
                    RecordRuntimeStep("Congregation.UpdateRuntime(schedule)", stepStart);
                    return;
                case RuntimeEscalationKind.BlacksiteRetrieval:
                    stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    UpdateBlacksiteRetrievalEscalation();
                    RecordRuntimeStep("UpdateBlacksiteRetrievalEscalation", stepStart);
                    return;
                default:
                    return;
            }
        }

        private static double ElapsedMilliseconds(long startTicks)
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0
                   / System.Diagnostics.Stopwatch.Frequency;
        }

        private static void RecordRuntimeStep(string stepName, long startTicks)
        {
            if (_runtimeStepCount >= MaxTimedRuntimeSteps)
                return;

            _runtimeStepNames[_runtimeStepCount] = stepName;
            _runtimeStepMilliseconds[_runtimeStepCount] = ElapsedMilliseconds(startTicks);
            _runtimeStepCount++;
        }

        /// <summary>Warning level on purpose: Info is filtered off disk in the diagnostic profiles
        /// that read these logs. Unthrottled because a call this far above budget is rare, and the
        /// CCTV harness already proved that throttling the report loses the one pass worth reading.</summary>
        private static void ReportSlowUpdateRuntime(double passMilliseconds)
        {
            if (passMilliseconds < SlowUpdateRuntimeThresholdMilliseconds)
                return;

            double attributed = 0.0;
            var line = new System.Text.StringBuilder(256);
            line.Append("[MoonContracts.Timing] Slow MoonEscalationState.UpdateRuntime ");
            line.Append(passMilliseconds.ToString("0.00"));
            line.Append("ms (escalation=");
            line.Append(_runtimeEscalation);
            line.Append("):");
            for (int i = 0; i < _runtimeStepCount; i++)
            {
                attributed += _runtimeStepMilliseconds[i];
                if (_runtimeStepMilliseconds[i] < 0.5)
                    continue;
                line.Append(' ');
                line.Append(_runtimeStepNames[i]);
                line.Append('=');
                line.Append(_runtimeStepMilliseconds[i].ToString("0.00"));
                line.Append("ms");
            }

            double unattributed = passMilliseconds - attributed;
            if (unattributed >= 0.5)
            {
                line.Append(" unattributed=");
                line.Append(unattributed.ToString("0.00"));
                line.Append("ms");
            }

            ContractsBootstrap.Log?.LogWarning(line.ToString());
        }

        private static void UpdateBlacksiteRetrievalEscalation()
        {
            if (!ContractsBootstrap.BlacksiteRetrievalEnabled.Value)
                return;

            if (_landingInProgress)
            {
                if (Time.time - _landingStartTime >= 90f)
                    AbortBlacksiteLanding("helicopter landing timed out");
                return;
            }

            if (_active)
            {
                UpdateBlacksiteExtraction();
                return;
            }

            if (_complete)
                return;

            if (_rollFailed)
                return;

            if (_active)
                return;

            if (!_scheduled)
                ScheduleBlacksiteRetrieval(skipChance: true);

            if (_scheduled && Time.time >= _triggerTime)
                TryStartBlacksiteRetrieval();
        }

        internal static List<MoonContractObjective> GetActiveObjectives()
        {
            if (_strangerActive)
            {
                return new List<MoonContractObjective>
                {
                    new MoonContractObjective(
                        "HUNT ACTIVE · EVADE UNTIL IT ENDS",
                        _strangerComplete ? 1 : 0,
                        1,
                        kind: MoonContractObjectiveKind.Status,
                        key: "stranger.hunt",
                        lethal: true)
                };
            }

            BlacksiteRetrievalMissionController mission =
                BlacksiteHardDriveObjectiveService.ActiveMission;
            if (mission != null)
                return new List<MoonContractObjective> { mission.BuildObjective() };

            if (!_active)
                return CongregationEscalationState.GetActiveObjectives();

            return new List<MoonContractObjective>
            {
                new MoonContractObjective("Locate the blacksite hard drive", 0, 1, key: "blacksite.locate")
            };
        }

        private static void RollRuntimeEscalation()
        {
            if (!CanCurrentLevelReceiveEscalation())
            {
                _runtimeEscalation = RuntimeEscalationKind.None;
                ContractsBootstrap.Log?.LogDebug("[MoonContracts.Escalation] Runtime escalation skipped; current moon is not eligible.");
                SendStateToAll();
                return;
            }

            MoonContractType currentContract = MoonContractState.GetCurrentContract();
            bool blacksiteContractEligible =
                BlacksiteRetrievalRules.IsContractEligible(currentContract);

            if (ContractsBootstrap.StrangerEscalationEnabled.Value && ContractsBootstrap.StrangerEscalationForce.Value)
            {
                SelectRuntimeEscalation(RuntimeEscalationKind.Stranger, "forced");
                return;
            }

            if (ContractsBootstrap.CultEscalationEnabled.Value && ContractsBootstrap.CultEscalationForce.Value)
            {
                SelectRuntimeEscalation(RuntimeEscalationKind.Congregation, "forced");
                return;
            }

            if (ContractsBootstrap.BlacksiteRetrievalEnabled.Value
                && ContractsBootstrap.BlacksiteRetrievalForce.Value
                && blacksiteContractEligible)
            {
                SelectRuntimeEscalation(RuntimeEscalationKind.BlacksiteRetrieval, "forced");
                return;
            }

            if (ContractsBootstrap.BlacksiteRetrievalEnabled.Value && !blacksiteContractEligible)
            {
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Selection gate rejected contract {currentContract}; " +
                    $"force={ContractsBootstrap.BlacksiteRetrievalForce.Value}, weight=0.");
            }

            float noneWeight = Mathf.Clamp01(ContractsBootstrap.EscalationNoneChance.Value);
            float strangerWeight = ContractsBootstrap.StrangerEscalationEnabled.Value ? Mathf.Clamp01(ContractsBootstrap.StrangerEscalationChance.Value) : 0f;
            float congregationWeight = ContractsBootstrap.CultEscalationEnabled.Value ? Mathf.Clamp01(ContractsBootstrap.CultEscalationChance.Value) : 0f;
            float blacksiteWeight = ContractsBootstrap.BlacksiteRetrievalEnabled.Value && blacksiteContractEligible
                ? Mathf.Clamp01(ContractsBootstrap.BlacksiteRetrievalChance.Value)
                : 0f;
            float totalWeight = noneWeight + strangerWeight + congregationWeight + blacksiteWeight;
            if (totalWeight <= 0f)
            {
                SelectRuntimeEscalation(RuntimeEscalationKind.None, "all weights zero");
                return;
            }

            float originalRoll = UnityEngine.Random.value * totalWeight;
            float roll = originalRoll;
            if (roll < noneWeight)
            {
                SelectRuntimeEscalation(RuntimeEscalationKind.None, $"roll={originalRoll:0.000}/{totalWeight:0.000}");
                return;
            }

            roll -= noneWeight;
            if (roll < strangerWeight)
            {
                SelectRuntimeEscalation(RuntimeEscalationKind.Stranger, $"roll={originalRoll:0.000}/{totalWeight:0.000}");
                return;
            }

            roll -= strangerWeight;
            if (roll < congregationWeight)
            {
                SelectRuntimeEscalation(RuntimeEscalationKind.Congregation, $"roll={originalRoll:0.000}/{totalWeight:0.000}");
                return;
            }

            if (blacksiteWeight > 0f)
                SelectRuntimeEscalation(RuntimeEscalationKind.BlacksiteRetrieval, $"roll={originalRoll:0.000}/{totalWeight:0.000}");
            else
                SelectRuntimeEscalation(RuntimeEscalationKind.None, "Blacksite contract gate");
        }

        private static void SelectRuntimeEscalation(RuntimeEscalationKind kind, string reason)
        {
            _runtimeEscalation = kind;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Escalation] Runtime escalation selected: {FormatRuntimeEscalation(kind)} ({reason}).");
            SendStateToAll();
        }

        private static string FormatRuntimeEscalation(RuntimeEscalationKind kind)
        {
            switch (kind)
            {
                case RuntimeEscalationKind.None:
                    return "none";
                case RuntimeEscalationKind.Stranger:
                    return "The Stranger";
                case RuntimeEscalationKind.Congregation:
                    return "The Congregation";
                case RuntimeEscalationKind.BlacksiteRetrieval:
                    return "Blacksite Retrieval";
                default:
                    return "unrolled";
            }
        }

        private static void UpdateStrangerEscalation()
        {
            if (_strangerFailed || _strangerComplete)
                return;

            UpdateStrangerReference();
            if (_strangerActive)
            {
                UpdateStrangerTargetSnapshot();
                return;
            }

            if (_strangerSpawnInProgress)
                return;

            if (!_strangerScheduled)
                ScheduleStrangerEscalation();

            if (_strangerScheduled && Time.time >= _strangerTriggerTime)
                BeginStrangerEscalationSpawn();
        }

        private static void ScheduleStrangerEscalation()
        {
            if (!ContractsBootstrap.StrangerEscalationEnabled.Value || !CanCurrentLevelReceiveEscalation())
            {
                _strangerFailed = true;
                return;
            }

            float minDelay = Mathf.Max(10f, ContractsBootstrap.StrangerEscalationMinDelaySeconds.Value);
            float maxDelay = Mathf.Max(minDelay, ContractsBootstrap.StrangerEscalationMaxDelaySeconds.Value);
            float delay = ContractsBootstrap.StrangerEscalationForce.Value
                ? Mathf.Clamp(minDelay, 10f, maxDelay)
                : UnityEngine.Random.Range(minDelay, maxDelay);
            _strangerTriggerTime = Time.time + delay;
            _strangerScheduled = true;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Stranger] The Stranger scheduled in {Mathf.Max(0f, _strangerTriggerTime - Time.time):0}s.");
            BeginStrangerSpawnPlacementCache();
            BeginStrangerBundyPrewarm();
        }

        private static void BeginStrangerEscalationSpawn()
        {
            _strangerScheduled = false;
            MonoBehaviour runner = StartOfRound.Instance;
            if (runner == null)
            {
                FailStrangerSpawn("[MoonContracts.Stranger] The Stranger skipped because no round coroutine runner was available.");
                return;
            }

            _strangerSpawnInProgress = true;
            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts.Timing] Stranger spawn pipeline started: placement selection is capped at " +
                $"{StrangerSpawnCacheFrameBudgetMilliseconds:0.00}ms/frame and the Bundy prefab will use InstantiateAsync before NGO spawn.");
            try
            {
                _strangerSpawnRoutine = runner.StartCoroutine(StrangerEscalationSpawnCoroutine());
            }
            catch (Exception ex)
            {
                _strangerSpawnRoutine = null;
                _strangerSpawnInProgress = false;
                FailStrangerSpawn($"[MoonContracts.Stranger] Could not start the budgeted Stranger spawn pipeline: {ex.Message}");
            }
        }

        private static IEnumerator StrangerEscalationSpawnCoroutine()
        {
            IEnumerator routine = RunStrangerEscalationSpawnRoutine();
            while (true)
            {
                bool moved;
                object current = null;
                try
                {
                    moved = routine.MoveNext();
                    if (moved)
                        current = routine.Current;
                }
                catch (Exception ex)
                {
                    CleanupPendingStrangerInstantiateResults();
                    FailStrangerSpawn($"[MoonContracts.Stranger] Budgeted Stranger spawn pipeline failed: {ex.GetBaseException().Message}");
                    break;
                }

                if (!moved)
                    break;

                yield return current;
            }

            _strangerInstantiateOperation = null;
            _strangerSpawnRoutine = null;
            _strangerSpawnInProgress = false;
        }

        private static IEnumerator RunStrangerEscalationSpawnRoutine()
        {
            // StartCoroutine advances an iterator immediately through its first yield. Deferring the
            // first real step keeps the trigger frame's instrumented UpdateRuntime call lightweight.
            yield return null;

            var total = System.Diagnostics.Stopwatch.StartNew();
            var placementPerf = new StrangerSpawnPerfContext { Source = "cache-budgeted" };
            int cacheWaitFrames = 0;

            if (!TryGetBundyStrangerEnemyType(out EnemyType bundyEnemyType, out string bundyLabel, out string reason))
            {
                FailStrangerSpawn($"[MoonContracts.Stranger] The Stranger skipped: {reason}");
                yield break;
            }

            if (!_strangerBundyPrefabPrewarmed)
                PrewarmStrangerBundyPrefab(bundyEnemyType.enemyPrefab);

            while (_strangerSpawnPlacementCacheRoutine != null)
            {
                cacheWaitFrames++;
                yield return null;
            }

            StrangerSpawnPlacementCache cache = _strangerSpawnPlacementCache;
            if (cache == null || !cache.Complete || cache.Candidates.Count == 0)
            {
                BeginStrangerSpawnPlacementCache();
                while (_strangerSpawnPlacementCacheRoutine != null)
                {
                    cacheWaitFrames++;
                    yield return null;
                }
                cache = _strangerSpawnPlacementCache;
            }

            if (cache == null || !cache.Complete || cache.Candidates.Count == 0)
            {
                FailStrangerSpawn("[MoonContracts.Stranger] Could not build an outside fire-exit placement cache; escalation skipped.");
                yield break;
            }

            var selection = new StrangerSpawnSelection();
            IEnumerator selectionRoutine = TrySelectStrangerSpawnPlacementBudgeted(cache, selection, placementPerf);
            while (selectionRoutine.MoveNext())
                yield return selectionRoutine.Current;

            if (!selection.Succeeded)
            {
                FailStrangerSpawn("[MoonContracts.Stranger] Could not find an outside fire-exit spawn away from the ship; escalation skipped.");
                yield break;
            }

            Vector3 position = selection.Position;
            Quaternion rotation = selection.Rotation;
            RoundManager round = RoundManager.Instance;
            if (round == null || !round.IsServer)
            {
                FailStrangerSpawn("[MoonContracts.Stranger] The Stranger skipped because the server round ended before async spawn.");
                yield break;
            }

            bool synchronousFallback = false;
            int asyncFrames = 0;
            double instantiateKickoffMs = 0d;
            var instantiateWall = System.Diagnostics.Stopwatch.StartNew();
            GameObject obj = null;
            try
            {
                long kickoffStart = System.Diagnostics.Stopwatch.GetTimestamp();
                _strangerInstantiateOperation = UnityEngine.Object.InstantiateAsync(
                    bundyEnemyType.enemyPrefab,
                    position,
                    rotation);
                instantiateKickoffMs = ElapsedMilliseconds(kickoffStart);
            }
            catch (Exception ex)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Timing] Stranger InstantiateAsync could not start; using the original synchronous fallback: " +
                    $"{ex.GetBaseException().Message}");
            }

            if (_strangerInstantiateOperation != null)
            {
                while (!_strangerInstantiateOperation.isDone)
                {
                    asyncFrames++;
                    yield return null;
                }

                try
                {
                    GameObject[] results = _strangerInstantiateOperation.Result;
                    if (results != null && results.Length > 0)
                        obj = results[0];
                }
                catch (Exception ex)
                {
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts.Timing] Stranger InstantiateAsync completed without a usable result; " +
                        $"using the original synchronous fallback: {ex.GetBaseException().Message}");
                }
                finally
                {
                    _strangerInstantiateOperation = null;
                }
            }

            if (obj == null)
            {
                synchronousFallback = true;
                long fallbackStart = System.Diagnostics.Stopwatch.GetTimestamp();
                Exception fallbackFailure = null;
                try
                {
                    obj = UnityEngine.Object.Instantiate(bundyEnemyType.enemyPrefab, position, rotation);
                }
                catch (Exception ex)
                {
                    fallbackFailure = ex;
                }
                if (fallbackFailure != null)
                {
                    FailStrangerSpawn(
                        $"[MoonContracts.Stranger] Bundy prefab instantiation failed: " +
                        $"{fallbackFailure.GetBaseException().Message}");
                    yield break;
                }
                instantiateKickoffMs += ElapsedMilliseconds(fallbackStart);
            }
            double instantiateWallMs = instantiateWall.Elapsed.TotalMilliseconds;

            NetworkObject networkObject = obj != null
                ? obj.GetComponent<NetworkObject>() ?? obj.GetComponentInChildren<NetworkObject>(true)
                : null;
            EnemyAI enemy = obj != null
                ? obj.GetComponent<EnemyAI>() ?? obj.GetComponentInChildren<EnemyAI>(true)
                : null;
            if (networkObject == null || enemy == null)
            {
                CleanupStrangerClone(obj, networkObject, enemy);
                FailStrangerSpawn("[MoonContracts.Stranger] Bundy async spawn returned no NetworkObject or EnemyAI; escalation skipped.");
                yield break;
            }

            double networkSpawnMs = 0d;
            double setupMs = 0d;
            Exception spawnFailure = null;
            try
            {
                long networkStart = System.Diagnostics.Stopwatch.GetTimestamp();
                networkObject.Spawn(destroyWithScene: true);
                RegisterSpawnedObject(obj);
                RegisterSpawnedEnemy(enemy);
                networkSpawnMs = ElapsedMilliseconds(networkStart);

                long setupStart = System.Diagnostics.Stopwatch.GetTimestamp();
                // Every other Y4NGZ enemy spawn routes through this helper; the Stranger did not, so a
                // placement that landed off the baked exterior mesh left the agent unplaced and Unity
                // logged "Failed to create agent because it is not close enough to the NavMesh".
                ContractAssetLoader.TryActivateAgentOnNavMesh(obj, 6f);

                obj.name = string.Equals(bundyLabel, "Chainsaw Bundy", StringComparison.OrdinalIgnoreCase)
                    ? "TheStranger_ChainsawBundy"
                    : "TheStranger_Bundy";
                enemy.enemyType = bundyEnemyType;
                enemy.isOutside = true;
                _strangerEnemy = enemy;
                _strangerActive = true;
                _strangerActiveStartTime = Time.time;
                _strangerComplete = false;
                _strangerTarget = SelectStrangerTarget();
                ActivateStrangerBundyTargeting(enemy, _strangerTarget);
                SendStateToAll();
                HUDManager.Instance?.DisplayTip("ESCALATION", "The Stranger: survive.", isWarning: true);
                setupMs = ElapsedMilliseconds(setupStart);
            }
            catch (Exception ex)
            {
                spawnFailure = ex;
            }
            if (spawnFailure != null)
            {
                CleanupStrangerClone(obj, networkObject, enemy);
                FailStrangerSpawn(
                    $"[MoonContracts.Stranger] Bundy network spawn or setup failed: " +
                    $"{spawnFailure.GetBaseException().Message}");
                yield break;
            }

            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts.Timing] Stranger spawn pipeline completed: placementCpu={placementPerf.SelectionCpuMilliseconds:0.00}ms " +
                $"placementFrames={placementPerf.SelectionFrames} cacheWaitFrames={cacheWaitFrames} source={placementPerf.Source} " +
                $"navSamples={placementPerf.NavMeshSamples} clearanceChecks={placementPerf.ClearanceChecks} " +
                $"candidates={placementPerf.CandidatesEvaluated}/{placementPerf.CandidatesTotal} " +
                $"instantiate={(synchronousFallback ? "sync-fallback" : "async")} kickoffCpu={instantiateKickoffMs:0.00}ms " +
                $"asyncFrames={asyncFrames} instantiateWall={instantiateWallMs:0.00}ms networkSpawn={networkSpawnMs:0.00}ms " +
                $"setup={setupMs:0.00}ms totalWall={total.Elapsed.TotalMilliseconds:0.00}ms.");
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Stranger] The Stranger spawned {bundyLabel} at {position}; fire exit nearby.");
        }

        private static void FailStrangerSpawn(string message)
        {
            _strangerFailed = true;
            ContractsBootstrap.Log?.LogWarning(message);
            SendStateToAll();
        }

        private static void CancelStrangerSpawn(string reason)
        {
            bool hadWork = _strangerSpawnInProgress ||
                _strangerSpawnRoutine != null ||
                _strangerInstantiateOperation != null;
            if (!hadWork)
                return;

            MonoBehaviour runner = StartOfRound.Instance;
            if (_strangerSpawnRoutine != null && runner != null)
            {
                try
                {
                    runner.StopCoroutine(_strangerSpawnRoutine);
                }
                catch
                {
                    // The StartOfRound host can already be tearing down during reset.
                }
            }

            if (_strangerInstantiateOperation != null)
            {
                try
                {
                    if (!_strangerInstantiateOperation.isDone)
                        _strangerInstantiateOperation.Cancel();
                }
                catch (Exception ex)
                {
                    ContractsBootstrap.Log?.LogDebug(
                        $"[MoonContracts.Stranger] Async instantiate cancellation during {reason} reported: {ex.Message}");
                }
            }

            CleanupPendingStrangerInstantiateResults();
            _strangerInstantiateOperation = null;
            _strangerSpawnRoutine = null;
            _strangerSpawnInProgress = false;
            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts.Timing] Stranger async spawn pipeline cancelled during {reason}; " +
                "cancellation was requested and any completed pending clones were cleaned up.");
        }

        private static void CleanupPendingStrangerInstantiateResults()
        {
            AsyncInstantiateOperation<GameObject> operation = _strangerInstantiateOperation;
            if (operation == null)
                return;

            try
            {
                if (!operation.isDone)
                    return;

                GameObject[] results = operation.Result;
                if (results == null)
                    return;

                for (int i = 0; i < results.Length; i++)
                {
                    GameObject obj = results[i];
                    if (obj == null)
                        continue;
                    NetworkObject networkObject = obj.GetComponent<NetworkObject>()
                        ?? obj.GetComponentInChildren<NetworkObject>(true);
                    EnemyAI enemy = obj.GetComponent<EnemyAI>()
                        ?? obj.GetComponentInChildren<EnemyAI>(true);
                    CleanupStrangerClone(obj, networkObject, enemy);
                }
            }
            catch
            {
                // A cancelled native async operation may not expose a Result array.
            }
        }

        private static void CleanupStrangerClone(GameObject obj, NetworkObject networkObject, EnemyAI enemy)
        {
            if (obj == null)
                return;

            SpawnedObjects.Remove(obj);
            if (enemy != null && RoundManager.Instance?.SpawnedEnemies != null)
                RoundManager.Instance.SpawnedEnemies.Remove(enemy);

            try
            {
                if (networkObject != null && networkObject.IsSpawned && IsServer())
                    networkObject.Despawn(destroy: true);
                else
                    UnityEngine.Object.Destroy(obj);
            }
            catch
            {
                UnityEngine.Object.Destroy(obj);
            }
        }

        private static void ActivateStrangerBundyTargeting(EnemyAI enemy, PlayerControllerB target)
        {
            if (enemy == null)
                return;

#if LGUCONTRACTHUD_STANDALONE
            if (!TryResolveStrangerBundyMethod(
                    enemy,
                    "ActivateStrangerTargeting",
                    out _,
                    out _))
#else
            if (!TryGetStrangerBundy(enemy, out BundyAIBase bundy))
#endif
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Stranger] Spawned Stranger enemy does not expose BundyAIBase; perception integration disabled.");
                return;
            }

            if (!IsLivingStrangerTarget(target))
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Stranger] No living target available for initial Stranger assignment.");
                return;
            }

#if LGUCONTRACTHUD_STANDALONE
            if (!TryInvokeStrangerBundy(
                    enemy,
                    "ActivateStrangerTargeting",
                    target,
                    target.transform.position,
                    Time.time))
            {
                return;
            }
            TryInvokeStrangerBundy(enemy, "UpdateStrangerPerceptionEscalation", 0f);
#else
            bundy.ActivateStrangerTargeting(target, target.transform.position, Time.time);
            bundy.UpdateStrangerPerceptionEscalation(0f);
#endif
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Stranger] Targeting {target.playerUsername}; exact position updates now require Bundy sight or hearing.");
        }

        private static void UpdateStrangerTargetSnapshot()
        {
            if (!_strangerActive || _strangerEnemy == null)
                return;

            bool targetChanged = false;
            if (!IsLivingStrangerTarget(_strangerTarget))
            {
                _strangerTarget = SelectStrangerTarget();
                targetChanged = true;
            }

            if (!IsLivingStrangerTarget(_strangerTarget))
                return;

#if LGUCONTRACTHUD_STANDALONE
            if (!TryInvokeStrangerBundy(
                    _strangerEnemy,
                    "UpdateStrangerPerceptionEscalation",
                    Mathf.Max(0f, Time.time - _strangerActiveStartTime)))
            {
                return;
            }
#else
            if (!TryGetStrangerBundy(_strangerEnemy, out BundyAIBase bundy))
                return;

            bundy.UpdateStrangerPerceptionEscalation(
                Mathf.Max(0f, Time.time - _strangerActiveStartTime));
#endif
            if (!targetChanged)
                return;

#if LGUCONTRACTHUD_STANDALONE
            TryInvokeStrangerBundy(
                _strangerEnemy,
                "UpdateStrangerTargetSnapshot",
                _strangerTarget,
                _strangerTarget.transform.position,
                Time.time);
#else
            bundy.UpdateStrangerTargetSnapshot(_strangerTarget, _strangerTarget.transform.position, Time.time);
#endif
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Stranger] Primary target changed after the prior target became unavailable: " +
                $"{_strangerTarget.playerUsername}.");
        }

#if LGUCONTRACTHUD_STANDALONE
        private static bool TryInvokeStrangerBundy(EnemyAI enemy, string methodName, params object[] arguments)
        {
            if (!TryResolveStrangerBundyMethod(enemy, methodName, out object target, out MethodInfo method))
                return false;

            try
            {
                method.Invoke(target, arguments);
                return true;
            }
            catch (Exception ex)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Stranger] Standalone Bundy bridge failed invoking {methodName}: {ex.GetBaseException().Message}");
                return false;
            }
        }

        private static bool TryResolveStrangerBundyMethod(
            EnemyAI enemy,
            string methodName,
            out object target,
            out MethodInfo method)
        {
            target = null;
            method = null;
            if (enemy == null || string.IsNullOrWhiteSpace(methodName))
                return false;

            target = enemy;
            method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (method == null)
            {
                MonoBehaviour[] components = enemy.gameObject != null
                    ? enemy.gameObject.GetComponentsInChildren<MonoBehaviour>(true)
                    : Array.Empty<MonoBehaviour>();
                for (int i = 0; i < components.Length; i++)
                {
                    MonoBehaviour component = components[i];
                    if (component == null)
                        continue;

                    MethodInfo candidate = component.GetType().GetMethod(
                        methodName,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (candidate == null)
                        continue;

                    target = component;
                    method = candidate;
                    break;
                }
            }

            if (method == null)
                return false;

            return true;
        }
#else
        private static bool TryGetStrangerBundy(EnemyAI enemy, out BundyAIBase bundy)
        {
            bundy = enemy as BundyAIBase;
            if (bundy != null)
            {
                return true;
            }

            GameObject root = enemy != null ? enemy.gameObject : null;
            bundy = root != null
                ? root.GetComponent<BundyAIBase>() ?? root.GetComponentInChildren<BundyAIBase>(true)
                : null;
            return bundy != null;
        }

        /// <summary>
        /// Resolves the live Stranger Bundy for world-event hooks (e.g. the teleporter reveal patch).
        /// Returns false whenever no Stranger escalation is active.
        /// </summary>
        internal static bool TryGetActiveStrangerBundy(out BundyAIBase bundy)
        {
            bundy = null;
            return _strangerActive &&
                _strangerEnemy != null &&
                TryGetStrangerBundy(_strangerEnemy, out bundy);
        }
#endif

        private static PlayerControllerB SelectStrangerTarget()
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
                return null;

            var candidates = new List<PlayerControllerB>();
            foreach (PlayerControllerB player in players)
            {
                if (IsLivingStrangerTarget(player))
                    candidates.Add(player);
            }

            if (candidates.Count == 0)
                return null;

            return candidates[UnityEngine.Random.Range(0, candidates.Count)];
        }

        private static bool IsLivingStrangerTarget(PlayerControllerB player)
        {
            return player != null &&
                player.isPlayerControlled &&
                !player.isPlayerDead &&
                player.gameObject != null &&
                player.gameObject.activeInHierarchy;
        }

        private static bool TryGetBundyStrangerEnemyType(out EnemyType enemyType, out string selectedLabel, out string reason)
        {
            enemyType = null;
            selectedLabel = "Chainsaw Bundy";
            reason = string.Empty;

            Type pluginType = Type.GetType(BundyPluginTypeName, throwOnError: false)
                ?? Type.GetType(BundyStandalonePluginTypeName, throwOnError: false);
            if (pluginType == null)
            {
                reason = "Bundy plugin type was not found. Is the Bundy plugin loaded?";
                return false;
            }

            if (TryReadBundyEnemyType(pluginType, BundyChainsawEnemyTypeFieldName, out enemyType))
            {
                selectedLabel = "Chainsaw Bundy";
                return true;
            }

            reason = "Bundy ChainsawEnemyType is not registered yet; The Stranger is chainsaw-only and will not fall back to standard Bundy.";
            return false;
        }

        private static bool TryReadBundyEnemyType(Type pluginType, string fieldName, out EnemyType enemyType)
        {
            enemyType = null;
            FieldInfo field = pluginType?.GetField(
                fieldName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null)
                return false;

            enemyType = field.GetValue(null) as EnemyType;
            if (enemyType == null || enemyType.enemyPrefab == null)
            {
                enemyType = null;
                return false;
            }

            return true;
        }

        private static void BeginStrangerBundyPrewarm()
        {
            if (_strangerBundyPrefabPrewarmed)
                return;

            if (!TryGetBundyStrangerEnemyType(out EnemyType enemyType, out _, out _))
                return;

            PrewarmStrangerBundyPrefab(enemyType.enemyPrefab);
        }

        private static void PrewarmStrangerBundyPrefab(GameObject prefab)
        {
            if (_strangerBundyPrefabPrewarmed || prefab == null)
                return;

            var perf = System.Diagnostics.Stopwatch.StartNew();
            int renderers = 0;
            int materials = 0;
            int meshes = 0;

            try
            {
                Renderer[] prefabRenderers = prefab.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer renderer in prefabRenderers)
                {
                    if (renderer == null)
                        continue;

                    renderers++;
                    Material[] sharedMaterials = renderer.sharedMaterials;
                    if (sharedMaterials != null)
                    {
                        materials += sharedMaterials.Length;
                        foreach (Material material in sharedMaterials)
                        {
                            if (material?.shader != null)
                                _ = material.shader.isSupported;
                        }
                    }

                    if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                    {
                        meshes++;
                        _ = skinned.sharedMesh.vertexCount;
                    }
                    else
                    {
                        MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
                        if (meshFilter?.sharedMesh != null)
                        {
                            meshes++;
                            _ = meshFilter.sharedMesh.vertexCount;
                        }
                    }
                }

                _strangerBundyPrefabPrewarmed = true;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Stranger] Stranger spawn perf: prewarmed Bundy prefab render metadata " +
                    $"renderers={renderers} materials={materials} meshes={meshes} elapsed={perf.Elapsed.TotalMilliseconds:0.00}ms.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Stranger] Bundy prefab prewarm skipped: {e.Message}");
            }
        }

        private static void UpdateStrangerReference()
        {
            if (!_strangerActive)
                return;

            if (_strangerEnemy != null && !_strangerEnemy.isEnemyDead)
                return;

            _strangerComplete = true;
            _strangerActive = false;
            _strangerActiveStartTime = 0f;
            _strangerEnemy = null;
            _strangerTarget = null;
            SendStateToAll();
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Stranger] The Stranger is no longer active.");
        }

        internal static void RequestOpenBlacksiteCrate(ShadowRaidCargoCrate crate)
        {
            if (crate == null || crate.Opened)
                return;

            if (IsServer())
            {
                PlayerControllerB opener = GameNetworkManager.Instance?.localPlayerController
                                           ?? StartOfRound.Instance?.localPlayerController;
                crate.OpenFromServer(opener);
                return;
            }

            EnsureNetworkHandlers();
            NetworkManager manager = NetworkManager.Singleton;
            if (manager?.CustomMessagingManager == null || !manager.IsClient || !manager.IsListening)
                return;

            using (var writer = new FastBufferWriter(sizeof(ulong), Allocator.Temp))
            {
                ulong id = crate.NetworkId;
                writer.WriteValueSafe(id);
                manager.CustomMessagingManager.SendNamedMessage(MsgCrateOpenRequest, NetworkManager.ServerClientId, writer);
            }
        }

        internal static void NotifyBlacksiteCrateOpened(ShadowRaidCargoCrate crate)
        {
            BlacksiteRetrievalMissionController mission =
                BlacksiteHardDriveObjectiveService.ActiveMission;
            if (mission == null)
                return;

            SendCrateOpened(crate != null ? crate.NetworkId : 0UL);
            if (mission.IsServer)
                BlacksiteHardDriveObjectiveService.UpdateMissionServer(mission);
        }

        private static void ScheduleBlacksiteRetrieval(bool skipChance)
        {
            MoonContractType contract = MoonContractState.GetCurrentContract();
            if (!BlacksiteRetrievalRules.CanSchedule(
                    contract,
                    CanCurrentLevelReceiveEscalation(),
                    ContractsBootstrap.BlacksiteRetrievalEnabled.Value))
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Scheduling rejected for contract {contract}.");
                return;
            }

            bool force = ContractsBootstrap.BlacksiteRetrievalForce.Value;
            float chance = Mathf.Clamp01(ContractsBootstrap.BlacksiteRetrievalChance.Value);
            if (!skipChance && !force && UnityEngine.Random.value > chance)
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogDebug("[MoonContracts.Blacksite] Blacksite Retrieval roll failed for this moon.");
                return;
            }

            float minDelay = Mathf.Max(10f, ContractsBootstrap.BlacksiteRetrievalMinDelaySeconds.Value);
            float maxDelay = Mathf.Max(minDelay, ContractsBootstrap.BlacksiteRetrievalMaxDelaySeconds.Value);
            float delay = force ? 0f : UnityEngine.Random.Range(minDelay, maxDelay);
            _triggerTime = Time.time + delay;
            _scheduled = true;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Blacksite Retrieval scheduled in {Mathf.Max(0f, _triggerTime - Time.time):0}s.");
        }

        private static void TryStartBlacksiteRetrieval()
        {
            _scheduled = false;

            MoonContractType contract = MoonContractState.GetCurrentContract();
            if (!BlacksiteRetrievalRules.IsContractEligible(contract))
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Blacksite] Start rejected for ineligible contract {contract}.");
                return;
            }

            if (ContractAssetLoader.BlacksiteHelicopterPrefab == null
                || ContractAssetLoader.BlacksiteSoldierPrefab == null)
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Blacksite] Missing helicopter or soldier prefab; escalation skipped.");
                return;
            }

            if (!TryGetLandingPlacement(out Vector3 landingPosition, out Quaternion landingRotation))
            {
                _rollFailed = true;
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Blacksite] Could not find a valid helicopter landing point; escalation skipped.");
                return;
            }

            Vector3 outsideMain = FindOutsideMainEntrancePosition();
            Vector3 insideMain = FindInsideMainEntrancePosition();
            Vector3 insideFireExit = FindInsideFireExitPosition(insideMain);
            Vector3 outsideFireExit = FindOutsideFireExitPosition(outsideMain, insideFireExit);
            Vector3[] interiorClearRoute = FindInteriorClearRoute(insideMain, insideFireExit);

            _pendingLandingPosition = landingPosition;
            _pendingLandingRotation = landingRotation;
            _pendingOutsideMain = outsideMain;
            _pendingInsideMain = insideMain;
            _pendingInsideFireExit = insideFireExit;
            _pendingOutsideFireExit = outsideFireExit;
            _pendingInteriorClearRoute = interiorClearRoute;

            Vector3 approachPosition = GetHelicopterApproachPosition(landingPosition, landingRotation);
            GameObject helicopter = SpawnHelicopter(approachPosition, landingRotation);
            var controller = helicopter != null ? helicopter.GetComponent<BlacksiteHelicopterController>() : null;
            var mission = helicopter != null
                ? helicopter.GetComponent<BlacksiteRetrievalMissionController>()
                : null;
            if (controller == null || mission == null)
            {
                RegisterSpawnedObject(helicopter);
                AbortBlacksiteLanding("helicopter prefab lacks a required controller");
                return;
            }

            _blacksiteMission = mission;
            if (!mission.InitializeServer(contract))
            {
                AbortBlacksiteLanding("mission context initialization failed");
                return;
            }

            _landingInProgress = true;
            _landingStartTime = Time.time;
            _active = false;
            _complete = false;
            _announcementShown = true;
            _extractionStarted = false;
            _extractionStartTime = 0f;
            _blacksiteHelicopter = controller;
            controller.InitializeServer(approachPosition, landingPosition, landingRotation, 22f);
            SendStateToAll();
            HUDManager.Instance?.DisplayTip("ESCALATION", "Blacksite Retrieval: hostile recovery team inbound.", isWarning: true);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Blacksite Retrieval aircraft inbound. Landing={landingPosition}, outsideMain={outsideMain}, insideMain={insideMain}, insideFire={insideFireExit}, outsideFire={outsideFireExit}.");
        }

        internal static void NotifyBlacksiteHelicopterLanded(BlacksiteHelicopterController helicopter, Vector3 landingPosition, Quaternion landingRotation)
        {
            if (!IsServer() || !_landingInProgress || _active || _complete)
                return;

            if (HorizontalDistance(landingPosition, _pendingLandingPosition) > 24f)
            {
                landingPosition = _pendingLandingPosition;
                landingRotation = _pendingLandingRotation;
            }

            _blacksiteMission?.MarkDeployingServer();
            if (!SpawnSoldiers(
                    landingPosition,
                    landingRotation,
                    _pendingOutsideMain,
                    _pendingInsideMain,
                    _pendingInsideFireExit,
                    _pendingOutsideFireExit,
                    _pendingInteriorClearRoute))
            {
                AbortBlacksiteLanding("native soldier deployment failed");
                return;
            }

            _landingInProgress = false;
            _active = true;
            _complete = false;
            _blacksiteActiveStartTime = Time.time;
            _blacksiteMission?.MarkInfiltratingServer();
            SendStateToAll();
            HUDManager.Instance?.DisplayTip("ESCALATION", "Blacksite Retrieval: hard drive contested. Hostiles deployed.", isWarning: true);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Blacksite Retrieval active at {landingPosition}.");
        }

        private static void AbortBlacksiteLanding(string reason)
        {
            _landingInProgress = false;
            _active = false;
            _complete = false;
            _rollFailed = true;
            if (_blacksiteMission != null)
            {
                BlacksiteHardDriveObjectiveService.CleanupMissionServer(
                    _blacksiteMission,
                    "landing abort");
                _blacksiteMission.ResolveServer(BlacksiteRetrievalOutcome.Aborted);
            }
            SendStateToAll();
            DespawnSpawnedObjects();
            _blacksiteMission = null;
            ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Blacksite Retrieval aborted: {reason}.");
        }

        internal static void NotifyBlacksiteHelicopterDeparted(BlacksiteHelicopterController helicopter)
        {
            if (helicopter == null || helicopter != _blacksiteHelicopter)
                return;

            if (_blacksiteMission != null)
            {
                if (_blacksiteMission.Outcome == BlacksiteRetrievalOutcome.Pending)
                {
                    _blacksiteMission.ResolveServer(
                        _blacksiteMission.DriveState == BlacksiteHardDriveState.Extracted
                            ? BlacksiteRetrievalOutcome.Recovered
                            : BlacksiteRetrievalOutcome.Denied);
                }
                BlacksiteHardDriveObjectiveService.CleanupMissionServer(
                    _blacksiteMission,
                    "helicopter departure");
            }
            TryDespawnObject(helicopter.gameObject);
            _blacksiteHelicopter = null;
            _blacksiteMission = null;
            _active = false;
            _complete = true;
            SendStateToAll();
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Blacksite] Blacksite Retrieval helicopter despawned after departure.");
        }

        private static void UpdateBlacksiteExtraction()
        {
            if (Time.time < _nextExtractionCheckTime)
                return;

            _nextExtractionCheckTime = Time.time + 0.5f;
            PruneBlacksiteSoldiers();
            if (_blacksiteHelicopter == null || _blacksiteMission == null)
                return;
            if (float.IsPositiveInfinity(_extractionStartTime))
                return;

            BlacksiteSquadDirector director = _blacksiteMission.SquadDirector;
            if (director == null)
                return;

            if (_blacksiteMission.Outcome == BlacksiteRetrievalOutcome.Denied)
            {
                if (_extractionStarted)
                    return;
                _extractionStarted = true;
                _extractionStartTime = Time.time;
                Vector3 deniedDeparture = GetHelicopterDeparturePosition(
                    _pendingLandingPosition,
                    _pendingLandingRotation);
                _blacksiteHelicopter.BeginDepartureServer(deniedDeparture, 18f);
                _extractionStartTime = float.PositiveInfinity;
                ContractsBootstrap.Log?.LogInfo(
                    "[MoonContracts.Blacksite] Total squad loss denied retrieval; aircraft departing while drive remains in play.");
                return;
            }

            if (!_extractionStarted)
            {
                if (!director.ExtractionOrdered)
                    return;

                _extractionStarted = true;
                _extractionStartTime = Time.time;
                ContractsBootstrap.Log?.LogInfo(
                    "[MoonContracts.Blacksite] Director-authorized extraction active; carrier boards before covering members.");
            }

            if (!director.CarrierAboard)
            {
                if (!director.ExtractionOrdered)
                {
                    _extractionStarted = false;
                    _extractionStartTime = 0f;
                }
                return;
            }

            if (!director.AllLivingMembersBoarded()
                && Time.time - _extractionStartTime < 50f)
                return;

            for (int i = BlacksiteSoldiers.Count - 1; i >= 0; i--)
            {
                BlacksiteSoldierAI soldier = BlacksiteSoldiers[i];
                if (soldier != null)
                    TryDespawnObject(soldier.gameObject);
            }
            BlacksiteSoldiers.Clear();

            Vector3 departure = GetHelicopterDeparturePosition(_pendingLandingPosition, _pendingLandingRotation);
            _blacksiteHelicopter.BeginDepartureServer(departure, 18f);
            _extractionStartTime = float.PositiveInfinity;
            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts.Blacksite] Carrier and drive secured; living covering members boarded or boarding window elapsed. Aircraft departing.");
        }

        internal static void CollectActiveBlacksiteSoldiers(List<BlacksiteSoldierAI> buffer)
        {
            if (buffer == null)
                return;

            buffer.Clear();
            PruneBlacksiteSoldiers();
            for (int i = 0; i < BlacksiteSoldiers.Count; i++)
            {
                BlacksiteSoldierAI soldier = BlacksiteSoldiers[i];
                if (soldier != null && !soldier.isEnemyDead && soldier.gameObject != null && soldier.gameObject.activeInHierarchy)
                    buffer.Add(soldier);
            }
        }

        private static void PruneBlacksiteSoldiers()
        {
            for (int i = BlacksiteSoldiers.Count - 1; i >= 0; i--)
            {
                if (BlacksiteSoldiers[i] == null)
                    BlacksiteSoldiers.RemoveAt(i);
            }
        }

        private static GameObject SpawnHelicopter(Vector3 position, Quaternion rotation)
        {
            GameObject obj = UnityEngine.Object.Instantiate(ContractAssetLoader.BlacksiteHelicopterPrefab, position, rotation);
            obj.name = "BlacksiteRetrieval_Helicopter";
            RegisterSpawnedObject(obj);
            SpawnNetworkObject(obj);
            return obj;
        }

        private static bool SpawnSoldiers(Vector3 landingPosition, Quaternion landingRotation, Vector3 outsideMain, Vector3 insideMain, Vector3 insideFireExit, Vector3 outsideFireExit, Vector3[] interiorClearRoute)
        {
            RoundManager round = RoundManager.Instance;
            if (round == null
                || !round.IsServer
                || ContractAssetLoader.BlacksiteSoldierEnemyType == null
                || _blacksiteMission == null
                || _blacksiteMission.NetworkObject == null
                || !_blacksiteMission.NetworkObject.IsSpawned
                || !_blacksiteMission.IsInitialized
                || _blacksiteMission.IsTerminal
                || !BlacksiteRetrievalRules.IsContractEligible(_blacksiteMission.Contract))
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Blacksite] Native soldier deployment rejected without an eligible active mission, EnemyType, and server RoundManager.");
                return false;
            }

            int soldierCount = Mathf.Clamp(ContractsBootstrap.BlacksiteRetrievalSoldierCount.Value, 1, 10);
            BlacksiteSoldiers.Clear();
            _blacksiteMission.ConfigureSquadServer(
                landingPosition,
                outsideMain,
                insideMain,
                insideFireExit,
                outsideFireExit,
                soldierCount);

            for (int i = 0; i < soldierCount; i++)
            {
                BlacksiteSoldierTacticalRole tacticalRole =
                    _blacksiteMission.SquadDirector.GetRoleForMember(i);
                Vector3 offset = GetSoldierDeploymentOffset(landingRotation, i, soldierCount);
                Vector3 desiredPosition = landingPosition + offset;
                Vector3 position = ResolveDeploymentPosition(landingPosition, landingRotation, desiredPosition, i);
                Vector3 look = (outsideMain - position).WithY(0f);
                if (look.sqrMagnitude < 0.01f)
                    look = Vector3.forward;
                Quaternion rotation = Quaternion.LookRotation(look.normalized, Vector3.up);

                HashSet<int> soldiersBeforeSpawn = CaptureBlacksiteSoldierInstanceIds();
                NetworkObjectReference spawned;
                try
                {
                    spawned = round.SpawnEnemyGameObject(
                        position,
                        rotation.eulerAngles.y,
                        -1,
                        ContractAssetLoader.BlacksiteSoldierEnemyType);
                }
                catch (Exception e)
                {
                    CleanupNewBlacksiteSoldiers(round, soldiersBeforeSpawn, $"spawn {i} exception");
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] RoundManager soldier spawn {i} failed: {e.Message}");
                    return false;
                }

                if (!spawned.TryGet(out NetworkObject networkObject) || networkObject == null)
                {
                    CleanupNewBlacksiteSoldiers(round, soldiersBeforeSpawn, $"spawn {i} returned no NetworkObject");
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] RoundManager soldier spawn {i} returned no NetworkObject.");
                    return false;
                }

                GameObject obj = networkObject.gameObject;
                obj.name = $"BlacksiteRetrieval_{tacticalRole}_{i + 1}";
                RegisterSpawnedObject(obj);
                ContractAssetLoader.TryActivateAgentOnNavMesh(obj, 6f);
                var ai = obj.GetComponent<BlacksiteSoldierAI>()
                    ?? obj.GetComponentInChildren<BlacksiteSoldierAI>(true);
                if (ai == null)
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Native soldier prefab '{obj.name}' has no BlacksiteSoldierAI.");
                    return false;
                }

                if (!ai.InitializeServer(
                        _blacksiteMission,
                        landingPosition,
                        outsideMain,
                        insideMain,
                        insideFireExit,
                        outsideFireExit,
                        i,
                        i,
                        offset,
                        interiorClearRoute))
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Native soldier {i} rejected replicated mission initialization.");
                    return false;
                }

                int roundOwnershipCount = round.SpawnedEnemies.Count(enemy => enemy == ai);
                if (roundOwnershipCount != 1)
                {
                    ContractsBootstrap.Log?.LogError($"[MoonContracts.Blacksite] Soldier {i} has invalid RoundManager ownership count {roundOwnershipCount}; aborting deployment.");
                    return false;
                }

                BlacksiteSoldiers.Add(ai);
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Spawned native {tacticalRole} {i + 1}/{soldierCount} member={ai.MemberIndex}, squad={ai.SquadId}, formation={ai.FormationSlot}, seed={ai.AnimationSeed}, health={ai.ReplicatedHealth}, position={position}, desired={desiredPosition}, helicopter={landingPosition}, outsideMain={outsideMain}, insideMain={insideMain}.");
            }

            return BlacksiteSoldiers.Count == soldierCount;
        }

        private static HashSet<int> CaptureBlacksiteSoldierInstanceIds()
        {
            BlacksiteSoldierAI[] soldiers = UnityEngine.Object.FindObjectsOfType<BlacksiteSoldierAI>(
                includeInactive: true);
            var instanceIds = new HashSet<int>();
            for (int i = 0; i < soldiers.Length; i++)
            {
                if (soldiers[i] != null)
                    instanceIds.Add(soldiers[i].GetInstanceID());
            }
            return instanceIds;
        }

        private static void CleanupNewBlacksiteSoldiers(
            RoundManager round,
            HashSet<int> soldiersBeforeSpawn,
            string context)
        {
            BlacksiteSoldierAI[] soldiers = UnityEngine.Object.FindObjectsOfType<BlacksiteSoldierAI>(
                includeInactive: true);
            int cleaned = 0;

            for (int i = 0; i < soldiers.Length; i++)
            {
                BlacksiteSoldierAI soldier = soldiers[i];
                if (soldier == null
                    || (soldiersBeforeSpawn != null
                        && soldiersBeforeSpawn.Contains(soldier.GetInstanceID())))
                {
                    continue;
                }

                GameObject obj = soldier.gameObject;
                NetworkObject networkObject = obj.GetComponent<NetworkObject>()
                    ?? obj.GetComponentInChildren<NetworkObject>(includeInactive: true);

                BlacksiteSoldiers.Remove(soldier);
                SpawnedObjects.Remove(obj);
                round?.SpawnedEnemies?.Remove(soldier);

                try
                {
                    if (networkObject != null && networkObject.IsSpawned && IsServer())
                        networkObject.Despawn(destroy: true);
                    else
                    {
                        obj.SetActive(false);
                        UnityEngine.Object.Destroy(obj);
                    }
                }
                catch (Exception exception)
                {
                    obj.SetActive(false);
                    UnityEngine.Object.Destroy(obj);
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts.Blacksite] Fallback cleanup for incomplete soldier after {context}: {exception.Message}");
                }

                cleaned++;
            }

            if (cleaned > 0)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Blacksite] Cleaned {cleaned} incomplete soldier object(s) after {context}.");
            }
        }

        private static void RegisterSpawnedEnemy(EnemyAI enemy)
        {
            if (enemy == null || RoundManager.Instance == null || RoundManager.Instance.SpawnedEnemies == null)
                return;

            if (!RoundManager.Instance.SpawnedEnemies.Contains(enemy))
                RoundManager.Instance.SpawnedEnemies.Add(enemy);
        }

        private static Vector3 ResolveDeploymentPosition(Vector3 landingPosition, Quaternion landingRotation, Vector3 desiredPosition, int index)
        {
            var candidates = new List<Vector3>
            {
                desiredPosition,
                landingPosition + landingRotation * new Vector3((index - 2.5f) * 1.6f, 0f, -5.5f),
                landingPosition + landingRotation * new Vector3((index % 2 == 0 ? -1f : 1f) * 4.5f, 0f, -4f - index * 0.25f),
                landingPosition,
            };

            foreach (Vector3 candidate in candidates)
            {
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                    continue;
                if (HorizontalDistance(hit.position, landingPosition) > 20f)
                    continue;

                return hit.position + Vector3.up * 0.05f;
            }

            ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Could not find close deployment NavMesh for squad member {index}; using helicopter landing position.");
            return landingPosition + landingRotation * new Vector3((index - 2.5f) * 1.2f, 0.1f, -3.5f);
        }

        private static Vector3 GetSoldierDeploymentOffset(Quaternion landingRotation, int index, int memberCount)
        {
            switch (BlacksiteFormationPlanner.ResolveRole(index, memberCount))
            {
                case BlacksiteSoldierTacticalRole.Leader:
                    return landingRotation * new Vector3(0f, 0f, -8f);
                case BlacksiteSoldierTacticalRole.Pointman:
                    return landingRotation * new Vector3(0f, 0f, -11f);
                case BlacksiteSoldierTacticalRole.Support:
                    return landingRotation * new Vector3(0f, 0f, -6f);
                case BlacksiteSoldierTacticalRole.RearGuard:
                    return landingRotation * new Vector3(0f, 0f, -3.8f);
                default:
                    return landingRotation * new Vector3(
                        (index & 1) == 0 ? -3.2f : 3.2f,
                        0f,
                        -8.8f);
            }
        }

        private static bool TryGetStrangerSpawnPlacement(out Vector3 position, out Quaternion rotation, StrangerSpawnPerfContext perf = null)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;

            if (TryGetCachedStrangerSpawnPlacement(out position, out rotation, perf))
                return true;

            if (!TryBuildStrangerSpawnPlacementCacheImmediate(out StrangerSpawnPlacementCache cache, perf))
                return false;

            return TrySelectStrangerSpawnPlacement(cache, out position, out rotation, perf, "sync");
        }

        private static bool TryGetCachedStrangerSpawnPlacement(out Vector3 position, out Quaternion rotation, StrangerSpawnPerfContext perf)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;

            StrangerSpawnPlacementCache cache = _strangerSpawnPlacementCache;
            if (cache == null || !cache.Complete || cache.Candidates.Count == 0)
                return false;

            if (!IsCurrentStrangerSpawnCache(cache))
                return false;

            return TrySelectStrangerSpawnPlacement(cache, out position, out rotation, perf, "cache");
        }

        private static bool TrySelectStrangerSpawnPlacement(
            StrangerSpawnPlacementCache cache,
            out Vector3 position,
            out Quaternion rotation,
            StrangerSpawnPerfContext perf,
            string source)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;

            if (cache == null || cache.Candidates.Count == 0)
                return false;

            if (perf != null)
            {
                perf.Source = source;
                perf.CandidatesTotal = cache.Candidates.Count;
            }

            Vector3 best = Vector3.zero;
            float bestScore = float.MinValue;
            foreach (Vector3 candidate in cache.Candidates)
            {
                if (perf != null)
                    perf.CandidatesEvaluated++;

                float shipDistance = HorizontalDistance(candidate, cache.Ship);
                float fireDistance = HorizontalDistance(candidate, cache.FireExit);
                if (shipDistance < 48f || fireDistance < 12f || fireDistance > 44f)
                    continue;
                if (!HasStrangerSpawnClearanceOnNavMesh(candidate, perf))
                    continue;

                float firePenalty = Mathf.Abs(fireDistance - 28f) * 2.2f;
                float score = Mathf.Min(shipDistance, 130f) * 0.35f - firePenalty + UnityEngine.Random.Range(0f, 10f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            if (best == Vector3.zero)
                return false;

            position = best + Vector3.up * 0.05f;
            rotation = GetStrangerRotation(position, cache.Ship);
            return true;
        }

        private static IEnumerator TrySelectStrangerSpawnPlacementBudgeted(
            StrangerSpawnPlacementCache cache,
            StrangerSpawnSelection selection,
            StrangerSpawnPerfContext perf)
        {
            if (selection == null)
                yield break;

            selection.Succeeded = false;
            selection.Position = Vector3.zero;
            selection.Rotation = Quaternion.identity;
            if (cache == null || cache.Candidates.Count == 0)
                yield break;

            if (perf != null)
            {
                perf.Source = "cache-budgeted";
                perf.CandidatesTotal = cache.Candidates.Count;
                perf.SelectionFrames = 1;
            }

            Vector3 best = Vector3.zero;
            float bestScore = float.MinValue;
            var frame = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < cache.Candidates.Count; i++)
            {
                Vector3 candidate = cache.Candidates[i];
                if (perf != null)
                    perf.CandidatesEvaluated++;

                float shipDistance = HorizontalDistance(candidate, cache.Ship);
                float fireDistance = HorizontalDistance(candidate, cache.FireExit);
                if (shipDistance >= 48f &&
                    fireDistance >= 12f &&
                    fireDistance <= 44f &&
                    HasStrangerSpawnClearanceOnNavMesh(candidate, perf))
                {
                    float firePenalty = Mathf.Abs(fireDistance - 28f) * 2.2f;
                    float score = Mathf.Min(shipDistance, 130f) * 0.35f -
                        firePenalty +
                        UnityEngine.Random.Range(0f, 10f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                    }
                }

                if (!ShouldYieldStrangerSpawnCacheFrame(frame))
                    continue;

                if (perf != null)
                {
                    perf.SelectionCpuMilliseconds += frame.Elapsed.TotalMilliseconds;
                    perf.SelectionFrames++;
                }
                yield return null;
                frame.Restart();
            }

            if (perf != null)
                perf.SelectionCpuMilliseconds += frame.Elapsed.TotalMilliseconds;
            if (best == Vector3.zero)
                yield break;

            selection.Succeeded = true;
            selection.Position = best + Vector3.up * 0.05f;
            selection.Rotation = GetStrangerRotation(selection.Position, cache.Ship);
        }

        private static bool TryFindOutsideFireExitForStranger(out Vector3 position)
        {
            position = Vector3.zero;

            Vector3 ship = StartOfRound.Instance?.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.position
                : Vector3.zero;

            EntranceTeleport best = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>()
                .Where(entrance => entrance != null)
                .Where(entrance => entrance.entranceId != 0 && entrance.isEntranceToBuilding)
                .OrderByDescending(entrance => HorizontalDistance(GetEntrancePosition(entrance), ship))
                .FirstOrDefault();
            if (best == null)
                return false;

            position = GetEntrancePosition(best);
            return true;
        }

        private static void BeginStrangerSpawnPlacementCache()
        {
            if (_strangerSpawnPlacementCacheRoutine != null)
                return;

            if (_strangerSpawnPlacementCache != null && _strangerSpawnPlacementCache.Complete && IsCurrentStrangerSpawnCache(_strangerSpawnPlacementCache))
                return;

            MonoBehaviour runner = StartOfRound.Instance;
            if (runner == null)
                return;

            _strangerSpawnPlacementCacheRoutine = runner.StartCoroutine(BuildStrangerSpawnPlacementCacheCoroutine());
        }

        private static void StopStrangerSpawnPlacementCache(string reason)
        {
            if (_strangerSpawnPlacementCacheRoutine == null)
                return;

            MonoBehaviour runner = StartOfRound.Instance;
            if (runner != null)
            {
                try
                {
                    runner.StopCoroutine(_strangerSpawnPlacementCacheRoutine);
                }
                catch
                {
                    // The round object can be mid-teardown during run reset.
                }
            }

            _strangerSpawnPlacementCacheRoutine = null;
            ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Stranger] Stranger spawn placement cache stopped: {reason}.");
        }

        private static IEnumerator BuildStrangerSpawnPlacementCacheCoroutine()
        {
            var total = System.Diagnostics.Stopwatch.StartNew();
            var frame = System.Diagnostics.Stopwatch.StartNew();
            int frames = 1;
            var perf = new StrangerSpawnPerfContext { Source = "cache-build" };

            if (!TryInitializeStrangerSpawnPlacementCache(out StrangerSpawnPlacementCache cache))
            {
                _strangerSpawnPlacementCache = null;
                _strangerSpawnPlacementCacheRoutine = null;
                yield break;
            }

            _strangerSpawnPlacementCache = cache;

            GameObject[] nodes = GetOutsideAINodesForStrangerSpawn();
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Length; i++)
                {
                    GameObject node = nodes[i];
                    if (node != null)
                        TryAddStrangerNodeCandidate(cache, node.transform.position, perf);

                    if (ShouldYieldStrangerSpawnCacheFrame(frame))
                    {
                        frames++;
                        yield return null;
                        frame.Restart();
                    }
                }
            }

            float[] radii = { 18f, 24f, 30f, 36f, 42f };
            Vector3 awayFromShip = GetStrangerFireExitDirectionAwayFromShip(cache.FireExit, cache.Ship);
            float baseAngle = Mathf.Atan2(awayFromShip.z, awayFromShip.x);
            for (int radiusIndex = 0; radiusIndex < radii.Length; radiusIndex++)
            {
                float radius = radii[radiusIndex];
                for (int i = 0; i < 12; i++)
                {
                    float angle = baseAngle + (i * 30f * Mathf.Deg2Rad);
                    Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    TryAddStrangerRadialCandidate(cache, cache.FireExit + offset, perf);

                    if (ShouldYieldStrangerSpawnCacheFrame(frame))
                    {
                        frames++;
                        yield return null;
                        frame.Restart();
                    }
                }
            }

            cache.Complete = cache.Candidates.Count > 0;
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Stranger] Stranger spawn perf: cache built complete={cache.Complete} " +
                $"candidates={cache.Candidates.Count} navSamples={perf.NavMeshSamples} frames={frames} " +
                $"elapsed={total.Elapsed.TotalMilliseconds:0.00}ms fireExit={cache.FireExit}.");
            _strangerSpawnPlacementCacheRoutine = null;
        }

        private static bool TryBuildStrangerSpawnPlacementCacheImmediate(out StrangerSpawnPlacementCache cache, StrangerSpawnPerfContext perf)
        {
            if (!TryInitializeStrangerSpawnPlacementCache(out cache))
                return false;

            GameObject[] nodes = GetOutsideAINodesForStrangerSpawn();
            if (nodes != null)
            {
                foreach (GameObject node in nodes)
                {
                    if (node != null)
                        TryAddStrangerNodeCandidate(cache, node.transform.position, perf);
                }
            }

            AddStrangerRadialCandidates(cache, perf);
            cache.Complete = cache.Candidates.Count > 0;
            _strangerSpawnPlacementCache = cache.Complete ? cache : null;
            return cache.Complete;
        }

        private static bool TryInitializeStrangerSpawnPlacementCache(out StrangerSpawnPlacementCache cache)
        {
            cache = null;
            if (!TryFindOutsideFireExitForStranger(out Vector3 fireExit))
                return false;

            Vector3 ship = StartOfRound.Instance?.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.position
                : Vector3.zero;

            cache = new StrangerSpawnPlacementCache
            {
                FireExit = fireExit,
                Ship = ship
            };
            return true;
        }

        private static bool IsCurrentStrangerSpawnCache(StrangerSpawnPlacementCache cache)
        {
            if (cache == null)
                return false;

            if (!TryFindOutsideFireExitForStranger(out Vector3 fireExit))
                return false;

            Vector3 ship = StartOfRound.Instance?.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.position
                : Vector3.zero;

            return HorizontalDistance(cache.FireExit, fireExit) <= 1f &&
                HorizontalDistance(cache.Ship, ship) <= 2f;
        }

        private static GameObject[] GetOutsideAINodesForStrangerSpawn()
        {
            GameObject[] nodes = RoundManager.Instance?.outsideAINodes;
            if (nodes == null || nodes.Length == 0)
                nodes = GameObject.FindGameObjectsWithTag("OutsideAINode");
            return nodes;
        }

        private static bool ShouldYieldStrangerSpawnCacheFrame(System.Diagnostics.Stopwatch frame)
        {
            return frame != null && frame.Elapsed.TotalMilliseconds >= StrangerSpawnCacheFrameBudgetMilliseconds;
        }

        private static void TryAddStrangerNodeCandidate(StrangerSpawnPlacementCache cache, Vector3 nodePosition, StrangerSpawnPerfContext perf)
        {
            if (cache == null)
                return;

            if (HorizontalDistance(nodePosition, cache.FireExit) > 54f)
                return;

            if (!TryResolveNavMeshPosition(nodePosition, 12f, out Vector3 resolved, perf))
                return;

            if (HorizontalDistance(resolved, cache.FireExit) <= 44f)
                AddUniqueStrangerSpawnCandidate(cache.Candidates, resolved);
        }

        private static void AddStrangerRadialCandidates(StrangerSpawnPlacementCache cache, StrangerSpawnPerfContext perf)
        {
            if (cache == null)
                return;

            Vector3 awayFromShip = GetStrangerFireExitDirectionAwayFromShip(cache.FireExit, cache.Ship);
            float baseAngle = Mathf.Atan2(awayFromShip.z, awayFromShip.x);
            foreach (float radius in new[] { 18f, 24f, 30f, 36f, 42f })
            {
                for (int i = 0; i < 12; i++)
                {
                    float angle = baseAngle + (i * 30f * Mathf.Deg2Rad);
                    Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    TryAddStrangerRadialCandidate(cache, cache.FireExit + offset, perf);
                }
            }
        }

        private static void TryAddStrangerRadialCandidate(StrangerSpawnPlacementCache cache, Vector3 origin, StrangerSpawnPerfContext perf)
        {
            if (cache == null)
                return;

            if (TryResolveNavMeshPosition(origin, 18f, out Vector3 candidate, perf))
                AddUniqueStrangerSpawnCandidate(cache.Candidates, candidate);
        }

        private static Vector3 GetStrangerFireExitDirectionAwayFromShip(Vector3 fireExit, Vector3 ship)
        {
            Vector3 awayFromShip = (fireExit - ship).WithY(0f);
            if (awayFromShip.sqrMagnitude < 4f)
                awayFromShip = Vector3.forward;
            awayFromShip.Normalize();
            return awayFromShip;
        }

        private static void AddUniqueStrangerSpawnCandidate(List<Vector3> candidates, Vector3 candidate)
        {
            if (candidates != null && candidates.All(existing => HorizontalDistance(existing, candidate) > 6f))
                candidates.Add(candidate);
        }

        private static bool HasStrangerSpawnClearance(Vector3 position, StrangerSpawnPerfContext perf = null)
        {
            if (perf != null)
                perf.NavMeshSamples++;

            if (!NavMesh.SamplePosition(position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                return false;
            if (Mathf.Abs(hit.position.y - position.y) > 3f)
                return false;

            return HasStrangerSpawnClearanceOnNavMesh(hit.position, perf);
        }

        private static bool HasStrangerSpawnClearanceOnNavMesh(Vector3 position, StrangerSpawnPerfContext perf = null)
        {
            if (perf != null)
                perf.ClearanceChecks++;

            Collider[] hits = Physics.OverlapSphere(position + Vector3.up * 1.25f, 1.15f, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider collider in hits)
            {
                if (collider == null || collider.isTrigger || collider is TerrainCollider)
                    continue;
                Bounds bounds = collider.bounds;
                if (bounds.max.y <= position.y + 0.8f)
                    continue;

                string name = FormatColliderName(collider).ToLowerInvariant();
                if (name.Contains("terrain") || name.Contains("ground") || name.Contains("floor"))
                    continue;

                return false;
            }

            return true;
        }

        private static Quaternion GetStrangerRotation(Vector3 position, Vector3 ship)
        {
            Vector3 look = (ship - position).WithY(0f);
            return look.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                : Quaternion.identity;
        }

        private static bool TryGetLandingPlacement(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;

            Vector3 ship = StartOfRound.Instance?.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.position
                : Vector3.zero;
            Vector3 main = FindOutsideMainEntrancePosition();
            GameObject[] nodes = RoundManager.Instance?.outsideAINodes;
            if (nodes == null || nodes.Length == 0)
                nodes = GameObject.FindGameObjectsWithTag("OutsideAINode");

            var candidates = new List<Vector3>();
            if (nodes != null)
            {
                foreach (GameObject node in nodes)
                {
                    if (node != null)
                        candidates.Add(ResolveNavMeshPosition(node.transform.position, 18f));
                }
            }
            AddRadialLandingCandidates(candidates, main, ship);

            if (candidates.Count == 0)
            {
                Vector3 away = (ship - main).WithY(0f);
                if (away.sqrMagnitude < 4f)
                    away = Vector3.forward;
                candidates.Add(ResolveNavMeshPosition(ship + away.normalized * 72f, 30f));
            }

            Vector3 best = Vector3.zero;
            float bestScore = float.MinValue;
            foreach (Vector3 candidate in candidates)
            {
                float shipDistance = HorizontalDistance(candidate, ship);
                float mainDistance = HorizontalDistance(candidate, main);
                if (shipDistance < 34f || mainDistance < 55f || mainDistance > 115f)
                    continue;

                Quaternion candidateRotation = GetLandingRotation(candidate, main, ship);
                if (!HasLandingClearance(candidate, candidateRotation, out string blocker))
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Landing candidate rejected at {candidate}: blocked by {blocker}.");
                    continue;
                }

                float desiredMainDistance = 72f;
                float mainDistancePenalty = Mathf.Abs(mainDistance - desiredMainDistance) * 1.85f;
                float tooFarPenalty = shipDistance > 150f ? (shipDistance - 150f) * 1.2f : 0f;
                float score = Mathf.Min(shipDistance, 105f) * 0.35f - mainDistancePenalty - tooFarPenalty + UnityEngine.Random.Range(0f, 16f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            if (bestScore == float.MinValue)
                best = candidates
                    .Where(candidate => HasLandingClearance(candidate, GetLandingRotation(candidate, main, ship), out _))
                    .Where(candidate => HorizontalDistance(candidate, main) >= 45f)
                    .OrderBy(candidate => Mathf.Abs(HorizontalDistance(candidate, main) - 72f))
                    .ThenByDescending(candidate => HorizontalDistance(candidate, ship))
                    .FirstOrDefault();
            if (best == Vector3.zero)
                return false;

            position = best + Vector3.up * 0.05f;
            rotation = GetLandingRotation(position, main, ship);
            return true;
        }

        private static void AddRadialLandingCandidates(List<Vector3> candidates, Vector3 main, Vector3 ship)
        {
            if (candidates == null)
                return;

            Vector3 baseDirection = (ship - main).WithY(0f);
            if (baseDirection.sqrMagnitude < 4f)
                baseDirection = Vector3.forward;
            baseDirection.Normalize();

            float baseAngle = Mathf.Atan2(baseDirection.z, baseDirection.x);
            foreach (float radius in new[] { 42f, 55f, 68f, 82f })
            {
                for (int i = 0; i < 12; i++)
                {
                    float angle = baseAngle + (i * 30f * Mathf.Deg2Rad);
                    Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    Vector3 candidate = ResolveNavMeshPosition(main + offset, 32f);
                    if (candidates.All(existing => HorizontalDistance(existing, candidate) > 8f))
                        candidates.Add(candidate);
                }
            }
        }

        private static Quaternion GetLandingRotation(Vector3 position, Vector3 main, Vector3 ship)
        {
            Vector3 look = (main - position).WithY(0f);
            if (look.sqrMagnitude < 1f)
                look = (ship - position).WithY(0f);
            return look.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                : Quaternion.identity;
        }

        private static bool HasLandingClearance(Vector3 position, Quaternion rotation, out string blocker)
        {
            blocker = "none";
            if (!HasStableNavmeshFootprint(position, rotation, out blocker))
                return false;

            Vector3 center = position + Vector3.up * 5f;
            Vector3 halfExtents = new Vector3(10f, 5.2f, 15f);
            Collider[] hits = Physics.OverlapBox(center, halfExtents, rotation, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider collider in hits)
            {
                if (collider == null || collider.isTrigger)
                    continue;
                if (!IsColliderBlockingLanding(collider, position))
                    continue;

                blocker = FormatColliderName(collider);
                return false;
            }

            return true;
        }

        private static bool HasStableNavmeshFootprint(Vector3 position, Quaternion rotation, out string blocker)
        {
            blocker = "navmesh footprint";
            Vector3[] localSamples =
            {
                Vector3.zero,
                new Vector3(8f, 0f, 0f),
                new Vector3(-8f, 0f, 0f),
                new Vector3(0f, 0f, 12f),
                new Vector3(0f, 0f, -12f),
                new Vector3(7f, 0f, 10f),
                new Vector3(-7f, 0f, 10f),
                new Vector3(7f, 0f, -10f),
                new Vector3(-7f, 0f, -10f),
            };

            int validSamples = 0;
            for (int i = 0; i < localSamples.Length; i++)
            {
                Vector3 local = localSamples[i];
                Vector3 sample = position + rotation * local;
                if (!NavMesh.SamplePosition(sample, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                {
                    if (i == 0)
                        return false;
                    continue;
                }

                if (Mathf.Abs(hit.position.y - position.y) > 3f)
                {
                    if (i == 0)
                        return false;
                    continue;
                }

                validSamples++;
                if (validSamples >= 6)
                {
                    blocker = "none";
                    return true;
                }
            }

            if (validSamples < 6)
            {
                blocker = "navmesh footprint";
                return false;
            }

            blocker = "none";
            return true;
        }

        private static bool IsColliderBlockingLanding(Collider collider, Vector3 landingPosition)
        {
            if (collider is TerrainCollider)
                return false;

            Bounds bounds = collider.bounds;
            if (bounds.max.y <= landingPosition.y + 1.25f)
                return false;

            string name = FormatColliderName(collider).ToLowerInvariant();
            if (name.Contains("terrain") || name.Contains("ground") || name.Contains("floor"))
                return false;

            if (ColliderNameContains(name, "tree", "branch", "bush", "rock", "roof", "wall", "house", "facility", "entrance", "building", "fence", "pipe", "stair", "catwalk"))
                return true;

            return bounds.size.y > 2.4f || bounds.size.x > 3.5f || bounds.size.z > 3.5f;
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

        private static Vector3 GetHelicopterApproachPosition(Vector3 landingPosition, Quaternion landingRotation)
        {
            Vector3 approach = landingPosition - landingRotation * Vector3.forward * 185f + Vector3.up * 62f;
            return approach;
        }

        private static Vector3 GetHelicopterDeparturePosition(Vector3 landingPosition, Quaternion landingRotation)
        {
            return landingPosition + landingRotation * Vector3.forward * 150f + Vector3.up * 72f;
        }

        private static Vector3 FindOutsideMainEntrancePosition()
        {
            EntranceTeleport best = FindEntrance(entrance => entrance.entranceId == 0 && entrance.isEntranceToBuilding)
                ?? FindEntrance(entrance => entrance.entranceId == 0);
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

        private static Vector3 FindInsideMainEntrancePosition()
        {
            Vector3 outsideMain = FindOutsideMainEntrancePosition();
            EntranceTeleport best = FindEntrance(entrance => entrance.entranceId == 0 && !entrance.isEntranceToBuilding)
                ?? FindEntrance(entrance => entrance.entranceId == 0);
            if (best != null)
            {
                Vector3 position = best.entrancePoint != null ? best.entrancePoint.position : best.transform.position;
                if (IsLikelyInteriorPosition(position, outsideMain))
                    return position;
            }

            GameObject[] nodes = RoundManager.Instance?.insideAINodes;
            if (nodes != null && nodes.Length > 0)
            {
                GameObject nearest = nodes
                    .Where(node => node != null)
                    .OrderBy(node => HorizontalDistance(node.transform.position, outsideMain))
                    .FirstOrDefault();
                if (nearest != null)
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Main interior entrance teleport unavailable; using nearest inside AI node {nearest.transform.position}.");
                    return nearest.transform.position;
                }
            }

            ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Main interior entrance could not be resolved; falling back to outside main {outsideMain}.");
            return outsideMain;
        }

        private static Vector3 FindInsideFireExitPosition(Vector3 fallback)
        {
            EntranceTeleport best = FindEntrance(entrance => entrance.entranceId != 0 && !entrance.isEntranceToBuilding, fallback, farthest: true);
            if (best != null)
                return best.entrancePoint != null ? best.entrancePoint.position : best.transform.position;

            GameObject[] nodes = RoundManager.Instance?.insideAINodes;
            if (nodes != null && nodes.Length > 0)
            {
                GameObject farthest = nodes
                    .Where(node => node != null)
                    .OrderByDescending(node => HorizontalDistance(node.transform.position, fallback))
                    .FirstOrDefault();
                if (farthest != null)
                    return farthest.transform.position;
            }

            return fallback;
        }

        private static bool IsLikelyInteriorPosition(Vector3 position, Vector3 outsideReference)
        {
            if (position.y < -40f)
                return true;
            if (outsideReference.y < -40f)
                return position.y < outsideReference.y + 8f;
            return position.y < outsideReference.y - 25f;
        }

        private static Vector3[] FindInteriorClearRoute(Vector3 insideMain, Vector3 insideFireExit)
        {
            var route = new List<Vector3>();
            GameObject[] nodes = RoundManager.Instance?.insideAINodes;
            if (nodes != null && nodes.Length > 0)
            {
                Vector3 mainToFire = (insideFireExit - insideMain).WithY(0f);
                float routeLength = Mathf.Max(1f, mainToFire.magnitude);
                Vector3 routeDirection = routeLength > 0.01f ? mainToFire.normalized : Vector3.forward;

                var candidates = nodes
                    .Where(node => node != null)
                    .Select(node => node.transform.position)
                    .Where(pos => HorizontalDistance(pos, insideMain) > 16f)
                    .Select(pos =>
                    {
                        Vector3 fromMain = (pos - insideMain).WithY(0f);
                        float projected = Vector3.Dot(fromMain, routeDirection);
                        float progress = Mathf.Clamp01(projected / routeLength);
                        float fireDistance = HorizontalDistance(pos, insideFireExit);
                        return new { Position = pos, Progress = progress, FireDistance = fireDistance };
                    })
                    .Where(candidate => candidate.Progress > 0.18f && candidate.Progress < 0.95f)
                    .OrderBy(candidate => candidate.Progress)
                    .ToList();

                foreach (float targetProgress in new[] { 0.28f, 0.52f, 0.76f })
                {
                    var selected = candidates
                        .Where(candidate => route.All(existing => HorizontalDistance(existing, candidate.Position) > 12f))
                        .OrderBy(candidate => Mathf.Abs(candidate.Progress - targetProgress))
                        .ThenBy(candidate => candidate.FireDistance)
                        .FirstOrDefault();
                    if (selected != null)
                        route.Add(ResolveNavMeshPosition(selected.Position, 10f));
                }
            }

            if (route.Count == 0 || HorizontalDistance(route[route.Count - 1], insideFireExit) > 5f)
                route.Add(ResolveNavMeshPosition(insideFireExit, 10f));

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] Interior clear route has {route.Count} point(s): {string.Join(" -> ", route.Select(p => p.ToString()))}.");
            return route.ToArray();
        }

        private static Vector3 FindOutsideFireExitPosition(Vector3 fallback, Vector3 interiorFireExit)
        {
            EntranceTeleport best = FindEntrance(entrance => entrance.entranceId != 0 && entrance.isEntranceToBuilding, interiorFireExit, farthest: false);
            if (best != null)
                return best.entrancePoint != null ? best.entrancePoint.position : best.transform.position;
            return fallback;
        }

        private static EntranceTeleport FindEntrance(Func<EntranceTeleport, bool> predicate)
        {
            return UnityEngine.Object.FindObjectsOfType<EntranceTeleport>()
                .Where(entrance => entrance != null)
                .Where(predicate)
                .OrderBy(entrance => entrance.entranceId)
                .FirstOrDefault();
        }

        private static EntranceTeleport FindEntrance(Func<EntranceTeleport, bool> predicate, Vector3 reference, bool farthest)
        {
            var ordered = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>()
                .Where(entrance => entrance != null)
                .Where(predicate);

            return farthest
                ? ordered.OrderByDescending(entrance => HorizontalDistance(GetEntrancePosition(entrance), reference)).FirstOrDefault()
                : ordered.OrderBy(entrance => HorizontalDistance(GetEntrancePosition(entrance), reference)).FirstOrDefault();
        }

        private static Vector3 GetEntrancePosition(EntranceTeleport entrance)
        {
            if (entrance == null)
                return Vector3.zero;
            return entrance.entrancePoint != null ? entrance.entrancePoint.position : entrance.transform.position;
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
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Blacksite] Network spawn failed for {obj.name}: {e.Message}");
            }
        }

        private static void RegisterSpawnedObject(GameObject obj)
        {
            if (obj != null && !SpawnedObjects.Contains(obj))
                SpawnedObjects.Add(obj);
        }

        private static void TryDespawnObject(GameObject obj)
        {
            if (obj == null)
                return;

            if (TryDespawnNativeBlacksiteSoldier(obj))
                return;

            SpawnedObjects.Remove(obj);
            UnregisterSpawnedEnemy(obj);
            RetireSpawnedObject(obj);
        }

        /// <summary>Retires one spawned object. A live <see cref="NetworkObject"/> may only be
        /// retired by the server: destroying one on a client tears it out from under Netcode and
        /// desyncs the session, and the server's despawn is what removes it on that client anyway.
        /// Anything that is not a live network object - a client-local prop, an object whose spawn
        /// failed - is destroyed directly.</summary>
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

                if (TryDespawnNativeBlacksiteSoldier(obj))
                    continue;

                UnregisterSpawnedEnemy(obj);
                RetireSpawnedObject(obj);
            }

            SpawnedObjects.Clear();
            BlacksiteSoldiers.Clear();
            _blacksiteHelicopter = null;
        }

        private static bool TryDespawnNativeBlacksiteSoldier(GameObject obj)
        {
            if (obj == null || !IsServer() || RoundManager.Instance == null)
                return false;

            BlacksiteSoldierAI soldier = obj.GetComponent<BlacksiteSoldierAI>()
                ?? obj.GetComponentInChildren<BlacksiteSoldierAI>(true);
            NetworkObject networkObject = obj.GetComponent<NetworkObject>()
                ?? obj.GetComponentInChildren<NetworkObject>(true);
            if (soldier == null || networkObject == null || !networkObject.IsSpawned)
                return false;

            SpawnedObjects.Remove(obj);
            BlacksiteSoldiers.Remove(soldier);
            RoundManager.Instance.DespawnEnemyOnServer(networkObject);
            return true;
        }

        private static void UnregisterSpawnedEnemy(GameObject obj)
        {
            if (obj == null || RoundManager.Instance == null || RoundManager.Instance.SpawnedEnemies == null)
                return;

            EnemyAI enemy = obj.GetComponent<EnemyAI>() ?? obj.GetComponentInChildren<EnemyAI>();
            if (enemy != null)
                RoundManager.Instance.SpawnedEnemies.Remove(enemy);
        }

        private static Vector3 ResolveNavMeshPosition(Vector3 origin, float maxDistance)
        {
            if (TryResolveNavMeshPosition(origin, maxDistance, out Vector3 position))
                return position;
            return origin;
        }

        private static bool TryResolveNavMeshPosition(Vector3 origin, float maxDistance, out Vector3 position, StrangerSpawnPerfContext perf = null)
        {
            if (perf != null)
                perf.NavMeshSamples++;

            if (NavMesh.SamplePosition(origin, out NavMeshHit hit, maxDistance, NavMesh.AllAreas))
            {
                position = hit.position;
                return true;
            }

            position = origin;
            return false;
        }

        private sealed class StrangerSpawnPlacementCache
        {
            internal Vector3 FireExit;
            internal Vector3 Ship;
            internal bool Complete;
            internal readonly List<Vector3> Candidates = new List<Vector3>();
        }

        private sealed class StrangerSpawnPerfContext
        {
            internal string Source = "sync";
            internal int NavMeshSamples;
            internal int ClearanceChecks;
            internal int CandidatesTotal;
            internal int CandidatesEvaluated;
            internal int SelectionFrames;
            internal double SelectionCpuMilliseconds;
        }

        private sealed class StrangerSpawnSelection
        {
            internal bool Succeeded;
            internal Vector3 Position;
            internal Quaternion Rotation = Quaternion.identity;
        }

        private static void EnsureNetworkHandlers()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || manager.CustomMessagingManager == null || !manager.IsListening)
                return;

            if (_networkHandlersRegistered && _registeredNetworkManager == manager)
                return;

            if (_networkHandlersRegistered && _registeredNetworkManager != null && _registeredNetworkManager.CustomMessagingManager != null)
            {
                TryUnregister(_registeredNetworkManager, MsgState);
                TryUnregister(_registeredNetworkManager, MsgCrateOpenRequest);
                TryUnregister(_registeredNetworkManager, MsgCrateOpened);
            }

            try
            {
                manager.CustomMessagingManager.RegisterNamedMessageHandler(MsgState, OnReceiveState);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(MsgCrateOpenRequest, OnReceiveCrateOpenRequest);
                manager.CustomMessagingManager.RegisterNamedMessageHandler(MsgCrateOpened, OnReceiveCrateOpened);
                _registeredNetworkManager = manager;
                _networkHandlersRegistered = true;
                ContractsBootstrap.Log?.LogDebug("[MoonContracts.Blacksite] Network message handlers registered.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Network handler registration skipped: {e.Message}");
            }
        }

        private static void TryUnregister(NetworkManager manager, string message)
        {
            try
            {
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(message);
            }
            catch
            {
                // Transport can already be torn down during disconnects.
            }
        }

        private static void SendStateToAll()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager?.CustomMessagingManager == null || !manager.IsServer)
                return;

            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteValueSafe((int)_runtimeEscalation);
                writer.WriteValueSafe(_strangerActive);
                writer.WriteValueSafe(_strangerComplete);
                writer.WriteValueSafe(_strangerScheduled);
                writer.WriteValueSafe(_active);
                writer.WriteValueSafe(_landingInProgress);
                writer.WriteValueSafe(_complete);
                writer.WriteValueSafe(_announcementShown);
                writer.WriteValueSafe(_cratesOpened);
                writer.WriteValueSafe(_cratesTotal);
                manager.CustomMessagingManager.SendNamedMessageToAll(MsgState, writer);
            }
        }

        private static void SendCrateOpened(ulong networkObjectId)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager?.CustomMessagingManager == null || !manager.IsServer)
                return;

            using (var writer = new FastBufferWriter(sizeof(ulong) + sizeof(int) * 2, Allocator.Temp))
            {
                writer.WriteValueSafe(networkObjectId);
                writer.WriteValueSafe(_cratesOpened);
                writer.WriteValueSafe(_cratesTotal);
                manager.CustomMessagingManager.SendNamedMessageToAll(MsgCrateOpened, writer);
            }
        }

        private static void OnReceiveState(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId))
                return;

            try
            {
                bool wasStrangerActive = _strangerActive;
                bool wasActive = _active;
                bool wasLanding = _landingInProgress;
                reader.ReadValueSafe(out int runtimeEscalation);
                reader.ReadValueSafe(out _strangerActive);
                reader.ReadValueSafe(out _strangerComplete);
                reader.ReadValueSafe(out _strangerScheduled);
                reader.ReadValueSafe(out _active);
                reader.ReadValueSafe(out _landingInProgress);
                reader.ReadValueSafe(out _complete);
                reader.ReadValueSafe(out _announcementShown);
                reader.ReadValueSafe(out _cratesOpened);
                reader.ReadValueSafe(out _cratesTotal);
                _runtimeEscalation = (RuntimeEscalationKind)runtimeEscalation;

                if (_strangerActive && !wasStrangerActive)
                    HUDManager.Instance?.DisplayTip("ESCALATION", "The Stranger: survive.", isWarning: true);
                else if (_active && !wasActive)
                    HUDManager.Instance?.DisplayTip("ESCALATION", "Blacksite Retrieval: cache exposed. Hostiles deployed.", isWarning: true);
                else if (_landingInProgress && !wasLanding)
                    HUDManager.Instance?.DisplayTip("ESCALATION", "Blacksite Retrieval: hostile recovery team inbound.", isWarning: true);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Failed reading state message: {e.Message}");
            }
        }

        private static void OnReceiveCrateOpenRequest(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer())
                return;

            try
            {
                reader.ReadValueSafe(out ulong networkObjectId);
                ShadowRaidCargoCrate crate = ShadowRaidCargoCrate.FindByNetworkId(networkObjectId);
                if (crate == null || crate.Opened)
                    return;

                PlayerControllerB opener = FindPlayerByClientId(senderClientId);
                if (opener == null)
                    return;

                crate.OpenFromServer(opener);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Failed reading crate request: {e.Message}");
            }
        }

        private static void OnReceiveCrateOpened(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId))
                return;

            try
            {
                reader.ReadValueSafe(out ulong networkObjectId);
                reader.ReadValueSafe(out _cratesOpened);
                reader.ReadValueSafe(out _cratesTotal);
                _active = true;
                _landingInProgress = false;
                _complete = _cratesTotal > 0 && _cratesOpened >= _cratesTotal;

                ShadowRaidCargoCrate crate = ShadowRaidCargoCrate.FindByNetworkId(networkObjectId);
                if (crate != null)
                    crate.ApplyOpenedLocal();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Blacksite] Failed reading crate-opened message: {e.Message}");
            }
        }

        private static PlayerControllerB FindPlayerByClientId(ulong clientId)
        {
            var players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            foreach (PlayerControllerB player in players)
            {
                if (player == null)
                    continue;
                if (player.actualClientId == clientId)
                    return player;
            }

            return null;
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

        private static Vector3 WithY(this Vector3 value, float y)
        {
            value.y = y;
            return value;
        }
    }
}
