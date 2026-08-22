using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using DunGen;
using GameNetcodeStuff;
using HarmonyLib;
using Y4NGZCompany.Facility.Interior.Placement;
using Y4NGZCompany.Facility.Interior.Placement.Authored;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.BlackoutAudit;
using Y4NGZCompany.Contracts.Survey;
using Y4NGZCompany.Contracts.Whistleblower;
using Y4NGZCompany.Contracts.ContainmentBreach;
using Y4NGZCompany.Contracts.Defuse;
using Y4NGZCompany.Contracts.Payload;
using Y4NGZCompany.Contracts.WasteDisposal;
using Y4NGZCompany.Contracts.PestControl;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCompany.Core.Compat;
namespace Y4NGZCompany.Contracts._Shared
{
    internal static class MoonContractState
    {
        private static readonly MoonContractType[] ContractPool =
        {
            MoonContractType.None,
            MoonContractType.None,
            MoonContractType.Whistleblower,
            MoonContractType.BlackoutAudit,
            MoonContractType.ShadowRaid,
            MoonContractType.ContainmentBreach,
            MoonContractType.Survey,
            MoonContractType.Defuse,
            MoonContractType.Payload,
            MoonContractType.PestControl,
            MoonContractType.WasteDisposal
        };

        private static readonly Dictionary<int, MoonContractType> Assignments =
            new Dictionary<int, MoonContractType>();
        private static readonly Dictionary<int, MoonContractType> LockedAssignments =
            new Dictionary<int, MoonContractType>();
        private const string AssignmentSnapshotMessage = "Y4NGZCompany.ContractAssignments.v2";
        private const string BlackoutZoneSnapshotMessage = "Y4NGZCompany.BlackoutZones.v1";
        // #435: latch the CustomMessagingManager, not the NetworkManager. NGO builds a fresh
        // messaging manager on every StartHost/StartClient while NetworkManager.Singleton lives
        // for the whole process, so a NetworkManager-keyed guard skips registration entirely in
        // the second lobby of one session and no snapshot ever arrives.
        private static CustomMessagingManager _assignmentMessaging;
        private static float _nextAssignmentSnapshotAt;
        private static Dictionary<string, List<string>> _constellationMoonMap;
        private static DateTime _constellationMoonMapWriteTimeUtc = DateTime.MinValue;

        private static int _assignmentCycleKey = int.MinValue;
        private static int _assignmentSeed = int.MinValue;
        private static MoonContractType _lastRuntimeContract = MoonContractType.None;
        private const float WhistleblowerGuardSweepIntervalSeconds = 2f;
        private static float _nextWhistleblowerGuardSweepAt;
        private static readonly List<EnemyAI> WhistleblowerEnemySweepBuffer = new List<EnemyAI>();
        private static WhistleblowerEnemyAI _whistleblowerEnemy;
        private static int _whistleblowerEscapeCount;
        private static bool _whistleblowerNeutralized;
        private static bool _blackoutInitialized;
        private static BlackoutAuditLever _blackoutLever;
        private static BreakerBox _blackoutBreaker;
        private const string BlackoutFallbackBreakerNamePrefix = "BlackoutAuditFallbackBreakerBox";
        private const float BlackoutBreakerDefaultMountHeight = 1.15f;
        private const float BlackoutBreakerDefaultWallInset = 0.22f;
        private const float BlackoutBreakerMaxWallProbeDistance = 2.4f;
        private const float BlackoutBreakerMarkerMatchRadius = 2f;
        private const float BlackoutBreakerMaxPlanFloorGap = 1.25f;
        private static bool _blackoutCompleted;
        private static bool _blackoutUnsupportedThisRound;
        private static bool _blackoutPowerForced;
        private static bool _blackoutForceInProgress;
        private static float _blackoutNextPowerForceTime;
        private static float _blackoutNextLightAuditTime;
        private static readonly List<BlackoutBreakerZone> BlackoutBreakerZones = new List<BlackoutBreakerZone>();
        private static readonly List<BlackoutPoweredFixture> BlackoutPoweredFixtures = new List<BlackoutPoweredFixture>();
        private static readonly List<BlackoutBreakerSpawnCurveOverride> BlackoutBreakerSpawnCurveOverrides =
            new List<BlackoutBreakerSpawnCurveOverride>();
        private static IndoorMapHazard[] _blackoutOriginalIndoorMapHazards;
        private static SelectableLevel _blackoutOriginalIndoorMapHazardsLevel;
        private static float _blackoutZoneEnforceUntil;
        private static float _blackoutNextAmbientPulseTime;
        private static float _blackoutAmbientPulseEndTime;
        private static int _blackoutAmbientPulseZoneIndex = -1;
        private static int _blackoutOriginalIncreasedMapHazardSpawnRateIndex = int.MinValue;
        private static int _blackoutBreakerMapObjectMarkerCount = -1;
        private static int _blackoutBreakerSyncedSourceCount = -1;
        private static readonly Dictionary<Light, BlackoutNightVisionState> BlackoutSuppressedNightVision =
            new Dictionary<Light, BlackoutNightVisionState>();
        // #290: at audit start the NightVision sweep walked all 32 player slots and the
        // light audit walked every scene Light in the same frame, which the 2026-08-05
        // profiler measured as a single 1,150 ms UpdateActiveContractMechanics call.
        // Both sweeps are now cursor-sliced across RoundManager.Update passes; the end
        // state is unchanged, only the per-frame cost is bounded.
        private const int BlackoutNightVisionSlotsPerPass = 4;
        private const int BlackoutLightAuditLightsPerPass = 48;
        private const int BlackoutLightAuditSummaryExamples = 3;
        private const int BlackoutLightAuditVerboseDetailLines = 12;
        private static int _blackoutNightVisionSweepCursor;
        private static Light[] _blackoutLightAuditPending;
        private static int _blackoutLightAuditCursor;
        private static Bounds[] _blackoutLightAuditTileBounds;
        private static HashSet<Light> _blackoutLightAuditTrackedLights;
        private static List<BlackoutLightAuditRecord> _blackoutLightAuditSuspects;
        private static Transform _blackoutLightAuditPlayerTransform;
        private static Transform _blackoutLightAuditCameraTransform;
        private static int _blackoutLightAuditEnabledCount;
        private static int _blackoutLightAuditInsideDungeonCount;
        private static int _blackoutLightAuditUntrackedCount;
        private static int _salvageKnownTotalValue;
        private static bool _containmentStarted;
        private static bool _containmentCompleted;
        private static float _containmentInsideSeconds;
        private static float _containmentNextWaveTime;
        private static float _containmentNextUpdateTime;
        private static float _containmentLastUpdateTime;
        private static float _containmentEntryTime;
        private static float _containmentLockdownWarningTime;
        private static float _containmentLockdownStartTime;
        private static float _containmentNextPowerRestoreTime;
        // Fixed length of the wave-start alarm pulse (blackout + fixture/lens
        // strobe); presentation only, never detection-driven.
        private const float ContainmentWaveAlarmPulseSeconds = 7f;
        private static int _containmentWave;
        // #406: highest wave already credited as survived, so a wave pays exactly once.
        private static int _containmentCreditedWave;
        private static System.Random _containmentRandom;
        private static List<ContainmentEnemyCandidate> _containmentEnemyPool;
        private static List<EnemyVent> _containmentVents;
        private static bool _containmentLockdownLinePlayed;
        private static bool _containmentLockedDown;
        // True while the Containment Breach contract itself is holding the
        // lockdown gates closed. Other lockdown users (protocol drill, CCTV
        // alarm) must not release the shared gates while this holds.
        internal static bool ContainmentLockdownHeld => _containmentLockedDown && !_containmentCompleted;
        private static bool _containmentEndSequencePlayed;
        private static bool _containmentPowerRestored;
        private static List<SurveyTarget> _surveyTargets;
        private static bool _surveyTargetsInitialized;
        private static bool _surveyDeliveryRequested;
        private static bool _surveyDronesDelivered;
        private static Item _surveyDroneItemProperties;
        private static MethodInfo _surveyDropshipLandMethod;

        internal static void RefreshAssignments(string reason, bool force = false, bool clearLocks = false)
        {
            TryRegisterAssignmentSnapshotHandler();
            var start = StartOfRound.Instance;
            if (start == null || start.levels == null)
                return;

            // Connected clients never roll locally: the host snapshot
            // (OnAssignmentSnapshot) is authoritative. A local roll would use this
            // machine's own map seed, quota state, and unsynced weight config, so the
            // terminal could list a contract the host never assigned — and the host's
            // next snapshot would silently replace it after routing.
            if (IsAssignmentAuthorityRemote())
                return;

            int cycleKey = BuildCycleKey(start);
            if (!force && Assignments.Count > 0)
            {
                if (!start.inShipPhase)
                    return;
                if (_assignmentCycleKey == cycleKey)
                    return;
            }

            // Locked (routed-to) contracts survive re-rolls so the contract the
            // terminal listed at route time is still the one active on landing,
            // even though the cycle key shifts with quota/day state and the map
            // seed changes at StartGame. Locks are wiped only when a new orbit
            // begins (clearLocks, from SetShipReadyToLand).
            if (clearLocks)
                LockedAssignments.Clear();

            Assignments.Clear();
            _assignmentCycleKey = cycleKey;
            _assignmentSeed = BuildAssignmentSeed(start, cycleKey);

            for (int i = 0; i < start.levels.Length; i++)
            {
                var level = start.levels[i];
                if (level == null)
                    continue;

                MoonContractType contract = PickContractForLevel(level, _assignmentSeed);
                Assignments[i] = contract;

                if (level.levelID >= 0 && level.levelID != i && !Assignments.ContainsKey(level.levelID))
                    Assignments[level.levelID] = contract;
            }

            // Keep Assignments in agreement with surviving locks so snapshots,
            // logs, and direct Assignments readers all report the locked value.
            foreach (var locked in LockedAssignments)
                Assignments[locked.Key] = locked.Value;

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Refreshed assignments ({reason}, cycle={cycleKey}, seed={_assignmentSeed}, mapSeed={start.randomMapSeed}).");
            LogAssignmentSnapshot(start, reason);
            if (NetworkManager.Singleton?.IsServer == true)
                SendAssignmentSnapshot();
            MoonContractShipMonitor.RefreshCurrent();
        }

        private static void LogAssignmentSnapshot(StartOfRound start, string reason)
        {
            if (start?.levels == null)
                return;

            var entries = new List<string>();
            for (int i = 0; i < start.levels.Length; i++)
            {
                SelectableLevel level = start.levels[i];
                if (level == null)
                    continue;

                Assignments.TryGetValue(i, out MoonContractType contract);
                if (contract != MoonContractType.None || ReferenceEquals(level, start.currentLevel))
                    entries.Add($"{i}:{FormatLevelForLog(level)}={contract}");
            }

            string activeAssignments = entries.Count > 0
                ? string.Join("; ", entries)
                : "no non-salvage assignments";

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Assignment snapshot ({reason}): {GetCurrentContractDebugContext()}; assignments={activeAssignments}");
        }

        /// <summary>Resets the round's contract runtime. <paramref name="deferEntityTeardown"/> is
        /// passed straight through to the escalations (#540): at ship-leave their spawned entities
        /// stay standing until vanilla's own end-of-round sweep clears the moon, while every flag,
        /// timer and ledger here still resets on the spot.</summary>
        internal static void ResetRunState(bool deferEntityTeardown = false)
        {
            // #406: the progression replay ledger is deliberately NOT cleared here. This method is
            // called from ShipLeave_Postfix immediately after the round's ContractCompleted /
            // ContractFailed events are published, so clearing it here would delete exactly the
            // events a client is most likely to still be missing. The ledger is keyed by round id
            // inside ContractProgressionNetwork and expires on the next round's first event.
            BlackoutBreakerActorLatch.Clear();
            _containmentCreditedWave = 0;
            MoonEscalationState.ResetRunState(deferEntityTeardown);
            PayloadContract.ResetRunState();
            WasteDisposalContract.ResetRunState();
            PestControlContract.ResetRunState();
            _lastRuntimeContract = MoonContractType.None;
            _nextWhistleblowerGuardSweepAt = 0f;
            WhistleblowerEnemySweepBuffer.Clear();
            ClearWhistleblowerEnemyReference();
            _whistleblowerEscapeCount = 0;
            _whistleblowerNeutralized = false;
            ResetBlackoutRuntimeState("run reset");
            _salvageKnownTotalValue = 0;
            _containmentStarted = false;
            _containmentCompleted = false;
            _containmentInsideSeconds = 0f;
            _containmentNextWaveTime = 0f;
            _containmentNextUpdateTime = 0f;
            _containmentLastUpdateTime = 0f;
            _containmentEntryTime = 0f;
            _containmentLockdownWarningTime = 0f;
            _containmentLockdownStartTime = 0f;
            _containmentNextPowerRestoreTime = 0f;
            _containmentWave = 0;
            _containmentRandom = null;
            _containmentEnemyPool = null;
            _containmentVents = null;
            _containmentLockdownLinePlayed = false;
            _containmentLockedDown = false;
            _containmentEndSequencePlayed = false;
            _containmentPowerRestored = false;
            ContainmentWaveHunter.ResetRunState();
            ContainmentBreachDirector.ResetDirector();
            // #393: the CCTV round reset that used to run here moved into LethalCCTV's own
            // CctvRoundLifecyclePatches, which hooks the same vanilla moments this method is
            // called from. Reaching across for it would be a hard reference to an optional
            // plugin, and a reflective call would only re-time work that plugin already does.
            InteriorAnchorService.ResetRunState();
            InteriorInjectionService.ResetRunState();
            ShadowRaidContract.ResetRunState();
            AuthoredInteriorTileInjectionService.ResetRunState();
            AuthoredPlacementRoundReport.ResetRound();
            _surveyTargets = null;
            _surveyTargetsInitialized = false;
            _surveyDeliveryRequested = false;
            _surveyDronesDelivered = false;
            _surveyDroneItemProperties = null;
            DefuseContract.ResetRunState();
            ContractSpatialAudio.ResetRunState();
            CodeRebirthCrashedShipObjectiveState.ResetRunState();
            ShipPowerEscalationObjectiveState.ResetRunState();
        }

        private static void ResetBlackoutRuntimeState(string reason)
        {
            bool hadBlackoutRuntimeState = _blackoutPowerForced
                || _blackoutInitialized
                || _blackoutBreaker != null
                || _blackoutLever != null
                || BlackoutBreakerZones.Count > 0
                || BlackoutPoweredFixtures.Count > 0
                || BlackoutSuppressedNightVision.Count > 0;

            if (_blackoutPowerForced || _blackoutInitialized || _blackoutBreaker != null)
            {
                RestoreBlackoutPower();
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout Audit restored facility power during {reason}.");
            }
            else
            {
                RestoreBlackoutPlayerNightVision();
            }

            DestroyBlackoutLever();
            ClearBlackoutZoneState(destroySpawnedBreakers: true);
            _blackoutBreaker = null;
            _blackoutInitialized = false;
            _blackoutCompleted = false;
            _blackoutUnsupportedThisRound = false;
            _blackoutPowerForced = false;
            _blackoutForceInProgress = false;
            _blackoutNextPowerForceTime = 0f;
            _blackoutNextLightAuditTime = 0f;
            _blackoutNightVisionSweepCursor = 0;
            ResetBlackoutLightAuditPass();
            _blackoutZoneEnforceUntil = 0f;
            _blackoutBreakerMapObjectMarkerCount = -1;
            _blackoutBreakerSyncedSourceCount = -1;
            RestoreBlackoutVanillaBreakerSpawnCurves(RoundManager.Instance);

            if (hadBlackoutRuntimeState)
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Blackout Audit runtime state cleared ({reason}).");
        }

        internal static MoonContractType GetCurrentContract()
        {
            var start = StartOfRound.Instance;
            if (start == null || start.currentLevel == null)
                return MoonContractType.None;
            return GetContractForLevel(start.currentLevel);
        }

        internal static char GetCurrentRiskTier()
        {
            return GetRiskTier(StartOfRound.Instance?.currentLevel);
        }

        internal static float GetRewardPenaltyFractionForCurrentMoon()
        {
            int percent = ContractConfigRules.GetTierInt(
                ContractConfigRules.ParseTierIntMap(ContractsBootstrap.ContractRewardPenaltyPercentByTier?.Value),
                GetCurrentRiskTier(),
                25);
            return Mathf.Clamp(percent, 0, 100) / 100f;
        }

        internal static int GetSurveyDroneCountForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.SurveyBalance.DroneCount(GetCurrentRiskTier()), 1, 8);
        }

        internal static int GetBlackoutBreakerCountForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.BlackoutBalance.ForRisk(GetCurrentRiskTier()).BreakerCount.Value, 1, 3);
        }

        private static int GetBlackoutAmbientFlickerIntervalSecondsForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.BlackoutBalance.ForRisk(GetCurrentRiskTier()).AmbientFlickerIntervalSeconds.Value, 20, 180);
        }

        internal static bool TryPrepareBlackoutVanillaBreakerSpawns(RoundManager round, out string reason)
        {
            RestoreBlackoutVanillaBreakerSpawnCurves(round);
            reason = "not a Blackout Audit round";
            if (round?.currentLevel == null)
            {
                reason = "round/current level unavailable";
                return false;
            }

            if (GetCurrentContract() != MoonContractType.BlackoutAudit)
                return false;

            int targetCount = GetBlackoutBreakerCountForCurrentMoon();
            RecordBlackoutBreakerSpawnSourceCounts();

            IndoorMapHazard[] hazards = round.currentLevel.indoorMapHazards ?? Array.Empty<IndoorMapHazard>();

            int hazardIndex = -1;
            IndoorMapHazard breakerHazard = null;
            for (int i = 0; i < hazards.Length; i++)
            {
                IndoorMapHazard hazard = hazards[i];
                if (!IsBreakerBoxHazard(hazard))
                    continue;

                hazardIndex = i;
                breakerHazard = hazard;
                break;
            }

            if (breakerHazard == null)
            {
                if (!TryCreateBlackoutBreakerHazardFromSpawnMarkers(round, out breakerHazard, out reason))
                    return false;

                _blackoutOriginalIndoorMapHazards = round.currentLevel.indoorMapHazards;
                _blackoutOriginalIndoorMapHazardsLevel = round.currentLevel;
                hazards = hazards.Concat(new[] { breakerHazard }).ToArray();
                round.currentLevel.indoorMapHazards = hazards;
                hazardIndex = hazards.Length - 1;
            }

            BlackoutBreakerSpawnCurveOverrides.Add(new BlackoutBreakerSpawnCurveOverride
            {
                Hazard = breakerHazard,
                OriginalCurve = breakerHazard.numberToSpawn
            });
            breakerHazard.numberToSpawn = AnimationCurve.Constant(0f, 1f, targetCount);

            if (round.increasedMapHazardSpawnRateIndex == hazardIndex)
            {
                _blackoutOriginalIncreasedMapHazardSpawnRateIndex = round.increasedMapHazardSpawnRateIndex;
                round.increasedMapHazardSpawnRateIndex = -1;
            }

            reason = $"forcing vanilla breaker hazard count to {targetCount}";
            return true;
        }

        private static void RecordBlackoutBreakerSpawnSourceCounts()
        {
            _blackoutBreakerMapObjectMarkerCount = CountBlackoutBreakerMapObjectMarkers();
            _blackoutBreakerSyncedSourceCount = CountBlackoutBreakerSyncedSources();
        }

        private static int CountBlackoutBreakerMapObjectMarkers()
        {
            RandomMapObject[] markers = UnityEngine.Object.FindObjectsOfType<RandomMapObject>();
            if (markers == null || markers.Length == 0)
                return 0;

            int count = 0;
            foreach (RandomMapObject marker in markers)
            {
                if (marker?.spawnablePrefabs == null)
                    continue;

                if (marker.spawnablePrefabs.Any(IsBreakerBoxPrefab))
                    count++;
            }

            return count;
        }

        private static int CountBlackoutBreakerSyncedSources()
        {
            return CollectBlackoutBreakerSyncedMarkers().Count;
        }

        private static List<SpawnSyncedObject> CollectBlackoutBreakerSyncedMarkers()
        {
            var markers = new List<SpawnSyncedObject>();
            SpawnSyncedObject[] sources = UnityEngine.Object.FindObjectsOfType<SpawnSyncedObject>();
            if (sources == null)
                return markers;

            foreach (SpawnSyncedObject source in sources)
            {
                if (source != null && IsBreakerBoxPrefab(source.spawnPrefab))
                    markers.Add(source);
            }

            return markers;
        }

        /// <summary>
        /// Per-marker detail for the capability audit: vanilla spawns one breaker per synced
        /// marker, so a marker with no live breaker beside it is a mount the mod can claim.
        /// Logging the pairing is what proves (or disproves) that 1:1 relationship on flows we
        /// have never captured.
        /// </summary>
        private static string DescribeBlackoutBreakerSyncedMarkers(IReadOnlyList<BreakerBox> liveBreakers)
        {
            List<SpawnSyncedObject> markers = CollectBlackoutBreakerSyncedMarkers();
            if (markers.Count == 0)
                return "<none>";

            var parts = new List<string>(markers.Count);
            for (int i = 0; i < markers.Count; i++)
            {
                Transform marker = markers[i]?.transform;
                if (marker == null)
                    continue;

                Vector3 position = marker.position;
                bool claimed = liveBreakers != null
                    && HasBlackoutBreakerNear(liveBreakers, position, BlackoutBreakerMarkerMatchRadius);
                Tile tile = FindBlackoutTileForPosition(position);
                parts.Add($"[{i}] pos=({position.x:0.0},{position.y:0.0},{position.z:0.0}) tile='{(tile != null ? tile.name : "<none>")}' live={claimed}");
            }

            return parts.Count > 0 ? string.Join(" ", parts) : "<none>";
        }

        private static bool HasBlackoutBreakerNear(IReadOnlyList<BreakerBox> breakers, Vector3 position, float radius)
        {
            if (breakers == null)
                return false;

            float radiusSqr = radius * radius;
            for (int i = 0; i < breakers.Count; i++)
            {
                BreakerBox breaker = breakers[i];
                if (breaker == null || breaker.transform == null)
                    continue;
                if ((breaker.transform.position - position).sqrMagnitude <= radiusSqr)
                    return true;
            }

            return false;
        }

        private static void LogBlackoutBreakerCapabilityAudit(
            int targetCount,
            int vanillaCount,
            int actualCount,
            int effectiveCount,
            int fallbackSpawned,
            IReadOnlyList<BreakerBox> breakers)
        {
            int markerCount = _blackoutBreakerMapObjectMarkerCount >= 0
                ? _blackoutBreakerMapObjectMarkerCount
                : CountBlackoutBreakerMapObjectMarkers();
            int syncedSourceCount = _blackoutBreakerSyncedSourceCount >= 0
                ? _blackoutBreakerSyncedSourceCount
                : CountBlackoutBreakerSyncedSources();
            string flowName = GetCurrentBlackoutDungeonFlowName();

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Blackout breaker capability audit: {GetCurrentContractDebugContext()}, flow='{flowName}', target={targetCount}, mapObjectMarkers={markerCount}, syncedSources={syncedSourceCount}, vanillaBreakers={vanillaCount}, fallbackSpawned={fallbackSpawned}, actualBreakers={actualCount}, effectiveZones={effectiveCount}, supportsTwo={effectiveCount >= 2}, supportsThree={effectiveCount >= 3}.");
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Blackout breaker synced markers: {DescribeBlackoutBreakerSyncedMarkers(breakers)}.");
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Blackout breaker boxes: {DescribeBlackoutBreakers(breakers)}.");
        }

        private static string DescribeBlackoutBreakers(IReadOnlyList<BreakerBox> breakers)
        {
            if (breakers == null || breakers.Count == 0)
                return "<none>";

            var parts = new List<string>(breakers.Count);
            for (int i = 0; i < breakers.Count; i++)
            {
                BreakerBox breaker = breakers[i];
                if (breaker == null || breaker.transform == null)
                    continue;

                Vector3 position = breaker.transform.position;
                Tile tile = FindBlackoutTileForPosition(position);
                bool spawnedByBlackout = breaker.name != null
                    && breaker.name.StartsWith(BlackoutFallbackBreakerNamePrefix, StringComparison.Ordinal);
                string floor = InteriorAnchorService.TryResolveFloorPosition(position + Vector3.up * 0.75f, out Vector3 floorPoint)
                    ? $"{position.y - floorPoint.y:0.00}"
                    : "<no-floor>";
                parts.Add($"[{i}] name='{breaker.name}' pos=({position.x:0.0},{position.y:0.0},{position.z:0.0}) tile='{(tile != null ? tile.name : "<none>")}' aboveFloor={floor} modSpawned={spawnedByBlackout}");
            }

            return parts.Count > 0 ? string.Join(" ", parts) : "<none>";
        }

        private static string GetCurrentBlackoutDungeonFlowName()
        {
            RoundManager round = RoundManager.Instance;
            if (round != null && round.currentDungeonType >= 0)
                return GetDungeonFlowName(round, round.currentDungeonType);

            try
            {
                return round?.dungeonGenerator?.Generator?.DungeonFlow?.name ?? "<unknown>";
            }
            catch
            {
                return "<unknown>";
            }
        }

        internal static void RestoreBlackoutVanillaBreakerSpawnCurves(RoundManager round = null)
        {
            for (int i = 0; i < BlackoutBreakerSpawnCurveOverrides.Count; i++)
            {
                BlackoutBreakerSpawnCurveOverride restore = BlackoutBreakerSpawnCurveOverrides[i];
                if (restore?.Hazard == null)
                    continue;

                restore.Hazard.numberToSpawn = restore.OriginalCurve;
            }

            BlackoutBreakerSpawnCurveOverrides.Clear();
            if (_blackoutOriginalIndoorMapHazardsLevel != null
                && round?.currentLevel == _blackoutOriginalIndoorMapHazardsLevel)
            {
                round.currentLevel.indoorMapHazards = _blackoutOriginalIndoorMapHazards;
            }

            _blackoutOriginalIndoorMapHazards = null;
            _blackoutOriginalIndoorMapHazardsLevel = null;
            if (round != null && _blackoutOriginalIncreasedMapHazardSpawnRateIndex != int.MinValue)
            {
                round.increasedMapHazardSpawnRateIndex = _blackoutOriginalIncreasedMapHazardSpawnRateIndex;
                _blackoutOriginalIncreasedMapHazardSpawnRateIndex = int.MinValue;
            }
        }

        private static bool TryCreateBlackoutBreakerHazardFromSpawnMarkers(
            RoundManager round,
            out IndoorMapHazard hazard,
            out string reason)
        {
            hazard = null;
            reason = "no breaker-capable vanilla map-object markers found";
            GameObject prefab = FindBlackoutBreakerSpawnPrefab();
            if (prefab == null)
                return false;

            var hazardType = ScriptableObject.CreateInstance<IndoorMapHazardType>();
            hazardType.name = "BlackoutAuditTemporaryBreakerHazard";
            hazardType.prefabToSpawn = prefab;
            if (!TryCopyBlackoutBreakerHazardTemplate(hazardType)
                && !TryCopyBlackoutBreakerSpawnableMapObjectTemplate(round?.currentLevel, prefab, hazardType))
            {
                ApplyDefaultBlackoutBreakerHazardFlags(hazardType);
            }

            hazard = new IndoorMapHazard
            {
                hazardType = hazardType,
                numberToSpawn = AnimationCurve.Constant(0f, 1f, 0f)
            };
            reason = $"temporary vanilla breaker hazard from spawn marker prefab '{prefab.name}'";
            return true;
        }

        private static GameObject FindBlackoutBreakerSpawnPrefab()
        {
            RandomMapObject[] markers = UnityEngine.Object.FindObjectsOfType<RandomMapObject>();
            if (markers != null)
            {
                foreach (RandomMapObject marker in markers)
                {
                    if (marker?.spawnablePrefabs == null)
                        continue;

                    foreach (GameObject prefab in marker.spawnablePrefabs)
                    {
                        if (IsBreakerBoxPrefab(prefab))
                            return prefab;
                    }
                }
            }

            SelectableLevel level = RoundManager.Instance?.currentLevel;
            if (level?.spawnableMapObjects != null)
            {
                foreach (SpawnableMapObject mapObject in level.spawnableMapObjects)
                {
                    if (IsBreakerBoxPrefab(mapObject?.prefabToSpawn))
                        return mapObject.prefabToSpawn;
                }
            }

            return null;
        }

        private static bool TryCopyBlackoutBreakerHazardTemplate(IndoorMapHazardType destination)
        {
            IndoorMapHazardType[] templates = Resources.FindObjectsOfTypeAll<IndoorMapHazardType>();
            if (templates == null)
                return false;

            foreach (IndoorMapHazardType template in templates)
            {
                if (template == null || !IsBreakerBoxPrefab(template.prefabToSpawn))
                    continue;

                CopyBlackoutBreakerHazardFlags(destination, template);
                return true;
            }

            return false;
        }

        private static bool TryCopyBlackoutBreakerSpawnableMapObjectTemplate(
            SelectableLevel level,
            GameObject prefab,
            IndoorMapHazardType destination)
        {
            if (level?.spawnableMapObjects == null)
                return false;

            foreach (SpawnableMapObject template in level.spawnableMapObjects)
            {
                if (template == null || template.prefabToSpawn != prefab)
                    continue;

                destination.spawnFacingAwayFromWall = template.spawnFacingAwayFromWall;
                destination.spawnFacingWall = template.spawnFacingWall;
                destination.spawnWithBackToWall = template.spawnWithBackToWall;
                destination.spawnWithBackFlushAgainstWall = template.spawnWithBackFlushAgainstWall;
                destination.requireDistanceBetweenSpawns = template.requireDistanceBetweenSpawns;
                destination.disallowSpawningNearEntrances = template.disallowSpawningNearEntrances;
                return true;
            }

            return false;
        }

        private static void CopyBlackoutBreakerHazardFlags(IndoorMapHazardType destination, IndoorMapHazardType source)
        {
            destination.spawnFacingAwayFromWall = source.spawnFacingAwayFromWall;
            destination.spawnFacingWall = source.spawnFacingWall;
            destination.spawnWithBackToWall = source.spawnWithBackToWall;
            destination.spawnWithBackFlushAgainstWall = source.spawnWithBackFlushAgainstWall;
            destination.requireDistanceBetweenSpawns = source.requireDistanceBetweenSpawns;
            destination.disallowSpawningNearEntrances = source.disallowSpawningNearEntrances;
            destination.allowInMineshaft = source.allowInMineshaft;
        }

        private static void ApplyDefaultBlackoutBreakerHazardFlags(IndoorMapHazardType hazardType)
        {
            hazardType.spawnFacingAwayFromWall = true;
            hazardType.spawnFacingWall = false;
            hazardType.spawnWithBackToWall = true;
            hazardType.spawnWithBackFlushAgainstWall = true;
            hazardType.requireDistanceBetweenSpawns = true;
            hazardType.disallowSpawningNearEntrances = true;
            hazardType.allowInMineshaft = true;
        }

        private static bool IsBreakerBoxHazard(IndoorMapHazard hazard)
        {
            GameObject prefab = hazard?.hazardType?.prefabToSpawn;
            return IsBreakerBoxPrefab(prefab);
        }

        private static bool IsBreakerBoxPrefab(GameObject prefab)
        {
            return prefab != null
                && (prefab.GetComponent<BreakerBox>() != null
                    || prefab.GetComponentInChildren<BreakerBox>(true) != null);
        }

        internal static float GetShadowRaidDrillDurationSecondsForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.ShadowRaidBalance.ForRisk(GetCurrentRiskTier()).DrillDurationSeconds.Value, 5f, 300f);
        }

        internal static int GetShadowRaidContainerCountForCurrentMoon(int availableCount)
        {
            if (availableCount <= 0)
                return 0;

            int count = ContractsBootstrap.ShadowRaidBalance.ForRisk(GetCurrentRiskTier()).ContainerCount.Value;
            return Mathf.Clamp(count, 1, availableCount);
        }

        internal static int GetContainmentWaveCountForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).WaveCount.Value, 1, 8);
        }

        internal static int GetContainmentWaveDurationSecondsForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).WaveDurationSeconds.Value, 15, 300);
        }

        internal static char GetRiskTier(SelectableLevel level)
        {
            return ContractConfigRules.ResolveRiskTier(level?.riskLevel ?? string.Empty);
        }

        internal static string GetCurrentContractDebugContext()
        {
            var start = StartOfRound.Instance;
            SelectableLevel currentLevel = start?.currentLevel;
            MoonContractType contract = currentLevel != null ? GetContractForLevel(currentLevel) : MoonContractType.None;
            return $"current={FormatLevelForLog(currentLevel)}, contract={contract}, display='{MoonContractCatalog.Get(contract).DisplayName}'";
        }

        internal static string GetLevelDebugName(SelectableLevel level)
        {
            return FormatLevelForLog(level);
        }

        internal static MoonContractType GetContractForLevel(int levelIndex)
        {
            var start = StartOfRound.Instance;
            if (start == null || start.levels == null || levelIndex < 0 || levelIndex >= start.levels.Length)
                return MoonContractType.None;
            return GetContractForLevel(start.levels[levelIndex]);
        }

        internal static MoonContractType GetContractForLevelId(int levelId)
        {
            SelectableLevel level = FindLevelById(levelId);
            if (level != null)
                return GetContractForLevel(level);

            if (Assignments.Count == 0)
                RefreshAssignments("lazy level id lookup", force: true);

            if (Assignments.TryGetValue(levelId, out var assigned))
                return assigned;

            return MoonContractType.None;
        }

        internal static MoonContractType GetContractForLevel(SelectableLevel level)
        {
            if (level == null)
                return MoonContractType.None;

            if (ContractsBootstrap.ShadowRaidForceAllMoonsContract != null
                && ContractsBootstrap.ShadowRaidForceAllMoonsContract.Value
                && CanReceiveContract(level))
            {
                return MoonContractType.ShadowRaid;
            }

            if (ContractsBootstrap.DefuseBalance != null
                && ContractsBootstrap.DefuseBalance.ForceAllMoons
                && CanReceiveContract(level))
            {
                return MoonContractType.Defuse;
            }

            if (Assignments.Count == 0)
                RefreshAssignments("lazy init", force: true);

            int key = GetAssignmentKey(level);
            if (key >= 0 && LockedAssignments.TryGetValue(key, out var locked))
                return locked;

            if (key >= 0 && Assignments.TryGetValue(key, out var assigned))
                return assigned;

            // Clients must not invent a contract for a level the host snapshot did not
            // cover; an ad-hoc local roll here can disagree with the host every frame.
            if (IsAssignmentAuthorityRemote())
                return MoonContractType.None;

            int seed = _assignmentSeed != int.MinValue
                ? _assignmentSeed
                : BuildAssignmentSeed(StartOfRound.Instance, BuildCycleKey(StartOfRound.Instance));
            return PickContractForLevel(level, seed);
        }

        // True on machines that receive assignments from the host instead of rolling
        // them: any connected non-server peer. Solo play and hosting both run the
        // embedded server, so this is false there.
        private static bool IsAssignmentAuthorityRemote()
        {
            NetworkManager network = NetworkManager.Singleton;
            return network != null && network.IsListening && !network.IsServer;
        }

        internal static bool LockContractForLevel(int levelIndex, string reason)
        {
            var start = StartOfRound.Instance;
            if (start == null || start.levels == null || levelIndex < 0 || levelIndex >= start.levels.Length)
                return false;

            return LockContractForLevel(start.levels[levelIndex], reason, $"levelIndex={levelIndex}");
        }

        internal static bool LockContractForLevelId(int levelId, string reason)
        {
            SelectableLevel level = FindLevelById(levelId);
            if (level == null)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Could not lock contract for levelId={levelId}; level was not found ({reason}).");
                return false;
            }

            return LockContractForLevel(level, reason, $"levelId={levelId}");
        }

        private static bool LockContractForLevel(SelectableLevel level, string reason, string source)
        {
            if (level == null)
                return false;

            int key = GetAssignmentKey(level);
            if (key < 0)
                return false;

            MoonContractType contract = GetContractForLevel(level);
            Assignments[key] = contract;
            LockedAssignments[key] = contract;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Locked contract for {FormatLevelForLog(level)} at key={key}: {contract} ({source}; {reason}).");
            return true;
        }

        internal static string GetAssignableContractNameForLevelId(int levelId, string requestedContract)
        {
            MoonContractType requested = ParseContractName(requestedContract);
            SelectableLevel level = FindLevelById(levelId);
            return IsContractAssignableForLevel(level, requested)
                ? requested.ToString()
                : MoonContractType.None.ToString();
        }

        internal static bool TrySetContractForLevelId(int levelId, string contractName)
        {
            MoonContractType requested = ParseContractName(contractName);
            string assignableName = GetAssignableContractNameForLevelId(levelId, contractName);
            MoonContractType assignable = ParseContractName(assignableName);
            SelectableLevel level = FindLevelById(levelId);
            int key = level != null ? GetAssignmentKey(level) : levelId;
            if (key < 0)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Ignored external contract assignment for invalid levelId={levelId}: requested={requested}, caller={GetExternalContractAssignmentCaller()}.");
                return false;
            }

            if (LockedAssignments.TryGetValue(key, out MoonContractType locked))
            {
                Assignments[key] = locked;
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Ignored external contract assignment for locked {FormatLevelForLog(level)} at key={key}: requested={requested}, assignable={assignable}, locked={locked}, levelId={levelId}, caller={GetExternalContractAssignmentCaller()}.");
                return locked == requested;
            }

            StartOfRound start = StartOfRound.Instance;
            if (start != null && !start.inShipPhase && level != null && ReferenceEquals(level, start.currentLevel))
            {
                MoonContractType current = GetContractForLevel(level);
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Ignored external contract assignment for current {FormatLevelForLog(level)} at key={key} while round is underway: requested={requested}, assignable={assignable}, current={current}, levelId={levelId}, caller={GetExternalContractAssignmentCaller()}.");
                return current == requested;
            }

            Assignments[key] = assignable;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] External contract assignment accepted for {FormatLevelForLog(level)} at key={key}: requested={requested}, assigned={assignable}, levelId={levelId}, caller={GetExternalContractAssignmentCaller()}.");
            if (start != null && level != null && ReferenceEquals(level, start.currentLevel))
                MoonContractShipMonitor.RefreshCurrent();
            return assignable == requested;
        }

        internal static string GetDisplayNameForLevel(int levelIndex)
        {
            var start = StartOfRound.Instance;
            if (start == null || start.levels == null || levelIndex < 0 || levelIndex >= start.levels.Length)
                return MoonContractCatalog.Get(MoonContractType.None).DisplayName;

            return GetDisplayNameForLevel(start.levels[levelIndex]);
        }

        internal static string GetDisplayNameForLevelId(int levelId)
        {
            SelectableLevel level = FindLevelById(levelId);
            if (level != null)
                return GetDisplayNameForLevel(level);

            return MoonContractCatalog.Get(GetContractForLevelId(levelId)).DisplayName;
        }

        internal static string GetDisplayNameForLevel(SelectableLevel level)
        {
            MoonContractType contract = GetContractForLevel(level);
            if (contract == MoonContractType.None && ShouldDisplayLiteralNone(level))
                return "None";

            return MoonContractCatalog.Get(contract).DisplayName;
        }

        internal static string GetShortNameForLevel(int levelIndex)
        {
            var start = StartOfRound.Instance;
            if (start == null || start.levels == null || levelIndex < 0 || levelIndex >= start.levels.Length)
                return MoonContractCatalog.Get(MoonContractType.None).ShortName;

            return GetShortNameForLevel(start.levels[levelIndex]);
        }

        internal static string GetShortNameForLevelId(int levelId)
        {
            SelectableLevel level = FindLevelById(levelId);
            if (level != null)
                return GetShortNameForLevel(level);

            return MoonContractCatalog.Get(GetContractForLevelId(levelId)).ShortName;
        }

        internal static string GetShortNameForLevel(SelectableLevel level)
        {
            MoonContractType contract = GetContractForLevel(level);
            if (contract == MoonContractType.None && ShouldDisplayLiteralNone(level))
                return "None";

            return MoonContractCatalog.Get(contract).ShortName;
        }

        internal static string GetGameplayDescriptionForLevel(int levelIndex)
        {
            var start = StartOfRound.Instance;
            if (start == null || start.levels == null || levelIndex < 0 || levelIndex >= start.levels.Length)
                return MoonContractCatalog.Get(MoonContractType.None).GameplayDescription;

            return MoonContractCatalog.Get(GetContractForLevel(start.levels[levelIndex])).GameplayDescription;
        }

        internal static string GetGameplayDescriptionForLevelId(int levelId)
        {
            SelectableLevel level = FindLevelById(levelId);
            if (level != null)
                return MoonContractCatalog.Get(GetContractForLevel(level)).GameplayDescription;

            return MoonContractCatalog.Get(GetContractForLevelId(levelId)).GameplayDescription;
        }

        internal static int GetShipScrapValue()
        {
            int total = 0;
            var scrap = UnityEngine.Object.FindObjectsOfType<GrabbableObject>();
            foreach (var item in scrap)
            {
                if (item == null || item.itemProperties == null || !item.itemProperties.isScrap)
                    continue;
                if (item.isInShipRoom || item.isInElevator)
                    total += Mathf.Max(0, item.scrapValue);
            }
            return total;
        }

        internal static int GetKnownSalvageTotalValue()
        {
            int shipValue = GetShipScrapValue();
            int interiorValue = GetInteriorScrapValue();
            int observedTotal = Mathf.Max(0, shipValue + interiorValue);
            _salvageKnownTotalValue = Mathf.Max(_salvageKnownTotalValue, observedTotal);
            return Mathf.Max(1, _salvageKnownTotalValue);
        }

        internal static bool CurrentLevelSupportsSalvageContract()
        {
            return CanReceiveContract(StartOfRound.Instance?.currentLevel);
        }

        private static List<MoonContractObjective> GetSalvageObjectives()
        {
            if (!CurrentLevelSupportsSalvageContract())
                return new List<MoonContractObjective>();

            int shipValue = GetShipScrapValue();
            int total = GetKnownSalvageTotalValue();

            return new List<MoonContractObjective>
            {
                new MoonContractObjective(
                    $"SCRAP REMAINING \u00B7 ${Mathf.Max(0, total - shipValue)}",
                    shipValue,
                    total,
                    kind: MoonContractObjectiveKind.Status,
                    key: "salvage.remaining")
            };
        }

        private static int GetInteriorScrapValue()
        {
            int total = 0;
            var scrap = UnityEngine.Object.FindObjectsOfType<GrabbableObject>();
            foreach (var item in scrap)
            {
                if (item == null || item.itemProperties == null || !item.itemProperties.isScrap)
                    continue;
                if (item.isInFactory && !item.isInShipRoom && !item.isInElevator)
                    total += Mathf.Max(0, item.scrapValue);
            }
            return total;
        }

        internal static List<MoonContractObjective> GetCurrentObjectives()
        {
            return GetObjectives(GetCurrentContract());
        }

        /// <summary>
        /// Allocation-free signature used by event-driven presentation caches.
        /// It changes whenever the per-moon assignment or lock table changes,
        /// without exposing either mutable dictionary.
        /// </summary>
        internal static int GetAssignmentStateToken()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + Assignments.Count;
                foreach (KeyValuePair<int, MoonContractType> pair in Assignments)
                {
                    hash = hash * 31 + pair.Key;
                    hash = hash * 31 + (int)pair.Value;
                }
                hash = hash * 31 + LockedAssignments.Count;
                foreach (KeyValuePair<int, MoonContractType> pair in LockedAssignments)
                    hash = hash * 31 + pair.Key * 31 + (int)pair.Value;
                return hash;
            }
        }

        internal static IReadOnlyList<MoonContractObjectiveMarker> GetCctvObjectiveMarkers()
        {
            var markers = new List<MoonContractObjectiveMarker>();
            MoonContractType currentContract = GetCurrentContract();
            bool allowPreRuntime = currentContract == MoonContractType.ShadowRaid;
            if (!allowPreRuntime && !IsContractRuntimeActive())
                return markers;

            switch (currentContract)
            {
                case MoonContractType.Whistleblower:
                    AddWhistleblowerCctvMarkers(markers);
                    break;
                case MoonContractType.BlackoutAudit:
                    AddBlackoutCctvMarkers(markers);
                    break;
                case MoonContractType.ContainmentBreach:
                    // #542 — deliberately emits nothing. Every other contract in
                    // this switch has a physical thing to walk to: a breaker, a
                    // bomb, a cart, an incinerator. ContainmentBreach has none.
                    // Its objectives are timed survival waves (see
                    // GetContainmentBreachObjectives), scored on how long the crew
                    // stays inside a sealed facility, and the lockdown gates
                    // ContainmentBreachDirector prepares are the boundary of the
                    // fight rather than a destination in it. A blip here would
                    // have to be invented, and an invented objective marker is
                    // worse than none. This case exists so the absence reads as a
                    // decision instead of an oversight; if the contract ever gains
                    // a real target object, add AddContainmentBreachCctvMarkers
                    // here alongside the others.
                    break;
                case MoonContractType.ShadowRaid:
                    AddShadowRaidCctvMarkers(markers);
                    break;
                case MoonContractType.Survey:
                    AddSurveyCctvMarkers(markers);
                    break;
                case MoonContractType.Defuse:
                    AddDefuseCctvMarkers(markers);
                    break;
                case MoonContractType.Payload:
                    AddPayloadCctvMarkers(markers);
                    break;
                case MoonContractType.WasteDisposal:
                    AddWasteDisposalCctvMarkers(markers);
                    break;
                case MoonContractType.PestControl:
                    AddPestControlCctvMarkers(markers);
                    break;
            }

            return markers;
        }

        internal static List<MoonContractObjective> GetObjectives(MoonContractType contractType)
        {
            switch (contractType)
            {
                case MoonContractType.Whistleblower:
                    return GetWhistleblowerObjectives();
                case MoonContractType.BlackoutAudit:
                    return GetBlackoutAuditObjectives();
                case MoonContractType.ShadowRaid:
                    return GetShadowRaidObjectives();
                case MoonContractType.ContainmentBreach:
                    return GetContainmentBreachObjectives();
                case MoonContractType.Survey:
                    return GetSurveyObjectives();
                case MoonContractType.Defuse:
                    return DefuseContract.GetObjectives();
                case MoonContractType.Payload:
                    return PayloadContract.GetObjectives();
                case MoonContractType.WasteDisposal:
                    return WasteDisposalContract.GetObjectives();
                case MoonContractType.PestControl:
                    return PestControlContract.GetObjectives();
                default:
                    return GetSalvageObjectives();
            }
        }

        internal static bool IsCurrentContractComplete()
        {
            var objectives = GetCurrentObjectives();
            if (objectives.Count == 0)
                return true;

            foreach (var objective in objectives)
            {
                if (!objective.IsComplete)
                    return false;
            }
            return true;
        }

        internal static bool IsCurrentContractFailed()
        {
            var objectives = GetCurrentObjectives();
            foreach (var objective in objectives)
            {
                if (objective.IsFailed)
                    return true;
            }

            return false;
        }

        internal static (int Complete, int Total) GetObjectiveSummary()
        {
            int complete = 0;
            int total = 0;
            var objectives = GetCurrentObjectives();

            foreach (var objective in objectives)
            {
                total += Mathf.Max(1, objective.Total);
                complete += Mathf.Clamp(objective.Complete, 0, Mathf.Max(1, objective.Total));
            }

            return (complete, total);
        }

        internal static void UpdateActiveContractMechanics()
        {
            long step = System.Diagnostics.Stopwatch.GetTimestamp();
            TryRegisterAssignmentSnapshotHandler();
            step = MarkMechanicsStep(MechanicsStepRegisterHandler, step);
            // #406: TryRegisterAssignmentSnapshotHandler short-circuits once its own messaging
            // manager is latched, so the progression channel needs its own tick to retry the
            // replay request a client's first attempt may have raced. This is the only call
            // site: #503 removed the duplicate inside TryRegisterAssignmentSnapshotHandler,
            // which could only fire on a messaging-manager change this line already covers.
            ContractProgressionNetwork.EnsureNetworkHandlers();
            step = MarkMechanicsStep(MechanicsStepProgressionHandlers, step);
            // #438: runs above the runtime-active gate below - the round-end report has to be
            // retried while the crew is in orbit, when no contract runtime is active.
            MoonContractRoundEndState.TickPendingRoundEndBroadcast();
            step = MarkMechanicsStep(MechanicsStepRoundEndBroadcast, step);
            if (NetworkManager.Singleton?.IsServer == true && Time.realtimeSinceStartup >= _nextAssignmentSnapshotAt)
            {
                _nextAssignmentSnapshotAt = Time.realtimeSinceStartup + 5f;
                SendAssignmentSnapshot();
                SendBlackoutZoneSnapshot();
                step = MarkMechanicsStep(MechanicsStepSnapshotBroadcast, step);
            }
            if (!IsContractRuntimeActive())
            {
                if (HasInactiveBlackoutState())
                    ClearInactiveBlackoutState("contract runtime inactive");
                _lastRuntimeContract = MoonContractType.None;
                _nextWhistleblowerGuardSweepAt = 0f;
                _mechanicsBranchLabel = null;
                return;
            }

            MoonContractType currentContract = GetCurrentContract();
            HandleRuntimeContractTransition(currentContract);
            step = MarkMechanicsStep(MechanicsStepContractTransition, step);
            // The branch cost is meaningless without knowing which contract paid it, so the
            // active contract's name rides along into the slow-pass line.
            _mechanicsBranchLabel = currentContract.ToString();

            switch (currentContract)
            {
                case MoonContractType.BlackoutAudit:
                    UpdateBlackoutAudit();
                    break;
                case MoonContractType.ShadowRaid:
                    break;
                case MoonContractType.Whistleblower:
                    UpdateWhistleblowerContract();
                    break;
                case MoonContractType.ContainmentBreach:
                    UpdateContainmentBreach();
                    break;
                case MoonContractType.Survey:
                    UpdateSurvey();
                    break;
                case MoonContractType.Defuse:
                    DefuseContract.UpdateRuntime();
                    break;
                case MoonContractType.Payload:
                    PayloadContract.UpdateRuntime();
                    break;
                case MoonContractType.WasteDisposal:
                    WasteDisposalContract.UpdateRuntime();
                    break;
                case MoonContractType.PestControl:
                    PestControlContract.UpdateRuntime();
                    break;
            }

            MarkMechanicsStep(MechanicsStepContractBranch, step);
        }

        // #503: the 2026-08-14 log recorded a 26 ms single-frame spike attributed only to
        // "MoonContractState.UpdateActiveContractMechanics" - the same shape as the #290
        // BlackoutAudit incident, where the owner stayed hidden until the pass was broken
        // into named steps. These nested steps are recorded unconditionally (two timestamp
        // reads per step) and are only formatted when the outer harness in
        // MoonContractRuntimePatch already decided the pass was slow.
        private const int MechanicsStepRegisterHandler = 0;
        private const int MechanicsStepProgressionHandlers = 1;
        private const int MechanicsStepRoundEndBroadcast = 2;
        private const int MechanicsStepSnapshotBroadcast = 3;
        private const int MechanicsStepContractTransition = 4;
        private const int MechanicsStepContractBranch = 5;

        private static readonly string[] MechanicsStepNames =
        {
            "TryRegisterAssignmentSnapshotHandler",
            "ContractProgressionNetwork.EnsureNetworkHandlers",
            "TickPendingRoundEndBroadcast",
            "AssignmentSnapshotBroadcast",
            "HandleRuntimeContractTransition",
            "ContractBranch",
        };

        // Sized from MechanicsStepNames so adding a step cannot silently desync the two.
        private static readonly double[] MechanicsStepMilliseconds = new double[MechanicsStepNames.Length];
        private static string _mechanicsBranchLabel;

        private static long MarkMechanicsStep(int index, long stepStart)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            MechanicsStepMilliseconds[index] =
                (now - stepStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return now;
        }

        /// <summary>Appends the per-step breakdown of the last mechanics pass. Called only from
        /// the slow-pass report, and only when this step was itself over the report threshold.</summary>
        internal static void AppendMechanicsBreakdown(System.Text.StringBuilder line, double stepThresholdMilliseconds)
        {
            for (int i = 0; i < MechanicsStepMilliseconds.Length; i++)
            {
                if (MechanicsStepMilliseconds[i] < stepThresholdMilliseconds)
                    continue;
                line.Append(' ');
                line.Append(MechanicsStepNames[i]);
                if (i == MechanicsStepContractBranch && !string.IsNullOrEmpty(_mechanicsBranchLabel))
                {
                    line.Append('(');
                    line.Append(_mechanicsBranchLabel);
                    line.Append(')');
                }
                line.Append('=');
                line.Append(MechanicsStepMilliseconds[i].ToString("0.00"));
                line.Append("ms");
            }
        }

        internal static void ClearMechanicsStepTimes()
        {
            for (int i = 0; i < MechanicsStepMilliseconds.Length; i++)
                MechanicsStepMilliseconds[i] = 0.0;
        }

        private static void TryRegisterAssignmentSnapshotHandler()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsListening || network.CustomMessagingManager == null) return;
            CustomMessagingManager messaging = network.CustomMessagingManager;
            if (ReferenceEquals(messaging, _assignmentMessaging)) return;
            if (_assignmentMessaging != null)
            {
                try { _assignmentMessaging.UnregisterNamedMessageHandler(AssignmentSnapshotMessage); } catch { }
                try { _assignmentMessaging.UnregisterNamedMessageHandler(BlackoutZoneSnapshotMessage); } catch { }
            }
            messaging.RegisterNamedMessageHandler(AssignmentSnapshotMessage, OnAssignmentSnapshot);
            messaging.RegisterNamedMessageHandler(BlackoutZoneSnapshotMessage, OnBlackoutZoneSnapshot);
            // #503: ContractProgressionNetwork.EnsureNetworkHandlers() used to run here too.
            // UpdateActiveContractMechanics calls it unconditionally on every pass immediately
            // after this method returns, so this call could never observe a state the caller
            // had not already handled in the same frame.
            QuotaSyncNetwork.EnsureNetworkHandlers();
            _assignmentMessaging = messaging;
            _nextAssignmentSnapshotAt = 0f;
        }

        private static void SendAssignmentSnapshot()
        {
            StartOfRound start = StartOfRound.Instance;
            CustomMessagingManager manager = NetworkManager.Singleton?.CustomMessagingManager;
            if (start?.levels == null || manager == null || NetworkManager.Singleton?.IsServer != true) return;
            using (var writer = new FastBufferWriter(sizeof(int) + start.levels.Length * (sizeof(int) * 2 + sizeof(byte)), Allocator.Temp))
            {
                writer.WriteValueSafe(start.levels.Length);
                for (int i = 0; i < start.levels.Length; i++)
                {
                    writer.WriteValueSafe(i);
                    writer.WriteValueSafe((int)(Assignments.TryGetValue(i, out MoonContractType contract) ? contract : MoonContractType.None));
                    writer.WriteValueSafe(LockedAssignments.ContainsKey(i) ? (byte)1 : (byte)0);
                }
                manager.SendNamedMessageToAll(AssignmentSnapshotMessage, writer);
            }
        }

        private static void OnAssignmentSnapshot(ulong senderClientId, FastBufferReader reader)
        {
            if (senderClientId != NetworkManager.ServerClientId) return;
            // The server's own assignments are authoritative; applying its own broadcast
            // would wipe LockedAssignments and reopen locked contracts to overwrites.
            if (NetworkManager.Singleton?.IsServer == true) return;
            reader.ReadValueSafe(out int count);
            StartOfRound start = StartOfRound.Instance;
            if (count < 0 || count > 1024) return;
            Assignments.Clear();
            LockedAssignments.Clear();
            for (int entry = 0; entry < count; entry++)
            {
                reader.ReadValueSafe(out int index);
                reader.ReadValueSafe(out int contractValue);
                reader.ReadValueSafe(out byte lockedFlag);
                if (index < 0 || !Enum.IsDefined(typeof(MoonContractType), contractValue)) continue;
                MoonContractType contract = (MoonContractType)contractValue;
                Assignments[index] = contract;
                if (lockedFlag != 0)
                    LockedAssignments[index] = contract;
                SelectableLevel level = start?.levels != null && index < start.levels.Length ? start.levels[index] : null;
                if (level != null && level.levelID >= 0 && level.levelID != index)
                {
                    Assignments[level.levelID] = contract;
                    if (lockedFlag != 0)
                        LockedAssignments[level.levelID] = contract;
                }
            }
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Applied host assignment snapshot ({count} level entries).");
            MoonContractShipMonitor.RefreshCurrent();
        }

        // Blackout zone membership and restore state are computed host-side and
        // pushed over the same weave-free named-message channel as assignments;
        // clients only ever apply. Light writes stay local: MaintainBlackoutPowerOff
        // re-applies zone power every ~1s on every machine once the flags agree.
        private static void SendBlackoutZoneSnapshot()
        {
            if (BlackoutBreakerZones.Count == 0 && !_blackoutCompleted)
                return;
            CustomMessagingManager manager = NetworkManager.Singleton?.CustomMessagingManager;
            if (manager == null || NetworkManager.Singleton?.IsServer != true)
                return;

            using (var writer = new FastBufferWriter(
                sizeof(byte) + sizeof(int) + BlackoutBreakerZones.Count * (sizeof(ulong) + sizeof(byte)), Allocator.Temp))
            {
                writer.WriteValueSafe(_blackoutCompleted ? (byte)1 : (byte)0);
                writer.WriteValueSafe(BlackoutBreakerZones.Count);
                foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
                {
                    NetworkObject networkObject = zone?.Breaker != null
                        ? zone.Breaker.GetComponentInParent<NetworkObject>()
                        : null;
                    writer.WriteValueSafe(networkObject != null ? networkObject.NetworkObjectId : 0UL);
                    writer.WriteValueSafe(zone != null && zone.Restored ? (byte)1 : (byte)0);
                }
                manager.SendNamedMessageToAll(BlackoutZoneSnapshotMessage, writer);
            }
        }

        private static void OnBlackoutZoneSnapshot(ulong senderClientId, FastBufferReader reader)
        {
            if (senderClientId != NetworkManager.ServerClientId) return;
            if (NetworkManager.Singleton?.IsServer == true) return;

            reader.ReadValueSafe(out byte completedFlag);
            reader.ReadValueSafe(out int count);
            if (count < 0 || count > 16) return;

            var spawned = NetworkManager.Singleton?.SpawnManager?.SpawnedObjects;
            var breakers = new List<BreakerBox>(count);
            var restoredFlags = new List<bool>(count);
            bool resolvedAll = true;
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong networkObjectId);
                reader.ReadValueSafe(out byte restoredFlag);
                BreakerBox breaker = null;
                if (networkObjectId != 0UL && spawned != null
                    && spawned.TryGetValue(networkObjectId, out NetworkObject networkObject)
                    && networkObject != null)
                {
                    breaker = networkObject.GetComponentInChildren<BreakerBox>(true);
                }
                if (breaker == null)
                    resolvedAll = false;
                breakers.Add(breaker);
                restoredFlags.Add(restoredFlag != 0);
            }

            if (completedFlag != 0)
            {
                if (!_blackoutCompleted)
                    CompleteBlackoutAudit("host zone snapshot");
                return;
            }

            if (count == 0 || GetCurrentContract() != MoonContractType.BlackoutAudit
                || _blackoutCompleted || _blackoutUnsupportedThisRound)
                return;
            // A breaker the host knows about has not replicated here yet; the next
            // periodic snapshot retries rather than building a diverged zone list.
            if (!resolvedAll)
                return;

            bool matches = BlackoutBreakerZones.Count == count;
            if (matches)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!ReferenceEquals(BlackoutBreakerZones[i].Breaker, breakers[i]))
                    {
                        matches = false;
                        break;
                    }
                }
            }

            if (!matches)
            {
                ClearBlackoutZoneState(destroySpawnedBreakers: false);
                if (!BuildBlackoutPoweredFixtures())
                    return;
                for (int i = 0; i < count; i++)
                    RegisterBlackoutBreakerZone(breakers[i], i, spawnedByBlackout: false);
                AssignBlackoutFixturesToZones();
                _blackoutInitialized = true;
                _blackoutBreaker = BlackoutBreakerZones.Count > 0 ? BlackoutBreakerZones[0].Breaker : null;
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout zones rebuilt from host snapshot ({count} zone(s), {BlackoutPoweredFixtures.Count} fixture(s)).");
            }

            bool restoredChanged = false;
            for (int i = 0; i < BlackoutBreakerZones.Count && i < restoredFlags.Count; i++)
            {
                if (BlackoutBreakerZones[i].Restored != restoredFlags[i])
                {
                    BlackoutBreakerZones[i].Restored = restoredFlags[i];
                    restoredChanged = true;
                }
            }

            if (restoredChanged || !matches)
            {
                ApplyBlackoutZonePowerState();
                MarkBlackoutZoneStateDirty(1.25f);
                if (restoredChanged)
                    ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout zone restore flags applied from host snapshot: {BlackoutBreakerZones.Count(z => z.Restored)}/{BlackoutBreakerZones.Count} restored.");
            }
        }

        private static void HandleRuntimeContractTransition(MoonContractType currentContract)
        {
            bool runtimeContractChanged = _lastRuntimeContract != currentContract;
            if (runtimeContractChanged)
            {
                if ((_lastRuntimeContract == MoonContractType.BlackoutAudit || currentContract != MoonContractType.BlackoutAudit)
                    && HasInactiveBlackoutState())
                {
                    ClearInactiveBlackoutState($"contract changed from {_lastRuntimeContract} to {currentContract}");
                }
                _lastRuntimeContract = currentContract;
            }
            else if (currentContract != MoonContractType.BlackoutAudit && HasInactiveBlackoutState())
            {
                ClearInactiveBlackoutState($"active contract is {currentContract}");
            }

            if (ShouldRunWhistleblowerGuardSweep(currentContract, runtimeContractChanged))
            {
                RemoveWhistleblowerFromLevelSpawnPools(currentContract);
                RemoveNonContractWhistleblowers(currentContract);
            }
        }

        private static bool ShouldRunWhistleblowerGuardSweep(MoonContractType currentContract, bool runtimeContractChanged)
        {
            if (currentContract == MoonContractType.Whistleblower)
                return false;

            float now = Time.unscaledTime;
            if (!runtimeContractChanged && now < _nextWhistleblowerGuardSweepAt)
                return false;

            _nextWhistleblowerGuardSweepAt = now + WhistleblowerGuardSweepIntervalSeconds;
            return true;
        }

        private static bool HasInactiveBlackoutState()
        {
            return _blackoutPowerForced
                || _blackoutInitialized
                || _blackoutBreaker != null
                || _blackoutLever != null
                || BlackoutSuppressedNightVision.Count > 0;
        }

        private static void ClearInactiveBlackoutState(string reason)
        {
            if (!HasInactiveBlackoutState())
                return;

            ResetBlackoutRuntimeState(reason);
        }

        private static bool IsContractRuntimeActive()
        {
            var start = StartOfRound.Instance;
            return start != null
                && !start.inShipPhase
                && !start.shipIsLeaving
                && start.shipHasLanded;
        }

        private static List<MoonContractObjective> GetBlackoutAuditObjectives()
        {
            if (_blackoutUnsupportedThisRound)
            {
                return new List<MoonContractObjective>
                {
                    new MoonContractObjective("Recover salvage and extract", 0, 0, key: "blackout.fallback")
                };
            }

            if (!IsBlackoutRuntimeSupported(allowFlowPrediction: false))
            {
                DisableBlackoutForCurrentRound("generated interior has no switchable powered lights");
                return new List<MoonContractObjective>
                {
                    new MoonContractObjective("Recover salvage and extract", 0, 0, key: "blackout.fallback")
                };
            }

            EnsureBlackoutAudit();
            bool complete = IsBlackoutAuditComplete();
            int breakerTotal = BlackoutBreakerZones.Count;
            if (breakerTotal > 1)
            {
                return new List<MoonContractObjective>
                {
                    new MoonContractObjective("Restore the breaker boxes", GetBlackoutRestoredBreakerCount(), breakerTotal, key: "blackout.breakers")
                };
            }

            return new List<MoonContractObjective>
            {
                new MoonContractObjective("Restore the breaker box", complete ? 1 : 0, 1, key: "blackout.breakers")
            };
        }

        private static void EnsureBlackoutAudit()
        {
            if (_blackoutCompleted || _blackoutUnsupportedThisRound)
                return;

            if (!IsBlackoutRuntimeSupported(allowFlowPrediction: false))
            {
                DisableBlackoutForCurrentRound("generated interior has no switchable powered lights");
                return;
            }

            if (_blackoutInitialized && (BlackoutBreakerZones.Count > 0 || _blackoutBreaker != null || _blackoutLever != null))
                return;

            if (RoundManager.Instance == null)
                return;

            if (TryInitializeBlackoutZones(out string reason))
            {
                _blackoutInitialized = true;
                ForceBlackoutPowerOff(playEffects: false, syncBreaker: true);
                ApplyBlackoutZonePowerState();
                MarkBlackoutZoneStateDirty();
                SendBlackoutZoneSnapshot();
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Blackout Audit initialized breaker zones and forced facility power offline.");
                return;
            }

            DisableBlackoutForCurrentRound(reason);
        }

        private static bool TryInitializeBlackoutZones(out string reason)
        {
            reason = string.Empty;
            if (BlackoutBreakerZones.Count > 0 && BlackoutPoweredFixtures.Count > 0)
                return true;

            ClearBlackoutZoneState(destroySpawnedBreakers: false);

            var round = RoundManager.Instance;
            if (round == null)
            {
                reason = "round manager unavailable";
                return false;
            }

            if (round.allPoweredLightsAnimators == null || round.allPoweredLightsAnimators.Count == 0)
                round.RefreshLightsList();

            if (!BuildBlackoutPoweredFixtures())
            {
                reason = "no powered-light fixtures could be grouped";
                return false;
            }

            int targetCount = Mathf.Clamp(GetBlackoutBreakerCountForCurrentMoon(), 1, 3);
            Vector3 entrance = GetMainEntranceReferencePosition() ?? RoundManager.FindMainEntrancePosition();
            var existingBreakers = UnityEngine.Object.FindObjectsOfType<BreakerBox>()
                .Where(breaker => breaker != null && breaker.gameObject != null && breaker.gameObject.scene.IsValid())
                .OrderByDescending(breaker => (breaker.transform.position - entrance).sqrMagnitude)
                .ThenBy(breaker => breaker.name, StringComparer.Ordinal)
                .ToList();

            // Modded interiors (e.g. flows without the vanilla breaker markers) can generate
            // zero breaker boxes. That must not sink the contract: the fallback placer can
            // spawn every breaker from the prefab, so only fail after it has had its chance.
            int vanillaBreakerCount = existingBreakers.Count;
            int fallbackSpawned = TrySpawnBlackoutFallbackBreakers(existingBreakers, targetCount);
            int effectiveTargetCount = Mathf.Min(targetCount, existingBreakers.Count);
            LogBlackoutBreakerCapabilityAudit(targetCount, vanillaBreakerCount, existingBreakers.Count, effectiveTargetCount, fallbackSpawned, existingBreakers);
            if (existingBreakers.Count == 0)
            {
                reason = $"vanilla spawned 0/{targetCount} breaker boxes and fallback placement spawned none";
                return false;
            }
            if (effectiveTargetCount < targetCount)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blackout Audit clamped breaker zones to {effectiveTargetCount}/{targetCount}; vanilla/authored generation did not provide more valid breaker boxes.");
            }

            // A zone with zero fixtures makes its breaker a no-op restore. With fewer
            // fixtures than zones that is unavoidable, so merge down: fewer zones,
            // every one guaranteed at least one fixture by the rebalance pass.
            if (BlackoutPoweredFixtures.Count < effectiveTargetCount)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blackout Audit merged breaker zones {effectiveTargetCount} -> {BlackoutPoweredFixtures.Count}; only {BlackoutPoweredFixtures.Count} powered fixture(s) exist to assign.");
                effectiveTargetCount = BlackoutPoweredFixtures.Count;
            }

            for (int i = 0; i < effectiveTargetCount; i++)
            {
                BreakerBox breaker = existingBreakers[i];
                if (breaker == null)
                    continue;

                RegisterBlackoutBreakerZone(breaker, i, spawnedByBlackout: i >= vanillaBreakerCount);
            }

            if (BlackoutBreakerZones.Count == 0)
            {
                reason = "no breaker boxes could be registered";
                return false;
            }

            AssignBlackoutFixturesToZones();
            if (BlackoutBreakerZones.All(zone => zone.Fixtures.Count == 0))
            {
                reason = "no powered-light fixtures could be assigned";
                return false;
            }

            _blackoutBreaker = BlackoutBreakerZones[0].Breaker;
            ScheduleNextBlackoutAmbientFlicker();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout Audit initialized {BlackoutBreakerZones.Count} breaker zone(s) for {BlackoutPoweredFixtures.Count} powered fixture(s).");
            return true;
        }

        private static int TrySpawnBlackoutFallbackBreakers(List<BreakerBox> breakers, int targetCount)
        {
            // breakers may be empty: interiors without vanilla breaker markers rely on this
            // method to spawn every breaker from the prefab.
            if (breakers == null || breakers.Count >= targetCount)
                return 0;

            var round = RoundManager.Instance;
            if (round == null || !round.IsServer)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts] Blackout breaker fallback placement skipped: server-only spawn unavailable.");
                return 0;
            }

            GameObject prefab = FindBlackoutFallbackBreakerPrefab(breakers);
            if (prefab == null)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts] Blackout breaker fallback placement skipped: no vanilla breaker prefab/template available.");
                return 0;
            }

            // Authored vanilla spawn markers beat anything the procedural placer can
            // synthesise, so harvest any marker the vanilla pass left unused before falling
            // back to generated poses. On every flow captured so far each marker already
            // carries its own breaker (markers and spawned boxes run 1:1), which makes this a
            // no-op — but when a marker does go unused it is a free, guaranteed-valid mount.
            int spawned = TrySpawnBlackoutBreakersAtUnusedVanillaMarkers(breakers, targetCount);

            BreakerBox mountTemplate = SelectBlackoutFallbackMountTemplate(breakers);
            var excludedTiles = new HashSet<Tile>();
            foreach (BreakerBox breaker in breakers)
            {
                Tile tile = FindBlackoutTileForPosition(breaker.transform.position);
                if (tile != null)
                    excludedTiles.Add(tile);
            }

            int attempts = Mathf.Clamp((targetCount - breakers.Count) * 6, 6, 18);
            for (int attempt = 0; attempt < attempts && breakers.Count < targetCount; attempt++)
            {
                var request = new InteriorPlacementRequest
                {
                    Role = InteriorPlacementRole.GenericWallFixture,
                    Footprint = CreateBlackoutBreakerFootprint(),
                    ExcludedTiles = excludedTiles,
                    MinEntranceDistance = 12f,
                    AllowEntranceRoom = false,
                    RequireWallContact = true,
                    RequireFloorContact = false,
                    RequireBodyClearance = true,
                    RequireReachableInteractionPoint = true,
                    DisallowHallway = true,
                    VariantIndex = attempt + breakers.Count * 3,
                    DebugLabel = $"Blackout breaker fallback {breakers.Count + 1}/{targetCount}"
                };

                if (!InteriorPlacementService.TryBuildPlan(request, out InteriorPlacementPlan plan) || plan?.Pose.Tile == null)
                    break;

                BreakerBox breaker = SpawnBlackoutFallbackBreakerAtPose(
                    prefab,
                    mountTemplate,
                    plan.Pose,
                    breakers.Count,
                    out BlackoutBreakerRuntimeMountPose mountPose,
                    out string rejectReason);
                if (breaker == null)
                {
                    // The plan pose passed the placement service but the real mount pose did
                    // not survive its own re-validation. Retire the tile and try another one
                    // rather than mounting a breaker the player can never reach.
                    excludedTiles.Add(plan.Pose.Tile);
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts] Blackout breaker fallback pose rejected on tile='{plan.Pose.TileName}' source={plan.Pose.Source} tier={plan.FallbackTier} planPos=({plan.Pose.Position.x:0.00},{plan.Pose.Position.y:0.00},{plan.Pose.Position.z:0.00}): {rejectReason}.");
                    continue;
                }

                breakers.Add(breaker);
                excludedTiles.Add(plan.Pose.Tile);
                spawned++;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Blackout breaker fallback placement spawned {spawned}/{targetCount} at tile='{plan.Pose.TileName}' source={plan.Pose.Source} mountSource={mountPose.Source} tier={plan.FallbackTier} pos=({mountPose.Position.x:0.00},{mountPose.Position.y:0.00},{mountPose.Position.z:0.00}) euler=({mountPose.Rotation.eulerAngles.x:0.0},{mountPose.Rotation.eulerAngles.y:0.0},{mountPose.Rotation.eulerAngles.z:0.0}) forward=({mountPose.Forward.x:0.00},{mountPose.Forward.y:0.00},{mountPose.Forward.z:0.00}) height={mountPose.MountHeight:0.00} inset={mountPose.WallInset:0.00}.");
            }

            if (breakers.Count < targetCount)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blackout breaker fallback placement found {breakers.Count}/{targetCount} total breaker boxes after {spawned} fallback spawn(s).");
            }

            return spawned;
        }

        private static FixtureFootprint CreateBlackoutBreakerFootprint()
        {
            return new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                new Vector3(1.2f, 1.35f, 0.55f),
                0.16f,
                0.05f,
                1.2f,
                1.1f);
        }

        private static BreakerBox SelectBlackoutFallbackMountTemplate(IReadOnlyList<BreakerBox> breakers)
        {
            if (breakers == null)
                return null;

            for (int i = 0; i < breakers.Count; i++)
            {
                BreakerBox breaker = breakers[i];
                if (breaker == null || breaker.gameObject == null)
                    continue;
                if (breaker.name != null && breaker.name.StartsWith(BlackoutFallbackBreakerNamePrefix, StringComparison.Ordinal))
                    continue;
                return breaker;
            }

            for (int i = 0; i < breakers.Count; i++)
            {
                BreakerBox breaker = breakers[i];
                if (breaker != null && breaker.gameObject != null)
                    return breaker;
            }

            return null;
        }

        private static bool BuildBlackoutBreakerRuntimeMountPose(
            GameObject prefab,
            BreakerBox templateBreaker,
            PlacementPose pose,
            out BlackoutBreakerRuntimeMountPose mountPose,
            out string rejectReason)
        {
            mountPose = default;
            rejectReason = string.Empty;
            if (prefab == null || pose.Tile == null)
            {
                rejectReason = "prefab/tile unavailable";
                return false;
            }

            Vector3 targetForward = SafeBlackoutHorizontalAxis(pose.Forward, pose.WallNormal);
            if (targetForward.sqrMagnitude < 1e-6f)
                targetForward = SafeBlackoutHorizontalAxis(pose.Rotation * Vector3.forward, Vector3.forward);

            Transform templateTransform = templateBreaker != null && templateBreaker.transform != null
                ? templateBreaker.transform
                : prefab.transform;
            Quaternion templateRotation = templateTransform != null ? templateTransform.rotation : Quaternion.identity;

            Vector3 templateForward;
            float wallInset;
            string source;
            if (FindBlackoutMountedWallNormal(templateBreaker, out templateForward, out wallInset))
            {
                source = $"vanilla:{templateBreaker.name}";
            }
            else
            {
                // The vanilla BreakerBox is authored mesh-Z-up: transform.forward
                // points at the ceiling and the box FACE is -transform.up. Verified
                // across two live runs: aligning +up to the wall normal spawned
                // every box back-to-player (2026-07-30 run 2), so the out-of-wall
                // axis is the negated up-axis.
                Vector3 horizontalOut = -(templateRotation * Vector3.up);
                horizontalOut.y = 0f;
                Vector3 horizontalForward = templateRotation * Vector3.forward;
                horizontalForward.y = 0f;
                templateForward = horizontalForward.sqrMagnitude >= horizontalOut.sqrMagnitude
                    ? SafeBlackoutHorizontalAxis(horizontalForward, targetForward)
                    : SafeBlackoutHorizontalAxis(horizontalOut, targetForward);
                wallInset = BlackoutBreakerDefaultWallInset;
                source = "fallback-template-axis";
            }

            // Yaw-only alignment: rotate the template's authored orientation about the
            // world up axis until its out-of-wall direction meets targetForward.
            // FromToRotation between two horizontal vectors picks an arbitrary
            // rotation axis when they are near-opposite, which can pitch or roll the
            // breaker; a yaw can only ever spin it in place.
            float yawDelta = Vector3.SignedAngle(templateForward, targetForward, Vector3.up);
            Quaternion rotation = Quaternion.AngleAxis(yawDelta, Vector3.up) * templateRotation;
            float mountHeight = ComputeBlackoutBreakerMountHeight(templateBreaker);
            float clampedWallInset = Mathf.Clamp(wallInset, 0.08f, 0.65f);
            float planWallInset = CreateBlackoutBreakerFootprint().BackPlaneOffset;

            // A floor probe that misses means the plan pose has nothing underneath it — it is
            // over a void or, on an irregular tile, past the mesh on the tile's AABB face. The
            // probe used to answer "the floor is exactly at my origin" in that case, and the
            // mount height was then stacked on top of that fiction, which is how a breaker
            // reached the skybox. Treat the miss as a rejected candidate.
            if (!InteriorAnchorService.TryResolveFloorPosition(pose.Position + Vector3.up * 0.75f, out Vector3 floor))
            {
                rejectReason = "plan-pose-floor-resolve-miss";
                return false;
            }

            float planFloorGap = pose.Position.y - floor.y;
            if (planFloorGap < -0.6f || planFloorGap > BlackoutBreakerMaxPlanFloorGap)
            {
                // The plan pose is generated at floor level, so a large gap means the probe
                // resolved some other surface (a different storey, a catwalk below).
                rejectReason = $"plan-pose-floor-gap={planFloorGap:0.00}";
                return false;
            }

            Vector3 position = pose.Position + targetForward * (clampedWallInset - planWallInset);
            position.y = floor.y + mountHeight;

            mountPose = new BlackoutBreakerRuntimeMountPose(
                position,
                rotation,
                targetForward,
                mountHeight,
                clampedWallInset,
                source);

            if (!ValidateBlackoutBreakerMountPose(pose, mountPose, out rejectReason))
            {
                mountPose = default;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Re-validates the pose the breaker is actually mounted at. The placement service
        /// validates its plan pose, but the mount pose above then moves that point to the
        /// template's wall inset and mount height — so the validated pose and the spawned pose
        /// are not the same point, and nothing used to check the one that ships.
        /// </summary>
        private static bool ValidateBlackoutBreakerMountPose(
            PlacementPose pose,
            BlackoutBreakerRuntimeMountPose mountPose,
            out string reason)
        {
            Vector3 position = mountPose.Position;
            Vector3 forward = mountPose.Forward;
            int mask = StartOfRound.Instance != null ? StartOfRound.Instance.collidersAndRoomMaskAndDefault : ~0;

            if (pose.Tile != null)
            {
                Bounds bounds = pose.Tile.Bounds;
                if (position.x < bounds.min.x - 0.4f
                    || position.x > bounds.max.x + 0.4f
                    || position.z < bounds.min.z - 0.4f
                    || position.z > bounds.max.z + 0.4f)
                {
                    reason = "mount-outside-tile-bounds";
                    return false;
                }
            }

            if (!Physics.Raycast(
                    position,
                    Vector3.down,
                    out RaycastHit floorHit,
                    mountPose.MountHeight + 1.5f,
                    mask,
                    QueryTriggerInteraction.Ignore))
            {
                reason = "no-floor-under-mount";
                return false;
            }

            if (!Physics.Raycast(
                    position,
                    -forward,
                    out RaycastHit wallHit,
                    mountPose.WallInset + 0.75f,
                    mask,
                    QueryTriggerInteraction.Ignore))
            {
                reason = "no-wall-behind-mount";
                return false;
            }

            // One center ray accepts a thin partition edge or a pillar corner as "a
            // wall" and lets the box overhang void on both sides. Every corner of the
            // box face must find backing within the same distance for the surface to
            // actually carry the mount.
            Vector3 wallRight = Vector3.Cross(Vector3.up, forward).normalized;
            float wallProbeReach = mountPose.WallInset + 0.75f;
            foreach (Vector3 cornerOffset in new[]
                     {
                         wallRight * 0.3f + Vector3.up * 0.35f,
                         wallRight * 0.3f - Vector3.up * 0.35f,
                         -wallRight * 0.3f + Vector3.up * 0.35f,
                         -wallRight * 0.3f - Vector3.up * 0.35f
                     })
            {
                if (!Physics.Raycast(
                        position + cornerOffset,
                        -forward,
                        wallProbeReach,
                        mask,
                        QueryTriggerInteraction.Ignore))
                {
                    reason = $"wall-coverage-miss offset=({cornerOffset.x:0.##},{cornerOffset.y:0.##},{cornerOffset.z:0.##})";
                    return false;
                }
            }

            // The player stands in front of the box to flip switches. A mount on a
            // ledge over a pit has floor under the wall but nothing under the player.
            Vector3 standPoint = position + forward * 0.6f;
            if (!Physics.Raycast(
                    standPoint,
                    Vector3.down,
                    out RaycastHit standFloorHit,
                    mountPose.MountHeight + 1.5f,
                    mask,
                    QueryTriggerInteraction.Ignore))
            {
                reason = "no-floor-under-approach";
                return false;
            }

            if (!NavMesh.SamplePosition(standFloorHit.point, out NavMeshHit standNavHit, 1.0f, NavMesh.AllAreas))
            {
                reason = "approach-floor-off-navmesh";
                return false;
            }

            // Navmesh under the standing spot proves surface, not reachability — a
            // sealed shaft or the far side of a wall can carry its own island of
            // navmesh. Require an actual complete path from the main entrance.
            Vector3? entrance = GetMainEntranceReferencePosition();
            if (entrance.HasValue
                && NavMesh.SamplePosition(entrance.Value, out NavMeshHit entranceNavHit, 4f, NavMesh.AllAreas))
            {
                var approachPath = new NavMeshPath();
                if (!NavMesh.CalculatePath(entranceNavHit.position, standNavHit.position, NavMesh.AllAreas, approachPath)
                    || approachPath.status != NavMeshPathStatus.PathComplete)
                {
                    reason = "approach-unreachable-from-entrance";
                    return false;
                }
            }

            // Buried in geometry and unreachable approach are the same symptom: solid volume
            // where a player has to stand to flip the switches.
            if (Physics.CheckBox(
                    position + forward * 0.6f,
                    new Vector3(0.45f, 0.5f, 0.4f),
                    mountPose.Rotation,
                    mask,
                    QueryTriggerInteraction.Ignore))
            {
                reason = "mount-approach-blocked";
                return false;
            }

            if (!NavMesh.SamplePosition(floorHit.point, out NavMeshHit navHit, 2.5f, NavMesh.AllAreas))
            {
                reason = "mount-floor-off-navmesh";
                return false;
            }

            reason = $"ok wall={wallHit.distance:0.00} floor={floorHit.distance:0.00} nav={Vector3.Distance(navHit.position, floorHit.point):0.00}";
            return true;
        }

        private static bool FindBlackoutMountedWallNormal(BreakerBox breaker, out Vector3 wallNormal, out float wallDistance)
        {
            wallNormal = Vector3.zero;
            wallDistance = BlackoutBreakerDefaultWallInset;
            if (breaker == null || breaker.transform == null)
                return false;

            Vector3 origin = ResolveBlackoutBreakerWallProbeOrigin(breaker);
            List<Vector3> directions = BuildBlackoutBreakerWallProbeDirections(breaker.transform);
            int mask = StartOfRound.Instance != null ? StartOfRound.Instance.collidersAndRoomMaskAndDefault : ~0;
            float bestDistance = float.MaxValue;
            Vector3 bestNormal = Vector3.zero;

            for (int i = 0; i < directions.Count; i++)
            {
                Vector3 direction = directions[i];
                if (direction.sqrMagnitude < 1e-6f)
                    continue;

                RaycastHit[] hits = Physics.RaycastAll(
                    origin,
                    direction,
                    BlackoutBreakerMaxWallProbeDistance,
                    mask,
                    QueryTriggerInteraction.Ignore);
                if (hits == null || hits.Length == 0)
                    continue;

                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                for (int h = 0; h < hits.Length; h++)
                {
                    RaycastHit hit = hits[h];
                    if (hit.collider == null || hit.collider.transform == null)
                        continue;
                    if (hit.collider.transform == breaker.transform || hit.collider.transform.IsChildOf(breaker.transform))
                        continue;

                    Vector3 normal = hit.normal;
                    normal.y = 0f;
                    if (normal.sqrMagnitude < 0.05f)
                        continue;

                    normal.Normalize();
                    if (Vector3.Dot(normal, -direction) < 0.25f)
                        continue;

                    if (hit.distance < bestDistance)
                    {
                        bestDistance = hit.distance;
                        bestNormal = normal;
                    }

                    break;
                }
            }

            if (bestDistance == float.MaxValue)
                return false;

            wallNormal = bestNormal;
            wallDistance = bestDistance;
            return true;
        }

        private static float ComputeBlackoutBreakerMountHeight(BreakerBox templateBreaker)
        {
            if (templateBreaker != null
                && templateBreaker.transform != null
                && InteriorAnchorService.TryResolveFloorPosition(
                    templateBreaker.transform.position + Vector3.up * 0.75f,
                    out Vector3 floor))
            {
                float rootHeight = templateBreaker.transform.position.y - floor.y;
                if (rootHeight >= 0.45f && rootHeight <= 2.25f)
                    return rootHeight;

                if (TryGetBlackoutBreakerWorldBounds(templateBreaker.gameObject, out Bounds bounds))
                {
                    float centerHeight = bounds.center.y - floor.y;
                    if (centerHeight >= 0.65f && centerHeight <= 2.1f)
                        return centerHeight;
                }
            }

            return BlackoutBreakerDefaultMountHeight;
        }

        private static Vector3 ResolveBlackoutBreakerWallProbeOrigin(BreakerBox breaker)
        {
            if (breaker != null && breaker.gameObject != null && TryGetBlackoutBreakerWorldBounds(breaker.gameObject, out Bounds bounds))
            {
                Vector3 floor = InteriorAnchorService.ResolveFloorPosition(breaker.transform.position + Vector3.up * 0.75f);
                Vector3 origin = bounds.center;
                origin.y = Mathf.Clamp(origin.y, floor.y + 0.75f, floor.y + 1.65f);
                return origin;
            }

            return breaker != null && breaker.transform != null
                ? breaker.transform.position + Vector3.up * 0.95f
                : Vector3.zero;
        }

        private static bool TryGetBlackoutBreakerWorldBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            if (root == null)
                return false;

            bool hasBounds = false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (hasBounds)
                return true;

            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null)
                    continue;

                if (!hasBounds)
                {
                    bounds = collider.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            return hasBounds;
        }

        private static List<Vector3> BuildBlackoutBreakerWallProbeDirections(Transform transform)
        {
            var directions = new List<Vector3>(10);
            if (transform != null)
            {
                AddBlackoutBreakerWallProbeDirection(directions, transform.forward);
                AddBlackoutBreakerWallProbeDirection(directions, -transform.forward);
                AddBlackoutBreakerWallProbeDirection(directions, transform.right);
                AddBlackoutBreakerWallProbeDirection(directions, -transform.right);
                AddBlackoutBreakerWallProbeDirection(directions, transform.up);
                AddBlackoutBreakerWallProbeDirection(directions, -transform.up);
            }

            AddBlackoutBreakerWallProbeDirection(directions, Vector3.forward);
            AddBlackoutBreakerWallProbeDirection(directions, Vector3.back);
            AddBlackoutBreakerWallProbeDirection(directions, Vector3.right);
            AddBlackoutBreakerWallProbeDirection(directions, Vector3.left);
            return directions;
        }

        private static void AddBlackoutBreakerWallProbeDirection(List<Vector3> directions, Vector3 direction)
        {
            if (directions == null)
                return;

            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f)
                return;

            direction.Normalize();
            for (int i = 0; i < directions.Count; i++)
            {
                if (Vector3.Dot(directions[i], direction) > 0.96f)
                    return;
            }

            directions.Add(direction);
        }

        private static Vector3 SafeBlackoutHorizontalAxis(Vector3 preferred, Vector3 fallback)
        {
            preferred.y = 0f;
            if (preferred.sqrMagnitude >= 1e-6f)
                return preferred.normalized;

            fallback.y = 0f;
            if (fallback.sqrMagnitude >= 1e-6f)
                return fallback.normalized;

            return Vector3.forward;
        }

        private static GameObject FindBlackoutFallbackBreakerPrefab(IReadOnlyList<BreakerBox> existingBreakers)
        {
            BreakerBox[] prefabCandidates = Resources.FindObjectsOfTypeAll<BreakerBox>();
            if (prefabCandidates != null)
            {
                foreach (BreakerBox candidate in prefabCandidates)
                {
                    if (candidate == null || candidate.gameObject == null)
                        continue;
                    if (candidate.gameObject.scene.IsValid())
                        continue;
                    if (candidate.breakerSwitches == null || candidate.breakerSwitches.Length == 0)
                        continue;

                    return candidate.gameObject;
                }
            }

            GameObject mapObjectPrefab = FindBlackoutBreakerSpawnPrefab();
            if (mapObjectPrefab != null)
                return mapObjectPrefab;

            if (existingBreakers != null)
            {
                foreach (BreakerBox breaker in existingBreakers)
                {
                    if (breaker != null && breaker.gameObject != null)
                        return breaker.gameObject;
                }
            }

            return null;
        }

        /// <summary>
        /// Claims any vanilla breaker spawn marker the vanilla pass left without a breaker.
        /// Authored marker poses are exact, so they beat every generated candidate.
        /// </summary>
        private static int TrySpawnBlackoutBreakersAtUnusedVanillaMarkers(List<BreakerBox> breakers, int targetCount)
        {
            if (breakers == null || breakers.Count >= targetCount)
                return 0;

            List<SpawnSyncedObject> markers = CollectBlackoutBreakerSyncedMarkers();
            if (markers.Count == 0)
                return 0;

            int spawned = 0;
            foreach (SpawnSyncedObject marker in markers)
            {
                if (breakers.Count >= targetCount)
                    break;
                if (marker == null || marker.transform == null || marker.spawnPrefab == null)
                    continue;

                Vector3 position = marker.transform.position;
                if (HasBlackoutBreakerNear(breakers, position, BlackoutBreakerMarkerMatchRadius))
                    continue;

                BreakerBox breaker = InstantiateBlackoutBreaker(
                    marker.spawnPrefab,
                    position,
                    marker.transform.rotation,
                    breakers.Count);
                if (breaker == null)
                    continue;

                breakers.Add(breaker);
                spawned++;
                Tile tile = FindBlackoutTileForPosition(position);
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Blackout breaker claimed unused vanilla marker {spawned} pos=({position.x:0.00},{position.y:0.00},{position.z:0.00}) tile='{(tile != null ? tile.name : "<none>")}'.");
            }

            return spawned;
        }

        private static BreakerBox SpawnBlackoutFallbackBreakerAtPose(
            GameObject prefab,
            BreakerBox mountTemplate,
            PlacementPose pose,
            int index,
            out BlackoutBreakerRuntimeMountPose mountPose,
            out string rejectReason)
        {
            mountPose = default;
            rejectReason = string.Empty;
            if (prefab == null)
            {
                rejectReason = "no prefab";
                return null;
            }
            if (!BuildBlackoutBreakerRuntimeMountPose(prefab, mountTemplate, pose, out mountPose, out rejectReason))
                return null;

            // Claim the volume so a later fixture cannot be planned into the same wall, and so a
            // second fallback breaker cannot stack on this one.
            if (!FixtureReservationRegistry.TryReserve(
                    $"blackout-breaker-{index + 1}",
                    "blackout-audit-fallback",
                    CreateBlackoutBreakerFootprint(),
                    mountPose.Position,
                    mountPose.Rotation,
                    out _,
                    out FixtureReservationConflict conflict))
            {
                rejectReason = $"reservation-conflict existing-label='{conflict.ExistingLabel}' existing-source='{conflict.ExistingSource}'";
                mountPose = default;
                return null;
            }

            BreakerBox spawnedBreaker = InstantiateBlackoutBreaker(prefab, mountPose.Position, mountPose.Rotation, index, mountPose.Forward);
            if (spawnedBreaker == null)
            {
                FixtureReservationRegistry.Release($"blackout-breaker-{index + 1}");
                rejectReason = "instantiate-failed";
                mountPose = default;
            }

            return spawnedBreaker;
        }

        private static BreakerBox InstantiateBlackoutBreaker(
            GameObject prefab,
            Vector3 position,
            Quaternion rotation,
            int index,
            Vector3? faceDirection = null)
        {
            if (prefab == null)
                return null;

            GameObject instance = null;
            try
            {
                Transform parent = GetBlackoutMapPropsParent();
                instance = UnityEngine.Object.Instantiate(prefab);
                if (instance == null)
                    return null;

                instance.name = $"{BlackoutFallbackBreakerNamePrefix}_{index + 1}";
                instance.transform.SetPositionAndRotation(position, rotation);
                BreakerBox breaker = instance.GetComponent<BreakerBox>() ?? instance.GetComponentInChildren<BreakerBox>(true);
                if (breaker == null)
                {
                    UnityEngine.Object.Destroy(instance);
                    return null;
                }

                // Closed-loop facing: rotation math has to guess which template axis
                // faces out of the wall, and both guesses so far shipped a wrong-facing
                // box. Measure the spawned instance's real face (the switch levers sit
                // on the face side of the box) and yaw-correct the difference before
                // the transform is captured for the network spawn below.
                if (faceDirection.HasValue)
                {
                    CorrectBlackoutBreakerFacing(instance.transform, breaker, faceDirection.Value);
                    position = instance.transform.position;
                    rotation = instance.transform.rotation;
                }

                breaker.roundManager = RoundManager.Instance;
                try
                {
                    if (breaker.breakerSwitches != null && breaker.breakerSwitches.Length > 0)
                        breaker.SetSwitchesOff();
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Blackout fallback breaker switch preparation skipped: {e.Message}");
                }

                breaker.leversSwitchedOff = Mathf.Max(1, breaker.leversSwitchedOff);
                breaker.isPowerOn = false;
                if (breaker.breakerBoxHum != null && breaker.breakerBoxHum.isPlaying)
                    breaker.breakerBoxHum.Stop();

                var networkObject = instance.GetComponent<NetworkObject>() ?? instance.GetComponentInChildren<NetworkObject>(true);
                if (networkObject != null && RoundManager.Instance != null && RoundManager.Instance.IsServer && !networkObject.IsSpawned)
                {
                    networkObject.SynchronizeTransform = true;
                    networkObject.Spawn(destroyWithScene: true);
                }
                else if (networkObject == null)
                {
                    // Vanilla spawns breaker boxes through SpawnSyncedObject, which network-spawns
                    // each one, so the prefab is expected to carry a NetworkObject. Without it the
                    // box exists on the host only and every client sees an unreachable objective.
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts] Blackout breaker '{instance.name}' has no NetworkObject; it will be host-only and invisible to clients.");
                }

                instance.transform.SetPositionAndRotation(position, rotation);
                if (networkObject == null && parent != null)
                    instance.transform.SetParent(parent, true);

                return breaker;
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blackout breaker spawn failed: {e.Message}");
                if (instance != null)
                    UnityEngine.Object.Destroy(instance);
                return null;
            }
        }

        // Only ever flips 180 degrees, decided by physics: the wall must be behind
        // the box and open space in front. An earlier version measured the face
        // from the switch-lever offset and applied a free yaw — the levers sit in
        // a column offset to the SIDE of the box, so the lateral component
        // dominated and boxes yawed ~90 degrees out of their walls.
        private static void CorrectBlackoutBreakerFacing(Transform root, BreakerBox breaker, Vector3 targetForward)
        {
            targetForward.y = 0f;
            if (root == null || breaker == null || targetForward.sqrMagnitude < 1e-6f)
                return;
            targetForward.Normalize();

            if (!TryGetBlackoutBreakerWorldBounds(root.gameObject, out Bounds bounds))
                return;

            int mask = StartOfRound.Instance != null ? StartOfRound.Instance.collidersAndRoomMaskAndDefault : ~0;
            Vector3 center = bounds.center;
            bool backBlocked = BlackoutFacingRayHits(center, -targetForward, 0.9f, root, mask);
            bool frontBlocked = BlackoutFacingRayHits(center, targetForward, 0.9f, root, mask);

            if (backBlocked && !frontBlocked)
            {
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Blackout breaker facing verified: wall behind, clear ahead.");
                return;
            }

            if (frontBlocked && !backBlocked)
            {
                Vector3 pivot = new Vector3(center.x, root.position.y, center.z);
                root.RotateAround(pivot, Vector3.up, 180f);
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Blackout breaker facing flipped 180 deg: wall was ahead of the face, open space behind.");
                return;
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout breaker facing left as spawned (backBlocked={backBlocked}, frontBlocked={frontBlocked}).");
        }

        private static bool BlackoutFacingRayHits(Vector3 origin, Vector3 direction, float distance, Transform ignoreRoot, int mask)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, distance, mask, QueryTriggerInteraction.Ignore);
            if (hits == null)
                return false;

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || hit.collider.transform == null)
                    continue;
                Transform hitTransform = hit.collider.transform;
                if (hitTransform == ignoreRoot || hitTransform.IsChildOf(ignoreRoot))
                    continue;
                return true;
            }

            return false;
        }

        private static Transform GetBlackoutMapPropsParent()
        {
            GameObject container = RoundManager.Instance?.mapPropsContainer;
            if (container == null)
                container = GameObject.FindGameObjectWithTag("MapPropsContainer");
            return container != null ? container.transform : null;
        }

        private static Tile FindBlackoutTileForPosition(Vector3 position)
        {
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null)
                return null;

            foreach (Tile tile in dungeon.AllTiles)
            {
                if (tile == null)
                    continue;

                Bounds bounds = tile.Bounds;
                if (position.x >= bounds.min.x - 0.4f
                    && position.x <= bounds.max.x + 0.4f
                    && position.z >= bounds.min.z - 0.4f
                    && position.z <= bounds.max.z + 0.4f)
                {
                    return tile;
                }
            }

            return null;
        }

        private static bool BuildBlackoutPoweredFixtures()
        {
            BlackoutPoweredFixtures.Clear();

            var round = RoundManager.Instance;
            if (round == null)
                return false;

            var seenRoots = new HashSet<GameObject>();
            var seenLights = new HashSet<Light>();
            if (round.allPoweredLightsAnimators != null)
            {
                foreach (Animator animator in round.allPoweredLightsAnimators)
                {
                    if (animator == null || animator.gameObject == null || !seenRoots.Add(animator.gameObject))
                        continue;

                    var fixture = new BlackoutPoweredFixture
                    {
                        Root = animator.gameObject,
                        Animator = animator,
                        Position = animator.transform.position
                    };

                    Light[] lights = animator.gameObject.GetComponentsInChildren<Light>(true);
                    foreach (Light light in lights)
                    {
                        if (light == null || light.CompareTag("IndirectLightSource") || !seenLights.Add(light))
                            continue;
                        fixture.Lights.Add(light);
                    }

                    BlackoutPoweredFixtures.Add(fixture);
                }
            }

            if (round.allPoweredLights != null)
            {
                foreach (Light light in round.allPoweredLights)
                {
                    if (light == null || seenLights.Contains(light))
                        continue;

                    seenLights.Add(light);
                    var fixture = new BlackoutPoweredFixture
                    {
                        Root = light.gameObject,
                        Animator = light.GetComponentInParent<Animator>(),
                        Position = light.transform.position
                    };
                    fixture.Lights.Add(light);
                    BlackoutPoweredFixtures.Add(fixture);
                }
            }

            // Interiors like CIDOM light most of their tiles with untagged Lights the
            // vanilla PoweredLight lists never see — 51 of them stayed lit through a
            // full blackout on Deadlock. Sweep every other enabled light inside the
            // dungeon into its own fixture. Swept fixtures carry no Animator on
            // purpose: their parent animators are not lighting rigs, and a stray
            // SetBool("on") could drive anything.
            int sweptCount = 0;
            foreach (Light light in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                if (light == null || seenLights.Contains(light))
                    continue;
                if (!light.enabled || !light.gameObject.activeInHierarchy || light.intensity <= 0.0001f)
                    continue;
                if (light.CompareTag("IndirectLightSource"))
                    continue;
                if (!IsPositionInsideBlackoutDungeon(light.transform.position))
                    continue;
                if (IsBlackoutSweepExemptLight(light))
                    continue;

                seenLights.Add(light);
                var fixture = new BlackoutPoweredFixture
                {
                    Root = light.gameObject,
                    Animator = null,
                    Position = light.transform.position
                };
                fixture.Lights.Add(light);
                BlackoutPoweredFixtures.Add(fixture);
                sweptCount++;
            }

            if (sweptCount > 0)
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout fixture sweep added {sweptCount} untagged interior light(s) beyond the vanilla PoweredLight lists.");

            return BlackoutPoweredFixtures.Count > 0;
        }

        private static bool IsBlackoutSweepExemptLight(Light light)
        {
            // Breaker indicator lights are the beacon players search for in the dark,
            // and the apparatus glow is the facility's power source, not a consumer.
            if (light.GetComponentInParent<BreakerBox>() != null)
                return true;
            if (light.GetComponentInParent<LungProp>() != null)
                return true;
            if (light.GetComponentInParent<PlayerControllerB>() != null)
                return true;

            string path = GetTransformPath(light.transform);
            return ContainsIgnoreCase(path, "LethalCCTV")
                || ContainsIgnoreCase(path, "CCTV")
                || ContainsIgnoreCase(path, "NightVisionFillLight")
                || ContainsIgnoreCase(path, "helmet")
                || ContainsIgnoreCase(path, "nightvision")
                || ContainsIgnoreCase(path, "night vision")
                || ContainsIgnoreCase(path, "flashlight")
                || ContainsIgnoreCase(path, "glow");
        }

        private static void RegisterBlackoutBreakerZone(BreakerBox breaker, int index, bool spawnedByBlackout)
        {
            if (breaker == null)
                return;

            breaker.roundManager = RoundManager.Instance;
            BlackoutBreakerZones.Add(new BlackoutBreakerZone
            {
                Index = index,
                Breaker = breaker,
                Position = breaker.transform.position,
                Restored = breaker.isPowerOn && breaker.leversSwitchedOff <= 0,
                SpawnedByBlackout = spawnedByBlackout
            });
        }

        private static void AssignBlackoutFixturesToZones()
        {
            foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
                zone.Fixtures.Clear();

            foreach (BlackoutPoweredFixture fixture in BlackoutPoweredFixtures)
            {
                BlackoutBreakerZone nearest = BlackoutBreakerZones
                    .OrderBy(zone => (fixture.Position - zone.Position).sqrMagnitude)
                    .ThenBy(zone => zone.Index)
                    .FirstOrDefault();
                if (nearest == null)
                    continue;

                fixture.ZoneIndex = nearest.Index;
                nearest.Fixtures.Add(fixture);
            }

            if (BlackoutBreakerZones.Count > 1)
            {
                // Fixture count >= zone count is guaranteed at init (zones merge down
                // otherwise), so a donor with >= 2 fixtures always exists while any
                // zone is empty. Take the fixture nearest to the starved zone across
                // every donor, not just the largest one, so the donated fixture is
                // the best spatial fit available.
                foreach (BlackoutBreakerZone empty in BlackoutBreakerZones.Where(zone => zone.Fixtures.Count == 0).ToList())
                {
                    BlackoutBreakerZone donor = null;
                    BlackoutPoweredFixture fixture = null;
                    float bestDistance = float.MaxValue;
                    foreach (BlackoutBreakerZone candidateZone in BlackoutBreakerZones)
                    {
                        if (candidateZone.Fixtures.Count < 2)
                            continue;
                        foreach (BlackoutPoweredFixture candidate in candidateZone.Fixtures)
                        {
                            float distance = (candidate.Position - empty.Position).sqrMagnitude;
                            if (distance < bestDistance)
                            {
                                bestDistance = distance;
                                donor = candidateZone;
                                fixture = candidate;
                            }
                        }
                    }

                    if (donor == null || fixture == null)
                        break;

                    donor.Fixtures.Remove(fixture);
                    fixture.ZoneIndex = empty.Index;
                    empty.Fixtures.Add(fixture);
                }
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout zone fixture assignment: {string.Join(", ", BlackoutBreakerZones.Select(zone => $"zone {zone.Index + 1}={zone.Fixtures.Count}"))} (total {BlackoutPoweredFixtures.Count}).");
        }

        private static void ApplyBlackoutZonePowerState()
        {
            if (BlackoutBreakerZones.Count == 0)
                return;

            float now = Time.time;
            bool pulseActive = _blackoutAmbientPulseZoneIndex >= 0 && now < _blackoutAmbientPulseEndTime;
            if (_blackoutAmbientPulseZoneIndex >= 0 && !pulseActive)
                _blackoutAmbientPulseZoneIndex = -1;

            foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
            {
                bool on = _blackoutCompleted
                    || zone.Restored
                    || (pulseActive && zone.Index == _blackoutAmbientPulseZoneIndex);
                foreach (BlackoutPoweredFixture fixture in zone.Fixtures)
                    SetBlackoutFixturePowered(fixture, on);
                UpdateBlackoutBreakerDistressEffect(zone, distressed: !_blackoutCompleted && !zone.Restored);
            }
        }

        // Runs from ApplyBlackoutZonePowerState (~1s cadence on every machine), so
        // effects self-attach after client zone rebuilds and self-clear on restore.
        private static void UpdateBlackoutBreakerDistressEffect(BlackoutBreakerZone zone, bool distressed)
        {
            if (zone?.Breaker == null)
                return;

            if (zone.DistressEffect == null)
            {
                if (!distressed)
                    return;
                zone.DistressEffect = BlackoutBreakerDistressEffect.Attach(zone.Breaker);
            }

            zone.DistressEffect?.SetDistressed(distressed);
        }

        private static void SetBlackoutFixturePowered(BlackoutPoweredFixture fixture, bool on)
        {
            if (fixture == null)
                return;

            if (fixture.Animator != null)
                fixture.Animator.SetBool("on", on);
            foreach (Light light in fixture.Lights)
            {
                if (light != null)
                    light.enabled = on;
            }
        }

        private static void TriggerBlackoutZoneFlicker(BlackoutBreakerZone zone)
        {
            if (zone == null)
                return;

            foreach (BlackoutPoweredFixture fixture in zone.Fixtures)
            {
                if (fixture?.Animator != null)
                    fixture.Animator.SetTrigger("Flicker");
            }
        }

        private static void MarkBlackoutZoneStateDirty(float seconds = 0.75f)
        {
            _blackoutZoneEnforceUntil = Mathf.Max(_blackoutZoneEnforceUntil, Time.time + Mathf.Max(0.1f, seconds));
            _blackoutNextPowerForceTime = 0f;
        }

        private static void ScheduleNextBlackoutAmbientFlicker()
        {
            if (BlackoutBreakerZones.Count == 0)
                return;

            int total = Mathf.Max(1, BlackoutBreakerZones.Count);
            int restored = BlackoutBreakerZones.Count(zone => zone.Restored);
            float progress = Mathf.Clamp01((float)restored / total);
            float interval = GetBlackoutAmbientFlickerIntervalSecondsForCurrentMoon();
            interval *= Mathf.Lerp(1f, 0.65f, progress);
            interval *= UnityEngine.Random.Range(0.9f, 1.1f);
            _blackoutNextAmbientPulseTime = Time.time + Mathf.Max(20f, interval);
        }

        private static void UpdateBlackoutAmbientFlicker()
        {
            if (BlackoutBreakerZones.Count == 0 || _blackoutCompleted)
                return;

            float now = Time.time;
            if (_blackoutAmbientPulseZoneIndex >= 0)
            {
                if (now >= _blackoutAmbientPulseEndTime)
                {
                    _blackoutAmbientPulseZoneIndex = -1;
                    ApplyBlackoutZonePowerState();
                }
                return;
            }

            if (now < _blackoutNextAmbientPulseTime)
                return;

            var darkZones = BlackoutBreakerZones.Where(zone => !zone.Restored && zone.Fixtures.Count > 0).ToList();
            if (darkZones.Count == 0)
                return;

            BlackoutBreakerZone zone = darkZones[UnityEngine.Random.Range(0, darkZones.Count)];
            _blackoutAmbientPulseZoneIndex = zone.Index;
            _blackoutAmbientPulseEndTime = now + UnityEngine.Random.Range(1.0f, 2.0f);
            TriggerBlackoutZoneFlicker(zone);
            ApplyBlackoutZonePowerState();
            MarkBlackoutZoneStateDirty(2.1f);
            ScheduleNextBlackoutAmbientFlicker();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout ambient surge pulsed zone {zone.Index + 1}/{BlackoutBreakerZones.Count} ({zone.Fixtures.Count} fixture(s)) for {_blackoutAmbientPulseEndTime - now:0.##}s; next window ~{_blackoutNextAmbientPulseTime - now:0}s.");
        }

        private static void UpdateBlackoutAudit()
        {
            if (_blackoutCompleted || _blackoutUnsupportedThisRound)
                return;

            if (!IsBlackoutRuntimeSupported(allowFlowPrediction: false))
            {
                DisableBlackoutForCurrentRound("generated interior has no switchable powered lights");
                return;
            }

            EnsureBlackoutAudit();
            if (_blackoutCompleted || _blackoutUnsupportedThisRound)
                return;

            MaintainBlackoutPowerOff();
            MaintainBlackoutPlayerNightVisionOff();
            UpdateBlackoutAmbientFlicker();
            AuditBlackoutLocalLights();
        }

        private static void MaintainBlackoutPlayerNightVisionOff()
        {
            PlayerControllerB localPlayer = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;

            // The local player is swept every pass: its NightVision is the one light
            // that would visibly defeat the blackout on this machine, so it never waits
            // for its slot in the sliced walk below.
            if (localPlayer != null)
                SuppressBlackoutNightVision(localPlayer.nightVision);

            var players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
            {
                _blackoutNightVisionSweepCursor = 0;
                return;
            }

            // #290: the remaining slots are walked a few per pass with a wrapping
            // cursor instead of all 32 in the audit's first frame. The cursor keeps
            // wrapping while the audit runs, so every slot is still swept (and
            // re-swept for players who join or respawn) within a handful of frames.
            int slots = Mathf.Min(BlackoutNightVisionSlotsPerPass, players.Length);
            for (int i = 0; i < slots; i++)
            {
                if (_blackoutNightVisionSweepCursor >= players.Length)
                    _blackoutNightVisionSweepCursor = 0;

                PlayerControllerB player = players[_blackoutNightVisionSweepCursor++];
                if (player == null || player == localPlayer)
                    continue;

                SuppressBlackoutNightVision(player.nightVision);
            }
        }

        private static void SuppressBlackoutNightVision(Light nightVision)
        {
            if (nightVision == null)
                return;

            if (!BlackoutSuppressedNightVision.ContainsKey(nightVision))
            {
                BlackoutSuppressedNightVision[nightVision] = new BlackoutNightVisionState(nightVision);
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Blackout Audit suppressed player NightVision light '{GetTransformPath(nightVision.transform)}' (intensity={nightVision.intensity:0.###}, range={nightVision.range:0.###}, enabled={nightVision.enabled}).");
            }

            nightVision.enabled = false;
            nightVision.intensity = 0f;
            nightVision.range = 0f;
        }

        private static void RestoreBlackoutPlayerNightVision()
        {
            if (BlackoutSuppressedNightVision.Count == 0)
                return;

            int restored = 0;
            foreach (var pair in BlackoutSuppressedNightVision.ToList())
            {
                Light light = pair.Key;
                if (light == null)
                    continue;

                BlackoutNightVisionState state = pair.Value;
                light.intensity = state.Intensity;
                light.range = state.Range;
                light.enabled = state.Enabled;
                restored++;
            }

            BlackoutSuppressedNightVision.Clear();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout Audit restored {restored} player NightVision light(s).");
        }

        // #290: one full sweep (FindObjectsOfType<Light> plus a per-light test against
        // every dungeon tile) measured 20-24 ms and ran inside the same frame as audit
        // setup. The sweep now runs as a sliced pass: it snapshots its inputs once,
        // examines a bounded number of lights per RoundManager.Update, and reports when
        // the cursor reaches the end. The 2 s window is measured from pass completion.
        private static void AuditBlackoutLocalLights()
        {
            if (_blackoutLightAuditPending == null)
            {
                if (Time.time < _blackoutNextLightAuditTime)
                    return;

                if (!TryBeginBlackoutLightAuditPass())
                {
                    _blackoutNextLightAuditTime = Time.time + 2f;
                    return;
                }
            }

            // The audit can end (death, exit, contract completion) mid-slice; drop the
            // partial pass rather than reporting against a stale viewpoint.
            if (_blackoutLightAuditPlayerTransform == null || _blackoutLightAuditCameraTransform == null)
            {
                ResetBlackoutLightAuditPass();
                _blackoutNextLightAuditTime = Time.time + 2f;
                return;
            }

            Light[] lights = _blackoutLightAuditPending;
            int end = Mathf.Min(lights.Length, _blackoutLightAuditCursor + BlackoutLightAuditLightsPerPass);
            for (; _blackoutLightAuditCursor < end; _blackoutLightAuditCursor++)
                ExamineBlackoutLightAuditCandidate(lights[_blackoutLightAuditCursor]);

            if (_blackoutLightAuditCursor < lights.Length)
                return;

            ReportBlackoutLightAuditPass();
            ResetBlackoutLightAuditPass();
            _blackoutNextLightAuditTime = Time.time + 2f;
        }

        private static bool TryBeginBlackoutLightAuditPass()
        {
            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
            if (player == null || player.isPlayerDead || !player.isInsideFactory)
                return false;

            Transform playerTransform = player.transform;
            Transform cameraTransform = player.gameplayCamera != null
                ? player.gameplayCamera.transform
                : playerTransform;
            if (playerTransform == null || cameraTransform == null)
                return false;

            _blackoutLightAuditPlayerTransform = playerTransform;
            _blackoutLightAuditCameraTransform = cameraTransform;
            _blackoutLightAuditPending = UnityEngine.Object.FindObjectsOfType<Light>();
            _blackoutLightAuditCursor = 0;
            _blackoutLightAuditEnabledCount = 0;
            _blackoutLightAuditInsideDungeonCount = 0;
            _blackoutLightAuditUntrackedCount = 0;
            _blackoutLightAuditSuspects = new List<BlackoutLightAuditRecord>();

            // Lights the blackout system owns: legitimately on when their zone is
            // restored. Anything else enabled inside dungeon bounds is leakage.
            _blackoutLightAuditTrackedLights = new HashSet<Light>();
            foreach (BlackoutPoweredFixture fixture in BlackoutPoweredFixtures)
            {
                foreach (Light tracked in fixture.Lights)
                {
                    if (tracked != null)
                        _blackoutLightAuditTrackedLights.Add(tracked);
                }
            }

            // Tile bounds are snapshotted once per pass instead of re-walking
            // Dungeon.AllTiles for every light, which was the bulk of the sweep cost.
            _blackoutLightAuditTileBounds = SnapshotBlackoutDungeonTileBounds();
            return true;
        }

        private static void ResetBlackoutLightAuditPass()
        {
            _blackoutLightAuditPending = null;
            _blackoutLightAuditCursor = 0;
            _blackoutLightAuditTileBounds = null;
            _blackoutLightAuditTrackedLights = null;
            _blackoutLightAuditSuspects = null;
            _blackoutLightAuditPlayerTransform = null;
            _blackoutLightAuditCameraTransform = null;
            _blackoutLightAuditEnabledCount = 0;
            _blackoutLightAuditInsideDungeonCount = 0;
            _blackoutLightAuditUntrackedCount = 0;
        }

        private static void ExamineBlackoutLightAuditCandidate(Light light)
        {
            if (light == null || !light.enabled || !light.gameObject.activeInHierarchy || light.intensity <= 0.0001f)
                return;

            Transform playerTransform = _blackoutLightAuditPlayerTransform;
            Transform cameraTransform = _blackoutLightAuditCameraTransform;

            _blackoutLightAuditEnabledCount++;
            Transform lightTransform = light.transform;
            float playerDistance = Vector3.Distance(playerTransform.position, lightTransform.position);
            float cameraDistance = Vector3.Distance(cameraTransform.position, lightTransform.position);
            float viewDot = light.type == LightType.Spot
                ? Vector3.Dot(lightTransform.forward.normalized, cameraTransform.forward.normalized)
                : 0f;
            string path = GetTransformPath(lightTransform);
            bool cctv = ContainsIgnoreCase(path, "LethalCCTV")
                || ContainsIgnoreCase(path, "CCTV")
                || ContainsIgnoreCase(path, "NightVisionFillLight");
            bool playerAttached = lightTransform.IsChildOf(playerTransform);
            bool cameraAttached = lightTransform.IsChildOf(cameraTransform);
            bool namedPlayerLight = ContainsIgnoreCase(path, "helmet")
                || ContainsIgnoreCase(path, "nightvision")
                || ContainsIgnoreCase(path, "night vision")
                || ContainsIgnoreCase(path, "flashlight")
                || ContainsIgnoreCase(path, "glow");
            bool viewAligned = light.type == LightType.Spot && cameraDistance <= 2.5f && viewDot >= 0.9f;
            bool nearby = playerDistance <= 18f || cameraDistance <= 18f;

            bool insideDungeon = IsPositionInsideBlackoutTileBounds(lightTransform.position, _blackoutLightAuditTileBounds);
            if (insideDungeon)
                _blackoutLightAuditInsideDungeonCount++;
            bool interiorUntracked = insideDungeon
                && _blackoutLightAuditTrackedLights?.Contains(light) != true
                && !cctv && !playerAttached && !cameraAttached && !namedPlayerLight
                && !IsBlackoutSweepExemptLight(light);
            if (interiorUntracked)
                _blackoutLightAuditUntrackedCount++;

            if (!interiorUntracked && !cctv && !playerAttached && !cameraAttached && !namedPlayerLight && !viewAligned && !nearby)
                return;

            _blackoutLightAuditSuspects.Add(new BlackoutLightAuditRecord(
                light,
                path,
                BuildBlackoutLightTags(cctv, playerAttached, cameraAttached, namedPlayerLight, viewAligned, nearby, interiorUntracked),
                playerDistance,
                cameraDistance,
                viewDot,
                GetBlackoutLightPriority(cctv, playerAttached, cameraAttached, namedPlayerLight, viewAligned, nearby, interiorUntracked)));
        }

        // #290: the sweep used to emit one Info line per suspect on every pass, which
        // added up to a 2,036 ms hitch right after the audit started. A pass now reports
        // exactly one line with the counts plus a few notable suspects; the full per-light
        // dump stays available behind the BlackoutLightAuditVerboseLogging toggle.
        private static void ReportBlackoutLightAuditPass()
        {
            List<BlackoutLightAuditRecord> suspects = _blackoutLightAuditSuspects;
            if (suspects == null || suspects.Count == 0)
            {
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.BlackoutLightAudit] No enabled light suspects found. Enabled scene lights={_blackoutLightAuditEnabledCount}, inside dungeon={_blackoutLightAuditInsideDungeonCount}, interior untracked={_blackoutLightAuditUntrackedCount}.");
                return;
            }

            var ordered = suspects
                .OrderByDescending(record => record.Priority)
                .ThenBy(record => Mathf.Min(record.PlayerDistance, record.CameraDistance))
                .ToList();

            string notable = string.Join("; ", ordered
                .Take(BlackoutLightAuditSummaryExamples)
                .Select(record => $"{record.Tags}:'{(record.Light != null ? record.Light.name : "<destroyed>")}'@{Mathf.Min(record.PlayerDistance, record.CameraDistance):0.#}m")
                .ToArray());

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.BlackoutLightAudit] {suspects.Count} suspect light(s), enabled scene lights={_blackoutLightAuditEnabledCount}, inside dungeon={_blackoutLightAuditInsideDungeonCount}, interior untracked={_blackoutLightAuditUntrackedCount}, player={FormatVector(_blackoutLightAuditPlayerTransform.position)}; top: {notable}.");

            if (ContractsBootstrap.BlackoutLightAuditVerboseLogging?.Value != true)
                return;

            foreach (BlackoutLightAuditRecord record in ordered.Take(BlackoutLightAuditVerboseDetailLines))
            {
                Light light = record.Light;
                if (light == null)
                    continue;

                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.BlackoutLightAudit] tags={record.Tags}; name='{light.name}'; path='{record.Path}'; type={light.type}; intensity={light.intensity:0.###}; range={light.range:0.###}; spot={light.spotAngle:0.#}; pDist={record.PlayerDistance:0.##}; camDist={record.CameraDistance:0.##}; viewDot={record.ViewDot:0.###}; layer={light.gameObject.layer}; mask={light.cullingMask}");
            }
        }

        private static Bounds[] SnapshotBlackoutDungeonTileBounds()
        {
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null)
                return new Bounds[0];

            var bounds = new List<Bounds>();
            foreach (Tile tile in dungeon.AllTiles)
            {
                if (tile != null)
                    bounds.Add(tile.Bounds);
            }

            return bounds.ToArray();
        }

        private static bool IsPositionInsideBlackoutTileBounds(Vector3 position, Bounds[] tileBounds)
        {
            if (tileBounds == null)
                return false;

            for (int i = 0; i < tileBounds.Length; i++)
            {
                Bounds bounds = tileBounds[i];
                if (position.x >= bounds.min.x - 0.4f && position.x <= bounds.max.x + 0.4f
                    && position.z >= bounds.min.z - 0.4f && position.z <= bounds.max.z + 0.4f
                    && position.y >= bounds.min.y - 0.4f && position.y <= bounds.max.y + 0.4f)
                {
                    return true;
                }
            }

            return false;
        }

        // Full 3D tile-bounds containment, unlike FindBlackoutTileForPosition's
        // x/z footprint check: the y test is what keeps surface and ship lights
        // above the dungeon from counting as interior.
        private static bool IsPositionInsideBlackoutDungeon(Vector3 position)
        {
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null)
                return false;

            foreach (Tile tile in dungeon.AllTiles)
            {
                if (tile == null)
                    continue;

                Bounds bounds = tile.Bounds;
                if (position.x >= bounds.min.x - 0.4f && position.x <= bounds.max.x + 0.4f
                    && position.z >= bounds.min.z - 0.4f && position.z <= bounds.max.z + 0.4f
                    && position.y >= bounds.min.y - 0.4f && position.y <= bounds.max.y + 0.4f)
                {
                    return true;
                }
            }

            return false;
        }

        private static int GetBlackoutLightPriority(
            bool cctv,
            bool playerAttached,
            bool cameraAttached,
            bool namedPlayerLight,
            bool viewAligned,
            bool nearby,
            bool interiorUntracked)
        {
            int priority = 0;
            if (interiorUntracked)
                priority += 90;
            if (viewAligned)
                priority += 80;
            if (cameraAttached)
                priority += 70;
            if (playerAttached)
                priority += 60;
            if (cctv)
                priority += 50;
            if (namedPlayerLight)
                priority += 40;
            if (nearby)
                priority += 5;
            return priority;
        }

        private static string BuildBlackoutLightTags(
            bool cctv,
            bool playerAttached,
            bool cameraAttached,
            bool namedPlayerLight,
            bool viewAligned,
            bool nearby,
            bool interiorUntracked)
        {
            var tags = new List<string>();
            if (interiorUntracked)
                tags.Add("interior-untracked");
            if (cctv)
                tags.Add("cctv");
            if (playerAttached)
                tags.Add("player-child");
            if (cameraAttached)
                tags.Add("camera-child");
            if (namedPlayerLight)
                tags.Add("named-player-light");
            if (viewAligned)
                tags.Add("view-aligned-spot");
            if (nearby)
                tags.Add("nearby");
            return tags.Count > 0 ? string.Join(",", tags) : "none";
        }

        private static bool ContainsIgnoreCase(string value, string fragment)
        {
            return !string.IsNullOrEmpty(value)
                && !string.IsNullOrEmpty(fragment)
                && value.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetTransformPath(Transform transform)
        {
            if (transform == null)
                return string.Empty;

            var parts = new List<string>();
            Transform current = transform;
            while (current != null && parts.Count < 12)
            {
                parts.Add(current.name);
                current = current.parent;
            }

            parts.Reverse();
            string path = string.Join("/", parts);
            return current != null ? ".../" + path : path;
        }

        private static bool HasPlayerFoundBlackoutBreaker()
        {
            if (BlackoutBreakerZones.Count > 0)
                return GetBlackoutFoundBreakerCount() > 0;

            if (_blackoutBreaker == null)
                _blackoutBreaker = UnityEngine.Object.FindObjectOfType<BreakerBox>();
            if (_blackoutBreaker == null)
                return _blackoutLever != null;

            var players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return false;

            Vector3 target = _blackoutBreaker.transform.position;
            foreach (var player in players)
            {
                if (player == null || !player.isPlayerControlled || player.isPlayerDead || !player.isInsideFactory)
                    continue;
                if (Vector3.Distance(player.transform.position, target) <= 7f)
                    return true;
            }

            return false;
        }

        private static bool IsBlackoutAuditComplete()
        {
            if (_blackoutUnsupportedThisRound)
                return false;
            if (_blackoutCompleted)
                return true;

            if (BlackoutBreakerZones.Count > 0)
            {
                SynchronizeBlackoutBreakerZonesFromBreakers();
                if (AllBlackoutBreakerZonesRestored())
                {
                    CompleteBlackoutAudit("breaker boxes");
                    return true;
                }

                return false;
            }

            if (_blackoutLever != null && _blackoutLever.Pulled)
            {
                CompleteBlackoutAudit("audit lever");
                return true;
            }

            if (_blackoutBreaker != null && (_blackoutBreaker.isPowerOn || _blackoutBreaker.leversSwitchedOff <= 0))
            {
                CompleteBlackoutAudit("breaker box");
                return true;
            }

            return false;
        }

        /// <summary>
        /// #406: every completion path resolves its actor the same way - through the breaker
        /// trigger latch, which is the only blackout actor that reaches the host when the player
        /// responsible is a remote client. Per-player credit for this contract is therefore
        /// guaranteed on the breaker paths only; every other path falls back to the crew-wide
        /// fan-out, which is what this contract did for all paths before #406.
        /// </summary>
        internal static void CompleteBlackoutAudit(string source)
        {
            CompleteBlackoutAudit(source, BlackoutBreakerActorLatch.ResolveActorClientId());
        }

        internal static void CompleteBlackoutAudit(string source, ulong actorClientId)
        {
            if (GetCurrentContract() != MoonContractType.BlackoutAudit || _blackoutCompleted || _blackoutUnsupportedThisRound)
                return;

            _blackoutCompleted = true;
            // Drop any in-flight sliced sweep: the audit is over, so a partial pass has
            // nothing left to report.
            _blackoutNightVisionSweepCursor = 0;
            ResetBlackoutLightAuditPass();
            RestoreBlackoutPower(source);
            SendBlackoutZoneSnapshot();
            ContractProgressionEvents.PublishBlackoutAuditRestored(source, actorClientId);
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts] Blackout Audit completed by {source} "
                + (ContractProgressionEventIds.IsAttributable(actorClientId)
                    ? $"(credited to client {actorClientId})."
                    : "(no identifiable actor; credited crew-wide)."));
        }

        internal static void NotifyBreakerPowerRestored(BreakerBox breaker)
        {
            if (breaker == null || _blackoutUnsupportedThisRound || GetCurrentContract() != MoonContractType.BlackoutAudit)
                return;
            if (BlackoutBreakerZones.Count > 0)
            {
                MarkBlackoutBreakerZoneRestored(breaker);
                return;
            }

            if (breaker.leversSwitchedOff > 0 && !breaker.isPowerOn)
                return;

            _blackoutBreaker = breaker;
            CompleteBlackoutAudit("single breaker box");
        }

        private static BlackoutBreakerZone FindBlackoutBreakerZone(BreakerBox breaker)
        {
            if (breaker == null)
                return null;

            return BlackoutBreakerZones.FirstOrDefault(zone => zone.Breaker == breaker);
        }

        private static void SynchronizeBlackoutBreakerZonesFromBreakers()
        {
            foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
            {
                if (zone?.Breaker == null || zone.Restored)
                    continue;
                if (zone.Breaker.leversSwitchedOff <= 0)
                    zone.Restored = true;
            }
        }

        private static bool AllBlackoutBreakerZonesRestored()
        {
            return BlackoutBreakerZones.Count > 0 && BlackoutBreakerZones.All(zone => zone.Restored);
        }

        private static void MarkBlackoutBreakerZoneRestored(BreakerBox breaker)
        {
            BlackoutBreakerZone zone = FindBlackoutBreakerZone(breaker);
            if (zone == null)
                return;
            if (breaker.leversSwitchedOff > 0)
                return;
            if (zone.Restored)
            {
                ApplyBlackoutZonePowerState();
                return;
            }

            zone.Restored = true;
            MoonContractRoundStats.RecordBlackoutBreakerRestored(
                BlackoutBreakerZones.Count(z => z != null && z.Restored),
                BlackoutBreakerZones.Count);
            zone.Breaker.isPowerOn = true;
            if (zone.Breaker.breakerBoxHum != null && !zone.Breaker.breakerBoxHum.isPlaying)
                zone.Breaker.breakerBoxHum.Play();

            if (AllBlackoutBreakerZonesRestored())
            {
                _blackoutCompleted = true;
                RestoreBlackoutPower("breaker boxes");
                SendBlackoutZoneSnapshot();
                // #406: the actor is the player who just flipped this final breaker; the latch was
                // set from the switch trigger on the way in, on the host even for a remote flip.
                ulong finalBreakerActor = BlackoutBreakerActorLatch.ResolveActorClientId();
                ContractProgressionEvents.PublishBlackoutAuditRestored("breaker boxes", finalBreakerActor);
                ContractsBootstrap.Log?.LogInfo(
                    "[MoonContracts] Blackout Audit completed by restoring all breaker boxes "
                    + (ContractProgressionEventIds.IsAttributable(finalBreakerActor)
                        ? $"(credited to client {finalBreakerActor})."
                        : "(no identifiable actor; credited crew-wide)."));
                return;
            }

            TriggerBlackoutZoneFlicker(zone);
            ApplyBlackoutZonePowerState();
            MarkBlackoutZoneStateDirty(1.25f);
            ScheduleNextBlackoutAmbientFlicker();
            SendBlackoutZoneSnapshot();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout breaker zone {zone.Index + 1}/{BlackoutBreakerZones.Count} restored; powered {zone.Fixtures.Count} fixture(s).");
        }

        private static int GetBlackoutFoundBreakerCount()
        {
            var players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || BlackoutBreakerZones.Count == 0)
                return 0;

            foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
            {
                if (zone.Found || zone.Breaker == null)
                    continue;

                Vector3 target = zone.Breaker.transform.position;
                foreach (var player in players)
                {
                    if (player == null || !player.isPlayerControlled || player.isPlayerDead || !player.isInsideFactory)
                        continue;
                    if (Vector3.Distance(player.transform.position, target) <= 7f)
                    {
                        zone.Found = true;
                        break;
                    }
                }
            }

            return BlackoutBreakerZones.Count(zone => zone.Found || zone.Restored);
        }

        private static int GetBlackoutRestoredBreakerCount()
        {
            SynchronizeBlackoutBreakerZonesFromBreakers();
            return BlackoutBreakerZones.Count(zone => zone.Restored);
        }

        private static Vector3? GetMainEntranceReferencePosition()
        {
            var entrances = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>();
            if (entrances == null || entrances.Length == 0)
                return null;

            EntranceTeleport mainEntrance = entrances
                .Where(entrance => entrance != null && entrance.entranceId == 0 && !entrance.isEntranceToBuilding)
                .OrderBy(entrance => entrance.transform.position.sqrMagnitude)
                .FirstOrDefault();

            if (mainEntrance == null)
            {
                mainEntrance = entrances
                    .Where(entrance => entrance != null && entrance.entranceId == 0)
                    .OrderBy(entrance => entrance.transform.position.sqrMagnitude)
                    .FirstOrDefault();
            }

            if (mainEntrance == null)
                return null;

            return mainEntrance.entrancePoint != null
                ? mainEntrance.entrancePoint.position
                : mainEntrance.transform.position;
        }

        internal static void PrimeCurrentContractForRound()
        {
            MoonContractType currentContract = GetCurrentContract();
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Priming round contract: {GetCurrentContractDebugContext()}.");

            switch (currentContract)
            {
                case MoonContractType.BlackoutAudit:
                    _blackoutNextPowerForceTime = 0f;
                    if (IsContractRuntimeActive())
                        UpdateBlackoutAudit();
                    break;
                case MoonContractType.ContainmentBreach:
                    if (IsContractRuntimeActive())
                    {
                        EnsureContainmentInteriorPowerOn("round prime");
                        ContainmentBreachDirector.EnsureLockdownGatesPrepared();
                    }
                    break;
                case MoonContractType.Whistleblower:
                    if (IsContractRuntimeActive())
                        UpdateWhistleblowerContract();
                    break;
            }
        }

        private static void MaintainBlackoutPowerOff()
        {
            if (BlackoutBreakerZones.Count > 0)
            {
                float now = Time.time;
                if (now < _blackoutNextPowerForceTime && now >= _blackoutZoneEnforceUntil)
                    return;

                ApplyBlackoutZonePowerState();
                _blackoutPowerForced = true;
                _blackoutNextPowerForceTime = now + (now < _blackoutZoneEnforceUntil ? 0.1f : 1f);
                return;
            }

            if (Time.time < _blackoutNextPowerForceTime)
                return;

            ForceBlackoutPowerOff(playEffects: !_blackoutPowerForced, syncBreaker: !_blackoutPowerForced);
            _blackoutPowerForced = true;
            _blackoutNextPowerForceTime = Time.time + 1f;
        }

        internal static void ForceCurrentBlackoutPowerOff(string reason, bool validateSupport = true)
        {
            MoonContractType currentContract = GetCurrentContract();
            if (currentContract != MoonContractType.BlackoutAudit)
            {
                ClearInactiveBlackoutState($"blackout force skipped during {reason}; active contract is {currentContract}");
                return;
            }

            if (_blackoutCompleted || _blackoutUnsupportedThisRound)
                return;
            if (validateSupport && !IsBlackoutRuntimeSupported(allowFlowPrediction: false))
                return;

            if (BlackoutBreakerZones.Count > 0)
            {
                ApplyBlackoutZonePowerState();
                MarkBlackoutZoneStateDirty();
                _blackoutPowerForced = true;
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout zone power re-applied ({reason}): {GetCurrentContractDebugContext()}.");
                return;
            }

            ForceBlackoutPowerOff(playEffects: false, syncBreaker: !_blackoutPowerForced);
            _blackoutPowerForced = true;
            _blackoutNextPowerForceTime = Time.time + 1f;
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout power forced off ({reason}): {GetCurrentContractDebugContext()}.");
        }

        internal static void LogInteriorPowerState(string reason)
        {
            try
            {
                var round = RoundManager.Instance;
                if (round == null)
                    return;

                int poweredLights = 0;
                int enabledLights = 0;
                if (round.allPoweredLights != null)
                {
                    poweredLights = round.allPoweredLights.Count;
                    for (int i = 0; i < round.allPoweredLights.Count; i++)
                    {
                        Light light = round.allPoweredLights[i];
                        if (light != null && light.enabled)
                            enabledLights++;
                    }
                }

                // #292: Light.enabled stays true when vanilla darkens the interior through
                // the fixture animators' "on" bool, so an enabled-light count alone cannot
                // tell dark-via-animator apart from lit. Count the animator state too.
                int poweredAnimators = 0;
                int animatorsOn = 0;
                if (round.allPoweredLightsAnimators != null)
                {
                    poweredAnimators = round.allPoweredLightsAnimators.Count;
                    for (int i = 0; i < round.allPoweredLightsAnimators.Count; i++)
                    {
                        Animator animator = round.allPoweredLightsAnimators[i];
                        if (animator == null)
                            continue;

                        try
                        {
                            if (animator.GetBool("on"))
                                animatorsOn++;
                        }
                        catch
                        {
                        }
                    }
                }

                BreakerBox breaker = UnityEngine.Object.FindObjectOfType<BreakerBox>();
                string breakerState = breaker != null
                    ? $"breakerOn={breaker.isPowerOn}, leversOff={breaker.leversSwitchedOff}"
                    : "breaker=<none>";

                string flowName = "<unknown>";
                try
                {
                    flowName = round.dungeonGenerator?.Generator?.DungeonFlow?.name ?? "<unknown>";
                }
                catch
                {
                }

                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Interior power audit ({reason}): {GetCurrentContractDebugContext()}, flow='{flowName}', poweredLights={enabledLights}/{poweredLights}, poweredAnimatorsOn={animatorsOn}/{poweredAnimators}, {breakerState}.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Interior power audit skipped ({reason}): {e.Message}");
            }
        }

        private static void ForceBlackoutPowerOff(bool playEffects, bool syncBreaker)
        {
            if (_blackoutForceInProgress)
                return;

            _blackoutForceInProgress = true;
            try
            {
                if (syncBreaker)
                {
                    IEnumerable<BreakerBox> breakers = BlackoutBreakerZones.Count > 0
                        ? BlackoutBreakerZones.Select(zone => zone.Breaker)
                        : new[] { UnityEngine.Object.FindObjectOfType<BreakerBox>() };
                    foreach (BreakerBox breaker in breakers)
                    {
                        if (breaker == null)
                            continue;

                        _blackoutBreaker = breaker;
                        try
                        {
                            if (breaker.breakerSwitches != null && breaker.breakerSwitches.Length > 3)
                                breaker.SetSwitchesOff();
                            breaker.leversSwitchedOff = Mathf.Max(1, breaker.leversSwitchedOff);
                            breaker.isPowerOn = false;
                            BlackoutBreakerZone zone = FindBlackoutBreakerZone(breaker);
                            if (zone != null)
                                zone.Restored = false;
                        }
                        catch (Exception e)
                        {
                            ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Breaker sync skipped during blackout init: {e.Message}");
                        }
                    }
                }

                var round = RoundManager.Instance;
                if (round == null)
                    return;

                if (round.allPoweredLightsAnimators == null || round.allPoweredLightsAnimators.Count == 0)
                    round.RefreshLightsList();

                if (playEffects && round.IsServer)
                    round.SwitchPower(on: false);
                else if (playEffects)
                    round.TurnOnAllLights(on: false);

                SetPoweredLightAnimators(on: false);
                SetPoweredLights(on: false);
                if (BlackoutBreakerZones.Count > 0)
                    ApplyBlackoutZonePowerState();

                if (playEffects)
                    round.FlickerLights(flickerFlashlights: true);
            }
            finally
            {
                _blackoutForceInProgress = false;
            }
        }

        private static void RestoreBlackoutPower(string source = null)
        {
            _blackoutPowerForced = false;
            _blackoutNextPowerForceTime = 0f;
            _blackoutZoneEnforceUntil = 0f;
            _blackoutAmbientPulseZoneIndex = -1;
            RestoreBlackoutPlayerNightVision();

            IEnumerable<BreakerBox> breakers = BlackoutBreakerZones.Count > 0
                ? BlackoutBreakerZones.Select(zone => zone.Breaker)
                : new[] { UnityEngine.Object.FindObjectOfType<BreakerBox>() };
            foreach (BreakerBox breaker in breakers)
            {
                if (breaker == null)
                    continue;
                breaker.leversSwitchedOff = 0;
                breaker.isPowerOn = true;
                if (breaker.breakerBoxHum != null && !breaker.breakerBoxHum.isPlaying)
                    breaker.breakerBoxHum.Play();
            }
            foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
            {
                zone.Restored = true;
                UpdateBlackoutBreakerDistressEffect(zone, distressed: false);
            }

            var round = RoundManager.Instance;
            if (round == null)
                return;

            if (round.IsServer)
                round.SwitchPower(on: true);
            else
                round.TurnOnAllLights(on: true);

            SetPoweredLightAnimators(on: true);
            SetPoweredLights(on: true);
            round.FlickerLights(flickerFlashlights: true);
            if (!string.IsNullOrWhiteSpace(source))
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout Audit restored full facility power via {source}.");
        }

        private static void EnsureContainmentInteriorPowerOn(string reason)
        {
            if (GetCurrentContract() != MoonContractType.ContainmentBreach)
                return;

            // While the CCTV security alarm (or a protocol drill) blackout holds the
            // interior lights off, this 1 Hz restore loop used to fight it: the loop
            // snapped every powered light back on and the blackout slammed it off
            // again, reading as facility-wide flicker with the vanilla zap SFX on the
            // alarm beat. The blackout restores power itself when it ends, so stand
            // down while it is holding the lights. Both sides run locally on every
            // machine off the replicated alarm state, so no extra sync is needed.
            if (LethalCctvCompat.SecurityLightPulseActive)
                return;

            float now = Time.time;
            if (now < _containmentNextPowerRestoreTime)
                return;

            _containmentNextPowerRestoreTime = now + 1f;

            var round = RoundManager.Instance;
            if (round == null)
                return;

            if (round.allPoweredLights == null || round.allPoweredLights.Count == 0 ||
                round.allPoweredLightsAnimators == null || round.allPoweredLightsAnimators.Count == 0)
            {
                round.RefreshLightsList();
            }

            int poweredLights = round.allPoweredLights != null ? round.allPoweredLights.Count : 0;
            int enabledLights = 0;
            if (round.allPoweredLights != null)
            {
                for (int i = 0; i < round.allPoweredLights.Count; i++)
                {
                    Light light = round.allPoweredLights[i];
                    if (light != null && light.enabled)
                        enabledLights++;
                }
            }

            bool hasAnimatorOff = false;
            if (round.allPoweredLightsAnimators != null)
            {
                for (int i = 0; i < round.allPoweredLightsAnimators.Count; i++)
                {
                    Animator animator = round.allPoweredLightsAnimators[i];
                    if (animator != null && !animator.GetBool("on"))
                    {
                        hasAnimatorOff = true;
                        break;
                    }
                }
            }

            BreakerBox breaker = UnityEngine.Object.FindObjectOfType<BreakerBox>();
            bool breakerOff = breaker != null && (!breaker.isPowerOn || breaker.leversSwitchedOff > 0);
            bool lightsOff = poweredLights > 0 && enabledLights < poweredLights;
            if (!breakerOff && !lightsOff && !hasAnimatorOff)
                return;

            if (breaker != null)
            {
                breaker.leversSwitchedOff = 0;
                breaker.isPowerOn = true;
                if (breaker.breakerBoxHum != null && !breaker.breakerBoxHum.isPlaying)
                    breaker.breakerBoxHum.Play();
            }

            if (round.IsServer)
                round.SwitchPower(on: true);
            else
                round.TurnOnAllLights(on: true);

            SetPoweredLightAnimators(on: true);
            SetPoweredLights(on: true);

            string message =
                $"[MoonContracts] Containment power restored ({reason}): lights={enabledLights}/{poweredLights}, breakerOff={breakerOff}, animatorOff={hasAnimatorOff}.";
            if (_containmentPowerRestored)
                ContractsBootstrap.Log?.LogDebug(message);
            else
                ContractsBootstrap.Log?.LogInfo(message);
            _containmentPowerRestored = true;
        }

        private static void SetPoweredLightAnimators(bool on)
        {
            var round = RoundManager.Instance;
            if (round?.allPoweredLightsAnimators == null)
                return;

            foreach (var animator in round.allPoweredLightsAnimators)
            {
                if (animator != null)
                    animator.SetBool("on", on);
            }
        }

        private static void SetPoweredLights(bool on)
        {
            var round = RoundManager.Instance;
            if (round?.allPoweredLights == null)
                return;

            foreach (var light in round.allPoweredLights)
            {
                if (light != null)
                    light.enabled = on;
            }
        }

        private static bool IsBlackoutRuntimeSupported(bool allowFlowPrediction)
        {
            var round = RoundManager.Instance;
            if (round == null)
                return false;

            if (round.allPoweredLightsAnimators == null || round.allPoweredLightsAnimators.Count == 0)
                round.RefreshLightsList();

            // #290: this runs every UpdateBlackoutAudit pass. Only "is there at least
            // one live entry" matters, so stop at the first hit instead of counting the
            // whole list twice (each element costs a native Unity liveness check).
            if (HasLive(round.allPoweredLightsAnimators) || HasLive(round.allPoweredLights))
                return true;

            if (allowFlowPrediction && round.currentDungeonType >= 0 && IsDungeonFlowBlackoutCapable(round.currentDungeonType, out _))
                return true;

            return false;
        }

        private static bool HasLive<T>(IEnumerable<T> objects) where T : UnityEngine.Object
        {
            if (objects == null)
                return false;

            foreach (var obj in objects)
            {
                if (obj != null)
                    return true;
            }

            return false;
        }

        private static void DisableBlackoutForCurrentRound(string reason)
        {
            if (_blackoutUnsupportedThisRound)
                return;

            _blackoutUnsupportedThisRound = true;
            _blackoutCompleted = false;
            _blackoutPowerForced = false;
            _blackoutNightVisionSweepCursor = 0;
            ResetBlackoutLightAuditPass();
            DestroyBlackoutLever();
            RestoreBlackoutPower();
            ClearBlackoutZoneState(destroySpawnedBreakers: true);
            _blackoutBreaker = null;

            var level = StartOfRound.Instance?.currentLevel;
            int assignmentKey = GetAssignmentKey(level);
            if (assignmentKey >= 0)
            {
                Assignments[assignmentKey] = MoonContractType.None;
                LockedAssignments.Remove(assignmentKey);
            }
            if (level != null && level.levelID >= 0 && level.levelID != assignmentKey)
            {
                Assignments[level.levelID] = MoonContractType.None;
                LockedAssignments.Remove(level.levelID);
            }

            MoonContractRoundEndState.ClearRoundStartContractSnapshot("blackout unsupported");
            ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blackout Audit disabled for this round: {reason}.");
        }

        /// <summary>
        /// Replaces an unsupported active directive with Salvage before round-end evaluation.
        /// Callers must prove the expected contract still owns the current moon so an
        /// asynchronous placement failure cannot overwrite a newer route.
        /// </summary>
        internal static bool DisableCurrentContractForRound(MoonContractType expectedContract, string reason)
        {
            SelectableLevel level = StartOfRound.Instance?.currentLevel;
            if (level == null || GetContractForLevel(level) != expectedContract)
                return false;

            int assignmentKey = GetAssignmentKey(level);
            if (assignmentKey >= 0)
            {
                Assignments[assignmentKey] = MoonContractType.None;
                LockedAssignments.Remove(assignmentKey);
            }
            if (level.levelID >= 0 && level.levelID != assignmentKey)
            {
                Assignments[level.levelID] = MoonContractType.None;
                LockedAssignments.Remove(level.levelID);
            }

            _nextAssignmentSnapshotAt = 0f;
            MoonContractRoundEndState.ClearRoundStartContractSnapshot($"{expectedContract} unsupported");
            MoonContractShipMonitor.RefreshCurrent();

            // The contract card reveals on landing, which is before an asynchronous placement
            // resolver can report failure. Without this the HUD keeps showing the cancelled
            // directive and its objectives — "RIG THE TRAP" for a trap that never spawned. The
            // reveal path re-reads the current contract, and RefreshAssignments cannot re-roll
            // mid-round (it returns early once assignments exist and the ship has landed), so
            // this cannot resurrect the contract we just disabled.
            ContractHUDManager hud = ContractHUDManager.Instance;
            if (hud != null)
            {
                if (GetCurrentContract() == MoonContractType.None && !CurrentLevelSupportsSalvageContract())
                    hud.Hide();
                else
                    hud.ShowContract();
            }
            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts] {MoonContractCatalog.Get(expectedContract).DisplayName} disabled for this round: {reason}. Falling back to Salvage.");
            return true;
        }

        private static void DestroyBlackoutLever()
        {
            if (_blackoutLever == null)
                return;

            UnityEngine.Object.Destroy(_blackoutLever.gameObject);
            _blackoutLever = null;
        }

        private static void ClearBlackoutZoneState(bool destroySpawnedBreakers)
        {
            foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
            {
                if (zone?.DistressEffect == null)
                    continue;

                try
                {
                    UnityEngine.Object.Destroy(zone.DistressEffect.gameObject);
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Failed destroying breaker distress effect: {e.Message}");
                }
                zone.DistressEffect = null;
            }

            if (destroySpawnedBreakers)
            {
                foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
                {
                    if (zone == null || !zone.SpawnedByBlackout || zone.Breaker == null)
                        continue;

                    try
                    {
                        FixtureReservationRegistry.Release($"blackout-breaker-{zone.Index + 1}");
                        UnityEngine.Object.Destroy(zone.Breaker.gameObject);
                    }
                    catch (Exception e)
                    {
                        ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Failed destroying spawned blackout breaker: {e.Message}");
                    }
                }
            }

            BlackoutBreakerZones.Clear();
            BlackoutPoweredFixtures.Clear();
            _blackoutZoneEnforceUntil = 0f;
            _blackoutNextAmbientPulseTime = 0f;
            _blackoutAmbientPulseEndTime = 0f;
            _blackoutAmbientPulseZoneIndex = -1;
        }

        private static void ClearWhistleblowerEnemyReference()
        {
            _whistleblowerEnemy = null;
        }

        private static List<MoonContractObjective> GetContainmentBreachObjectives()
        {
            int required = GetContainmentRequiredSeconds();
            int interval = GetContainmentWaveDurationSecondsForCurrentMoon();
            int totalWaves = GetContainmentTotalWaves();
            int visibleWaves = Mathf.Clamp(Mathf.FloorToInt(_containmentInsideSeconds / interval) + 1, 1, totalWaves);
            if (_containmentCompleted || _containmentInsideSeconds >= required)
                visibleWaves = totalWaves;

            var objectives = new List<MoonContractObjective>();
            for (int wave = 1; wave <= visibleWaves; wave++)
            {
                int waveTargetSeconds = Mathf.Min(required, wave * interval);
                bool waveComplete = _containmentCompleted || _containmentInsideSeconds >= waveTargetSeconds;
                objectives.Add(new MoonContractObjective($"Endure assessment wave {wave}", waveComplete ? 1 : 0, 1, key: "containment.wave." + wave));
            }

            return objectives;
        }

        private static List<MoonContractObjective> GetShadowRaidObjectives()
        {
            bool delivered = ShadowRaidContract.DrillDelivered;
            bool attached = ShadowRaidContract.DrillAttached;
            bool hardDriveFound = ShadowRaidContract.HardDriveFound;
            int remaining = Mathf.CeilToInt(ShadowRaidContract.DrillRemainingSeconds);

            var objectives = new List<MoonContractObjective>
            {
                new MoonContractObjective("Requisition the raid drill", delivered ? 1 : 0, 1, key: "shadow.drill.collect"),
                new MoonContractObjective("Recover the hard drive", hardDriveFound ? 1 : 0, 1, key: "shadow.drive")
            };

            if (attached && remaining > 0)
                objectives.Insert(1, new MoonContractObjective(
                    $"DRILL \u00B7 {FormatCountdown(remaining)}",
                    0,
                    1,
                    kind: MoonContractObjectiveKind.Status,
                    // Explicit key: per-second countdown stays out of the signature (#520).
                    key: "shadow.drill.timer"));

            return objectives;
        }

        private static List<MoonContractObjective> GetSurveyObjectives()
        {
            EnsureSurveyTargets();
            EnsureSurveyDelivery();

            var objectives = new List<MoonContractObjective>();
            bool acquired = _surveyDronesDelivered || (_surveyTargets != null && _surveyTargets.Any(target => target.Placed));
            objectives.Add(new MoonContractObjective(
                "Requisition the survey drones",
                acquired ? 1 : 0,
                1,
                key: "survey.collect"));

            int droneCount = GetSurveyDroneCountForCurrentMoon();
            for (int i = 0; i < droneCount; i++)
            {
                bool placed = _surveyTargets != null && i < _surveyTargets.Count && _surveyTargets[i].Placed;

                objectives.Add(new MoonContractObjective(
                    $"Deploy survey drone {i + 1}",
                    placed ? 1 : 0,
                    1,
                    key: "survey.deploy." + (i + 1)));
            }

            return objectives;
        }

        private static void UpdateSurvey()
        {
            EnsureSurveyTargets();
            EnsureSurveyDelivery();
        }

        private static void UpdateWhistleblowerContract()
        {
            EnsureWhistleblowerTarget();
        }

        private static void AddWhistleblowerCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            EnsureWhistleblowerTarget();
            if (_whistleblowerEnemy == null || _whistleblowerNeutralized)
                return;

            AddCctvMarker(markers, "WHISTLEBLOWER", _whistleblowerEnemy.MarkerPosition, 1.8f, 1);
        }

        private static void AddBlackoutCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            EnsureBlackoutAudit();
            if (BlackoutBreakerZones.Count > 0 && !_blackoutCompleted)
            {
                foreach (BlackoutBreakerZone zone in BlackoutBreakerZones)
                {
                    if (zone?.Breaker == null || zone.Restored)
                        continue;
                    AddCctvMarker(markers, $"BREAKER {zone.Index + 1}", zone.Breaker.transform.position + Vector3.up * 1.0f, 1.45f, 0);
                }

                return;
            }

            if (_blackoutBreaker != null && !_blackoutCompleted)
            {
                AddCctvMarker(markers, "BREAKER BOX", _blackoutBreaker.transform.position + Vector3.up * 1.0f, 1.45f, 0);
                return;
            }

            if (_blackoutLever == null || _blackoutLever.Pulled)
                return;

            AddCctvMarker(markers, "AUDIT LEVER", _blackoutLever.transform.position + Vector3.up * 1.0f, 1.35f, 0);
        }

        private static void AddShadowRaidCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            ShadowRaidContract.AddObjectiveMarkers(markers);
        }

        private static void AddSurveyCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            EnsureSurveyTargets();
            if (_surveyTargets == null)
                return;

            for (int i = 0; i < _surveyTargets.Count; i++)
            {
                SurveyTarget target = _surveyTargets[i];
                if (target.Placed)
                    continue;

                AddCctvMarker(markers, $"SURVEY {i + 1}", target.Position + Vector3.up * 0.75f, Mathf.Clamp(target.Radius * 0.22f, 1.1f, 2.8f), 0);
            }
        }

        private static void AddDefuseCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            DefuseBombController bomb = DefuseContract.ActiveBomb;
            if (bomb == null || bomb.IsDefused || bomb.IsFailed)
                return;

            AddCctvMarker(markers, "DEFUSE", bomb.transform.position + Vector3.up * 0.45f, 1.4f, bomb.WirePhaseComplete ? 0 : 1);
        }

        private static void AddPayloadCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            PayloadCartController cart = PayloadContract.ActiveCart;
            if (cart == null || cart.IsDelivered)
                return;

            AddCctvMarker(markers, "PAYLOAD", cart.MarkerPosition, 1.6f, cart.IsAttached ? 0 : 1);
        }

        private static void AddWasteDisposalCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            WasteDisposalIncineratorController incinerator = WasteDisposalContract.ActiveIncinerator;
            if (incinerator == null || incinerator.IsComplete)
                return;

            int colorKind = incinerator.StagedValue >= incinerator.RequiredValue ? 0 : 1;
            AddCctvMarker(markers, "INCINERATOR", incinerator.MarkerPosition, 1.8f, colorKind);
        }

        private static void AddPestControlCctvMarkers(List<MoonContractObjectiveMarker> markers)
        {
            PestControlTrapController trap = PestControlContract.ActiveTrap;
            if (trap == null || trap.CapturedTotal > 0)
                return;

            AddCctvMarker(markers, "PEST TRAP", trap.MarkerPosition, 1.8f, trap.SpecimenLured ? 0 : 1);
        }

        private static void AddCctvMarker(List<MoonContractObjectiveMarker> markers, string label, Vector3 position, float radius, int colorKind)
        {
            if (markers == null)
                return;
            if (float.IsNaN(position.x) || float.IsNaN(position.y) || float.IsNaN(position.z))
                return;

            markers.Add(new MoonContractObjectiveMarker
            {
                Label = string.IsNullOrWhiteSpace(label) ? "OBJECTIVE" : label,
                Position = position,
                Radius = Mathf.Clamp(radius, 0.35f, 4f),
                ColorKind = colorKind,
                IsComplete = false,
            });
        }

        private static void UpdateContainmentBreach()
        {
            if (_containmentCompleted)
                return;

            float now = Time.time;
            if (now < _containmentNextUpdateTime)
                return;

            _containmentNextUpdateTime = now + 0.25f;
            ContainmentWaveHunter.Tick();
            if (_containmentLastUpdateTime <= 0f)
                _containmentLastUpdateTime = now;

            float elapsed = Mathf.Max(0f, now - _containmentLastUpdateTime);
            _containmentLastUpdateTime = now;

            ContainmentBreachDirector.EnsureLockdownGatesPrepared();
            EnsureContainmentInteriorPowerOn("containment update");

            bool playerInside = AnyPlayerInsideFactory();
            if (!_containmentStarted && !playerInside)
                return;

            if (!_containmentStarted)
            {
                _containmentStarted = true;
                _containmentEntryTime = now;
                _containmentNextWaveTime = 0f;
                _containmentRandom = new System.Random((StartOfRound.Instance?.randomMapSeed ?? 0) ^ 918273);

                var round = RoundManager.Instance;
                if (round != null)
                {
                    round.currentMaxInsidePower = Mathf.Max(
                        round.currentMaxInsidePower,
                        round.currentLevel.maxEnemyPowerCount +
                        ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).EnemiesPerWave.Value * GetContainmentTotalWaves());
                    round.cannotSpawnMoreInsideEnemies = false;
                    CacheContainmentSpawnData(round);
                }

                float entryStart = ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Entry);
                float countdownStart = ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Lockdown);
                _containmentLockdownWarningTime = countdownStart;
                _containmentLockdownStartTime = countdownStart + 10f;
                ContainmentBreachDirector.PrepareLockdownGates();
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Containment Breach entry sequence started; countdown scheduled for {Mathf.Max(0f, countdownStart - now):0.00}s from now and lockdown for {Mathf.Max(0f, _containmentLockdownStartTime - now):0.00}s from now.");
            }

            if (!_containmentLockdownLinePlayed && now >= _containmentLockdownWarningTime)
            {
                _containmentLockdownLinePlayed = true;
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Containment Breach lockdown countdown started.");
            }

            if (!_containmentLockedDown && now >= _containmentLockdownStartTime)
            {
                _containmentLockedDown = true;
                _containmentNextWaveTime = Time.time;
                ContainmentBreachDirector.BeginLockdown();
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Containment Breach lockdown engaged.");
            }

            if (!_containmentLockedDown)
                return;

            if (playerInside)
                _containmentInsideSeconds += elapsed;

            if (_containmentInsideSeconds >= GetContainmentRequiredSeconds())
            {
                CompleteContainmentBreach();
                return;
            }

            if (_containmentWave < GetContainmentTotalWaves() && Time.time >= _containmentNextWaveTime)
            {
                // #406: a wave is survived the moment the next one starts. Credit the wave that
                // just closed before spawning its successor.
                CreditContainmentWavesUpTo(_containmentWave);
                _containmentWave++;
                SpawnContainmentWave(_containmentWave);
                _containmentNextWaveTime = Time.time + GetContainmentWaveDurationSecondsForCurrentMoon();
            }
        }

        /// <summary>
        /// Publishes one ContainmentBreachWaveSurvived per wave that has closed and not yet been
        /// credited. Server-authoritative through <c>BroadcastServer</c>; a client's copy of this
        /// tick publishes nothing and receives the host's mirror instead.
        /// </summary>
        private static void CreditContainmentWavesUpTo(int lastClosedWave)
        {
            int total = GetContainmentTotalWaves();
            for (int wave = _containmentCreditedWave + 1; wave <= Mathf.Min(lastClosedWave, total); wave++)
                ContractProgressionEvents.PublishContainmentBreachWaveSurvived(wave, total);

            if (lastClosedWave > _containmentCreditedWave)
                _containmentCreditedWave = Mathf.Min(lastClosedWave, total);
        }

        private static void CompleteContainmentBreach()
        {
            _containmentCompleted = true;
            // The final wave closes with the contract itself, so it is credited here rather than
            // by a successor that never spawns.
            CreditContainmentWavesUpTo(_containmentWave);
            if (_containmentEndSequencePlayed)
                return;

            _containmentEndSequencePlayed = true;
            ContainmentWaveHunter.ClearTrackedEnemies();
            ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.End);
            ContainmentBreachDirector.IgniteInteriorEnemies();
            ContainmentBreachDirector.EndLockdown();
            ContractsBootstrap.Log?.LogInfo("[MoonContracts] Containment Breach complete; lockdown released.");
        }

        private static int GetContainmentTotalWaves()
        {
            return GetContainmentWaveCountForCurrentMoon();
        }

        private static int GetContainmentRequiredSeconds()
        {
            return Mathf.Max(1, GetContainmentTotalWaves() * GetContainmentWaveDurationSecondsForCurrentMoon());
        }

        private static void SpawnContainmentWave(int waveNumber)
        {
            // Wave-start alarm pulse: the normal CCTV alarm presentation (facility
            // blackout, alarm fixtures + camera lenses strobing on the shared
            // clock) time-boxed to 7 s, ending in the pulse's smooth restore. Runs
            // here on every machine — the same deterministic local path that plays
            // the wave voice lines — so no extra sync is needed. Detection stays
            // suppressed for the whole contract; this is presentation only.
            LethalCctvCompat.BeginContainmentWavePulse(ContainmentWaveAlarmPulseSeconds);

            switch (Mathf.Clamp(waveNumber, 1, 3))
            {
                case 1:
                    ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Wave1);
                    ContainmentBreachDirector.PlayLockdownSlam();
                    break;
                case 2:
                    ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Wave2);
                    break;
                default:
                    ContainmentBreachDirector.PlayVoice(ContainmentVoiceLine.Wave3);
                    break;
            }

            var round = RoundManager.Instance;
            if (round == null || !round.IsServer || round.currentLevel?.Enemies == null || round.currentLevel.Enemies.Count == 0)
                return;

            CacheContainmentSpawnData(round);
            if (_containmentEnemyPool == null || _containmentEnemyPool.Count == 0)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts] Containment Breach wave {waveNumber} skipped because the moon has no valid native indoor enemy entries.");
                return;
            }
            if (_containmentVents == null || _containmentVents.Count == 0)
                return;

            int count = Mathf.Max(1, ContractsBootstrap.ContainmentBalance.ForRisk(GetCurrentRiskTier()).EnemiesPerWave.Value);
            var spawnedEnemies = new List<EnemyAI>(count);

            for (int i = 0; i < count; i++)
            {
                var vent = PickContainmentVent(round);
                if (vent == null || vent.floorNode == null)
                    continue;

                int enemyIndex = PickContainmentEnemyIndex();
                if (enemyIndex < 0)
                    continue;

                int beforeCount = round.SpawnedEnemies.Count;
                round.SpawnEnemyGameObject(vent.floorNode.position, vent.floorNode.eulerAngles.y, enemyIndex);
                CaptureContainmentEnemies(round, beforeCount, spawnedEnemies);
            }

            ContainmentWaveHunter.RegisterSpawnedEnemies(spawnedEnemies);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Containment Breach wave {waveNumber} spawned {spawnedEnemies.Count} enemy/enemies from the native weighted indoor pool.");
        }

        private static void CacheContainmentSpawnData(RoundManager round)
        {
            if (round == null)
                return;

            if (_containmentEnemyPool == null)
                _containmentEnemyPool = ResolveContainmentEnemyPool(round);

            if (_containmentVents == null)
            {
                _containmentVents = round.allEnemyVents == null
                    ? new List<EnemyVent>()
                    : round.allEnemyVents
                        .Where(vent => vent != null && vent.floorNode != null)
                        .ToList();
            }
        }

        private static List<ContainmentEnemyCandidate> ResolveContainmentEnemyPool(RoundManager round)
        {
            var pool = new List<ContainmentEnemyCandidate>();
            for (int i = 0; i < round.currentLevel.Enemies.Count; i++)
            {
                var entry = round.currentLevel.Enemies[i];
                EnemyType enemy = entry?.enemyType;
                if (entry == null
                    || entry.rarity <= 0
                    || enemy == null
                    || enemy.spawningDisabled
                    || enemy.enemyPrefab == null)
                {
                    continue;
                }

                pool.Add(new ContainmentEnemyCandidate(i, entry.rarity));
            }

            return pool;
        }

        private static int PickContainmentEnemyIndex()
        {
            if (_containmentEnemyPool == null || _containmentEnemyPool.Count == 0 || _containmentRandom == null)
                return -1;

            int totalRarity = 0;
            for (int i = 0; i < _containmentEnemyPool.Count; i++)
                totalRarity += _containmentEnemyPool[i].Rarity;
            if (totalRarity <= 0)
                return -1;

            int roll = _containmentRandom.Next(totalRarity);
            for (int i = 0; i < _containmentEnemyPool.Count; i++)
            {
                ContainmentEnemyCandidate candidate = _containmentEnemyPool[i];
                if (roll < candidate.Rarity)
                    return candidate.EnemyIndex;

                roll -= candidate.Rarity;
            }

            return _containmentEnemyPool[_containmentEnemyPool.Count - 1].EnemyIndex;
        }

        private static EnemyVent PickContainmentVent(RoundManager round)
        {
            if (_containmentVents == null || _containmentVents.Count == 0)
                return null;

            return _containmentVents[_containmentRandom.Next(_containmentVents.Count)];
        }

        private static void CaptureContainmentEnemies(RoundManager round, int beforeCount, List<EnemyAI> captured)
        {
            if (round.SpawnedEnemies == null || round.SpawnedEnemies.Count <= beforeCount)
                return;

            for (int i = beforeCount; i < round.SpawnedEnemies.Count; i++)
            {
                var enemy = round.SpawnedEnemies[i];
                if (enemy == null)
                    continue;

                captured.Add(enemy);
            }
        }

        private struct ContainmentEnemyCandidate
        {
            internal readonly int EnemyIndex;
            internal readonly int Rarity;

            internal ContainmentEnemyCandidate(int enemyIndex, int rarity)
            {
                EnemyIndex = enemyIndex;
                Rarity = rarity;
            }
        }

        internal static void EnsureWhistleblowerTarget()
        {
            if (GetCurrentContract() != MoonContractType.Whistleblower)
                return;
            if (_whistleblowerNeutralized)
                return;
            if (TryCacheActiveWhistleblowerEnemy())
                return;

            var round = RoundManager.Instance;
            if (round == null || !round.IsServer)
                return;
            if (!WhistleblowerEnemyRegistry.Registered || WhistleblowerEnemyRegistry.EnemyType == null)
                return;
            if (!TryGetWhistleblowerSpawnPlacement(out Vector3 position, out Quaternion rotation))
                return;

            var spawned = round.SpawnEnemyGameObject(position, rotation.eulerAngles.y, -1, WhistleblowerEnemyRegistry.EnemyType);
            if (spawned.TryGet(out NetworkObject networkObject))
                _whistleblowerEnemy = networkObject.GetComponent<WhistleblowerEnemyAI>()
                    ?? networkObject.GetComponentInChildren<WhistleblowerEnemyAI>();

            if (_whistleblowerEnemy != null)
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Whistleblower enemy spawned at {FormatVector(position)}.");
            else
                ContractsBootstrap.Log?.LogWarning("[MoonContracts] Whistleblower spawn returned no WhistleblowerEnemyAI component.");
        }

        internal static bool ShouldAllowWhistleblowerSpawn(EnemyType enemyType)
        {
            if (!IsWhistleblowerEnemyType(enemyType))
                return true;

            bool allowed = GetCurrentContract() == MoonContractType.Whistleblower;
            if (!allowed)
            {
                ClearWhistleblowerEnemyReference();
                RemoveWhistleblowerFromLevelSpawnPools($"blocked spawn while current contract is {GetCurrentContract()}");
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blocked Whistleblower spawn while current contract is {GetCurrentContract()}.");
            }

            return allowed;
        }

        internal static EnemyType ResolveLevelEnemyType(RoundManager round, int enemyIndex)
        {
            if (round?.currentLevel?.Enemies == null)
                return null;
            if (enemyIndex < 0 || enemyIndex >= round.currentLevel.Enemies.Count)
                return null;

            return round.currentLevel.Enemies[enemyIndex]?.enemyType;
        }

        private static bool IsWhistleblowerEnemyType(EnemyType enemyType)
        {
            if (enemyType == null)
                return false;
            if (WhistleblowerEnemyRegistry.EnemyType != null && enemyType == WhistleblowerEnemyRegistry.EnemyType)
                return true;
            return string.Equals(enemyType.enemyName, WhistleblowerEnemyRegistry.EnemyName, StringComparison.OrdinalIgnoreCase);
        }

        private static void RemoveWhistleblowerFromLevelSpawnPools(
            string reason,
            MoonContractType activeContract,
            bool useActiveContractReason)
        {
            SelectableLevel level = RoundManager.Instance?.currentLevel ?? StartOfRound.Instance?.currentLevel;
            if (level?.Enemies == null || level.Enemies.Count == 0)
                return;

            int removed = level.Enemies.RemoveAll(entry => entry != null && IsWhistleblowerEnemyType(entry.enemyType));
            if (removed > 0)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts] Removed {removed} Whistleblower entr{(removed == 1 ? "y" : "ies")} from indoor spawn pool ({FormatWhistleblowerGuardReason(reason, activeContract, useActiveContractReason)}).");
            }
        }

        private static void RemoveWhistleblowerFromLevelSpawnPools(MoonContractType activeContract)
        {
            RemoveWhistleblowerFromLevelSpawnPools(null, activeContract, useActiveContractReason: true);
        }

        private static void RemoveWhistleblowerFromLevelSpawnPools(string reason)
        {
            RemoveWhistleblowerFromLevelSpawnPools(reason, MoonContractType.None, useActiveContractReason: false);
        }

        private static void RemoveNonContractWhistleblowers(
            string reason,
            MoonContractType activeContract,
            bool useActiveContractReason)
        {
            var round = RoundManager.Instance;
            if (round == null || !round.IsServer || round.SpawnedEnemies == null)
                return;

            WhistleblowerEnemySweepBuffer.Clear();
            WhistleblowerEnemySweepBuffer.AddRange(round.SpawnedEnemies);
            string formattedReason = null;

            try
            {
                for (int i = 0; i < WhistleblowerEnemySweepBuffer.Count; i++)
                {
                    EnemyAI enemy = WhistleblowerEnemySweepBuffer[i];
                    if (enemy == null)
                        continue;

                    EnemyType enemyType = enemy.enemyType;
                    if (enemyType != null && !IsWhistleblowerEnemyType(enemyType))
                        continue;

                    var whistleblower = enemy as WhistleblowerEnemyAI
                        ?? enemy.GetComponent<WhistleblowerEnemyAI>()
                        ?? enemy.GetComponentInChildren<WhistleblowerEnemyAI>();
                    if (whistleblower == null)
                        continue;

                    if (!IsWhistleblowerEnemyType(whistleblower.enemyType))
                        continue;

                    NetworkObject networkObject = whistleblower.NetworkObject;
                    if (networkObject != null && networkObject.IsSpawned)
                        networkObject.Despawn(destroy: true);
                    else
                        UnityEngine.Object.Destroy(whistleblower.gameObject);

                    if (_whistleblowerEnemy == whistleblower)
                        ClearWhistleblowerEnemyReference();

                    formattedReason ??= FormatWhistleblowerGuardReason(reason, activeContract, useActiveContractReason);
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Removed non-contract Whistleblower ({formattedReason}).");
                }
            }
            finally
            {
                WhistleblowerEnemySweepBuffer.Clear();
            }
        }

        private static void RemoveNonContractWhistleblowers(MoonContractType activeContract)
        {
            RemoveNonContractWhistleblowers(null, activeContract, useActiveContractReason: true);
        }

        private static string FormatWhistleblowerGuardReason(
            string reason,
            MoonContractType activeContract,
            bool useActiveContractReason)
        {
            if (!string.IsNullOrWhiteSpace(reason))
                return reason;
            return useActiveContractReason ? $"active contract is {activeContract}" : "unspecified reason";
        }

        private static bool TryCacheActiveWhistleblowerEnemy()
        {
            if (_whistleblowerEnemy != null && !_whistleblowerEnemy.isEnemyDead)
            {
                _whistleblowerEscapeCount = Mathf.Max(_whistleblowerEscapeCount, _whistleblowerEnemy.EscapeCount);
                return true;
            }

            if (_whistleblowerEnemy != null && _whistleblowerEnemy.Neutralized)
                _whistleblowerNeutralized = true;

            _whistleblowerEnemy = null;
            var spawned = RoundManager.Instance?.SpawnedEnemies;
            if (spawned == null)
                return false;

            foreach (EnemyAI enemy in spawned)
            {
                if (enemy == null)
                    continue;

                var whistleblower = enemy as WhistleblowerEnemyAI
                    ?? enemy.GetComponent<WhistleblowerEnemyAI>()
                    ?? enemy.GetComponentInChildren<WhistleblowerEnemyAI>();
                if (whistleblower == null || whistleblower.isEnemyDead)
                    continue;

                if (WhistleblowerEnemyRegistry.EnemyType != null && whistleblower.enemyType != WhistleblowerEnemyRegistry.EnemyType)
                    continue;

                _whistleblowerEnemy = whistleblower;
                _whistleblowerEscapeCount = Mathf.Max(_whistleblowerEscapeCount, whistleblower.EscapeCount);
                _whistleblowerNeutralized = _whistleblowerNeutralized || whistleblower.Neutralized;
                return true;
            }

            return false;
        }

        internal static void NotifyWhistleblowerEscaped(WhistleblowerEnemyAI enemy, int escapeCount)
        {
            if (enemy == null || GetCurrentContract() != MoonContractType.Whistleblower)
                return;
            if (_whistleblowerEnemy != null && _whistleblowerEnemy != enemy)
                return;

            _whistleblowerEnemy = enemy;
            int previous = _whistleblowerEscapeCount;
            _whistleblowerEscapeCount = Mathf.Clamp(Mathf.Max(_whistleblowerEscapeCount, escapeCount), 0, 4);
            if (_whistleblowerEscapeCount != previous)
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Whistleblower escape {_whistleblowerEscapeCount}/4 confirmed.");
        }

        internal static void NotifyWhistleblowerNeutralized(WhistleblowerEnemyAI enemy)
        {
            if (enemy == null || GetCurrentContract() != MoonContractType.Whistleblower)
                return;
            if (_whistleblowerEnemy != null && _whistleblowerEnemy != enemy)
                return;

            _whistleblowerEnemy = enemy;
            _whistleblowerEscapeCount = Mathf.Max(_whistleblowerEscapeCount, enemy.EscapeCount);
            bool alreadyNeutralized = _whistleblowerNeutralized;
            _whistleblowerNeutralized = true;
            if (!alreadyNeutralized)
            {
                ulong killerClientId = enemy.LastAttackerClientId;
                if (killerClientId == ulong.MaxValue)
                {
                    foreach (ulong participant in ContractProgressionEvents.EnumerateParticipants())
                        ContractProgressionEvents.PublishWhistleblowerNeutralized(participant, enemy.NetworkObjectId);
                }
                else
                {
                    ContractProgressionEvents.PublishWhistleblowerNeutralized(killerClientId, enemy.NetworkObjectId);
                }
            }

            ContractsBootstrap.Log?.LogInfo("[MoonContracts] Whistleblower neutralized.");
        }

        private static List<MoonContractObjective> GetWhistleblowerObjectives()
        {
            EnsureWhistleblowerTarget();
            if (_whistleblowerEnemy != null)
            {
                _whistleblowerEscapeCount = Mathf.Max(_whistleblowerEscapeCount, _whistleblowerEnemy.EscapeCount);
                _whistleblowerNeutralized = _whistleblowerNeutralized || _whistleblowerEnemy.Neutralized;
            }

            bool killObjective = _whistleblowerNeutralized
                || (_whistleblowerEnemy != null && _whistleblowerEnemy.IsObserved);
            return new List<MoonContractObjective>
            {
                // Default (text) key on purpose: the locate -> neutralize wording change is a
                // real state change the HUD should surface (#520).
                new MoonContractObjective(
                    killObjective ? "Neutralize the whistleblower" : "Locate the whistleblower",
                    _whistleblowerNeutralized ? 1 : 0,
                    1)
            };
        }

        private static bool TryGetWhistleblowerSpawnPlacement(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;

            var round = RoundManager.Instance;
            GameObject[] nodes = round?.insideAINodes;
            if (nodes == null || nodes.Length == 0 || nodes.All(node => node == null))
                nodes = GameObject.FindGameObjectsWithTag("AINode");
            if (nodes == null || nodes.Length == 0)
                return false;

            List<Vector3> entrancePoints = InteriorAnchorService.GetInteriorEntrancePositions();
            Vector3 entrance = entrancePoints.Count > 0 ? entrancePoints[0] : RoundManager.FindMainEntrancePosition();
            var allCandidates = nodes
                .Where(node => node != null)
                .Select(node => new
                {
                    Node = node,
                    Position = InteriorAnchorService.ResolveFloorPosition(node.transform.position),
                    PathDistance = InteriorAnchorService.EstimateNearestPathDistance(entrancePoints, node.transform.position),
                    StraightDistance = InteriorAnchorService.EstimateNearestHorizontalDistance(entrancePoints, node.transform.position),
                    TileDepth = EstimateNearestTileDepth(node.transform.position)
                })
                .Select(candidate => new
                {
                    candidate.Node,
                    candidate.Position,
                    candidate.PathDistance,
                    candidate.StraightDistance,
                    candidate.TileDepth,
                    Score = candidate.PathDistance
                        + candidate.StraightDistance * 0.65f
                        + candidate.TileDepth * 180f
                })
                .OrderByDescending(candidate => candidate.Score)
                .ToList();

            if (allCandidates.Count == 0)
                return false;

            WhistleblowerBalanceConfig.RiskConfig risk = ContractsBootstrap.WhistleblowerBalance.ForRisk(GetCurrentRiskTier());
            float minPath = Mathf.Max(0f, risk.MinSpawnPathDistance.Value);
            float minHorizontal = Mathf.Max(0f, risk.MinSpawnHorizontalDistance.Value);
            float minDepth = Mathf.Clamp01(risk.MinSpawnTileDepth.Value);
            float topScorePercent = Mathf.Clamp(risk.TopSpawnScorePercent.Value, 0.1f, 1f);

            var distanceFiltered = allCandidates
                .Where(candidate => candidate.PathDistance >= minPath && candidate.StraightDistance >= minHorizontal)
                .ToList();
            if (distanceFiltered.Count == 0)
                distanceFiltered = allCandidates
                    .Where(candidate => candidate.PathDistance >= minPath * 0.75f || candidate.StraightDistance >= minHorizontal * 0.75f || candidate.TileDepth >= minDepth)
                    .ToList();
            if (distanceFiltered.Count == 0)
                distanceFiltered = allCandidates;

            float bestScore = distanceFiltered[0].Score;
            float deepFloor = Mathf.Max(minPath, bestScore * topScorePercent);
            var candidates = distanceFiltered
                .Where(candidate =>
                    candidate.Score >= deepFloor
                    && (candidate.PathDistance >= minPath || candidate.StraightDistance >= minHorizontal || candidate.TileDepth >= minDepth))
                .OrderByDescending(candidate => candidate.Score)
                .ToList();

            if (candidates.Count == 0)
                candidates = distanceFiltered.Take(Math.Min(8, distanceFiltered.Count)).ToList();

            foreach (var candidate in candidates)
            {
                Vector3 candidatePosition = candidate.Position + Vector3.up * 0.04f;
                if (NavMesh.SamplePosition(candidatePosition, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                    candidatePosition = hit.position;

                position = candidatePosition;
                Vector3 away = candidatePosition - InteriorAnchorService.GetNearestEntrancePoint(entrancePoints, candidatePosition);
                away.y = 0f;
                rotation = away.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(away.normalized, Vector3.up)
                    : Quaternion.identity;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Whistleblower deep spawn selected path={candidate.PathDistance:0.0}, horizontal={candidate.StraightDistance:0.0}, tileDepth={candidate.TileDepth:0.00}, score={candidate.Score:0.0}, candidates={candidates.Count}/{allCandidates.Count}.");
                return true;
            }

            return false;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float EstimateNearestTileDepth(Vector3 position)
        {
            var dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return 0f;

            Tile bestTile = null;
            float bestDistance = float.MaxValue;
            foreach (Tile tile in dungeon.AllTiles)
            {
                if (tile == null)
                    continue;

                Vector3 closest = tile.Bounds.ClosestPoint(position);
                float distance = Vector3.SqrMagnitude(closest - position);
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                bestTile = tile;
            }

            return bestTile != null ? InteriorAnchorService.GetTileDepth(bestTile) : 0f;
        }

        private static string FormatVector(Vector3 value)
        {
            return $"{value.x:0.0},{value.y:0.0},{value.z:0.0}";
        }

        private static void EnsureSurveyTargets()
        {
            if (_surveyTargetsInitialized || GetCurrentContract() != MoonContractType.Survey)
                return;

            var dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return;

            // #550: depth is exactly the wrong sort key on its own. A sealed DunGen tile carries
            // its own NavMesh island, scores as pleasingly deep, and sorts to the front of this
            // list — which makes it the "deep route room" the crew is then asked to walk a drone
            // into. Gate the candidate pool on the tile-level reachability verdict; the area test
            // runs first because it is arithmetic and the verdict can cost a path query.
            List<Vector3> surveyEntrances = InteriorAnchorService.GetInteriorEntrancePositions();
            var allTiles = dungeon.AllTiles
                .Where(tile => tile != null
                               && InteriorAnchorService.GetTileArea(tile) >= 24f
                               && InteriorAnchorService.IsTileReachableFromEntrance(tile, surveyEntrances))
                .OrderByDescending(InteriorAnchorService.GetTileDepth)
                .ToList();
            if (allTiles.Count == 0)
                return;

            var mainPath = dungeon.MainPathTiles != null
                ? new HashSet<Tile>(dungeon.MainPathTiles.Where(tile => tile != null))
                : new HashSet<Tile>();
            var selected = new HashSet<Tile>();
            var targets = new List<SurveyTarget>();
            int targetCount = GetSurveyDroneCountForCurrentMoon();

            Tile deepTile = allTiles.FirstOrDefault();
            AddSurveyTarget(targets, selected, deepTile, "deep route room");

            if (targets.Count < targetCount)
            {
                Tile sideTile = allTiles
                    .Where(tile => !selected.Contains(tile) && !mainPath.Contains(tile))
                    .OrderByDescending(InteriorAnchorService.GetTileDepth)
                    .ThenByDescending(InteriorAnchorService.GetTileArea)
                    .FirstOrDefault();
                AddSurveyTarget(targets, selected, sideTile, "side chamber");
            }

            if (targets.Count < targetCount)
            {
                float baseFloor = targets.Count > 0 ? targets[0].FloorY : (deepTile != null ? deepTile.Bounds.center.y : 0f);
                Tile verticalTile = allTiles
                    .Where(tile => !selected.Contains(tile) && Mathf.Abs(tile.Bounds.center.y - baseFloor) >= 6f)
                    .OrderByDescending(tile => Mathf.Abs(tile.Bounds.center.y - baseFloor))
                    .ThenByDescending(InteriorAnchorService.GetTileDepth)
                    .FirstOrDefault();
                string verticalLabel = verticalTile != null && verticalTile.Bounds.center.y > baseFloor
                    ? "upper floor room"
                    : "lower floor room";
                AddSurveyTarget(targets, selected, verticalTile, verticalLabel);
            }

            foreach (var tile in allTiles.Where(tile => !selected.Contains(tile)).OrderByDescending(InteriorAnchorService.GetTileArea))
            {
                if (targets.Count >= targetCount)
                    break;
                AddSurveyTarget(targets, selected, tile, targets.Count == 2 ? "large survey room" : $"survey room {targets.Count + 1}");
            }

            if (targets.Count == 0)
                return;

            while (targets.Count < targetCount)
            {
                var clone = targets[targets.Count % targets.Count];
                clone.Label = $"backup survey point {targets.Count + 1}";
                clone.Position += new Vector3(1.5f * targets.Count, 0f, -1.5f * targets.Count);
                targets.Add(clone);
            }

            _surveyTargets = targets;
            _surveyTargetsInitialized = true;

            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts] Survey targets selected: " +
                string.Join(", ", _surveyTargets.Select(target => target.Label)));
        }

        private static void AddSurveyTarget(List<SurveyTarget> targets, HashSet<Tile> selected, Tile tile, string label)
        {
            if (tile == null || targets == null || selected == null || selected.Contains(tile))
                return;

            selected.Add(tile);
            Bounds bounds = tile.Bounds;
            float radius = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.z) * 0.42f, 5f, 14f);
            targets.Add(new SurveyTarget
            {
                Label = label,
                Position = bounds.center,
                Radius = radius,
                FloorY = bounds.center.y,
                Placed = false,
            });
        }

        private static void EnsureSurveyDelivery()
        {
            if (_surveyDronesDelivered || _surveyDeliveryRequested || !_surveyTargetsInitialized)
                return;
            if (GetCurrentContract() != MoonContractType.Survey)
                return;
            if (StartOfRound.Instance == null || !StartOfRound.Instance.shipHasLanded)
                return;

            var dropship = UnityEngine.Object.FindObjectOfType<ItemDropship>();
            if (dropship == null)
            {
                if (NetworkManager.Singleton == null || NetworkManager.Singleton.IsServer)
                    SpawnSurveyDronesAtPositions(null, StartOfRound.Instance.propsContainer);
                _surveyDeliveryRequested = true;
                return;
            }

            if (!dropship.IsServer)
                return;

            _surveyDeliveryRequested = true;

            var terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            bool existingDelivery = dropship.deliveringOrder
                || dropship.shipLanded
                || (terminal != null && terminal.orderedItemsFromTerminal != null && terminal.orderedItemsFromTerminal.Count > 0)
                || (terminal != null && terminal.orderedVehicleFromTerminal != -1);

            if (existingDelivery)
            {
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Survey drones will be added to the active dropship delivery.");
                return;
            }

            try
            {
                if (_surveyDropshipLandMethod == null)
                    _surveyDropshipLandMethod = AccessTools.Method(typeof(ItemDropship), "LandShipOnServer");

                _surveyDropshipLandMethod?.Invoke(dropship, null);
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Survey dropship delivery requested.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Survey dropship request failed; spawning drones in ship: {e.Message}");
                SpawnSurveyDronesAtPositions(null, StartOfRound.Instance.propsContainer);
            }
        }

        internal static void TrySpawnSurveyDronesFromDropship(ItemDropship dropship)
        {
            if (dropship == null || !dropship.IsServer)
                return;
            if (GetCurrentContract() != MoonContractType.Survey || _surveyDronesDelivered)
                return;

            EnsureSurveyTargets();
            if (!_surveyTargetsInitialized)
                return;

            SpawnSurveyDronesAtPositions(dropship.itemSpawnPositions, StartOfRound.Instance?.propsContainer);
        }

        private static void SpawnSurveyDronesAtPositions(IList<Transform> spawnPositions, Transform parent)
        {
            if (_surveyDronesDelivered)
                return;

            Item baseItem = FindSurveyDroneBaseItem();
            if (baseItem?.spawnPrefab == null)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts] Survey could not find a grabbable base item for drone delivery.");
                return;
            }

            Item surveyItem = GetSurveyDroneItemProperties(baseItem);
            Vector3 fallback = StartOfRound.Instance != null
                ? StartOfRound.Instance.elevatorTransform.position + StartOfRound.Instance.elevatorTransform.forward * 1.5f
                : Vector3.zero;

            int droneCount = _surveyTargets != null && _surveyTargets.Count > 0
                ? _surveyTargets.Count
                : GetSurveyDroneCountForCurrentMoon();
            float centerOffset = (droneCount - 1) * 0.5f;
            for (int i = 0; i < droneCount; i++)
            {
                Vector3 position = fallback + new Vector3((i - centerOffset) * 0.8f, 0.4f, 0f);
                if (spawnPositions != null && spawnPositions.Count > 0 && spawnPositions[i % spawnPositions.Count] != null)
                    position = spawnPositions[i % spawnPositions.Count].position + new Vector3((i - centerOffset) * 0.18f, 0f, 0f);

                GameObject drone = UnityEngine.Object.Instantiate(
                    baseItem.spawnPrefab,
                    position,
                    Quaternion.identity,
                    parent);
                PrepareSurveyDroneObject(drone, i, surveyItem);

                var networkObject = drone.GetComponent<NetworkObject>();
                if (networkObject != null && !networkObject.IsSpawned)
                {
                    networkObject.Spawn();
                    if (parent != null)
                        networkObject.TrySetParent(parent);
                }
            }

            _surveyDronesDelivered = true;
            ContractsBootstrap.Log?.LogInfo("[MoonContracts] Survey drones delivered.");
        }

        private static Item FindSurveyDroneBaseItem()
        {
            var items = StartOfRound.Instance?.allItemsList?.itemsList;
            if (items == null || items.Count == 0)
                return null;

            Item Match(Func<Item, bool> predicate)
            {
                return items.FirstOrDefault(item =>
                    item != null
                    && item.spawnPrefab != null
                    && item.spawnPrefab.GetComponent<GrabbableObject>() != null
                    && predicate(item));
            }

            return Match(item => !item.isScrap && NameContains(item, "radar"))
                ?? Match(item => !item.isScrap && NameContains(item, "walkie"))
                ?? Match(item => !item.isScrap && NameContains(item, "flashlight"))
                ?? Match(item => !item.isScrap)
                ?? Match(_ => true);
        }

        private static Item GetSurveyDroneItemProperties(Item baseItem)
        {
            if (_surveyDroneItemProperties != null)
                return _surveyDroneItemProperties;

            _surveyDroneItemProperties = UnityEngine.Object.Instantiate(baseItem);
            _surveyDroneItemProperties.name = "LGU Survey Drone Item";
            _surveyDroneItemProperties.itemName = "Survey Drone";
            _surveyDroneItemProperties.isScrap = false;
            _surveyDroneItemProperties.creditsWorth = 0;
            _surveyDroneItemProperties.minValue = 0;
            _surveyDroneItemProperties.maxValue = 0;
            _surveyDroneItemProperties.twoHanded = false;
            _surveyDroneItemProperties.twoHandedAnimation = false;
            _surveyDroneItemProperties.disallowUtilitySlot = true;
            _surveyDroneItemProperties.canBeGrabbedBeforeGameStart = true;
            _surveyDroneItemProperties.requiresBattery = false;
            _surveyDroneItemProperties.automaticallySetUsingPower = false;
            _surveyDroneItemProperties.batteryUsage = 0f;
            _surveyDroneItemProperties.spawnPrefab = baseItem.spawnPrefab;
            return _surveyDroneItemProperties;
        }

        private static bool NameContains(Item item, string fragment)
        {
            return item?.itemName != null
                && item.itemName.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void PrepareSurveyDroneObject(GameObject drone, int index, Item itemProperties)
        {
            if (drone == null)
                return;

            drone.name = $"LGU Survey Drone {index + 1}";

            var grabbable = drone.GetComponent<GrabbableObject>();
            if (grabbable != null)
            {
                if (itemProperties != null)
                    grabbable.itemProperties = itemProperties;
                grabbable.grabbable = true;
                grabbable.grabbableToEnemies = false;
                grabbable.scrapValue = 0;
                grabbable.customGrabTooltip = $"Grab survey drone {index + 1}";
                grabbable.isInFactory = false;
            }

            var scan = drone.GetComponentInChildren<ScanNodeProperties>();
            if (scan != null)
            {
                scan.headerText = $"Survey Drone {index + 1}";
                scan.subText = _surveyTargets != null && index < _surveyTargets.Count
                    ? $"Target: {_surveyTargets[index].Label}"
                    : "Company survey equipment";
                scan.scrapValue = 0;
            }

            var survey = drone.GetComponent<SurveyDroneItem>();
            if (survey == null)
                survey = drone.AddComponent<SurveyDroneItem>();
            survey.Initialize(index);
        }

        internal static bool TryGetSurveyTarget(int index, out Vector3 position, out float radius, out float floorY, out string label, out bool placed)
        {
            EnsureSurveyTargets();

            if (_surveyTargets != null && index >= 0 && index < _surveyTargets.Count)
            {
                var target = _surveyTargets[index];
                position = target.Position;
                radius = target.Radius;
                floorY = target.FloorY;
                label = target.Label;
                placed = target.Placed;
                return true;
            }

            position = Vector3.zero;
            radius = 0f;
            floorY = 0f;
            label = string.Empty;
            placed = false;
            return false;
        }

        internal static bool IsSurveyDroneInTarget(int index, Vector3 position)
        {
            if (!TryGetSurveyTarget(index, out Vector3 target, out float radius, out float floorY, out _, out bool placed) || placed)
                return false;

            Vector2 flatPosition = new Vector2(position.x, position.z);
            Vector2 flatTarget = new Vector2(target.x, target.z);
            return Vector2.Distance(flatPosition, flatTarget) <= Mathf.Max(2f, radius)
                && Mathf.Abs(position.y - floorY) <= 7f;
        }

        internal static void MarkSurveyDronePlaced(int index)
        {
            MarkSurveyDronePlaced(index, ulong.MaxValue);
        }

        /// <summary>
        /// Every peer detects the drone settling into its target independently, so the mark stays
        /// local while the progression event is published host-side once and mirrored out.
        /// </summary>
        internal static void MarkSurveyDronePlaced(int index, ulong placedByClientId)
        {
            if (_surveyTargets == null || index < 0 || index >= _surveyTargets.Count)
                return;

            var target = _surveyTargets[index];
            if (target.Placed)
                return;

            target.Placed = true;
            _surveyTargets[index] = target;
            int placedCount = _surveyTargets.Count(targetInfo => targetInfo.Placed);
            MoonContractRoundStats.RecordSurveyDronePlaced(placedCount, _surveyTargets.Count);
            if (placedByClientId == ulong.MaxValue)
            {
                // Crew-wide payout: nobody is known to have placed this drone, so every id carries
                // the '.crew.' segment and a consumer counting personal placements can reject it.
                foreach (ulong participant in ContractProgressionEvents.EnumerateParticipants())
                    ContractProgressionEvents.PublishSurveyDronePlaced(participant, index, placedCount, target.Label, attributed: false);
            }
            else
            {
                ContractProgressionEvents.PublishSurveyDronePlaced(placedByClientId, index, placedCount, target.Label, attributed: true);
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Survey drone {index + 1} deployed in {target.Label}.");
        }

        private static bool AnyPlayerInsideFactory()
        {
            var players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
                return false;

            foreach (var player in players)
            {
                if (player != null && player.isPlayerControlled && !player.isPlayerDead && player.isInsideFactory)
                    return true;
            }
            return false;
        }

        private static string FormatCountdown(int seconds)
        {
            seconds = Mathf.Max(0, seconds);
            int minutes = seconds / 60;
            int remainder = seconds % 60;
            return $"{minutes:00}:{remainder:00}";
        }

        private static MoonContractType PickContractForLevel(SelectableLevel level, int cycleKey)
        {
            if (!CanReceiveContract(level))
                return MoonContractType.None;

            if (ContractsBootstrap.ShadowRaidForceAllMoonsContract != null && ContractsBootstrap.ShadowRaidForceAllMoonsContract.Value)
            {
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.ShadowRaid] Forcing Shadow Raid contract on {level.PlanetName}.");
                return MoonContractType.ShadowRaid;
            }

            if (ContractsBootstrap.DefuseBalance != null && ContractsBootstrap.DefuseBalance.ForceAllMoons)
            {
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Defuse] Forcing Defuse contract on {level.PlanetName}.");
                return MoonContractType.Defuse;
            }

            int seed = cycleKey ^ (level.levelID * 73856093) ^ StableHash(level.PlanetName);
            var random = new System.Random(seed);
            var weightedPool = BuildWeightedContractPool(level);
            if (weightedPool.Count == 0)
                return MoonContractType.None;

            int totalWeight = weightedPool.Sum(entry => entry.Value);
            if (totalWeight <= 0)
                return MoonContractType.None;

            int roll = random.Next(0, totalWeight);
            int cursor = 0;
            for (int i = 0; i < weightedPool.Count; i++)
            {
                cursor += weightedPool[i].Value;
                if (roll < cursor)
                    return weightedPool[i].Key;
            }

            return weightedPool[weightedPool.Count - 1].Key;
        }

        private static bool IsContractAssignableForLevel(SelectableLevel level, MoonContractType contract)
        {
            if (contract == MoonContractType.None)
                return true;
            if (!CanReceiveContract(level))
                return false;
            ContractEligibilityDecision eligibility = EvaluateContractEligibility(level, contract, includeWeight: false);
            if (!eligibility.Allowed)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.Eligibility] {contract} rejected on '{level?.PlanetName}': {eligibility.Reason} ({eligibility.Detail}).");
                return false;
            }
            if (contract == MoonContractType.BlackoutAudit)
                return IsBlackoutAssignableForLevel(level);
            return true;
        }

        private static List<KeyValuePair<MoonContractType, int>> BuildWeightedContractPool(SelectableLevel level)
        {
            Dictionary<MoonContractType, int> weights = BuildConfiguredContractWeights(level);
            var weightedPool = new List<KeyValuePair<MoonContractType, int>>();
            foreach (var pair in weights)
            {
                if (pair.Value <= 0)
                    continue;
                if (!IsContractAssignableForLevel(level, pair.Key))
                    continue;

                weightedPool.Add(new KeyValuePair<MoonContractType, int>(pair.Key, pair.Value));
            }

            return weightedPool;
        }

        private static Dictionary<MoonContractType, int> BuildConfiguredContractWeights(SelectableLevel level)
        {
            Dictionary<MoonContractType, int> weights = ContractsBootstrap.ContractSelection != null
                ? ContractsBootstrap.ContractSelection.BuildBaseWeights()
                : ContractConfigRules.ParseContractWeights(ContractConfigRules.DefaultContractWeights);
            if (weights.Count == 0)
                weights = ContractPool.GroupBy(type => type).ToDictionary(group => group.Key, group => group.Count());

            // Additive migration: a DefaultContractWeights config saved before Payload existed won't
            // list it, and BepInEx keeps the stale saved value over the new code default — which would
            // silently exclude Payload from the pool. Default it to enabled unless explicitly set (incl. =0).
            if (!weights.ContainsKey(MoonContractType.Payload))
                weights[MoonContractType.Payload] = 1;
            if (!weights.ContainsKey(MoonContractType.PestControl))
                weights[MoonContractType.PestControl] = 1;

            if (!weights.ContainsKey(MoonContractType.WasteDisposal))
                weights[MoonContractType.WasteDisposal] = 1;

            ApplyConstellationWeightOverrides(level, weights);
            ApplyMoonWeightOverrides(level, weights);
            return weights;
        }

        private static void ApplyMoonWeightOverrides(SelectableLevel level, Dictionary<MoonContractType, int> weights)
        {
            if (level == null || weights == null)
                return;

            Dictionary<string, Dictionary<MoonContractType, int>> overrides =
                ContractConfigRules.ParseScopedContractWeights(ContractsBootstrap.ContractMoonWeights?.Value);
            foreach (var pair in overrides)
            {
                if (!ContractConfigRules.NameMatches(level.PlanetName, pair.Key))
                    continue;

                ApplyWeightOverrides(weights, pair.Value);
            }
        }

        private static void ApplyConstellationWeightOverrides(SelectableLevel level, Dictionary<MoonContractType, int> weights)
        {
            if (level == null || weights == null)
                return;

            Dictionary<string, Dictionary<MoonContractType, int>> overrides =
                ContractConfigRules.ParseScopedContractWeights(ContractsBootstrap.ContractConstellationWeights?.Value);
            if (overrides.Count == 0)
                return;

            IReadOnlyList<string> constellations = GetConstellationKeysForLevel(level);
            for (int i = 0; i < constellations.Count; i++)
            {
                string constellation = constellations[i];
                foreach (var pair in overrides)
                {
                    if (!ContractConfigRules.NameMatches(constellation, pair.Key))
                        continue;

                    ApplyWeightOverrides(weights, pair.Value);
                }
            }
        }

        private static void ApplyWeightOverrides(
            Dictionary<MoonContractType, int> weights,
            Dictionary<MoonContractType, int> overrides)
        {
            if (weights == null || overrides == null)
                return;

            foreach (var pair in overrides)
                weights[pair.Key] = Mathf.Max(0, pair.Value);
        }

        private static ContractEligibilityDecision EvaluateContractEligibility(
            SelectableLevel level,
            MoonContractType contract,
            string interiorName = null,
            bool includeWeight = true)
        {
            if (level == null || contract == MoonContractType.None)
                return new ContractEligibilityDecision(true, ContractEligibilityReason.Allowed);

            ContractSelectionProfile profile = ContractsBootstrap.ContractSelection?.Get(contract);
            IReadOnlyList<string> constellations = GetConstellationKeysForLevel(level);
            string constellationPath = Path.Combine(Paths.ConfigPath, "com.github.darmuh.LethalConstellations.cfg");
            int completedQuotas = TimeOfDay.Instance != null ? Math.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            if (!Y4NGZCompany.Core.QuotaProgressionRegistry.IsContractUnlocked(contract, completedQuotas))
                return new ContractEligibilityDecision(false, ContractEligibilityReason.QuotaLocked, "quota progression milestone has not unlocked this contract");
#endif
            return ContractEligibilityService.Evaluate(
                profile,
                completedQuotas,
                level.PlanetName,
                constellations,
                File.Exists(constellationPath),
                interiorName,
                includeWeight: includeWeight);
        }

        private static IReadOnlyList<string> GetConstellationKeysForLevel(SelectableLevel level)
        {
            if (level == null)
                return Array.Empty<string>();

            Dictionary<string, List<string>> map = LoadConstellationMoonMap();
            if (map.Count == 0)
                return Array.Empty<string>();

            var result = new List<string>();
            foreach (var pair in map)
            {
                List<string> moons = pair.Value;
                if (moons == null || moons.Count == 0)
                    continue;

                if (moons.Any(moon => ContractConfigRules.NameMatches(level.PlanetName, moon)))
                    result.Add(pair.Key);
            }

            return result;
        }

        private static Dictionary<string, List<string>> LoadConstellationMoonMap()
        {
            string path = Path.Combine(Paths.ConfigPath, "com.github.darmuh.LethalConstellations.cfg");
            DateTime writeTime = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (_constellationMoonMap != null && writeTime == _constellationMoonMapWriteTimeUtc)
                return _constellationMoonMap;

            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(path))
                {
                    foreach (string rawLine in File.ReadAllLines(path))
                    {
                        string line = rawLine.Trim();
                        if (!line.StartsWith("ManualSetupListing", StringComparison.OrdinalIgnoreCase))
                            continue;

                        int equals = line.IndexOf('=');
                        if (equals < 0 || equals >= line.Length - 1)
                            continue;

                        string value = line.Substring(equals + 1).Trim();
                        foreach (string segment in value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            int colon = segment.IndexOf(':');
                            if (colon < 0 || colon >= segment.Length - 1)
                                continue;

                            string constellation = segment.Substring(0, colon).Trim();
                            var moons = segment.Substring(colon + 1)
                                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                .Select(moon => moon.Trim())
                                .Where(moon => !string.IsNullOrWhiteSpace(moon))
                                .ToList();

                            if (string.IsNullOrWhiteSpace(constellation) || moons.Count == 0)
                                continue;

                            result[ContractConfigRules.NormalizeLookupKey(constellation)] = moons;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Failed to read LethalConstellations config for contract weights: {e.Message}");
            }

            _constellationMoonMap = result;
            _constellationMoonMapWriteTimeUtc = writeTime;
            return _constellationMoonMap;
        }

        private static SelectableLevel FindLevelById(int levelId)
        {
            var levels = StartOfRound.Instance?.levels;
            if (levels == null)
                return null;

            foreach (var level in levels)
            {
                if (level != null && level.levelID == levelId)
                    return level;
            }

            if (levelId >= 0 && levelId < levels.Length && levels[levelId] != null)
                return levels[levelId];

            return null;
        }

        private static int GetAssignmentKey(SelectableLevel level)
        {
            int index = FindLevelIndex(level);
            if (index >= 0)
                return index;

            return level != null ? level.levelID : -1;
        }

        private static int FindLevelIndex(SelectableLevel level)
        {
            var levels = StartOfRound.Instance?.levels;
            if (level == null || levels == null)
                return -1;

            for (int i = 0; i < levels.Length; i++)
            {
                if (ReferenceEquals(levels[i], level))
                    return i;
            }

            return -1;
        }

        private static string FormatLevelForLog(SelectableLevel level)
        {
            if (level == null)
                return "<none>";

            string planet = string.IsNullOrWhiteSpace(level.PlanetName)
                ? level.name ?? "<unnamed>"
                : level.PlanetName;

            return $"{planet} (index={FindLevelIndex(level)}, levelID={level.levelID}, asset='{level.name ?? "<unnamed>"}')";
        }

        private static string GetExternalContractAssignmentCaller()
        {
            try
            {
                var stack = new System.Diagnostics.StackTrace(2, false);
                var frames = stack.GetFrames();
                if (frames == null)
                    return "unknown";

                foreach (var frame in frames)
                {
                    MethodBase method = frame?.GetMethod();
                    Type type = method?.DeclaringType;
                    string typeName = type?.FullName ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(typeName))
                        continue;
                    if (typeName.StartsWith("LGUContractHUD.", StringComparison.Ordinal)
                        || typeName.StartsWith("Y4NGZCompany.Contracts.", StringComparison.Ordinal)
                        || typeName.StartsWith("Y4NGZCompany.Escalations.", StringComparison.Ordinal)
                        || typeName.StartsWith("Y4NGZCompany.Facility.", StringComparison.Ordinal)
                        || typeName.StartsWith("System.", StringComparison.Ordinal)
                        || typeName.StartsWith("HarmonyLib.", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    return $"{typeName}.{method.Name}";
                }
            }
            catch
            {
            }

            return "unknown";
        }

        private static MoonContractType ParseContractName(string contractName)
        {
            string normalized = NormalizeContractName(contractName);
            if (string.IsNullOrWhiteSpace(normalized))
                return MoonContractType.None;
            return Enum.TryParse(normalized, ignoreCase: true, out MoonContractType parsed)
                ? parsed
                : MoonContractType.None;
        }

        private static string NormalizeContractName(string contractName)
        {
            if (string.IsNullOrWhiteSpace(contractName))
                return string.Empty;

            string trimmed = contractName.Trim();
            string key = trimmed
                .Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty)
                .ToLowerInvariant();

            switch (key)
            {
                case "blacksite":
                case "shippingcontainer":
                case "shippingcontainercontract":
                case "shadowraid":
                    return nameof(MoonContractType.ShadowRaid);
                case "deaddrop":
                case "deaddropcontract":
                case "defuse":
                case "defusal":
                case "defusalcontract":
                case "bombdefusal":
                    return nameof(MoonContractType.Defuse);
                case "wastedisposal":
                case "wastedisposalcontract":
                case "incinerator":
                case "scrapincineration":
                    return nameof(MoonContractType.WasteDisposal);
                default:
                    return trimmed;
            }
        }

        internal static bool TryBuildBlackoutApprovedDungeonPool(RoundManager round, out IntWithRarity[] pool, out string reason)
        {
            pool = null;
            reason = "no RoundManager/current level";
            if (round?.currentLevel == null || round.dungeonFlowTypes == null || round.dungeonFlowTypes.Length == 0)
                return false;

            var entries = new List<IntWithRarity>();
            var usedIds = new HashSet<int>();
            IntWithRarity[] original = round.currentLevel.dungeonFlowTypes;

            if (original == null || original.Length == 0)
            {
                AddBlackoutDungeonFlowEntry(round, entries, usedIds, 0, 300, null);
            }
            else
            {
                foreach (var entry in original)
                {
                    if (entry == null)
                        continue;

                    AddBlackoutDungeonFlowEntry(
                        round,
                        entries,
                        usedIds,
                        entry.id,
                        Mathf.Max(1, entry.rarity),
                        entry.overrideLevelAmbience);
                }
            }

            bool usedMoonNativePool = entries.Count > 0;
            if (!usedMoonNativePool)
            {
                for (int i = 0; i < round.dungeonFlowTypes.Length; i++)
                    AddBlackoutDungeonFlowEntry(round, entries, usedIds, i, 300, null);
            }

            if (entries.Count == 0)
            {
                reason = "no blackout-approved dungeon flows were found";
                return false;
            }

            string filterReason;
            entries = FilterDungeonFlowsForContract(round, MoonContractType.BlackoutAudit, entries, out filterReason);
            if (entries.Count == 0)
            {
                reason = $"all blackout-approved dungeon flows were filtered by contract interior config: {filterReason}";
                return false;
            }

            pool = entries.ToArray();
            string source = usedMoonNativePool ? "moon-native approved flow(s)" : "global approved fallback flow(s)";
            reason = $"{source}: {string.Join(", ", entries.Select(entry => GetDungeonFlowName(round, entry.id)))}";
            if (!string.IsNullOrWhiteSpace(filterReason))
                reason += $"; {filterReason}";
            return true;
        }

        internal static bool TryBuildShadowRaidApprovedDungeonPool(RoundManager round, out IntWithRarity[] pool, out string reason)
        {
            pool = null;
            reason = "no RoundManager/current level";
            if (round?.currentLevel == null || round.dungeonFlowTypes == null || round.dungeonFlowTypes.Length == 0)
                return false;

            IReadOnlyList<string> configuredFlows =
                AuthoredInteriorPlacementStore.GetConfiguredFlowNames(
                    AuthoredInteriorPlacementKinds.BlacksiteContainer);
            if (configuredFlows == null || configuredFlows.Count == 0)
            {
                reason = "no authored Shadow Raid placement flows are configured";
                return false;
            }

            var entries = new List<IntWithRarity>();
            var usedIds = new HashSet<int>();
            Dictionary<int, IntWithRarity> nativeEntries = BuildNativeDungeonFlowEntryMap(round.currentLevel.dungeonFlowTypes);

            for (int i = 0; i < round.dungeonFlowTypes.Length; i++)
            {
                nativeEntries.TryGetValue(i, out IntWithRarity nativeEntry);
                AddBreachDungeonFlowEntry(
                    round,
                    entries,
                    usedIds,
                    i,
                    nativeEntry != null ? Mathf.Max(1, nativeEntry.rarity) : 300,
                    nativeEntry?.overrideLevelAmbience,
                    configuredFlows);
            }

            if (entries.Count == 0)
            {
                reason = $"no dungeon flow matched authored Shadow Raid placement flow(s): {string.Join(", ", configuredFlows)}";
                return false;
            }

            string filterReason;
            entries = FilterDungeonFlowsForContract(round, MoonContractType.ShadowRaid, entries, out filterReason);
            if (entries.Count == 0)
            {
                reason = $"all authored Shadow Raid dungeon flows were filtered by contract interior config: {filterReason}";
                return false;
            }

            pool = entries.ToArray();
            int nativeCount = entries.Count(entry => nativeEntries.ContainsKey(entry.id));
            reason = $"authored Shadow Raid flow(s) native={nativeCount}, globalFallback={entries.Count - nativeCount}: {string.Join(", ", entries.Select(entry => GetDungeonFlowName(round, entry.id)))}";
            if (!string.IsNullOrWhiteSpace(filterReason))
                reason += $"; {filterReason}";
            return true;
        }

        internal static bool TryBuildDefuseApprovedDungeonPool(RoundManager round, out IntWithRarity[] pool, out string reason)
        {
            pool = null;
            reason = "no RoundManager/current level";
            if (round?.currentLevel == null || round.dungeonFlowTypes == null || round.dungeonFlowTypes.Length == 0)
                return false;

            IReadOnlyList<string> configuredFlows =
                AuthoredInteriorPlacementStore.GetConfiguredFlowNames(
                    AuthoredInteriorPlacementKinds.DeadDropBomb);
            if (configuredFlows == null || configuredFlows.Count == 0)
            {
                reason = "no authored Defuse placement flows are configured";
                return false;
            }

            var entries = new List<IntWithRarity>();
            var usedIds = new HashSet<int>();
            Dictionary<int, IntWithRarity> nativeEntries = BuildNativeDungeonFlowEntryMap(round.currentLevel.dungeonFlowTypes);

            foreach (var pair in nativeEntries)
            {
                IntWithRarity nativeEntry = pair.Value;
                AddBreachDungeonFlowEntry(
                    round,
                    entries,
                    usedIds,
                    pair.Key,
                    nativeEntry != null ? Mathf.Max(1, nativeEntry.rarity) : 1,
                    nativeEntry?.overrideLevelAmbience,
                    configuredFlows);
            }

            if (entries.Count == 0)
            {
                reason = $"no native dungeon flow matched authored Defuse placement flow(s): {string.Join(", ", configuredFlows)}; leaving moon interior pool unchanged";
                return false;
            }

            string filterReason;
            entries = FilterDungeonFlowsForContract(round, MoonContractType.Defuse, entries, out filterReason);
            if (entries.Count == 0)
            {
                reason = $"all native authored Defuse dungeon flows were filtered by contract interior config: {filterReason}; leaving moon interior pool unchanged";
                return false;
            }

            pool = entries.ToArray();
            reason = $"native authored Defuse flow(s): {string.Join(", ", entries.Select(entry => GetDungeonFlowName(round, entry.id)))}";
            if (!string.IsNullOrWhiteSpace(filterReason))
                reason += $"; {filterReason}";
            return true;
        }

        private static IReadOnlyList<string> CombineConfiguredFlowNames(params IReadOnlyList<string>[] sources)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (sources == null)
                return result;

            for (int i = 0; i < sources.Length; i++)
            {
                IReadOnlyList<string> source = sources[i];
                if (source == null)
                    continue;

                for (int j = 0; j < source.Count; j++)
                {
                    string flow = source[j];
                    if (string.IsNullOrWhiteSpace(flow))
                        continue;

                    if (seen.Add(flow))
                        result.Add(flow);
                }
            }

            return result;
        }

        private static List<IntWithRarity> FilterDungeonFlowsForContract(
            RoundManager round,
            MoonContractType contract,
            List<IntWithRarity> entries,
            out string reason)
        {
            reason = string.Empty;
            if (entries == null || entries.Count == 0 || contract == MoonContractType.None)
                return entries ?? new List<IntWithRarity>();

            ContractSelectionProfile profile = ContractsBootstrap.ContractSelection?.Get(contract);
            bool hasWhitelist = profile != null && profile.InteriorAllows.Count > 0;

            var kept = new List<IntWithRarity>();
            var filtered = new List<string>();
            for (int i = 0; i < entries.Count; i++)
            {
                IntWithRarity entry = entries[i];
                if (entry == null)
                    continue;

                string flowName = GetDungeonFlowName(round, entry.id);
                SelectableLevel level = StartOfRound.Instance?.currentLevel;
                ContractEligibilityDecision eligibility = EvaluateContractEligibility(level, contract, flowName, includeWeight: false);
                if (!eligibility.Allowed)
                {
                    filtered.Add(flowName);
                    continue;
                }

                kept.Add(entry);
            }

            if (filtered.Count > 0 || hasWhitelist)
            {
                reason = $"interior config kept {kept.Count}/{entries.Count}";
                if (filtered.Count > 0)
                    reason += $" (filtered: {string.Join(", ", filtered.Distinct(StringComparer.OrdinalIgnoreCase))})";
            }

            return kept;
        }

        private static Dictionary<int, IntWithRarity> BuildNativeDungeonFlowEntryMap(IntWithRarity[] entries)
        {
            var result = new Dictionary<int, IntWithRarity>();
            if (entries == null)
                return result;

            for (int i = 0; i < entries.Length; i++)
            {
                IntWithRarity entry = entries[i];
                if (entry == null || entry.id < 0 || result.ContainsKey(entry.id))
                    continue;

                result.Add(entry.id, entry);
            }

            return result;
        }

        private static void AddBlackoutDungeonFlowEntry(
            RoundManager round,
            List<IntWithRarity> entries,
            HashSet<int> usedIds,
            int dungeonTypeId,
            int rarity,
            LevelAmbienceLibrary ambience)
        {
            if (round == null || usedIds.Contains(dungeonTypeId))
                return;

            if (!IsDungeonFlowBlackoutCapable(dungeonTypeId, out _))
                return;

            usedIds.Add(dungeonTypeId);
            entries.Add(new IntWithRarity(dungeonTypeId, Mathf.Max(1, rarity), ambience));
        }

        private static void AddBreachDungeonFlowEntry(
            RoundManager round,
            List<IntWithRarity> entries,
            HashSet<int> usedIds,
            int dungeonTypeId,
            int rarity,
            LevelAmbienceLibrary ambience,
            IReadOnlyList<string> configuredFlows)
        {
            if (round == null || usedIds.Contains(dungeonTypeId) || configuredFlows == null)
                return;
            if (round.dungeonFlowTypes == null || dungeonTypeId < 0 || dungeonTypeId >= round.dungeonFlowTypes.Length)
                return;

            string flowName = round.dungeonFlowTypes[dungeonTypeId]?.dungeonFlow?.name;
            if (string.IsNullOrWhiteSpace(flowName))
                return;

            bool configured = false;
            for (int i = 0; i < configuredFlows.Count; i++)
            {
                if (string.Equals(configuredFlows[i], flowName, StringComparison.OrdinalIgnoreCase))
                {
                    configured = true;
                    break;
                }
            }

            if (!configured)
                return;

            usedIds.Add(dungeonTypeId);
            entries.Add(new IntWithRarity(dungeonTypeId, Mathf.Max(1, rarity), ambience));
        }

        private static string GetDungeonFlowName(RoundManager round, int dungeonTypeId)
        {
            if (round?.dungeonFlowTypes == null || dungeonTypeId < 0 || dungeonTypeId >= round.dungeonFlowTypes.Length)
                return $"#{dungeonTypeId}";

            string name = round.dungeonFlowTypes[dungeonTypeId]?.dungeonFlow?.name;
            return string.IsNullOrWhiteSpace(name) ? $"#{dungeonTypeId}" : $"{name}#{dungeonTypeId}";
        }

        private static bool IsBlackoutAssignableForLevel(SelectableLevel level)
        {
            if (level == null)
                return false;

            if (!TryPredictDungeonType(level, out int dungeonTypeId))
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Blackout Audit unavailable on {level.PlanetName}: could not predict dungeon type.");
                return false;
            }

            bool capable = IsDungeonFlowBlackoutCapable(dungeonTypeId, out string reason);
            if (!capable)
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Blackout Audit unavailable on {level.PlanetName}: {reason}.");
            return capable;
        }

        private static bool TryPredictDungeonType(SelectableLevel level, out int dungeonTypeId)
        {
            dungeonTypeId = 0;
            if (level == null)
                return false;

            if (level.dungeonFlowTypes == null || level.dungeonFlowTypes.Length == 0)
                return true;

            int[] weights = level.dungeonFlowTypes.Select(flow => flow != null ? flow.rarity : 0).ToArray();
            int index = GetRandomWeightedIndex(weights, new System.Random(StartOfRound.Instance?.randomMapSeed ?? 0));
            if (index < 0 || index >= level.dungeonFlowTypes.Length || level.dungeonFlowTypes[index] == null)
                return false;

            dungeonTypeId = level.dungeonFlowTypes[index].id;
            return true;
        }

        private static int GetRandomWeightedIndex(int[] weights, System.Random random)
        {
            if (weights == null || weights.Length == 0)
                return -1;
            if (weights.Length == 1)
                return 0;

            int total = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] >= 0)
                    total += weights[i];
            }

            if (total <= 0)
                return random.Next(0, weights.Length);

            float roll = (float)random.NextDouble();
            float cursor = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0)
                    continue;

                cursor += weights[i] / (float)total;
                if (cursor >= roll)
                    return i;
            }

            return random.Next(0, weights.Length);
        }

        private static bool IsDungeonFlowBlackoutCapable(int dungeonTypeId, out string reason)
        {
            reason = "unknown dungeon flow";
            var round = RoundManager.Instance;
            if (round?.dungeonFlowTypes == null || dungeonTypeId < 0 || dungeonTypeId >= round.dungeonFlowTypes.Length)
                return false;

            var mapType = round.dungeonFlowTypes[dungeonTypeId];
            var flow = mapType?.dungeonFlow;
            if (flow == null)
                return false;

            var stats = new BlackoutFlowStats();
            ScanDungeonFlowForPoweredLights(flow, stats);

            reason = $"{flow.name} has {stats.PoweredLightPrefabs} powered light prefab(s), {stats.PoweredLightAnimators} animator(s), {stats.PoweredLights} light(s)";
            return stats.PoweredLightPrefabs > 0
                && (stats.PoweredLightAnimators > 0 || stats.PoweredLights > 0);
        }

        private static void ScanDungeonFlowForPoweredLights(DunGen.Graph.DungeonFlow flow, BlackoutFlowStats stats)
        {
            if (flow == null)
                return;

            if (flow.Lines != null)
            {
                foreach (var line in flow.Lines)
                {
                    if (line?.DungeonArchetypes == null)
                        continue;

                    foreach (var archetype in line.DungeonArchetypes)
                        ScanArchetypeForPoweredLights(archetype, stats);
                }
            }

            if (flow.TileInjectionRules != null)
            {
                foreach (var rule in flow.TileInjectionRules)
                {
                    if (rule != null)
                        ScanTileSetForPoweredLights(rule.TileSet, stats);
                }
            }
        }

        private static void ScanArchetypeForPoweredLights(DungeonArchetype archetype, BlackoutFlowStats stats)
        {
            if (archetype == null)
                return;

            ScanTileSetsForPoweredLights(archetype.TileSets, stats);
            ScanTileSetsForPoweredLights(archetype.BranchStartTileSets, stats);
            ScanTileSetsForPoweredLights(archetype.BranchCapTileSets, stats);
        }

        private static void ScanTileSetsForPoweredLights(IEnumerable<TileSet> tileSets, BlackoutFlowStats stats)
        {
            if (tileSets == null)
                return;

            foreach (var tileSet in tileSets)
                ScanTileSetForPoweredLights(tileSet, stats);
        }

        private static void ScanTileSetForPoweredLights(TileSet tileSet, BlackoutFlowStats stats)
        {
            if (tileSet?.TileWeights?.Weights == null)
                return;

            foreach (var chance in tileSet.TileWeights.Weights)
            {
                GameObject prefab = chance?.Value;
                if (prefab == null || !stats.SeenPrefabs.Add(prefab))
                    continue;

                CountPrefabPoweredLights(prefab, stats);
            }
        }

        private static void CountPrefabPoweredLights(GameObject prefab, BlackoutFlowStats stats)
        {
            if (prefab == null)
                return;

            bool prefabHasPoweredLight = false;
            Transform[] children = prefab.GetComponentsInChildren<Transform>(true);
            foreach (var child in children)
            {
                if (child == null || !HasTag(child.gameObject, "PoweredLight"))
                    continue;

                prefabHasPoweredLight = true;
                if (child.GetComponentInChildren<Animator>(true) != null)
                    stats.PoweredLightAnimators++;

                var lights = child.GetComponentsInChildren<Light>(true);
                foreach (var light in lights)
                {
                    if (light != null && !HasTag(light.gameObject, "IndirectLightSource"))
                        stats.PoweredLights++;
                }
            }

            if (prefabHasPoweredLight)
                stats.PoweredLightPrefabs++;
        }

        private static bool HasTag(GameObject obj, string tag)
        {
            if (obj == null)
                return false;

            try
            {
                return obj.CompareTag(tag);
            }
            catch
            {
                return false;
            }
        }

        private static bool CanReceiveContract(SelectableLevel level)
        {
            if (level == null || !level.spawnEnemiesAndScrap)
                return false;

            string name = level.PlanetName ?? string.Empty;
            if (name.IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            if (name.IndexOf("Company", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            if (name.IndexOf("Shutter", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            if (name.IndexOf("Liquidation", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;

            return true;
        }

        private static bool ShouldDisplayLiteralNone(SelectableLevel level)
        {
            string name = level?.PlanetName ?? string.Empty;
            return name.IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Company", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Shutter", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static int BuildCycleKey(StartOfRound start)
        {
            if (start == null)
                return 0;

            int quota = TimeOfDay.Instance != null ? TimeOfDay.Instance.timesFulfilledQuota : 0;
            int daysLeft = TimeOfDay.Instance != null ? TimeOfDay.Instance.daysUntilDeadline : 0;
            int quotaTarget = TimeOfDay.Instance != null ? TimeOfDay.Instance.profitQuota : 0;

            unchecked
            {
                int seed = 1729;
                seed = (seed * 397) ^ quota;
                seed = (seed * 397) ^ daysLeft;
                seed = (seed * 397) ^ quotaTarget;
                return seed;
            }
        }

        private static int BuildAssignmentSeed(StartOfRound start, int cycleKey)
        {
            unchecked
            {
                int seed = cycleKey;
                seed = (seed * 397) ^ (start != null ? start.randomMapSeed : 0);

                string saveName = GameNetworkManager.Instance != null
                    ? GameNetworkManager.Instance.currentSaveFileName
                    : null;
                seed = (seed * 397) ^ StableHash(saveName);

                return seed;
            }
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 23;
                if (value == null)
                    return hash;

                for (int i = 0; i < value.Length; i++)
                    hash = hash * 31 + value[i];

                return hash;
            }
        }
    }
}
