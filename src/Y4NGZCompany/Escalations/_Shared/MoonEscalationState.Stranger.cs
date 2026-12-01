using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Escalations.Bundy.AI;
namespace Y4NGZCompany.Escalations._Shared
{
    internal static partial class MoonEscalationState
    {
        // Bundy ships in this assembly, so the bundled plugin is referenced by type. The standalone
        // name below stays: that one really is a separately shipped mod.
        private const string BundyStandalonePluginTypeName = "Bundy.BundyPlugin, Bundy";
        private const string BundyChainsawEnemyTypeFieldName = "ChainsawEnemyType";
        private const double StrangerSpawnCacheFrameBudgetMilliseconds = 2.0;

        private static bool _strangerScheduled;
        private static bool _strangerActive;
        private static bool _strangerComplete;
        private static bool _strangerFailed;
        private static float _strangerTriggerTime;
        private static float _strangerActiveStartTime;
        private static EnemyAI _strangerEnemy;
        private static PlayerControllerB _strangerTarget;
        // The hunted player's index into allPlayerScripts, replicated in the state
        // payload so every client can tell whether it is the one being hunted. -1 = none.
        private static int _strangerTargetPlayerIndex = -1;
        private static Coroutine _strangerSpawnRoutine;
        private static AsyncInstantiateOperation<GameObject> _strangerInstantiateOperation;
        private static bool _strangerSpawnInProgress;
        private static StrangerSpawnPlacementCache _strangerSpawnPlacementCache;
        private static Coroutine _strangerSpawnPlacementCacheRoutine;
        private static bool _strangerBundyPrefabPrewarmed;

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
            bool debugForced = IsDebugForced(RuntimeEscalationKind.Stranger);
            if (!(debugForced || ContractsBootstrap.StrangerEscalationEnabled.Value) || !CanCurrentLevelReceiveEscalation(debugForced))
            {
                _strangerFailed = true;
                return;
            }

            float minDelay = ContractsBootstrap.StrangerEscalationMinDelaySeconds.Value;
            float maxDelay = Mathf.Max(minDelay, ContractsBootstrap.StrangerEscalationMaxDelaySeconds.Value);
            float delay = debugForced
                ? DebugForcedDelay(minDelay, maxDelay)
                : ContractsBootstrap.StrangerEscalationForce.Value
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
                instantiateKickoffMs = MoonContractStepRecorder.ElapsedMilliseconds(kickoffStart);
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
                instantiateKickoffMs += MoonContractStepRecorder.ElapsedMilliseconds(fallbackStart);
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
                networkSpawnMs = MoonContractStepRecorder.ElapsedMilliseconds(networkStart);

                long setupStart = System.Diagnostics.Stopwatch.GetTimestamp();
                // Every Y4NGZ enemy spawn routes through this helper: a placement off the baked
                // exterior mesh would otherwise leave the agent unplaced, and Unity would log
                // "Failed to create agent because it is not close enough to the NavMesh".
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
                _strangerTargetPlayerIndex = GetPlayerIndex(_strangerTarget);
                ActivateStrangerBundyTargeting(enemy, _strangerTarget);
                SendStateToAll();
                setupMs = MoonContractStepRecorder.ElapsedMilliseconds(setupStart);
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

            if (!TryGetStrangerBundy(enemy, out BundyAIBase bundy))
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Stranger] Spawned Stranger enemy does not expose BundyAIBase; perception integration disabled.");
                return;
            }

            if (!IsLivingStrangerTarget(target))
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Stranger] No living target available for initial Stranger assignment.");
                return;
            }

            bundy.ActivateStrangerTargeting(target, target.transform.position, Time.time);
            bundy.UpdateStrangerPerceptionEscalation(0f);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Stranger] Targeting {target.playerUsername}; exact position updates now require Bundy sight or hearing.");
        }

        private static void UpdateStrangerTargetSnapshot()
        {
            if (!_strangerActive || _strangerEnemy == null)
                return;

            bool targetChanged = false;
            // A living real target is also handed over when a Y4NGZDebugTools dummy is
            // alive, so a dummy spawned after Bundy is hunted. This runs every server frame, so the
            // dummy scan is paid only while the target is a living non-dummy.
            bool targetLiving = IsLivingStrangerTarget(_strangerTarget);
            bool targetIsDummy = targetLiving && Bundy.BundyDummyVictims.IsLivingHostDummy(_strangerTarget);
            bool anyLivingDummy = targetLiving &&
                !targetIsDummy &&
                StartOfRound.Instance != null &&
                Bundy.BundyDummyVictims.AnyLivingHostDummy(StartOfRound.Instance.allPlayerScripts);
            string retargetReason = targetLiving ? "DebugTools dummy preferred" : "prior target unavailable";
            if (Bundy.BundyDummyVictimPolicy.ShouldReselectStrangerTarget(targetLiving, targetIsDummy, anyLivingDummy))
            {
                PlayerControllerB previousTarget = _strangerTarget;
                _strangerTarget = SelectStrangerTarget();
                _strangerTargetPlayerIndex = GetPlayerIndex(_strangerTarget);
                // Clients render a different hunt line for the hunted player, so a
                // retarget is a state change they need to hear about.
                // An unchanged pick is no retarget (an ignored solo pilot reselects null every frame).
                // ReferenceEquals, because Unity's != calls a destroyed old target equal to a null pick.
                if (!ReferenceEquals(_strangerTarget, previousTarget))
                {
                    targetChanged = true;
                    SendStateToAll();
                }
            }

            if (!IsLivingStrangerTarget(_strangerTarget))
                return;

            if (!TryGetStrangerBundy(_strangerEnemy, out BundyAIBase bundy))
                return;

            bundy.UpdateStrangerPerceptionEscalation(
                Mathf.Max(0f, Time.time - _strangerActiveStartTime));
            if (!targetChanged)
                return;

            bundy.UpdateStrangerTargetSnapshot(_strangerTarget, _strangerTarget.transform.position, Time.time);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Stranger] Primary target changed: {_strangerTarget.playerUsername} ({retargetReason}).");
        }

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

        // Cached so the candidate filter does not allocate a delegate per selection.
        private static readonly Predicate<PlayerControllerB> IsLivingHostDummyPredicate =
            Bundy.BundyDummyVictims.IsLivingHostDummy;

        // Reused, because with the ignored pilot alone and no
        // dummy the Stranger reselects every server frame. Server-only and never re-entered.
        private static readonly List<PlayerControllerB> StrangerCandidates = new List<PlayerControllerB>();

        private static PlayerControllerB SelectStrangerTarget()
        {
            List<PlayerControllerB> candidates = StrangerCandidates;
            candidates.Clear();
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
                return null;

            foreach (PlayerControllerB player in players)
            {
                // The host's mob ignore applies to choosing a new
                // primary, per player object, and a dummy is never ignored. An old DebugTools build
                // answers by id, which matches dummies, and would otherwise filter the dummy out while
                // AnyLivingHostDummy forces a reselect every frame, flipping the target between real
                // players with a broadcast per flip. The || runs the dummy check only for a player
                // the bridge calls ignored.
                if (IsLivingStrangerTarget(player) &&
                    (!MobIgnoreBridge.IsIgnored(player) || IsLivingHostDummyPredicate(player)))
                    candidates.Add(player);
            }

            // A living Y4NGZDebugTools dummy is always preferred over real players.
            Bundy.BundyDummyVictimPolicy.KeepOnlyDummiesWhenAny(candidates, IsLivingHostDummyPredicate);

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

        /// <summary>Index into <c>allPlayerScripts</c>, or -1. The index is what the
        /// state payload carries, since it is stable for the session on every machine.</summary>
        private static int GetPlayerIndex(PlayerControllerB player)
        {
            if (player == null)
                return -1;

            return (int)player.playerClientId;
        }

        /// <summary>True on the machine whose local player the Stranger is hunting. The
        /// host reads its live reference; clients read the replicated index.</summary>
        internal static bool IsLocalPlayerStrangerTarget()
        {
            if (!_strangerActive)
                return false;

            PlayerControllerB local = GameNetworkManager.Instance?.localPlayerController;
            if (local == null)
                return false;

            if (_strangerTarget != null)
                return ReferenceEquals(_strangerTarget, local);

            return _strangerTargetPlayerIndex >= 0 && _strangerTargetPlayerIndex == (int)local.playerClientId;
        }

        private static bool TryGetBundyStrangerEnemyType(out EnemyType enemyType, out string selectedLabel, out string reason)
        {
            enemyType = null;
            selectedLabel = "Chainsaw Bundy";
            reason = string.Empty;

            // The bundled Bundy is a compile-time reference; the standalone plugin is the
            // reflection case, and is only consulted when the bundled one has not registered
            // an enemy type — which is the same order the two assembly-qualified probes gave.
            if (TryReadBundyEnemyType(
                    typeof(Y4NGZCompany.Bootstrap.BundyPlugin),
                    BundyChainsawEnemyTypeFieldName,
                    out enemyType))
            {
                selectedLabel = "Chainsaw Bundy";
                return true;
            }

            Type pluginType = Type.GetType(BundyStandalonePluginTypeName, throwOnError: false);
            if (pluginType == null)
            {
                reason = "Bundy ChainsawEnemyType is not registered yet and no standalone Bundy " +
                         "plugin is loaded; The Stranger is chainsaw-only and will not fall back " +
                         "to standard Bundy.";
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
            _strangerTargetPlayerIndex = -1;
            SendStateToAll();
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Stranger] The Stranger is no longer active.");
        }

        private static void RegisterSpawnedEnemy(EnemyAI enemy)
        {
            if (enemy == null || RoundManager.Instance == null || RoundManager.Instance.SpawnedEnemies == null)
                return;

            if (!RoundManager.Instance.SpawnedEnemies.Contains(enemy))
                RoundManager.Instance.SpawnedEnemies.Add(enemy);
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

            EntranceTeleport best = GetEntrances()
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

        private static string FormatColliderName(Collider collider)
        {
            if (collider == null)
                return "unknown";
            string objectName = collider.gameObject != null ? collider.gameObject.name : collider.name;
            string parentName = collider.transform != null && collider.transform.parent != null ? collider.transform.parent.name : string.Empty;
            return string.IsNullOrWhiteSpace(parentName) ? objectName : $"{parentName}/{objectName}";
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
            internal string Source;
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
    }
}
