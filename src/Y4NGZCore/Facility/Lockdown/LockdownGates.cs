using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

using Y4NGZCompany.Contracts.ContainmentBreach;
using Y4NGZCore;
namespace Y4NGZCompany.Facility.Lockdown
{
    /// <summary>
    /// The lockdown gates at every entrance: built retracted, closed with a slam when a lockdown
    /// begins, opened and removed when it ends. One hidden host holds the state; the gate prefab,
    /// fallback material, slam clip and log come from the owner chosen by <see cref="UseAssets"/>.
    /// </summary>
    internal sealed partial class LockdownGates : MonoBehaviour
    {
        private const float GatePrepareRetryInterval = 0.75f;
        private const float GateMissingAnchorLogInterval = 5f;
        private const double GatePreparationSlowStepMilliseconds = 12d;
        private const int GateRendererCensusItemsPerSlice = 256;
        private const double GateRendererCensusMillisecondsPerSlice = 2d;

        private readonly List<GameObject> _lockdownPanels = new List<GameObject>();
        private bool _lockdownActive;
        private bool _gatesPrepared;
        private Coroutine _gatePrepareCoroutine;
        private bool _preparedGatesClosedForActiveLockdown;
        // True while _lockdownPanels holds a gate staged for the main entrance (entranceId 0).
        private bool _mainEntranceGateStaged;
        private readonly ContainmentEntranceLeafLatch _mainEntranceLeafLatch = new ContainmentEntranceLeafLatch();
        private float _nextGatePrepareAttemptTime;
        private float _nextGateMissingAnchorLogTime;

        private static LockdownGates _instance;
        private static LockdownGateAssets _assets;
        private static Harmony _harmony;

        /// <summary>The owner's log, read at each line; Core's log while no owner is registered.</summary>
        private static ManualLogSource Log => _assets?.Log?.Invoke() ?? CorePlugin.Log;

        /// <summary>The owner's tag on every gate line (<c>[tag]</c>, <c>[tag.Perf]</c>).</summary>
        private static string Tag => _assets?.LogTag ?? "Y4NGZCore.Lockdown";

        /// <summary>True while a lockdown holds the gates shut; false with no host.</summary>
        internal static bool Active => _instance != null && _instance._lockdownActive;

        /// <summary>
        /// Registers an owner's gate assets and installs the two entrance patches. Both mods register at
        /// plugin start. A higher <see cref="LockdownGateAssets.Priority"/> replaces the current owner; a
        /// lower or equal one is ignored, so of equal priorities the first registered stays. A winner
        /// arriving after gates were built leaves those gates until the next <see cref="End"/>; the next
        /// build uses it. The winner's missing prefab means no gate and the winner's one line, even if
        /// another owner has a prefab. Returns true when <paramref name="assets"/> are now the ones Core uses.
        /// </summary>
        internal static bool UseAssets(LockdownGateAssets assets)
        {
            if (assets == null)
                return false;

            if (_assets == null || assets.Priority > _assets.Priority)
                _assets = assets;

            InstallPatches();
            return ReferenceEquals(_assets, assets);
        }

        /// <summary>Asks the owner to start loading its slam, then builds the gates retracted over the next frames.</summary>
        internal static void Prepare()
        {
            _assets?.SlamClip?.Invoke();
            EnsureInstance();
            _instance.PrepareLockdownGatesLocal();
        }

        /// <summary>Builds the gates when none are built, at most once per retry interval; nothing without a prefab.</summary>
        internal static void EnsurePrepared()
        {
            EnsureInstance();
            _instance.EnsureLockdownGatesPreparedLocal();
        }

        /// <summary>Closes the gates, hides the entrance prompts and plays the slam; a lockdown already on stays as it is.</summary>
        internal static void Begin()
        {
            EnsureInstance();
            _instance.SetLockdown(active: true);
        }

        /// <summary>Plays the slam at the gates unless it already played this lockdown.</summary>
        internal static void PlaySlam()
        {
            EnsureInstance();
            _instance.PlayLockdownSlamLocal();
        }

        /// <summary>
        /// Opens and removes the gates and restores the entrance prompts. It is also the round reset: it
        /// clears every per-round gate state. With no host it returns and creates none.
        /// </summary>
        internal static void End()
        {
            if (_instance == null)
                return;

            _instance.SetLockdown(active: false);
        }

        private static void EnsureInstance()
        {
            if (_instance != null)
                return;

            var host = new GameObject("Y4NGZCore_LockdownGates") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<LockdownGates>();
        }

        /// <summary>
        /// Installs the two entrance prefixes once, each on its own: a failure writes one warning naming
        /// the method and what still works, and the other still installs.
        /// </summary>
        private static void InstallPatches()
        {
            if (_harmony != null)
                return;

            _harmony = new Harmony(CorePlugin.PluginGuid + ".lockdowngates");
            try
            {
                _harmony.CreateClassProcessor(typeof(ContainmentExitBlockPatch)).Patch();
            }
            catch (Exception ex)
            {
                CorePlugin.Log?.LogWarning(
                    $"[Y4NGZCore.Lockdown] Lockdown gate patch on EntranceTeleport.TeleportPlayer failed ({ex.GetType().Name}: {ex.Message}); "
                    + "the gates still close, but players can still use the entrances during a lockdown.");
                CorePlugin.Log?.LogDebug(ex);
            }

            try
            {
                _harmony.CreateClassProcessor(typeof(ContainmentEntranceOpenBlockPatch)).Patch();
            }
            catch (Exception ex)
            {
                CorePlugin.Log?.LogWarning(
                    $"[Y4NGZCore.Lockdown] Lockdown gate patch on EntranceTeleport.StartOpeningEntrance failed ({ex.GetType().Name}: {ex.Message}); "
                    + "the gates still close, but the main entrance door can still open behind a closed gate.");
                CorePlugin.Log?.LogDebug(ex);
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
        }

        private void Update()
        {
            if (!_lockdownActive || _preparedGatesClosedForActiveLockdown)
                return;

            if (!_gatesPrepared)
                EnsureLockdownGatesPreparedLocal();
            if (!_gatesPrepared)
                return;
            DisableInteriorEntranceInteractions();

            // A lockdown can begin while only the exterior teleports exist. When the paired
            // dungeon endpoints arrive, close the newly staged gates immediately for every
            // holder (contract, alarm, or drill), without replaying the activation slam.
            for (int i = 0; i < _lockdownPanels.Count; i++)
            {
                GameObject panel = _lockdownPanels[i];
                if (panel == null)
                    continue;

                ContainmentLockdownPanel animator = panel.GetComponent<ContainmentLockdownPanel>();
                if (animator != null)
                    animator.Close();
            }
            CloseMainEntranceLeafWithGate();

            _preparedGatesClosedForActiveLockdown = true;
            Log?.LogInfo($"[{Tag}] Containment lockdown closed gates prepared after paired dungeon endpoints became available.");
        }

        private void SetLockdown(bool active)
        {
            if (_lockdownActive == active && active)
                return;

            _lockdownActive = active;

            if (active)
            {
                _lockdownSlamPlayed = false;
                StopSlamRetry();
                _preparedGatesClosedForActiveLockdown = false;
                _mainEntranceLeafLatch.Reset();
                DisableInteriorEntranceInteractions();
                CloseLockdownGates();
            }
            else
            {
                _lockdownSlamPlayed = false;
                StopSlamRetry();
                _preparedGatesClosedForActiveLockdown = false;
                _mainEntranceLeafLatch.Reset();
                RestoreInteriorEntranceInteractions();
                ReleaseLockdownPanels();
            }
        }

        private void EnsureLockdownGatesPreparedLocal()
        {
            if (_gatesPrepared && _lockdownPanels.Count > 0)
                return;

            // The owner loads the prefab and reports its own miss; without one no gate is prepared.
            GameObject prefab = _assets?.Prefab?.Invoke();
            if (prefab == null)
                return;

            // Throttle: a failed build retries at most once per GatePrepareRetryInterval, not every frame.
            float now = Time.time;
            if (now < _nextGatePrepareAttemptTime)
                return;

            _nextGatePrepareAttemptTime = now + GatePrepareRetryInterval;
            bool logMissingAnchors = now >= _nextGateMissingAnchorLogTime;
            PrepareLockdownGatesLocal(logMissingAnchors);
            if (_gatesPrepared)
                _nextGateMissingAnchorLogTime = 0f;
            else if (logMissingAnchors)
                _nextGateMissingAnchorLogTime = now + GateMissingAnchorLogInterval;
        }

        private void PrepareLockdownGatesLocal(bool logMissingAnchors = true)
        {
            if ((_gatesPrepared && _lockdownPanels.Count > 0) || _gatePrepareCoroutine != null)
                return;

            ReleaseLockdownPanels(immediate: true);
            _gatePrepareCoroutine = StartCoroutine(PrepareLockdownGatesOverFrames(logMissingAnchors));
        }

        private IEnumerator PrepareLockdownGatesOverFrames(bool logMissingAnchors)
        {
            // StartCoroutine runs synchronously until its first yield. Defer all scene discovery so
            // callers such as Begin never inherit the preparation spike on their own frame.
            yield return null;

            float wallStart = Time.realtimeSinceStartup;
            double cpuMilliseconds = 0d;
            double slowestStepMilliseconds = 0d;
            int preparationFrames = 0;
            var anchors = new List<GateAnchor>();
            List<EntranceTeleport> entrances = FindAllEntrances();
            if (entrances.Count == 0)
            {
                if (logMissingAnchors)
                    Log?.LogWarning($"[{Tag}] Containment lockdown is waiting for entrance teleport endpoints.");
                _gatePrepareCoroutine = null;
                yield break;
            }

            List<IGrouping<int, EntranceTeleport>> pairs = entrances
                .GroupBy(entrance => entrance.entranceId)
                .ToList();
            bool incompletePairFound = false;
            for (int i = 0; i < pairs.Count; i++)
            {
                IGrouping<int, EntranceTeleport> pair = pairs[i];
                bool hasInterior = pair.Any(entrance => !entrance.isEntranceToBuilding);
                bool hasExterior = pair.Any(entrance => entrance.isEntranceToBuilding);
                if (hasInterior && hasExterior)
                    continue;

                incompletePairFound = true;
                if (logMissingAnchors)
                {
                    string missingSide = !hasInterior ? "interior" : "exterior";
                    Log?.LogInfo(
                        $"[{Tag}] Containment lockdown entrance {pair.Key} is waiting for its {missingSide} endpoint; " +
                        "preparation remains pending.");
                }
            }

            if (incompletePairFound)
            {
                _gatePrepareCoroutine = null;
                yield break;
            }

            long censusStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            Renderer[] sceneRenderers = FindObjectsByType<Renderer>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            double censusMilliseconds = ElapsedGatePreparationMilliseconds(censusStarted);
            cpuMilliseconds += censusMilliseconds;
            slowestStepMilliseconds = Math.Max(slowestStepMilliseconds, censusMilliseconds);
            LogSlowGatePreparationStep("renderer-census", -1, censusMilliseconds);
            preparationFrames++;
            yield return null;

            var rendererMatches = new Dictionary<int, EntranceDoorRendererMatch>();
            int rendererIndex = 0;
            while (rendererIndex < sceneRenderers.Length)
            {
                long sliceStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                int processed = 0;
                while (rendererIndex < sceneRenderers.Length &&
                    processed < GateRendererCensusItemsPerSlice)
                {
                    AccumulateEntranceDoorRendererMatches(
                        sceneRenderers[rendererIndex],
                        entrances,
                        rendererMatches);
                    rendererIndex++;
                    processed++;
                    if (ElapsedGatePreparationMilliseconds(sliceStarted) >= GateRendererCensusMillisecondsPerSlice)
                        break;
                }

                double sliceMilliseconds = ElapsedGatePreparationMilliseconds(sliceStarted);
                cpuMilliseconds += sliceMilliseconds;
                slowestStepMilliseconds = Math.Max(slowestStepMilliseconds, sliceMilliseconds);
                LogSlowGatePreparationStep("renderer-index", -1, sliceMilliseconds);
                preparationFrames++;
                yield return null;
            }

            // Door renderers are scored once for all endpoints. Anchor resolution below only
            // consumes the cached winner and measures the opening; it never walks the scene again.

            // Consume one cached doorway winner per frame, then stage at most one physical gate on
            // each following frame so opening measurement and object creation remain isolated.
            for (int pairIndex = 0; pairIndex < pairs.Count; pairIndex++)
            {
                var endpointPositions = new List<Vector3>();
                foreach (EntranceTeleport entrance in pairs[pairIndex]
                    .OrderBy(endpoint => endpoint.isEntranceToBuilding ? 1 : 0))
                {
                    Vector3 endpointPosition = GetEntrancePosition(entrance);
                    if (endpointPositions.Any(position => Vector3.SqrMagnitude(position - endpointPosition) < 0.0625f))
                        continue;

                    endpointPositions.Add(endpointPosition);
                    long stepStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (TryCreateEntranceGateAnchor(entrance, rendererMatches, out GateAnchor anchor))
                        anchors.Add(anchor);
                    double stepMilliseconds = ElapsedGatePreparationMilliseconds(stepStarted);
                    cpuMilliseconds += stepMilliseconds;
                    slowestStepMilliseconds = Math.Max(slowestStepMilliseconds, stepMilliseconds);
                    LogSlowGatePreparationStep("resolve-anchor", entrance.entranceId, stepMilliseconds);
                    preparationFrames++;
                    yield return null;
                }
            }

            if (anchors.Count == 0)
            {
                if (logMissingAnchors)
                    Log?.LogWarning($"[{Tag}] Containment lockdown found no usable paired entrance endpoints; gates will retry.");
                _gatePrepareCoroutine = null;
                yield break;
            }

            foreach (GateAnchor anchor in anchors)
            {
                long stepStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                GameObject panel = CreateGatePanel(anchor);
                if (panel != null)
                {
                    _lockdownPanels.Add(panel);
                    if (anchor.EntranceId == ContainmentEntranceLeafLatch.MainEntranceId)
                        _mainEntranceGateStaged = true;
                }
                double stepMilliseconds = ElapsedGatePreparationMilliseconds(stepStarted);
                cpuMilliseconds += stepMilliseconds;
                slowestStepMilliseconds = Math.Max(slowestStepMilliseconds, stepMilliseconds);
                LogSlowGatePreparationStep("stage-gate", anchor.EntranceId, stepMilliseconds);
                preparationFrames++;
                yield return null;
            }

            _gatesPrepared = _lockdownPanels.Count > 0;
            _gatePrepareCoroutine = null;
            if (_gatesPrepared)
            {
                float wallMilliseconds = (Time.realtimeSinceStartup - wallStart) * 1000f;
                Log?.LogInfo(
                    $"[{Tag}] Containment lockdown prepared {_lockdownPanels.Count} retracted physical gate(s) " +
                    $"across {preparationFrames} sliced frame(s): cpuMs={cpuMilliseconds:F2}, " +
                    $"slowestStepMs={slowestStepMilliseconds:F2}, wallMs={wallMilliseconds:F2}.");
            }
            else if (logMissingAnchors)
                Log?.LogWarning($"[{Tag}] Containment lockdown prepared 0 gates; entrance anchors are not available yet.");
        }

        private static double ElapsedGatePreparationMilliseconds(long started)
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000d /
                System.Diagnostics.Stopwatch.Frequency;
        }

        private static void LogSlowGatePreparationStep(string step, int entranceId, double milliseconds)
        {
            if (milliseconds < GatePreparationSlowStepMilliseconds)
                return;

            Log?.LogWarning(
                $"[{Tag}.Perf] Containment lockdown {step} exceeded the slice budget: " +
                $"entranceId={entranceId}, elapsedMs={milliseconds:F2}.");
        }

        private void CloseLockdownGates()
        {
            PrepareLockdownGatesLocal();

            foreach (GameObject panel in _lockdownPanels)
            {
                if (panel == null)
                    continue;

                ContainmentLockdownPanel animator = panel.GetComponent<ContainmentLockdownPanel>();
                if (animator != null)
                    animator.Close();
            }
            CloseMainEntranceLeafWithGate();

            _preparedGatesClosedForActiveLockdown =
                _gatesPrepared && _lockdownPanels.Count > 0;

            PlayLockdownSlamLocal();

            Log?.LogInfo($"[{Tag}] Containment lockdown gate close started for {_lockdownPanels.Count} physical gate(s); slam triggered.");
        }

        // The vanilla leaf closes locally on every peer in the frame its gate closes; the
        // close sends no network message (each peer runs this from its own lockdown transition).
        // The latch catches everything, so a failed leaf close never skips the slam and the
        // bookkeeping after it.
        private void CloseMainEntranceLeafWithGate()
        {
            string line = _mainEntranceLeafLatch.OnGatesClosed(_mainEntranceGateStaged, FindEntranceLeaves);
            if (line != null)
                Log?.LogInfo($"[{Tag}] Containment lockdown " + line);
        }

        private static IEnumerable<IContainmentEntranceLeaf> FindEntranceLeaves()
        {
            return FindAllEntrances().Select(entrance => (IContainmentEntranceLeaf)new EntranceTeleportLeaf(entrance));
        }

        private void ReleaseLockdownPanels(bool immediate = false)
        {
            if (_gatePrepareCoroutine != null)
            {
                StopCoroutine(_gatePrepareCoroutine);
                _gatePrepareCoroutine = null;
            }

            foreach (GameObject panel in _lockdownPanels)
            {
                if (panel == null)
                    continue;

                var animator = panel.GetComponent<ContainmentLockdownPanel>();
                if (!immediate && animator != null)
                    animator.OpenAndDestroy();
                else
                    Destroy(panel);
            }

            if (_lockdownPanels.Count > 0 && !immediate)
                Log?.LogInfo($"[{Tag}] Containment lockdown released {_lockdownPanels.Count} gate(s).");

            _lockdownPanels.Clear();
            _mainEntranceGateStaged = false;
            _gatesPrepared = false;
            _preparedGatesClosedForActiveLockdown = false;
            _mainEntranceLeafLatch.Reset();
            if (!immediate)
            {
                _nextGatePrepareAttemptTime = 0f;
                _nextGateMissingAnchorLogTime = 0f;
            }
        }
    }
}
