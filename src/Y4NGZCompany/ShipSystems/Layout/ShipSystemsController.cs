using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Escalations.Bundy;
using Y4NGZCompany.Escalations.Bundy.AI;
using Y4NGZCompany.Facility.Shared;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal sealed class ShipSystemsController : MonoBehaviour
    {
        /// <summary>
        /// Shipped under ContractAudio for the mainframe hack, and reused here
        /// rather than copied into the ship audio set: two of the same file
        /// would only ever go out of step with each other.
        /// </summary>
        private const string ObjectiveChimeClipFile = "Mainframe/Hack_Success.wav";

        private const string MsgVoteStart = "LGUShipSystems.RequisitionStart";
        private const string MsgVoteSubmit = "LGUShipSystems.RequisitionVote";
        private const string MsgVoteCounts = "LGUShipSystems.RequisitionCounts";
        private const string MsgVoteResult = "LGUShipSystems.RequisitionResult";
        private const string MsgPowerState = "LGUShipSystems.PowerState";
        private const string MsgFuelState = "LGUShipSystems.FuelState";
        private const string MsgFuelRouteDenied = "LGUShipSystems.FuelRouteDenied";
        private const string MsgFuelChuteFeedback = "LGUShipSystems.FuelChuteFeedback";
        private const string MsgFuelChuteToggleRequest = "LGUShipSystems.FuelChuteToggleRequest";
        private const string MsgFuelChuteState = "LGUShipSystems.FuelChuteState";
        private const string MsgUpgradeState = "LGUShipSystems.UpgradeState";
        private const string MsgPowerSpend = "LGUShipSystems.PowerSpend";
        private const string MsgAbilityEvent = "LGUShipSystems.AbilityEvent";
        private const string MsgBatteryRestore = "LGUShipSystems.BatteryRestore";
        private const string MsgTechnicianRepair = "LGUShipSystems.TechnicianRepair";
        private const string MsgUpgradePurchaseRequest = "LGUShipSystems.UpgradePurchaseRequest";
        private const string MsgUpgradePurchaseResult = "LGUShipSystems.UpgradePurchaseResult";
        private const string MsgRefitTransition = "LGUShipSystems.RefitTransition";
        private const float WorldProbeReadyIntervalSeconds = 0.4f;
        private const float WorldProbeMissingShipIntervalSeconds = 1.5f;
        private const float SlowTickIntervalSeconds = 0.1f;
        private const float SlowTickPerfReportIntervalSeconds = 30f;
        private static readonly string[] SlowTickPerfStepNames =
        {
            "EnsureNetworkHandlers",
            "EnsureSaveLoaded",
            "TrackShipPhaseReset+FlightState",
            "FuelSourceSpawner.Tick",
            "ServerMaintenance",
            "IsShipWorldReady",
            "EnsureWorldSystems",
            "ShipPowerDisplay.Tick",
            "ShipMonitorStyler.Tick",
            "MonitorRowDirector.TickSlow"
        };

        private const int AbilityBatteryBroken = 3;
        private const int AbilityBatteryFailureSequence = 4;
        private const int AbilityBatterySabotageHit = 5;
        private const int AbilityBatteryRestored = 6;
        private const int AbilityBatteryCritical = 7;
        private const int AbilityBatteryRestoredSpare = 8;
        private const int AbilityBatteryDropRepaired = 9;
        private const int AbilityBatterySabotageHitCritical = 10;
        private const string SaveKey = "LGUShipSystems.Upgrades";
        private const string PendingLayoutSaveKey = "LGUShipSystems.PendingLayout";

        internal static ShipSystemsController Instance { get; private set; }

        private readonly Dictionary<ShipUpgradeId, int> _upgradeLevels = new Dictionary<ShipUpgradeId, int>();
        private readonly Dictionary<ulong, int> _votesByClient = new Dictionary<ulong, int>();

        private bool _networkHandlersRegistered;
        private NetworkManager _registeredNetworkManager;
        private bool _quotaVoteQueued;
        private bool _companySaleQuotaArmed;
        private int _companySaleProfit;
        private bool _orbitFallbackArmed;
        private float _orbitFallbackAt;
        private bool _voteActive;
        private ShipUpgradeId[] _voteOptions = Array.Empty<ShipUpgradeId>();
        private float _voteEndsAt;
        private bool _localVoteSubmitted;
        private int[] _latestVoteCounts = Array.Empty<int>();
        private float _nextStateBroadcastAt;
        private float _nextWorldProbeAt;
        private bool _lastInShipPhase = true;
        private bool _loadedSaveThisSession;
        private string _loadedSaveName;
        private float _nextSlowTickAt;
        private bool _shipWorldReady;
        private int _slowTickDisplayPhase;
        private readonly double[] _slowTickPerfStepTotals = new double[SlowTickPerfStepNames.Length];
        private readonly double[] _slowTickPerfStepMaxima = new double[SlowTickPerfStepNames.Length];
        private double _slowTickPerfTotalMilliseconds;
        private int _slowTickPerfCalls;
        private int _stableWorldEnsureCallsSuppressed;
        private float _slowTickPerfWindowStartedAt = -1f;
        private float _nextSlowTickPerfReportAt;
        private bool _loggedPowerDisplayEnsureGate;
        private bool _loggedMonitorStylerEnsureGate;

        private ShipLayoutType _pendingLayout = ShipLayoutType.Vanilla;
        private ShipLayoutType _appliedLayoutThisSession = ShipLayoutType.Vanilla;
        private bool _deferLayoutApply;
        private bool _refitTransitionQueued;
        // Client-side retry gate for the replicated layout snapshot. The snapshot
        // repeats every 2.5s, so a failed apply (scene not ready yet) is retried
        // without hammering the geometry rebuild on every message.
        private float _nextReplicatedLayoutApplyAt;
        // A layout snapshot that arrived while the crew was on a moon. Applying it there
        // would run the safeguard teleport (30 m above the ship, CharacterController
        // disabled) mid-round, so it is held until the ship is back in orbit (issue #436).
        private ShipLayoutType _deferredReplicatedLayout = ShipLayoutType.Vanilla;
        // Layout the host is running that this machine can never build because the
        // upstream mod is not installed here. Latched so the snapshot stops retrying and
        // the warning is logged exactly once (issue #436).
        private ShipLayoutType _replicatedLayoutBlockedByMissingMod = ShipLayoutType.Vanilla;

        private float _power;
        private float _fuel;
        private bool _fuelInitialized;
        private float _reservedRouteFuel;
        private ShipFuelRouteRequest _reservedFuelRoute;
        private string _reservedFuelRouteKey = string.Empty;
        private string _currentFuelConstellationKey = string.Empty;
        private bool _pendingRouteFuelAuthorization;
        private int _pendingRouteFuelRouteIndex = -1;
        private int _pendingRouteFuelPreviousLevelIndex = -1;
        private string _pendingRouteFuelRouteKey = string.Empty;
        private bool _shipPowerOnline = true;
        private bool _batteryBroken;
        private bool _restoreObjectiveActive;
        private bool _restoreUsesSpareBattery;
        private bool _spareBatterySpawnedForEmergency;
        private NetworkObject _spawnedSpareBatteryNetworkObject;
        private float _nextRestoreItemFallbackCheckAt;
        private bool _externalMonitorTakeoverActive;
        private Texture _externalMonitorTakeoverTexture;
        private bool _primaryMonitorTakeoverActive;
        private bool _quotaPresentationActive;
        private int _quotaPresentationQuota;
        private Texture _quotaPresentationFaceTexture;
        private Texture _quotaPresentationRibbonTexture;
        private bool _primaryMapScreenPowerDeferred;
        private bool _deferredPrimaryMapScreenPowerOnline;
        // Power-visual requests that arrived while the full-wall takeover owned
        // the monitors. Vanilla SwitchScreenOn rewrites the Cube.001 material
        // slot outright, so replaying it mid-takeover snaps the large monitor
        // back to the vanilla map view; we hold the request and apply it once
        // the takeover releases the wall.
        private bool _powerVisualDeferred;
        private bool _deferredPowerVisualOnline;
        // Change-guards (issue #500). These track what was last *applied* to the
        // world / last *received* off the wire, not what was requested, so the
        // periodic 2.5 s broadcast and a late joiner's first payload still land:
        // a null cache means "unknown", which always applies once. Anything that
        // can desync the visuals from the cache (round reset, monitor takeover)
        // invalidates them instead of trusting the last value.
        private bool? _appliedPowerVisualOnline;
        private bool? _appliedEmergencyProtocolActive;
        private bool? _lastReceivedPowerOnline;
        private bool? _lastReceivedBatteryBroken;
        private float _nextPowerDeltaBroadcastAt;
        private float _nextInteractionBlockTipAt;
        private float _lastBatteryFeedbackAt;
        private Coroutine _batteryFailureServerCoroutine;
        private Coroutine _batteryFailureLocalEffectsCoroutine;
        private Coroutine _criticalHitFlickerCoroutine;
#pragma warning disable CS0649, CS0169
        private AudioClip _objectiveChimeClip;
        private bool _objectiveChimeRequested;
        private AudioClip _batteryAlarmClip;
        private AudioClip _batteryThudClip;
        private AudioClip _batteryFaultClip;
        private AudioClip _batteryPowerDownClip;
        private AudioClip _batteryCriticalClip;
        private AudioClip _batteryRestoredClip;
        private AudioClip _batteryRepairClip;
        private AudioClip _batteryDockClip;
        private AudioClip _batteryWorkingLoopClip;
        private AudioClip _batteryBrokenLoopClip;
        private AudioClip _batteryHitMonsterClip;
        private bool _batteryAudioLoadStarted;
#pragma warning restore CS0649, CS0169
        private readonly BatteryCriticalMonitorAlert _criticalAlert = new BatteryCriticalMonitorAlert();
        private bool _loggedMonitorWallState;
        private readonly List<MeshRenderer> _shipScreenRenderers = new List<MeshRenderer>();
        private readonly List<Material[]> _shipScreenOriginalMaterials = new List<Material[]>();
        private readonly List<Material[]> _shipScreenBlackMaterials = new List<Material[]>();
        private Material _shipScreenBlackMaterial;
        private bool _shipScreenPowerOff;

        private RequisitionVoteUI _voteUi;
        // The interior-camera monitor's ceremony binding. Plain state, not a
        // claim consumer: that screen has no face-map entry, so its lifecycle
        // is driven entirely from this controller's scope transitions.
        private readonly CeremonyCameraMonitorBinding _ceremonyCameraBinding =
            new CeremonyCameraMonitorBinding();
        private MonitorWallFaceMap _monitorFaceMap;
        private MonitorRowDirector _monitorRowDirector;
        private ShipPowerDisplay _powerDisplay;
        private ShipMonitorStyler _monitorStyler;
        private FloodlightController _floodlight;
        private ExternalBatteryStation _batteryStation;
        private FuelChuteController _fuelChute;
        private bool _fuelSystemEnabled = true;
        private bool _fuelSystemEnabledReplicated;
        private bool _fuelChuteOpen;
        private float _fuelChuteIdleCloseAt;

        internal float Power => _power;
        internal float Fuel
        {
            get
            {
                EnsureFuelInitialized();
                return _fuel;
            }
        }

        // Fuel is host-authoritative: a client must never render or price fuel from
        // its own config, only from the flag the host ships in MsgFuelState. The
        // local config is the fallback used before the first state arrives.
        internal bool FuelSystemEnabled =>
            IsServer() || !_fuelSystemEnabledReplicated
                ? ConfiguredFuelSystemEnabled
                : _fuelSystemEnabled;

        internal static bool ConfiguredFuelSystemEnabled =>
            ShipSystemsBootstrap.FuelSystemEnabled?.Value ?? true;

        internal static bool IsFuelSystemEnabled()
        {
            ShipSystemsController instance = Instance;
            return instance != null ? instance.FuelSystemEnabled : ConfiguredFuelSystemEnabled;
        }

        /// <summary>
        /// Whether the fuel face draws a readout. Its overlay is built either
        /// way — see EnsureWorldSystems — so this only decides between the live
        /// gauge and the empty framed panel the rest of the wall is styled to.
        /// Host-authoritative through FuelSystemEnabled, local through the
        /// display config, exactly as the old build gate was.
        /// </summary>
        internal bool FuelMonitorDisplayContentEnabled =>
            FuelSystemEnabled && ShipSystemsBootstrap.EnableFuelMonitorDisplay?.Value == true;

        internal float PowerCapacity => GetPowerCapacity();
        internal float FuelCapacity => ShipFuelConfig.TankSize;
        internal float ReservedRouteFuel => _reservedRouteFuel;
        internal bool FuelChuteOpen => _fuelChuteOpen;
        internal bool ShipPowerOnline => _shipPowerOnline;
        internal bool BatteryBroken => _batteryBroken;
        internal bool EmergencyProtocolActive => _batteryBroken || !_shipPowerOnline;
        internal bool RestoreObjectiveActive => _restoreObjectiveActive;
        internal bool RestoreUsesSpareBattery => _restoreUsesSpareBattery;
        internal string RestoreItemDisplayName => _restoreUsesSpareBattery ? "spare battery" : "apparatus";
        internal string RestoreRecoveryObjectiveText => _restoreUsesSpareBattery ? "Find spare battery" : "Recover the apparatus";

        internal static void EnsureInstance()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("LGUShipSystems_Controller");
            DontDestroyOnLoad(go);
            go.AddComponent<ShipSystemsController>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            ResetRunState(fullPower: true);
            // Preload battery SFX now: the working loop must already be playing
            // the moment the ship lands, not 1-2 s later while clips stream in.
            EnsureBatteryAudioClips();
        }

        internal void Shutdown()
        {
            UnregisterNetworkHandlers();
            _appliedPowerVisualOnline = null;
            _appliedEmergencyProtocolActive = null;
            _lastReceivedPowerOnline = null;
            _lastReceivedBatteryBroken = null;
            StopBatteryFailureSequences();
            SetShipAlarmAnimation(active: false);
            _criticalAlert.Hide();
            _voteUi?.HideImmediate();
            _ceremonyCameraBinding.Release();
            _powerDisplay?.Destroy();
            _monitorStyler?.Destroy();
            _monitorRowDirector?.Destroy();
            _monitorRowDirector = null;
            _monitorFaceMap?.Destroy();
            _monitorFaceMap = null;
            _externalMonitorTakeoverTexture = null;
            _floodlight?.Destroy();
            _batteryStation?.Destroy();
            if (_fuelChute != null)
                Destroy(_fuelChute.gameObject);
            _fuelChute = null;
            if (Instance == this) Instance = null;
        }

        internal void Tick()
        {
            if (Time.unscaledTime >= _nextSlowTickAt)
            {
                _nextSlowTickAt = Time.unscaledTime + SlowTickIntervalSeconds;
                RunSlowTick();
            }

            if (IsServer())
            {
                ServerTickVote();
                ServerTickPower();
                ServerTickFuelChute();
            }

            _voteUi?.Tick();
            _criticalAlert.Tick();
            if (_shipWorldReady)
            {
                _monitorRowDirector?.TickFrame();
                TickQuotaCeremony();
                _floodlight?.Tick();
                _batteryStation?.Tick();
            }
        }

        private void RunSlowTick()
        {
            long passStart = System.Diagnostics.Stopwatch.GetTimestamp();
            long stepStart = passStart;
            EnsureNetworkHandlers();
            RecordSlowTickPerfStep(0, stepStart);

            stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            EnsureSaveLoaded();
            RecordSlowTickPerfStep(1, stepStart);

            stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            TrackShipPhaseReset();
            // Resolved once here for the whole ship. Every face that carries the
            // flight-state colour is told in this one pass, which is what stops
            // the row and the fuel screen sitting on different colours.
            if (ShipFlightState.Poll())
            {
                // Recorded from the shared poll rather than from the row's own
                // tick: the row only ticks while someone is looking at the wall,
                // and the moons-visited count has to follow the save file, not
                // the camera.
                // Host-only inside; a true result means the host's ledger grew, so
                // push the snapshot now rather than leaving the wall up to 2.5s
                // behind the landing everyone just felt (issue #444).
                if (MonitorRowMoonsVisited.OnPhaseChanged(ShipFlightState.Current))
                    BroadcastUpgradeState();
            }
            RecordSlowTickPerfStep(2, stepStart);

            stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            FuelSourceSpawner.Tick();
            RecordSlowTickPerfStep(3, stepStart);

            stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (IsServer())
            {
                ServerTickRestoreItemFallback();
                BatterySabotageDirector.TickServer();
                ServerTickPeriodicState();
            }
            RecordSlowTickPerfStep(4, stepStart);

            stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
            bool shipWorldReady = IsShipWorldReady();
            RecordSlowTickPerfStep(5, stepStart);
            _shipWorldReady = shipWorldReady;
            if (Time.unscaledTime >= _nextWorldProbeAt)
            {
                _nextWorldProbeAt = Time.unscaledTime + (shipWorldReady
                    ? WorldProbeReadyIntervalSeconds
                    : WorldProbeMissingShipIntervalSeconds);

                if (shipWorldReady)
                {
                    stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    EnsureWorldSystems();
                    RecordSlowTickPerfStep(6, stepStart);
                }
            }

            if (shipWorldReady)
            {
                if (_quotaPresentationActive)
                    MaintainQuotaPresentation();

                // Each monitor pipeline owns a distinct phase. Fuel and the two
                // styled CRTs can manually render on data changes; the ticker can
                // render at most one queued card. Keeping all three apart prevents
                // their canvas rebuild flushes from coalescing into the 83ms spike
                // profiled on 2026-08-06.
                _slowTickDisplayPhase = (_slowTickDisplayPhase + 1) % 3;
                if (_slowTickDisplayPhase == 0)
                {
                    // Ticked whether or not the fuel readout is shown: this is the
                    // repair probe that keeps the far-right face claimed across a
                    // face-map rebuild, and an unclaimed face is skipped by the
                    // takeover and the ceremony both (issue #564). With content
                    // disabled the display's own gate makes the pass a couple of
                    // compares — no data read and no camera render.
                    stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    _powerDisplay?.Tick();
                    RecordSlowTickPerfStep(7, stepStart);
                }
                else if (_slowTickDisplayPhase == 1)
                {
                    stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    _monitorStyler?.Tick();
                    RecordSlowTickPerfStep(8, stepStart);
                }
                else if (ShipSystemsBootstrap.MonitorRowEnabled?.Value == true)
                {
                    stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    // Deliberately ahead of TickSlow, which returns early when
                    // nobody can see the wall. The objective chime has to reach
                    // the player who completed the objective, and that player is
                    // nearly always inside the facility with the row unobserved.
                    _monitorRowDirector?.TickObjectives();
                    _monitorRowDirector?.TickSlow();
                    double tickerElapsed = SlowTickElapsedMilliseconds(stepStart);
                    _monitorRowDirector?.RecordSlowTickCost(tickerElapsed);
                    RecordSlowTickPerfStep(9, stepStart);
                }
            }

            RecordSlowTickPerfPass(passStart);
        }

        private static double SlowTickElapsedMilliseconds(long startTicks)
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0 /
                System.Diagnostics.Stopwatch.Frequency;
        }

        private void RecordSlowTickPerfStep(int index, long startTicks)
        {
            if (index < 0 || index >= _slowTickPerfStepTotals.Length)
                return;

            double elapsed = SlowTickElapsedMilliseconds(startTicks);
            _slowTickPerfStepTotals[index] += elapsed;
            if (elapsed > _slowTickPerfStepMaxima[index])
                _slowTickPerfStepMaxima[index] = elapsed;
        }

        private void RecordSlowTickPerfPass(long passStart)
        {
            float now = Time.unscaledTime;
            if (_slowTickPerfWindowStartedAt < 0f)
            {
                _slowTickPerfWindowStartedAt = now;
                _nextSlowTickPerfReportAt = now + SlowTickPerfReportIntervalSeconds;
            }

            _slowTickPerfTotalMilliseconds += SlowTickElapsedMilliseconds(passStart);
            _slowTickPerfCalls++;
            if (now < _nextSlowTickPerfReportAt)
                return;

            double windowSeconds = Math.Max(0.001d, now - _slowTickPerfWindowStartedAt);
            int dominantIndex = 0;
            for (int i = 1; i < _slowTickPerfStepTotals.Length; i++)
            {
                if (_slowTickPerfStepTotals[i] > _slowTickPerfStepTotals[dominantIndex])
                    dominantIndex = i;
            }

            ShipSystemsBootstrap.Log.LogWarning(
                $"[LGUShipSystems.Perf] RunSlowTick window={windowSeconds:0.0}s calls={_slowTickPerfCalls} " +
                $"total={_slowTickPerfTotalMilliseconds:0.00}ms " +
                $"rate={_slowTickPerfTotalMilliseconds / windowSeconds:0.00}ms/s " +
                $"average={(_slowTickPerfCalls > 0 ? _slowTickPerfTotalMilliseconds / _slowTickPerfCalls : 0d):0.000}ms/call " +
                $"dominant={SlowTickPerfStepNames[dominantIndex]}:" +
                $"{_slowTickPerfStepTotals[dominantIndex]:0.00}ms total/" +
                $"{_slowTickPerfStepMaxima[dominantIndex]:0.00}ms max " +
                $"stableWorldEnsureCallsSuppressed={_stableWorldEnsureCallsSuppressed}.");

            Array.Clear(_slowTickPerfStepTotals, 0, _slowTickPerfStepTotals.Length);
            Array.Clear(_slowTickPerfStepMaxima, 0, _slowTickPerfStepMaxima.Length);
            _slowTickPerfTotalMilliseconds = 0d;
            _slowTickPerfCalls = 0;
            _stableWorldEnsureCallsSuppressed = 0;
            _slowTickPerfWindowStartedAt = now;
            _nextSlowTickPerfReportAt = now + SlowTickPerfReportIntervalSeconds;
        }

        internal bool ShouldArmOrbitFallbackFromQuotaRollover()
        {
            if (!RequisitionVotesEnabled()) return false;
            if (!IsServer() || !IsCompanyMoon()) return false;
            if (_voteActive || _quotaVoteQueued || _companySaleQuotaArmed) return false;
            if (TimeOfDay.Instance == null) return false;
            if (TimeOfDay.Instance.quotaFulfilled < TimeOfDay.Instance.profitQuota) return false;

            EnsureSaveLoaded(force: true);
            return HasAnyAvailableUpgrade();
        }

        internal void SetExternalMonitorTakeoverActive(bool active, Texture takeoverTexture = null)
        {
            if (_externalMonitorTakeoverActive == active &&
                (!active || _externalMonitorTakeoverTexture == takeoverTexture))
                return;

            _externalMonitorTakeoverActive = active;
            _externalMonitorTakeoverTexture = active ? takeoverTexture : null;
            // Camera binding first, and unconditionally on takeover start: the
            // bridge fans this out on the same frame, immediately before the
            // takeover's own monitor pass, so the material that pass captures
            // must already be the vanilla one, never the ceremony clone.
            if (active)
                _ceremonyCameraBinding.Release();
            _powerDisplay?.SetExternalTakeoverActive(active, takeoverTexture);
            _monitorStyler?.SetExternalTakeoverActive(active);
            _monitorRowDirector?.SetExternalTakeoverActive(active, takeoverTexture);

            // A takeover made every presentation consumer drop its binding, so
            // the handoff trackers must forget what was already delivered or a
            // still-open presentation would never be re-fanned-out after it.
            if (!active && _quotaPresentationActive)
            {
                _quotaPresentationFaceTexture = null;
                _quotaPresentationRibbonTexture = null;
            }
            ShipSystemsBootstrap.Log.LogInfo(active
                ? "[LGUShipSystems] External monitor takeover started; claimed monitor faces painted by the takeover texture."
                : "[LGUShipSystems] External monitor takeover ended; physical monitor refresh resumed.");

            // Replay whatever power state arrived while we were paused, so a
            // battery failure during a takeover isn't lost once it ends.
            if (!active && _powerVisualDeferred)
            {
                bool online = _deferredPowerVisualOnline;
                _powerVisualDeferred = false;
                ShipSystemsBootstrap.Log.LogInfo(
                    $"[LGUShipSystems] Replaying deferred ship power visual state (online={online}).");
                ApplyShipPowerVisualState(online);
            }
        }

        internal void UpdateExternalMonitorTakeoverTexture(Texture takeoverTexture)
        {
            if (!_externalMonitorTakeoverActive || takeoverTexture == null ||
                _externalMonitorTakeoverTexture == takeoverTexture)
                return;

            _externalMonitorTakeoverTexture = takeoverTexture;
            _powerDisplay?.UpdateExternalTakeoverTexture(takeoverTexture);
            _monitorRowDirector?.UpdateExternalTakeoverTexture(takeoverTexture);
        }

        // Scoped takeover for the two large lower monitors (MonitorWall/Cube.001)
        // only. CCTV renders exclusively to Cube.001, while every LGUShipSystems
        // physical overlay (fuel, quota, deadline) lives on the small-monitor
        // 'Cube' mesh and the power swap targets 'Cube'/'SingleScreen' — so this
        // scope pauses nothing. Kept separate from the full-wall takeover above,
        // which LGUMonitorTakeover still uses to tear down the whole wall.
        // Lets cooperating features (e.g. the quota unlock announcement) test
        // whether another system (CCTV) already owns the large-monitor scope
        // before claiming it themselves.
        internal bool IsPrimaryMonitorTakeoverActive => _primaryMonitorTakeoverActive;

        internal void SetPrimaryMonitorTakeoverActive(bool active)
        {
            if (_primaryMonitorTakeoverActive == active) return;

            _primaryMonitorTakeoverActive = active;
            ShipSystemsBootstrap.Log.LogInfo(active
                ? "[LGUShipSystems] Primary monitor takeover started (large monitors only); physical monitor overlays untouched."
                : "[LGUShipSystems] Primary monitor takeover ended.");

            if (!active && _primaryMapScreenPowerDeferred)
            {
                bool online = _deferredPrimaryMapScreenPowerOnline;
                _primaryMapScreenPowerDeferred = false;
                ShipSystemsBootstrap.Log.LogInfo(
                    $"[LGUShipSystems] Replaying deferred primary map-screen power state (online={online}).");
                ApplyPrimaryMapScreenPower(StartOfRound.Instance, online);
            }
        }

        internal bool IsQuotaPresentationActive => _quotaPresentationActive;

        /// <summary>
        /// A ship-wide presentation scope. While it is held, every claim-owned
        /// monitor surface shows a coordinated Company broadcast and none of
        /// them resume normal content, whatever their own refresh cadence would
        /// otherwise do. The reward itself stays on the lower-left large
        /// monitor, which the announcement owns through the primary scope.
        /// </summary>
        internal void SetQuotaPresentationActive(bool active, int quota = 0)
        {
            if (_quotaPresentationActive == active)
                return;

            _quotaPresentationActive = active;
            _quotaPresentationQuota = active ? quota : 0;
            _quotaPresentationFaceTexture = null;
            _quotaPresentationRibbonTexture = null;

            if (!active)
                _ceremonyCameraBinding.Release();
            _monitorRowDirector?.SetQuotaPresentationActive(active, _quotaPresentationQuota);
            _monitorStyler?.SetPresentationActive(
                active,
                "The Company",
                "QUOTA MET",
                "Authorized",
                "REWARDS");
            _powerDisplay?.SetPresentationActive(active, null);
            if (active)
                MaintainQuotaPresentation();

            ShipSystemsBootstrap.Log.LogInfo(active
                ? $"[LGUShipSystems] Quota presentation scope opened (quota {_quotaPresentationQuota}); all claimed monitor surfaces held."
                : "[LGUShipSystems] Quota presentation scope released; monitor surfaces restored.");
        }

        /// <summary>
        /// The broadcast tile is produced by the monitor row's card rig, which
        /// only renders on an observed frame, so the other faces pick it up as
        /// soon as it exists rather than at scope entry.
        /// </summary>
        private void MaintainQuotaPresentation()
        {
            if (!_quotaPresentationActive)
                return;

            // The ceremony ribbon outranks the static broadcast tile. Both are
            // handed off on texture change only; the per-frame offset travels
            // through TickQuotaCeremony instead.
            MonitorRowCeremonyRibbon ribbon = _monitorRowDirector != null
                ? _monitorRowDirector.CeremonyRibbon
                : default;
            if (ribbon.Texture != null)
            {
                if (!ReferenceEquals(ribbon.Texture, _quotaPresentationRibbonTexture))
                {
                    _quotaPresentationRibbonTexture = ribbon.Texture;
                    _quotaPresentationFaceTexture = null;
                    _monitorStyler?.SetPresentationRibbon(ribbon);
                    _powerDisplay?.SetPresentationRibbon(ribbon);
                }

                // The camera monitor has no claim to replay through, so its
                // bind rides every maintenance pass instead of the one-shot
                // texture handoff: a no-op once bound, an internally throttled
                // scene resolve while it is not. Held off the wall while a
                // takeover owns it or ship power is visually down.
                if (!_externalMonitorTakeoverActive && !_shipScreenPowerOff)
                    _ceremonyCameraBinding.Bind(ribbon, _monitorFaceMap);
                return;
            }

            if (_quotaPresentationRibbonTexture != null)
            {
                // The ribbon went away mid-ceremony (theme repaint, cache
                // invalidation). Fall back to the static broadcast until the
                // director republishes it; the camera monitor stays with the
                // broadcast through the switch rather than dropping back to its
                // feed, and BindStatic re-resolves it out of ribbon mode.
                _quotaPresentationRibbonTexture = null;
                _monitorStyler?.SetPresentationRibbon(default);
                _powerDisplay?.SetPresentationRibbon(default);
            }

            Texture face = _monitorRowDirector?.QuotaPresentationFaceTexture;
            if (face == null)
            {
                // Nothing to show anywhere yet: the card rig renders on an
                // observed frame. Hand the camera screen back until it does.
                _ceremonyCameraBinding.Release();
                return;
            }

            // The camera monitor has no claim to replay through, so its bind
            // rides every maintenance pass rather than the one-shot texture
            // handoff below. Held off the wall on the same terms as the ribbon.
            if (!_externalMonitorTakeoverActive && !_shipScreenPowerOff)
                _ceremonyCameraBinding.BindStatic(face);

            if (ReferenceEquals(face, _quotaPresentationFaceTexture))
                return;

            _quotaPresentationFaceTexture = face;
            _powerDisplay?.SetPresentationActive(true, face);
        }

        /// <summary>
        /// Pushes the ceremony marquee's travel to the middle-row faces. Runs
        /// every frame beside the row director's own tick, so it must cost two
        /// null-or-flag checks whenever the ceremony is not live.
        /// </summary>
        private void TickQuotaCeremony()
        {
            if (!_quotaPresentationActive || _quotaPresentationRibbonTexture == null)
                return;

            MonitorRowCeremonyRibbon ribbon = _monitorRowDirector != null
                ? _monitorRowDirector.CeremonyRibbon
                : default;
            if (ribbon.Texture == null)
                return;

            _monitorStyler?.UpdatePresentationScroll(ribbon.Offset);
            _powerDisplay?.UpdatePresentationScroll(ribbon.Offset);
            _ceremonyCameraBinding.UpdateScroll(ribbon.Offset);
        }

        internal void ForceRebindPowerDisplay()
        {
            _powerDisplay?.Destroy();
            _powerDisplay = null;
            ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Power display forced rebind scheduled.");
        }

        internal void ForceRebindMonitorWall()
        {
            // The wall's topology is changing; the camera binding's saved slot
            // may not survive it, so restore now while the renderer still does.
            _ceremonyCameraBinding.Release();
            _powerDisplay?.Destroy();
            _powerDisplay = null;
            _monitorStyler?.Destroy();
            _monitorStyler = null;
            _monitorRowDirector?.Destroy();
            _monitorRowDirector = null;
            _monitorFaceMap?.Invalidate("ship layout changed");
            ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems.MonitorRow] Full monitor-wall rebind scheduled.");
        }

        internal MonitorWallFaceMap MonitorFaceMap => _monitorFaceMap;
        internal MonitorRowDirector MonitorRowDirector => _monitorRowDirector;

        private void MarkPowerDisplayDirty()
        {
            _powerDisplay?.MarkDirty();
            _monitorRowDirector?.MarkFeedDirty();
        }

        internal void OnProfitQuotaRolledOver(bool armOrbitFallback)
        {
            ResetFuelForQuota();
            _quotaVoteQueued = false;
            _companySaleQuotaArmed = false;
            _companySaleProfit = 0;
            if (!RequisitionVotesEnabled())
            {
                _orbitFallbackArmed = false;
                _orbitFallbackAt = 0f;
                return;
            }
            if (armOrbitFallback)
            {
                _orbitFallbackArmed = true;
                _orbitFallbackAt = 0f;
                ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Quota rollover armed orbit fallback requisition.");
            }
            else
            {
                _orbitFallbackArmed = false;
                _orbitFallbackAt = 0f;
                LogVerbose("Profit quota rolled over; cleared any stale requisition arm.");
            }
        }

        internal void OnCompanySaleProcessed(int profit, int quotaBeforeSale)
        {
            if (!RequisitionVotesEnabled()) return;
            if (!IsServer() || !IsCompanyMoon()) return;
            if (_voteActive || _quotaVoteQueued || _companySaleQuotaArmed) return;
            if (profit <= 0 || TimeOfDay.Instance == null) return;

            int quota = TimeOfDay.Instance.profitQuota;
            int quotaAfterSale = TimeOfDay.Instance.quotaFulfilled;
            bool crossedQuota = quotaBeforeSale < quota && quotaAfterSale >= quota;
            if (!crossedQuota) return;

            EnsureSaveLoaded(force: true);
            if (!HasAnyAvailableUpgrade())
            {
                ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Company sale completed quota, but no requisition upgrades remain.");
                return;
            }

            _companySaleQuotaArmed = true;
            _companySaleProfit = profit;
            ShipSystemsBootstrap.Log.LogInfo(
                $"[LGUShipSystems] Company sale armed requisition: before={quotaBeforeSale}, after={quotaAfterSale}, quota={quota}, profit={profit}.");
        }

        internal void OnCompanyCreditsAccepted(int creditsEarned)
        {
            if (!RequisitionVotesEnabled()) return;
            if (!IsServer() || !IsCompanyMoon()) return;
            if (!_companySaleQuotaArmed || _voteActive) return;
            if (_companySaleProfit > 0 && creditsEarned != _companySaleProfit) return;

            _companySaleQuotaArmed = false;
            _companySaleProfit = 0;
            _orbitFallbackArmed = false;
            _quotaVoteQueued = true;
            _orbitFallbackAt = Time.realtimeSinceStartup + Mathf.Max(0f, ShipSystemsBootstrap.RequisitionPopupDelay.Value);
            ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Company acceptance displayed. Requisition vote queued.");
        }

        internal void OnShipReadyToLand()
        {
            EnsureSaveLoaded(force: true);
            bool armOrbitFallback = RequisitionVotesEnabled() && _orbitFallbackArmed;
            ResetRunState(fullPower: true);
            ResetRouteAuthorizationStateForOrbit();
            FuelSourceSpawner.ClearRoundSource();
            _fuelChuteOpen = false;
            _fuelChuteIdleCloseAt = 0f;
            if (armOrbitFallback)
            {
                _orbitFallbackArmed = true;
                _quotaVoteQueued = true;
                _orbitFallbackAt = Time.realtimeSinceStartup + Mathf.Max(2f, ShipSystemsBootstrap.OrbitFallbackDelay.Value);
                ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Ship reached orbit. Delayed requisition fallback queued.");
            }
            BroadcastPowerState();
            BroadcastFuelState();
            BroadcastUpgradeState();

            if (_pendingLayout != ShipLayoutType.Vanilla && _pendingLayout != _appliedLayoutThisSession)
            {
                HUDManager.Instance?.DisplayTip(
                    "SHIP REFIT QUEUED",
                    "Structural changes will apply when you next depart for a moon.",
                    isWarning: false);
            }
        }

        internal void OnShipLeaving()
        {
            FuelSourceSpawner.ClearRoundSource();
            _batteryStation?.ClearRuntimeVisuals();
        }

        internal void OnDisconnected()
        {
            _quotaVoteQueued = false;
            _voteActive = false;
            _companySaleQuotaArmed = false;
            _companySaleProfit = 0;
            _orbitFallbackArmed = false;
            _orbitFallbackAt = 0f;
            _localVoteSubmitted = false;
            _lastBatteryFeedbackAt = 0f;
            _fuelInitialized = false;
            // The controller is DontDestroyOnLoad, so the replicated latch would carry a
            // previous host's setting into the next session. Drop it back to the local
            // config until a new host's MsgFuelState arrives.
            _fuelSystemEnabled = true;
            _fuelSystemEnabledReplicated = false;
            _fuel = 0f;
            // Pending unlanded route fuel is session-only. Because visible fuel is
            // not debited until landing, disconnect/reload safely drops the hold.
            ClearReservedFuelRoute(refundFuel: false, broadcast: false);
            _currentFuelConstellationKey = string.Empty;
            ClearPendingRouteFuelAuthorization();
            ShipFuelSourceAssignments.Clear();
            FuelRouteConstellationIndexCache.Clear();
            FuelSourceSpawner.ClearRoundSource();
            _fuelChuteOpen = false;
            _fuelChuteIdleCloseAt = 0f;
            StopBatteryFailureSequences();
            SetShipAlarmAnimation(active: false);
            _criticalAlert.Hide();
            _votesByClient.Clear();
            _voteUi?.HideImmediate();
            _ceremonyCameraBinding.Release();
            _powerDisplay?.Destroy();
            _powerDisplay = null;
            UnregisterNetworkHandlers();
        }

        private void ResetRouteAuthorizationStateForOrbit()
        {
            StartOfRound start = StartOfRound.Instance;
            bool clearedStartFlags = false;
            if (start != null)
            {
                if (start.travellingToNewLevel)
                {
                    start.travellingToNewLevel = false;
                    clearedStartFlags = true;
                }

                if (start.beganLoadingNewLevel)
                {
                    start.beganLoadingNewLevel = false;
                    clearedStartFlags = true;
                }
            }

            RoundManager round = RoundManager.Instance;
            bool clearedDungeonFlag = false;
            if (round != null && round.dungeonIsGenerating)
            {
                round.dungeonIsGenerating = false;
                clearedDungeonFlag = true;
            }

            bool hadReservation = _reservedRouteFuel > 0f || !string.IsNullOrEmpty(_reservedFuelRouteKey);
            bool hadPendingAuthorization = _pendingRouteFuelAuthorization ||
                _pendingRouteFuelRouteIndex >= 0 ||
                !string.IsNullOrEmpty(_pendingRouteFuelRouteKey);

            ClearReservedFuelRoute(refundFuel: false, broadcast: false);
            ClearPendingRouteFuelAuthorization();
            ResetTerminalRouteCooldown();

            if (clearedStartFlags || clearedDungeonFlag || hadReservation || hadPendingAuthorization)
            {
                ShipSystemsBootstrap.Log.LogInfo(
                    "[LGUShipSystems.Fuel] Cleared stale route state at orbit: " +
                    $"startFlags={clearedStartFlags}, dungeon={clearedDungeonFlag}, " +
                    $"reservation={hadReservation}, pending={hadPendingAuthorization}.");
            }
        }

        /// <summary>
        /// Host-authoritative. Side-effecting: begins the queued refit when one is due.
        /// Callers must gate on <see cref="IsServerRuntime"/> — a client running this
        /// would start a local-only refit and swallow its own start-lever RPC.
        /// </summary>
        internal bool ShouldBlockShipStart()
        {
            if (!IsServerRuntime())
                return false;

            if (TryBeginQueuedRefitTransition())
                return true;

            return RequisitionVotesEnabled() && (_voteActive || _quotaVoteQueued);
        }

        /// <summary>
        /// Read-only view of the same hold for clients, evaluated purely from replicated
        /// state so the HUD tip stays truthful without the client deciding anything.
        /// </summary>
        internal bool HasReplicatedShipStartHold()
        {
            if (RequisitionVotesEnabled() && (_voteActive || _quotaVoteQueued))
                return true;
            if (_refitTransitionQueued || ShipRefitTransition.IsRunning)
                return true;
            return _pendingLayout != ShipLayoutType.Vanilla && _pendingLayout != _appliedLayoutThisSession;
        }

        internal bool ShouldBlockShipDeparture()
        {
            return (RequisitionVotesEnabled() && (_voteActive || _quotaVoteQueued)) || _batteryBroken || !_shipPowerOnline;
        }

        internal bool ShouldBlockAutomaticShipDeparture()
        {
            // End-of-day autopilot still flies with a destroyed battery; only
            // requisition votes hold the ship in place.
            return RequisitionVotesEnabled() && (_voteActive || _quotaVoteQueued);
        }

        internal string GetShipLockReason()
        {
            if (RequisitionVotesEnabled() && (_voteActive || _quotaVoteQueued))
                return "Company requisition is awaiting crew selection.";
            if (_refitTransitionQueued || ShipRefitTransition.IsRunning)
                return "Ship refit is in progress. Structural systems are rebooting.";
            if (_pendingLayout != ShipLayoutType.Vanilla && _pendingLayout != _appliedLayoutThisSession)
                return "Ship refit queued. Structural systems must reload before departure.";
            if (_batteryBroken || !_shipPowerOnline)
                return "Ship power is offline. Dock the apparatus into the exterior battery socket.";
            return "Ship systems are not cleared.";
        }

        internal bool HasUpgrade(ShipUpgradeId upgrade)
        {
            return GetUpgradeLevel(upgrade) > 0;
        }

        internal int GetUpgradeLevel(ShipUpgradeId upgrade)
        {
            return _upgradeLevels.TryGetValue(upgrade, out int level) ? level : 0;
        }

        private static bool _widerShipModMissingWarned;
        private static bool _twoStoryShipModMissingWarned;

        internal ShipLayoutType GetComputedLayout()
        {
            bool widerPurchased = HasUpgrade(ShipUpgradeId.WiderShip);
            bool twoStoryPurchased = HasUpgrade(ShipUpgradeId.TwoStoryShip);

            // #429: a purchased layout upgrade whose mod is no longer installed degrades to
            // vanilla for layout purposes only - the purchase itself stays in save data so the
            // layout resumes if the mod comes back.
            bool w = widerPurchased && ShipLayoutModIntegration.WiderShipInstalled;
            bool t = twoStoryPurchased && ShipLayoutModIntegration.TwoStoryShipInstalled;

            if (widerPurchased && !w && !_widerShipModMissingWarned)
            {
                _widerShipModMissingWarned = true;
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] Wider Ship upgrade purchased but Wider Ship Mod is not installed; layout degraded to vanilla.");
            }

            if (twoStoryPurchased && !t && !_twoStoryShipModMissingWarned)
            {
                _twoStoryShipModMissingWarned = true;
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] 2-Story Ship upgrade purchased but 2 Story Ship is not installed; layout degraded to vanilla.");
            }

            if (w && t) return ShipLayoutType.WiderAndTwoStory;
            if (w) return ShipLayoutType.Wider;
            if (t) return ShipLayoutType.TwoStory;
            return ShipLayoutType.Vanilla;
        }

        internal void RefreshUpgradeStateForTerminal()
        {
            EnsureNetworkHandlers();
            EnsureSaveLoaded(force: true);
        }

        internal int GetUpgradePurchaseCost(ShipUpgradeId upgrade)
        {
            switch (upgrade)
            {
                case ShipUpgradeId.WiderShip:
                    return Mathf.Max(0, ShipSystemsBootstrap.WiderShipUpgradeCost != null ? ShipSystemsBootstrap.WiderShipUpgradeCost.Value : 500);
                case ShipUpgradeId.TwoStoryShip:
                    return Mathf.Max(0, ShipSystemsBootstrap.TwoStoryShipUpgradeCost != null ? ShipSystemsBootstrap.TwoStoryShipUpgradeCost.Value : 600);
                case ShipUpgradeId.Turret:
                    return Mathf.Max(0, ShipSystemsBootstrap.TurretUpgradeCost != null ? ShipSystemsBootstrap.TurretUpgradeCost.Value : 300);
                default:
                    return Mathf.Max(0, ShipSystemsBootstrap.ShipUpgradeCost != null ? ShipSystemsBootstrap.ShipUpgradeCost.Value : 300);
            }
        }

        internal bool IsUpgradeAvailableForPurchase(ShipUpgradeId upgrade)
        {
            EnsureSaveLoaded();
            return IsUpgradeAvailable(upgrade);
        }

        internal bool HasAnyAvailableUpgradeForPurchase()
        {
            EnsureSaveLoaded();
            return HasAnyAvailableUpgrade();
        }

        internal ShipUpgradePurchaseResult TryPurchaseUpgradeFromTerminal(
            ShipUpgradeId upgrade,
            Terminal terminal,
            out int cost)
        {
            cost = GetUpgradePurchaseCost(upgrade);
            EnsureNetworkHandlers();
            EnsureSaveLoaded(force: true);

            if (upgrade == ShipUpgradeId.None)
                return ShipUpgradePurchaseResult.NotAvailable;

            if (IsServer())
                return ServerPurchaseUpgrade(upgrade, terminal, out cost);

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null || !nm.IsClient || !nm.IsListening)
                return ShipUpgradePurchaseResult.NetworkUnavailable;

            SendUpgradePurchaseRequest(upgrade);
            return ShipUpgradePurchaseResult.RequestSent;
        }

        internal bool TrySpendPower(float amount, string reason)
        {
            if (amount <= 0f) return true;
            if (!_shipPowerOnline || _batteryBroken) return false;
            if (_power + 0.001f < amount) return false;

            _power = Mathf.Clamp(_power - amount, 0f, GetPowerCapacity());
            MarkPowerDisplayDirty();
            if (_power <= 0f)
            {
                BreakBattery($"{reason} depleted ship power");
            }
            BroadcastPowerState();
            LogVerbose($"Spent {amount:0.0} power ({reason}). Remaining={_power:0.0}.");
            return true;
        }

        internal ShipFuelQuote GetFuelQuote(ShipFuelRouteRequest request, int[] constellationRouteIndexes)
        {
            if (!FuelSystemEnabled)
                return DisabledFuelQuote();

            EnsureFuelInitialized();
            FuelRouteConstellationIndexCache.Remember(request.ConstellationKey, constellationRouteIndexes);

            bool emergencyRoute = ShipFuelConfig.IsEmergencyMoon(request.MoonName);
            string currentFuelConstellationKey = ResolveCurrentFuelConstellationKey();
            bool hasRequestConstellationKey = request.ConstellationKey.Length > 0;
            bool currentConstellation = request.IsCompanyMoon ||
                (hasRequestConstellationKey
                 && currentFuelConstellationKey.Length > 0
                 && string.Equals(currentFuelConstellationKey, request.ConstellationKey, StringComparison.OrdinalIgnoreCase));

            float entryCost = currentConstellation || emergencyRoute
                ? 0f
                : ShipFuelConfig.GetConstellationEntryFuelCost(request.ConstellationName);
            float moonCost = ShipFuelConfig.GetMoonFuelCostForConstellation(request.ConstellationName, request.IsCompanyMoon);
            if (request.IsCompanyMoon)
                entryCost = 0f;

            float reservedForSameRoute = string.Equals(_reservedFuelRouteKey, request.RouteKey, StringComparison.Ordinal)
                ? _reservedRouteFuel
                : 0f;
            float available = Mathf.Clamp(_fuel, 0f, FuelCapacity);
            float total = entryCost + moonCost;
            bool affordable = available + 0.001f >= total;
            bool hasFuelSource = ShipFuelSourceAssignments.HasSource(
                request.RouteIndex,
                request.ConstellationKey,
                constellationRouteIndexes,
                GetFuelGenerationSeed());

            string denial = affordable
                ? string.Empty
                : $"Insufficient ship fuel. Required {Mathf.CeilToInt(total)}, available {Mathf.FloorToInt(available)}.";

            return new ShipFuelQuote(
                fuelSystemAvailable: true,
                isAffordable: affordable,
                isCurrentConstellation: currentConstellation,
                hasFuelSource: hasFuelSource,
                fuelAvailable: available,
                fuelCapacity: FuelCapacity,
                reservedFuel: reservedForSameRoute,
                entryFuelCost: entryCost,
                moonFuelCost: moonCost,
                routeKey: request.RouteKey,
                constellationKey: request.ConstellationKey,
                constellationName: request.ConstellationName,
                denialText: denial);
        }

        internal bool TryReserveFuelForRoute(ShipFuelRouteRequest request, int[] constellationRouteIndexes, out ShipFuelQuote quote)
        {
            if (!FuelSystemEnabled)
            {
                quote = DisabledFuelQuote();
                return true;
            }

            EnsureFuelInitialized();
            quote = GetFuelQuote(request, constellationRouteIndexes);
            if (string.Equals(_reservedFuelRouteKey, request.RouteKey, StringComparison.Ordinal) &&
                Mathf.Abs(_reservedRouteFuel - quote.TotalFuelCost) <= 0.001f)
            {
                return quote.IsAffordable;
            }

            ClearReservedFuelRoute(refundFuel: false, broadcast: false);
            quote = GetFuelQuote(request, constellationRouteIndexes);
            if (!quote.IsAffordable)
            {
                BroadcastFuelState();
                return false;
            }

            _reservedRouteFuel = Mathf.Max(0f, quote.TotalFuelCost);
            _reservedFuelRoute = request;
            _reservedFuelRouteKey = request.RouteKey;
            MarkPowerDisplayDirty();
            BroadcastFuelState();
            LogVerbose($"Route fuel {_reservedRouteFuel:0.0} pending landing for route {request.MoonName}. Visible fuel={_fuel:0.0}.");
            return true;
        }

        internal bool CommitReservedFuelRoute(ShipFuelRouteRequest request)
        {
            EnsureFuelInitialized();
            bool matchedReservation = string.Equals(_reservedFuelRouteKey, request.RouteKey, StringComparison.Ordinal);
            if (matchedReservation)
            {
                BroadcastFuelState();
                return true;
            }

            return false;
        }

        internal void CancelReservedFuelRoute()
        {
            ClearReservedFuelRoute(refundFuel: false, broadcast: true);
        }

        internal float AddFuel(float amount, string source)
        {
            if (!FuelSystemEnabled)
                return 0f;

            EnsureFuelInitialized();
            if (amount <= 0f)
                return 0f;

            float before = _fuel;
            _fuel = Mathf.Clamp(_fuel + amount, 0f, FuelCapacity);
            float added = _fuel - before;
            if (added > 0f)
            {
                MarkPowerDisplayDirty();
                BroadcastFuelState();
                LogVerbose($"Added {added:0.0} fuel from {source}. Fuel={_fuel:0.0}/{FuelCapacity:0.0}.");
            }

            return added;
        }

        internal bool CurrentLevelHasFuelSource()
        {
            if (!FuelSystemEnabled)
                return false;

            StartOfRound start = StartOfRound.Instance;
            SelectableLevel level = start?.currentLevel;
            if (start == null || level == null)
                return false;

            int routeIndex = start.currentLevelID;
            string constellationKey;
            int[] routeIndexes;

            if (ShipFuelConstellationMap.TryResolveRoute(
                    routeIndex,
                    level,
                    start.levels,
                    out string resolvedKey,
                    out _,
                    out int[] resolvedRouteIndexes))
            {
                constellationKey = resolvedKey ?? string.Empty;
                routeIndexes = resolvedRouteIndexes ?? Array.Empty<int>();
                _currentFuelConstellationKey = constellationKey;
            }
            else if (FuelRouteConstellationIndexCache.TryGetConstellationKeyForRoute(routeIndex, out string cachedKey))
            {
                constellationKey = cachedKey ?? string.Empty;
                routeIndexes = FuelRouteConstellationIndexCache.GetRouteIndexes(constellationKey);
                _currentFuelConstellationKey = constellationKey;
            }
            else
            {
                constellationKey = string.IsNullOrWhiteSpace(_currentFuelConstellationKey)
                    ? ShipFuelConfig.NormalizeKey(level.PlanetName)
                    : _currentFuelConstellationKey;
                routeIndexes = FuelRouteConstellationIndexCache.GetRouteIndexes(constellationKey);
            }

            if (routeIndexes == null || routeIndexes.Length == 0)
                routeIndexes = routeIndex >= 0
                    ? new[] { routeIndex }
                    : FuelRouteConstellationIndexCache.GetKnownRouteIndexesOrFallback(start.levels);

            return ShipFuelSourceAssignments.HasSource(
                routeIndex,
                constellationKey,
                routeIndexes,
                GetFuelGenerationSeed());
        }

        internal bool CommitReservedFuelRouteIndex(int routeIndex)
        {
            EnsureFuelInitialized();
            if (_reservedFuelRouteKey.Length == 0 || _reservedFuelRoute.RouteIndex != routeIndex)
                return false;

            return CommitReservedFuelRoute(_reservedFuelRoute);
        }

        internal bool TryAuthorizeRouteChangeFromServer(int routeIndex, out string denialText)
        {
            denialText = string.Empty;
            if (!IsServer() || !FuelSystemEnabled)
                return true;

            if (!TryBuildServerRouteRequest(routeIndex, out ShipFuelRouteRequest request, out int[] constellationRouteIndexes))
                return true;

            StartOfRound start = StartOfRound.Instance;
            if (start != null && start.currentLevelID == routeIndex)
                return true;

            if (!TryReserveFuelForRoute(request, constellationRouteIndexes, out ShipFuelQuote quote))
            {
                denialText = quote.DenialText;
                ResetTerminalRouteCooldown();
                BroadcastFuelRouteDenied(denialText);
                return false;
            }

            _pendingRouteFuelAuthorization = true;
            _pendingRouteFuelRouteIndex = routeIndex;
            _pendingRouteFuelPreviousLevelIndex = start != null ? start.currentLevelID : -1;
            _pendingRouteFuelRouteKey = request.RouteKey;
            return true;
        }

        internal void CompleteAuthorizedRouteChangeFromServer(int routeIndex, bool originalRan)
        {
            if (!IsServer() || !_pendingRouteFuelAuthorization || _pendingRouteFuelRouteIndex != routeIndex)
                return;

            bool accepted = originalRan &&
                string.Equals(_reservedFuelRouteKey, _pendingRouteFuelRouteKey, StringComparison.Ordinal) &&
                RouteRpcStartedTravel(routeIndex);
            if (accepted)
            {
                CommitReservedFuelRoute(_reservedFuelRoute);
                ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems.Fuel] Route fuel pending landing for route {routeIndex}: charge={_reservedRouteFuel:0.0}, visible={_fuel:0.0}/{FuelCapacity:0.0}.");
            }
            else
            {
                ClearReservedFuelRoute(refundFuel: false, broadcast: true);
                ResetTerminalRouteCooldown();
                ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems.Fuel] Dropped pending route fuel for route {routeIndex}; vanilla route change was not accepted.");
            }

            ClearPendingRouteFuelAuthorization();
        }

        private bool RouteRpcStartedTravel(int routeIndex)
        {
            StartOfRound start = StartOfRound.Instance;
            if (start == null)
                return false;

            if (start.travellingToNewLevel)
                return true;

            return start.currentLevelID == routeIndex &&
                _pendingRouteFuelPreviousLevelIndex != routeIndex;
        }

        internal void OnShipLanded()
        {
            if (!IsServer() || !IsLandedOnMoon())
                return;

            ApplyReservedRouteFuelChargeOnLanding();
        }

        private bool ApplyReservedRouteFuelChargeOnLanding()
        {
            if (!FuelSystemEnabled)
                return false;

            EnsureFuelInitialized();
            if (string.IsNullOrEmpty(_reservedFuelRouteKey))
                return false;

            StartOfRound start = StartOfRound.Instance;
            int landedRouteIndex = start != null ? start.currentLevelID : -1;
            if (landedRouteIndex >= 0 &&
                _reservedFuelRoute.RouteIndex >= 0 &&
                landedRouteIndex != _reservedFuelRoute.RouteIndex)
            {
                ShipSystemsBootstrap.Log.LogWarning(
                    $"[LGUShipSystems.Fuel] Dropped pending route fuel for route {_reservedFuelRoute.RouteIndex}; landed route is {landedRouteIndex}.");
                ClearReservedFuelRoute(refundFuel: false, broadcast: true);
                return false;
            }

            ShipFuelRouteRequest route = _reservedFuelRoute;
            float charge = Mathf.Max(0f, _reservedRouteFuel);
            _fuel = Mathf.Clamp(_fuel - charge, 0f, FuelCapacity);
            _currentFuelConstellationKey = route.ConstellationKey;
            _reservedRouteFuel = 0f;
            _reservedFuelRoute = default;
            _reservedFuelRouteKey = string.Empty;
            MarkPowerDisplayDirty();
            BroadcastFuelState();
            ShipSystemsBootstrap.Log.LogInfo(
                $"[LGUShipSystems.Fuel] Charged {charge:0.0} fuel on landing at {route.MoonName}. Fuel={_fuel:0.0}/{FuelCapacity:0.0}.");
            return true;
        }

        internal void BroadcastFuelChuteFeedback(int added, int requested)
        {
            if (!IsServer())
                return;

            using (FastBufferWriter writer = new FastBufferWriter(sizeof(int) * 2, Allocator.Temp))
            {
                writer.WriteValueSafe(added);
                writer.WriteValueSafe(requested);
                SendToAll(MsgFuelChuteFeedback, writer);
            }
        }

        internal void RequestFuelChuteToggle()
        {
            if (!FuelSystemEnabled)
                return;

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer)
            {
                SetFuelChuteOpen(!FuelChuteOpen, broadcast: nm != null && nm.IsListening, resetIdleTimer: true);
                return;
            }

            using (FastBufferWriter writer = new FastBufferWriter(1, Allocator.Temp))
            {
                SendToServer(MsgFuelChuteToggleRequest, writer);
            }
        }

        internal void NotifyFuelChuteFuelDeposited()
        {
            if (!IsServer() || !_fuelChuteOpen)
                return;

            _fuelChuteIdleCloseAt = Time.realtimeSinceStartup + FuelChuteController.IdleCloseSeconds;
            BroadcastFuelChuteState();
        }

        private void ServerTickFuelChute()
        {
            // Still ticked while fuel is disabled: a hatch restored open from an older
            // save has to be closed rather than left swallowing items for no fuel.
            if (_fuelChuteOpen && !FuelSystemEnabled)
            {
                SetFuelChuteOpen(false, broadcast: true, resetIdleTimer: false);
                return;
            }

            if (!_fuelChuteOpen || _fuelChuteIdleCloseAt <= 0f)
                return;

            if (Time.realtimeSinceStartup >= _fuelChuteIdleCloseAt)
                SetFuelChuteOpen(false, broadcast: true, resetIdleTimer: false);
        }

        private void SetFuelChuteOpen(bool open, bool broadcast, bool resetIdleTimer)
        {
            // A chute left over from a save made with fuel enabled must go inert, not
            // stay a hatch that swallows items for zero fuel.
            if (open && !FuelSystemEnabled)
                open = false;

            if (open)
                _fuelChuteIdleCloseAt = Time.realtimeSinceStartup + FuelChuteController.IdleCloseSeconds;
            else
                _fuelChuteIdleCloseAt = 0f;

            bool changed = _fuelChuteOpen != open;
            _fuelChuteOpen = open;
            _fuelChute?.SetOpenLocal(open, immediate: false);

            if (broadcast && (changed || resetIdleTimer))
                BroadcastFuelChuteState();
        }

        private void BroadcastFuelChuteState()
        {
            using (FastBufferWriter writer = new FastBufferWriter(1, Allocator.Temp))
            {
                writer.WriteValueSafe(_fuelChuteOpen);
                SendToAll(MsgFuelChuteState, writer);
            }
        }
        private ShipFuelQuote DisabledFuelQuote()
        {
            return new ShipFuelQuote(
                fuelSystemAvailable: false,
                isAffordable: true,
                isCurrentConstellation: true,
                hasFuelSource: false,
                fuelAvailable: FuelCapacity,
                fuelCapacity: FuelCapacity,
                reservedFuel: 0f,
                entryFuelCost: 0f,
                moonFuelCost: 0f,
                routeKey: string.Empty,
                constellationKey: string.Empty,
                constellationName: string.Empty,
                denialText: string.Empty);
        }

        internal ShipFuelQuote GetServerRouteQuote(int routeIndex)
        {
            if (!FuelSystemEnabled)
                return DisabledFuelQuote();

            return TryBuildServerRouteRequest(routeIndex, out ShipFuelRouteRequest request, out int[] constellationRouteIndexes)
                ? GetFuelQuote(request, constellationRouteIndexes)
                : new ShipFuelQuote(
                    fuelSystemAvailable: false,
                    isAffordable: true,
                    isCurrentConstellation: true,
                    hasFuelSource: false,
                    fuelAvailable: FuelCapacity,
                    fuelCapacity: FuelCapacity,
                    reservedFuel: 0f,
                    entryFuelCost: 0f,
                    moonFuelCost: 0f,
                    routeKey: string.Empty,
                    constellationKey: string.Empty,
                    constellationName: string.Empty,
                    denialText: string.Empty);
        }

        private string ResolveCurrentFuelConstellationKey()
        {
            if (!string.IsNullOrWhiteSpace(_currentFuelConstellationKey))
                return _currentFuelConstellationKey;

            StartOfRound start = StartOfRound.Instance;
            if (start == null)
                return string.Empty;

            SelectableLevel[] levels = start.levels;
            int routeIndex = start.currentLevelID;
            SelectableLevel level = ResolveSelectableLevel(levels, routeIndex) ?? start.currentLevel;
            if (level == null)
                return string.Empty;

            if (ShipFuelConstellationMap.TryResolveRoute(
                    routeIndex,
                    level,
                    levels,
                    out string constellationKey,
                    out string constellationName,
                    out int[] routeIndexes))
            {
                _currentFuelConstellationKey = constellationKey ?? string.Empty;
                FuelRouteConstellationIndexCache.Remember(_currentFuelConstellationKey, routeIndexes);
                return _currentFuelConstellationKey;
            }

            _currentFuelConstellationKey = ShipFuelConfig.NormalizeKey(level.PlanetName);
            return _currentFuelConstellationKey;
        }

        private bool TryBuildServerRouteRequest(int routeIndex, out ShipFuelRouteRequest request, out int[] constellationRouteIndexes)
        {
            request = default;
            constellationRouteIndexes = Array.Empty<int>();
            StartOfRound start = StartOfRound.Instance;
            SelectableLevel[] levels = start?.levels;
            SelectableLevel level = ResolveSelectableLevel(levels, routeIndex);
            if (level == null)
                return false;

            string constellationKey;
            bool knownConstellation = ShipFuelConstellationMap.TryResolveRoute(
                routeIndex,
                level,
                levels,
                out constellationKey,
                out string constellationName,
                out constellationRouteIndexes);
            if (!knownConstellation)
                knownConstellation = FuelRouteConstellationIndexCache.TryGetConstellationKeyForRoute(routeIndex, out constellationKey);
            if (!knownConstellation || string.IsNullOrWhiteSpace(constellationKey))
                constellationKey = "frontier";

            if (constellationRouteIndexes == null || constellationRouteIndexes.Length == 0)
            {
                constellationRouteIndexes = knownConstellation
                    ? FuelRouteConstellationIndexCache.GetRouteIndexes(constellationKey)
                    : FuelRouteConstellationIndexCache.GetKnownRouteIndexesOrFallback(levels);
            }

            request = new ShipFuelRouteRequest(
                routeIndex,
                level.levelID,
                level.PlanetName,
                level.riskLevel,
                constellationKey,
                knownConstellation && !string.IsNullOrWhiteSpace(constellationName) ? constellationName : constellationKey,
                ShipFuelConfig.IsCompanyMoonName(level.PlanetName));
            return true;
        }

        private static SelectableLevel ResolveSelectableLevel(SelectableLevel[] levels, int routeIndex)
        {
            if (levels == null)
                return null;
            if (routeIndex >= 0 && routeIndex < levels.Length)
                return levels[routeIndex];
            for (int i = 0; i < levels.Length; i++)
            {
                SelectableLevel level = levels[i];
                if (level != null && level.levelID == routeIndex)
                    return level;
            }

            return null;
        }

        private void EnsureFuelInitialized()
        {
            if (_fuelInitialized)
                return;

            _fuelInitialized = true;
            _fuel = FuelCapacity;
            _reservedRouteFuel = 0f;
            _reservedFuelRoute = default;
            _reservedFuelRouteKey = string.Empty;
            _currentFuelConstellationKey = string.Empty;
            MarkPowerDisplayDirty();
        }

        private void ResetFuelForQuota()
        {
            _fuelInitialized = true;
            _fuel = FuelCapacity;
            ClearReservedFuelRoute(refundFuel: false, broadcast: false);
            _currentFuelConstellationKey = string.Empty;
            ShipFuelSourceAssignments.Clear();
            FuelRouteConstellationIndexCache.Clear();
            MarkPowerDisplayDirty();
            BroadcastFuelState();
            LogVerbose("Quota completed; ship fuel refilled.");
        }

        private void ClearReservedFuelRoute(bool refundFuel, bool broadcast)
        {
            // Reservations are bookkeeping holds only. Fuel is charged by
            // ApplyReservedRouteFuelChargeOnLanding, so cancellation never refunds.
            _reservedRouteFuel = 0f;
            _reservedFuelRoute = default;
            _reservedFuelRouteKey = string.Empty;

            if (broadcast)
            {
                MarkPowerDisplayDirty();
                BroadcastFuelState();
            }
        }

        private void ClearPendingRouteFuelAuthorization()
        {
            _pendingRouteFuelAuthorization = false;
            _pendingRouteFuelRouteIndex = -1;
            _pendingRouteFuelPreviousLevelIndex = -1;
            _pendingRouteFuelRouteKey = string.Empty;
        }

        private static void ResetTerminalRouteCooldown()
        {
            Terminal terminal = FindObjectOfType<Terminal>();
            if (terminal != null)
                terminal.useCreditsCooldown = false;
        }

        private int GetFuelGenerationSeed()
        {
            unchecked
            {
                int seed = 7103;
                if (TimeOfDay.Instance != null)
                    seed = (seed * 397) ^ TimeOfDay.Instance.timesFulfilledQuota;
                return seed;
            }
        }

        internal bool TrySpendTurretShotPower()
        {
            EnsureSaveLoaded();
            if (!HasUpgrade(ShipUpgradeId.Turret)) return false;

            float percent = ShipSystemsBootstrap.TurretShotPowerCostPercent != null
                ? ShipSystemsBootstrap.TurretShotPowerCostPercent.Value
                : 10f;
            float amount = GetPowerCapacity() * Mathf.Clamp(percent, 0f, 100f) / 100f;
            return TrySpendPower(amount, "turret shot");
        }

        internal void PredictAcceptedTurretShotPowerSpend()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer)
                return;
            if (!_shipPowerOnline || _batteryBroken)
                return;

            float percent = ShipSystemsBootstrap.TurretShotPowerCostPercent != null
                ? ShipSystemsBootstrap.TurretShotPowerCostPercent.Value
                : 10f;
            float amount = GetPowerCapacity() * Mathf.Clamp(percent, 0f, 100f) / 100f;
            if (amount <= 0f)
                return;

            _power = Mathf.Clamp(_power - amount, 0f, GetPowerCapacity());
            MarkPowerDisplayDirty();
            LogVerbose($"Predicted turret shot power spend locally. Remaining={_power:0.0}.");
        }

        internal bool IsSabotageEligible()
        {
            return true;
        }

        internal bool IsBatterySabotageAvailable()
        {
            return IsLandedOnMoon() && IsSabotageEligible() && !_batteryBroken && _shipPowerOnline;
        }

        internal bool TryGetBatterySocketPosition(out Vector3 position)
        {
            position = Vector3.zero;
            return _batteryStation != null && _batteryStation.TryGetSocketWorldPosition(out position);
        }

        internal bool TryGetBatterySabotagePosition(out Vector3 position)
        {
            position = Vector3.zero;
            return _batteryStation != null && _batteryStation.TryGetSabotageWorldPosition(out position);
        }

        internal void StartBatteryDebugPlacement(string layoutName)
        {
            EnsureBatteryStationForDebug()?.StartDebugPlacement(layoutName);
        }

        internal void ShowBatteryDebugPreview()
        {
            EnsureBatteryStationForDebug()?.ShowDebugPreview();
        }

        internal void ClearBatteryDebugPreview()
        {
            EnsureBatteryStationForDebug()?.ClearDebugPreview();
        }

        internal string GetBatteryDebugStatus()
        {
            ExternalBatteryStation station = EnsureBatteryStationForDebug();
            return station != null ? station.GetDebugStatus() : "battery station unavailable";
        }

        internal void RotateBatteryDebugPlacement(float xDegrees, float yDegrees, float zDegrees)
        {
            EnsureBatteryStationForDebug()?.RotateDebugPlacement(xDegrees, yDegrees, zDegrees);
        }

        internal void SetBatteryDebugPlacementScale(float uniformScale)
        {
            EnsureBatteryStationForDebug()?.SetDebugPlacementScale(uniformScale);
        }

        private ExternalBatteryStation EnsureBatteryStationForDebug()
        {
            if (_batteryStation == null)
                _batteryStation = new ExternalBatteryStation(this);

            _batteryStation.Ensure();
            return _batteryStation;
        }

        internal void PlayBatterySabotageFeedback(Vector3 sourcePosition, int hitCount, bool critical = false)
        {
            if (IsServer())
                BroadcastAbilityEvent(critical ? AbilityBatterySabotageHitCritical : AbilityBatterySabotageHit);

            PlayBatterySabotageFeedbackLocal(sourcePosition, hitCount, critical);
        }

        private void PlayBatterySabotageFeedbackLocal(Vector3 sourcePosition, int hitCount, bool critical = false)
        {
            if (_batteryBroken || !_shipPowerOnline)
                return;
            if (Time.unscaledTime - _lastBatteryFeedbackAt < 0.2f)
                return;

            _lastBatteryFeedbackAt = Time.unscaledTime;
            EnsureBatteryAudioClips();
            int clampedHits = Mathf.Clamp(hitCount, 1, 6);
            float thudVolume = Mathf.Clamp(0.65f + clampedHits * 0.08f, 0.7f, 1f);
            PlayShipAudibleOneShot(_batteryThudClip, thudVolume);
            PlayWorldOneShot(_batteryThudClip, sourcePosition, thudVolume, 45f);
            // Layer the user's monster-impact clip on top of the electric hit.
            PlayShipAudibleOneShot(_batteryHitMonsterClip, thudVolume * 0.9f);
            PlayWorldOneShot(_batteryHitMonsterClip, sourcePosition, thudVolume, 45f);
            _batteryStation?.DuckWorkingLoop(1f);
            _batteryStation?.PlayLocalSaboteurSwing(sourcePosition);

            if (critical)
                StartCriticalHitFlicker();

            // No klaxon / ship-alarm animation per hit: AlarmRinging is the
            // vanilla ship-takeover alarm and reads completely wrong here
            // (round-4 feedback). The break sequence still rings it briefly.
        }

        internal void BreakBattery(string reason)
        {
            if (_batteryBroken) return;

            _batteryBroken = true;
            _restoreObjectiveActive = true;
            MarkPowerDisplayDirty();
            EnsureRestoreItemAvailabilityForEmergency();
            _batteryStation?.ShowBrokenState();
            BroadcastPowerState();
            BroadcastAbilityEvent(AbilityBatteryFailureSequence);
            StartBatteryFailureLocalEffects();

            if (_batteryFailureServerCoroutine != null)
                StopCoroutine(_batteryFailureServerCoroutine);
            _batteryFailureServerCoroutine = StartCoroutine(CompleteBatteryBreakAfterSequence(reason));

            HUDManager.Instance?.DisplayTip("SHIP POWER FAILURE", "Dock the apparatus into the exterior battery socket.", isWarning: true);
            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Battery broken: {reason}");
            BatterySabotageDirector.ClearAllBatteryTargets();
            BatterySabotageDirector.CleanupDeadEnemies();
        }

        private IEnumerator CompleteBatteryBreakAfterSequence(string reason)
        {
            yield return new WaitForSecondsRealtime(1.45f);

            SetPowerOffline(reason);
            ForceHangarDoorOpenServer();
            ApplyEmergencyProtocol(active: true);
            BroadcastPowerState();
            BroadcastAbilityEvent(AbilityBatteryBroken);
            _criticalAlert.Hide();
            ForceHangarDoorOpenLocal();
            _batteryFailureServerCoroutine = null;
        }

        private static void ForceHangarDoorOpenServer()
        {
            try
            {
                StartOfRound sor = StartOfRound.Instance;
                if (sor != null && sor.hangarDoorsClosed)
                    sor.SetShipDoorsClosed(closed: false);
            }
            catch (Exception ex)
            {
                LogVerbose($"Forced hangar door state change failed: {ex.Message}");
            }
        }

        private static void ForceHangarDoorOpenLocal()
        {
            try
            {
                // Bypass HangarShipDoor.PlayDoorAnimation because emergency
                // protocol disables the door buttons before this runs.
                HangarShipDoor hangarDoor = FindObjectOfType<HangarShipDoor>();
                if (hangarDoor != null && hangarDoor.shipDoorsAnimator != null)
                    hangarDoor.shipDoorsAnimator.SetBool("Closed", false);
            }
            catch (Exception ex)
            {
                LogVerbose($"Forced hangar door animation failed: {ex.Message}");
            }
        }

        private void EnsureRestoreItemAvailabilityForEmergency()
        {
            if (!IsServer())
                return;

            if (HasAvailableApparatusInWorld())
            {
                _restoreUsesSpareBattery = false;
                return;
            }

            _restoreUsesSpareBattery = true;
            TrySpawnSpareBatteryFallback();
        }

        private bool TrySpawnSpareBatteryFallback()
        {
            if (!IsServer())
                return false;

            if (TryFindExistingSpareBattery(out NetworkObject existing))
            {
                _spawnedSpareBatteryNetworkObject = existing;
                _spareBatterySpawnedForEmergency = true;
                return true;
            }

            if (!TryGetSpareBatterySpawnPoint(out Vector3 position, out Quaternion rotation))
            {
                LogVerbose("Spare battery fallback spawn delayed; no interior node was available yet.");
                return false;
            }

            bool spawned = SpareBatteryItemRegistry.TrySpawn(
                position,
                rotation,
                StartOfRound.Instance != null ? StartOfRound.Instance.propsContainer : null,
                out NetworkObject spawnedObject);
            if (!spawned)
                return false;

            _spawnedSpareBatteryNetworkObject = spawnedObject;
            _spareBatterySpawnedForEmergency = true;
            if (_batteryBroken)
            {
                BroadcastPowerState();
                HUDManager.Instance?.DisplayTip("SHIP POWER FAILURE", "Find spare battery and dock it outside.", isWarning: true);
            }
            return true;
        }

        internal void EnsureInteriorSpareBatteryForRound()
        {
            if (!IsServer() || !IsLandedOnMoon() || IsCompanyMoon())
                return;

            if (HasAvailableApparatusInWorld())
                return;

            if (TryFindExistingSpareBattery(out NetworkObject existing))
            {
                _spawnedSpareBatteryNetworkObject = existing;
                return;
            }

            if (TrySpawnSpareBatteryFallback())
                ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] No apparatus on this interior; guaranteed spare battery spawned inside.");
        }

        private bool TryGetSpareBatterySpawnPoint(out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            position = Vector3.zero;

            GameObject[] nodes = RoundManager.Instance != null ? RoundManager.Instance.insideAINodes : null;
            if (nodes == null || nodes.Length == 0)
                nodes = GameObject.FindGameObjectsWithTag("AINode");
            if (nodes == null || nodes.Length == 0)
                return false;

            Vector3 shipPosition = StartOfRound.Instance != null && StartOfRound.Instance.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.position
                : Vector3.zero;

            GameObject best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < nodes.Length; i++)
            {
                GameObject node = nodes[i];
                if (node == null || !node.activeInHierarchy)
                    continue;

                float distance = Vector3.Distance(node.transform.position, shipPosition);
                float score = distance + Mathf.Abs(Mathf.Sin((i + 1) * 12.9898f)) * 6f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = node;
                }
            }

            if (best == null)
                return false;

            Vector3 raw = best.transform.position + Vector3.up * 0.35f;
            if (RoundManager.Instance != null)
            {
                Vector3 sampled = RoundManager.Instance.GetNavMeshPosition(raw, default(UnityEngine.AI.NavMeshHit), 4f);
                if (RoundManager.Instance.GotNavMeshPositionResult)
                    raw = sampled + Vector3.up * 0.35f;
            }

            position = raw;
            rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            return true;
        }

        private static bool HasAvailableApparatusInWorld()
        {
            GrabbableObject[] objects = FindObjectsOfType<GrabbableObject>(includeInactive: true);
            if (objects == null)
                return false;

            for (int i = 0; i < objects.Length; i++)
            {
                GrabbableObject item = objects[i];
                if (item == null || item.gameObject == SpareBatteryItemRegistry.Prefab)
                    continue;
                if (!item.gameObject.scene.IsValid() || !item.gameObject.scene.isLoaded)
                    continue;
                if (IsApparatusObject(item))
                    return true;
            }

            return false;
        }

        private static bool TryFindExistingSpareBattery(out NetworkObject networkObject)
        {
            networkObject = null;
            GrabbableObject[] objects = FindObjectsOfType<GrabbableObject>(includeInactive: true);
            if (objects == null)
                return false;

            for (int i = 0; i < objects.Length; i++)
            {
                GrabbableObject item = objects[i];
                if (item == null || item.gameObject == SpareBatteryItemRegistry.Prefab)
                    continue;
                if (!item.gameObject.scene.IsValid() || !item.gameObject.scene.isLoaded)
                    continue;
                if (!SpareBatteryItemRegistry.IsSpareBatteryObject(item))
                    continue;

                networkObject = item.NetworkObject != null
                    ? item.NetworkObject
                    : item.GetComponent<NetworkObject>();
                return networkObject != null;
            }

            return false;
        }

        private static bool IsSpawnedObjectAlive(NetworkObject networkObject)
        {
            return networkObject != null && networkObject.IsSpawned && networkObject.gameObject != null;
        }

        internal void RequestBatteryRestoreFromLocalPlayer()
        {
            if (!_batteryBroken && _shipPowerOnline) return;

            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController;
            if (player == null) return;

            if (!TryGetHeldRestoreItem(player, out GrabbableObject restoreItem)) return;

            bool usedApparatus = IsApparatusObject(restoreItem);
            if (IsServer())
            {
                ConsumeRestoreItem(player, restoreItem);
                RestoreBatteryPower(usedApparatus, player);
                return;
            }

            SendBatteryRestoreRequest(usedApparatus);
        }

        internal void RequestTechnicianBatteryRepairFromLocalPlayer()
        {
            if (!_batteryBroken) return;

            if (IsServer())
            {
                ServerPerformTechnicianRepair(GameNetworkManager.Instance?.localPlayerController);
                return;
            }

            using (FastBufferWriter writer = new FastBufferWriter(1, Allocator.Temp))
            {
                SendToServer(MsgTechnicianRepair, writer);
            }
        }

        private void ServerPerformTechnicianRepair(PlayerControllerB repairedBy = null)
        {
            if (!IsServer() || !_batteryBroken)
                return;

            Vector3 position;
            if (_batteryStation == null || !_batteryStation.TryGetBrokenDropPosition(out position))
            {
                if (!TryGetBatterySocketPosition(out position))
                    return;
            }

            bool spawned = SpareBatteryItemRegistry.TrySpawn(
                position + Vector3.up * 0.15f,
                Quaternion.identity,
                StartOfRound.Instance != null ? StartOfRound.Instance.propsContainer : null,
                out NetworkObject spawnedObject);
            if (!spawned)
            {
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] Technician repair could not spawn the repaired battery item.");
                return;
            }

            _spawnedSpareBatteryNetworkObject = spawnedObject;
            _spareBatterySpawnedForEmergency = true;
            _restoreUsesSpareBattery = true;
            BroadcastPowerState();
            BroadcastAbilityEvent(AbilityBatteryDropRepaired);
            OnBatteryDropRepairedLocal();
            ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Technician repaired the broken battery; repaired cell spawned as an item.");

            // Bundy noise bus (3b follow-up). The technician held still through the whole repair
            // and is about to bend down for the cell, so the clank pins them tightly.
            BundyWorldNoisePatchSupport.Report(position, BundyWorldNoise.BatteryRepair, repairedBy);
        }

        private void OnBatteryDropRepairedLocal()
        {
            EnsureBatteryAudioClips();
            Vector3 position;
            if (_batteryStation != null && _batteryStation.TryGetBrokenDropPosition(out position))
                PlayWorldOneShot(_batteryRepairClip, position, 0.85f, 30f);
            _batteryStation?.OnDropRepairedLocal();
            HUDManager.Instance?.DisplayTip("BATTERY REPAIRED", "Pick up the repaired battery and dock it at the socket.", isWarning: false);
        }

        internal void NotifyBatteryCriticalFromServer()
        {
            if (!IsServer()) return;

            BroadcastAbilityEvent(AbilityBatteryCritical);
            PlayBatteryCriticalLocal();
        }

        private void PlayBatteryCriticalLocal()
        {
            // A late critical event must never fire once the local failure
            // sequence has started — client _batteryBroken can lag the events.
            if (_batteryBroken || !_shipPowerOnline || _batteryFailureLocalEffectsCoroutine != null)
                return;

            EnsureBatteryAudioClips();
            PlayShipAudibleOneShot(_batteryCriticalClip, 0.9f);
            _criticalAlert.Show();
            _monitorRowDirector?.ShowBatteryCriticalBanner();
            HUDManager.Instance?.DisplayTip("SHIP BATTERY", "Battery in critical condition!", isWarning: true);
        }

        private void RestoreBatteryPower(bool usedApparatus, PlayerControllerB restoredBy = null)
        {
            _batteryBroken = false;
            _restoreObjectiveActive = false;
            _restoreUsesSpareBattery = false;
            _spareBatterySpawnedForEmergency = false;
            _spawnedSpareBatteryNetworkObject = null;
            _nextRestoreItemFallbackCheckAt = 0f;
            _shipPowerOnline = true;
            _power = Mathf.Max(_power, GetPowerCapacity() * 0.55f);
            MarkPowerDisplayDirty();
            _lastBatteryFeedbackAt = 0f;
            StopBatteryFailureSequences();
            SetShipAlarmAnimation(active: false);
            ApplyEmergencyProtocol(active: false);
            OnBatteryRestoredLocal(usedApparatus);
            BroadcastPowerState();
            BroadcastAbilityEvent(usedApparatus ? AbilityBatteryRestored : AbilityBatteryRestoredSpare);
            HUDManager.Instance?.DisplayTip("SHIP POWER RESTORED", "Auxiliary feed accepted.", isWarning: false);
            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Ship power restored by {(usedApparatus ? "apparatus" : "spare battery")}.");

            // Bundy noise bus (3b follow-up). The restore is the counterplay moment of his battery
            // siege -- the whole ship slams back to life, and the docker was just at the socket.
            // Only runs on the server, which is the only client whose bus acts anyway.
            if (TryGetBatterySocketPosition(out Vector3 restoreNoisePosition))
                BundyWorldNoisePatchSupport.Report(restoreNoisePosition, BundyWorldNoise.BatteryRestore, restoredBy);
            else if (restoredBy != null)
                BundyWorldNoisePatchSupport.Report(restoredBy.transform.position, BundyWorldNoise.BatteryRestore, restoredBy);
        }

        private void OnBatteryRestoredLocal(bool usedApparatus)
        {
            EnsureBatteryAudioClips();
            _criticalAlert.Hide();
            if (usedApparatus)
                _batteryStation?.ShowDockedRestoreVisual();
            if (TryGetBatterySocketPosition(out Vector3 socket))
                PlayWorldOneShot(_batteryDockClip, socket, 0.9f, 30f);
            // No PowerRestored.mp3 was provided: fall back to the replacement
            // clip so the power-on moment is audible everywhere in the ship.
            PlayShipAudibleOneShot(_batteryRestoredClip != null ? _batteryRestoredClip : _batteryDockClip, 0.85f);
        }

        internal static bool TryGetHeldApparatus(PlayerControllerB player, out GrabbableObject apparatus)
        {
            return TryGetHeldItemMatching(player, IsApparatusObject, out apparatus);
        }

        internal static bool TryGetHeldSpareBattery(PlayerControllerB player, out GrabbableObject spareBattery)
        {
            return TryGetHeldItemMatching(player, SpareBatteryItemRegistry.IsSpareBatteryObject, out spareBattery);
        }

        internal bool TryGetHeldRestoreItem(PlayerControllerB player, out GrabbableObject restoreItem)
        {
            if (_restoreUsesSpareBattery)
                return TryGetHeldSpareBattery(player, out restoreItem);

            if (TryGetHeldApparatus(player, out restoreItem))
                return true;

            return TryGetHeldSpareBattery(player, out restoreItem);
        }

        internal bool IsAnyPlayerHoldingRestoreItem()
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return false;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null || !player.isPlayerControlled || player.isPlayerDead)
                    continue;
                if (TryGetHeldRestoreItem(player, out _))
                    return true;
            }

            return false;
        }

        private static bool TryGetHeldItemMatching(
            PlayerControllerB player,
            Func<GrabbableObject, bool> predicate,
            out GrabbableObject item)
        {
            item = null;
            if (player == null || predicate == null)
                return false;

            GrabbableObject held = player.currentlyHeldObjectServer;
            if (predicate(held))
            {
                item = held;
                return true;
            }

            GrabbableObject[] slots = player.ItemSlots;
            if (slots == null || slots.Length == 0)
                return false;

            int selectedSlot = Mathf.Clamp(player.currentItemSlot, 0, slots.Length - 1);
            if (predicate(slots[selectedSlot]))
            {
                item = slots[selectedSlot];
                return true;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                if (predicate(slots[i]))
                {
                    item = slots[i];
                    return true;
                }
            }

            return false;
        }

        private static bool IsApparatusObject(GrabbableObject item)
        {
            if (item == null)
                return false;

            if (item is LungProp)
                return true;

            string itemName = item.itemProperties != null ? item.itemProperties.itemName : item.name;
            if (string.IsNullOrWhiteSpace(itemName))
                return false;

            return itemName.IndexOf("apparatus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   itemName.IndexOf("lung", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ConsumeRestoreItem(PlayerControllerB player, GrabbableObject apparatus)
        {
            if (player == null || apparatus == null)
                return;

            try
            {
                if (player.currentlyHeldObjectServer == apparatus)
                {
                    player.DespawnHeldObject();
                    return;
                }

                apparatus.DestroyObjectInHand(player);
                NetworkObject networkObject = apparatus.NetworkObject != null
                    ? apparatus.NetworkObject
                    : apparatus.GetComponent<NetworkObject>();
                if (networkObject != null && networkObject.IsSpawned)
                    networkObject.Despawn(true);
                else if (apparatus.gameObject != null)
                    Destroy(apparatus.gameObject);
            }
            catch (Exception ex)
            {
                LogVerbose($"Could not consume apparatus: {ex.Message}");
            }
        }

        private static PlayerControllerB FindPlayerByClientId(ulong clientId)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return null;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player != null && (player.actualClientId == clientId || player.playerClientId == clientId))
                    return player;
            }

            return null;
        }

        private void ServerTickVote()
        {
            if (!RequisitionVotesEnabled())
            {
                _quotaVoteQueued = false;
                _companySaleQuotaArmed = false;
                _companySaleProfit = 0;
                _orbitFallbackArmed = false;
                _orbitFallbackAt = 0f;
                if (_voteActive)
                {
                    _voteActive = false;
                    _localVoteSubmitted = false;
                    _votesByClient.Clear();
                    _voteUi?.HideImmediate();
                }
                return;
            }

            if (_quotaVoteQueued && Time.realtimeSinceStartup >= _orbitFallbackAt)
            {
                _quotaVoteQueued = false;
                _orbitFallbackArmed = false;
                BeginRequisitionVote();
            }

            if (!_voteActive) return;

            if (Time.realtimeSinceStartup >= _voteEndsAt || AllConnectedPlayersVoted())
            {
                ResolveRequisitionVote();
            }
        }

        private void ServerTickPower()
        {
            if (!_shipPowerOnline || _batteryBroken) return;
            if (!IsLandedOnMoon()) return;

            float capacity = GetPowerCapacity();
            float before = _power;

            if (HasUpgrade(ShipUpgradeId.Floodlight))
            {
                float drainPerSecond = Mathf.Max(0f, ShipSystemsBootstrap.FloodlightPassiveDrainPerMinute.Value) / 60f;
                if (drainPerSecond > 0f)
                    _power = Mathf.Clamp(_power - drainPerSecond * Time.deltaTime, 0f, capacity);
            }

            float regenPercent = ShipSystemsBootstrap.PowerRegenerationPercentPerTwoSeconds != null
                ? Mathf.Max(0f, ShipSystemsBootstrap.PowerRegenerationPercentPerTwoSeconds.Value)
                : 1f;
            float regenPerSecond = capacity * (regenPercent / 100f) / 2f;
            if (regenPerSecond > 0f && _power > 0f)
                _power = Mathf.Clamp(_power + regenPerSecond * Time.deltaTime, 0f, capacity);

            if (_power <= 0f)
            {
                BreakBattery("ship power depleted");
                BroadcastPowerState();
                return;
            }

            // Delta broadcast keeps the 0.25 % trigger but is rate-limited: the
            // 2.5 s periodic broadcast in ServerTickPeriodicState carries
            // steady-state drain, and binary flips (break/restore/offline)
            // broadcast immediately through their own call sites.
            if (Mathf.Abs(_power - before) >= capacity * 0.0025f &&
                Time.realtimeSinceStartup >= _nextPowerDeltaBroadcastAt)
            {
                _nextPowerDeltaBroadcastAt = Time.realtimeSinceStartup + 0.5f;
                BroadcastPowerState();
            }
        }

        private void ServerTickRestoreItemFallback()
        {
            if (!_restoreObjectiveActive || !_restoreUsesSpareBattery)
                return;
            if (_spareBatterySpawnedForEmergency && IsSpawnedObjectAlive(_spawnedSpareBatteryNetworkObject))
                return;
            if (Time.realtimeSinceStartup < _nextRestoreItemFallbackCheckAt)
                return;

            _nextRestoreItemFallbackCheckAt = Time.realtimeSinceStartup + 2f;
            TrySpawnSpareBatteryFallback();
        }

        private void ServerTickPeriodicState()
        {
            if (Time.realtimeSinceStartup < _nextStateBroadcastAt) return;
            _nextStateBroadcastAt = Time.realtimeSinceStartup + 2.5f;
            BroadcastPowerState();
            BroadcastFuelState();
            BroadcastUpgradeState();
        }

        private void BeginRequisitionVote()
        {
            if (!RequisitionVotesEnabled()) return;
            if (!IsCompanyMoon() || !HasAnyAvailableUpgrade()) return;

            _voteOptions = PickUpgradeOptions();
            if (_voteOptions.Length == 0) return;

            _votesByClient.Clear();
            _latestVoteCounts = new int[_voteOptions.Length];
            _voteActive = true;
            _localVoteSubmitted = false;
            _voteEndsAt = Time.realtimeSinceStartup + Mathf.Max(8f, ShipSystemsBootstrap.RequisitionVoteSeconds.Value);

            BroadcastVoteStart(_voteOptions, ShipSystemsBootstrap.RequisitionVoteSeconds.Value);
            ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Requisition vote started.");
        }

        private ShipUpgradeId[] PickUpgradeOptions()
        {
            List<ShipUpgradeId> candidates = new List<ShipUpgradeId>();
            IReadOnlyList<ShipUpgradeDefinition> all = ShipUpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                ShipUpgradeId id = all[i].Id;
                if (!IsUpgradeAvailable(id)) continue;
                candidates.Add(id);
            }

            int seed = StartOfRound.Instance != null ? StartOfRound.Instance.randomMapSeed : Environment.TickCount;
            seed ^= TimeOfDay.Instance != null ? TimeOfDay.Instance.timesFulfilledQuota * 397 : 0;
            System.Random random = new System.Random(seed);

            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            int count = Mathf.Clamp(ShipSystemsBootstrap.RequisitionOptionCount.Value, 2, 4);
            return candidates.Take(count).ToArray();
        }

        private bool IsUpgradeAvailable(ShipUpgradeId id)
        {
            if (id == ShipUpgradeId.None) return false;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            int completedQuotas = TimeOfDay.Instance != null ? Mathf.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
            if (!Y4NGZCompany.Core.QuotaProgressionRegistry.IsShipUpgradePurchaseUnlocked(id, completedQuotas))
                return false;
#endif

            // Layout upgrades are orbit-only, non-repeatable, and #429-gated behind the real
            // Wider Ship Mod / 2 Story Ship being installed - this mod no longer bundles them.
            if (id == ShipUpgradeId.WiderShip || id == ShipUpgradeId.TwoStoryShip)
            {
                if (!IsInOrbit()) return false;
                if (id == ShipUpgradeId.WiderShip && !ShipLayoutModIntegration.WiderShipInstalled) return false;
                if (id == ShipUpgradeId.TwoStoryShip && !ShipLayoutModIntegration.TwoStoryShipInstalled) return false;
                return GetUpgradeLevel(id) <= 0;
            }

            int level = GetUpgradeLevel(id);

            if (!ShipUpgradeCatalog.IsRepeatable(id))
                return level <= 0;

            switch (id)
            {
                case ShipUpgradeId.BatteryReinforcement:
                case ShipUpgradeId.BackupCapacitor:
                    return level < 3;
                default:
                    return false;
            }
        }

        private bool HasAnyAvailableUpgrade()
        {
            IReadOnlyList<ShipUpgradeDefinition> all = ShipUpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (IsUpgradeAvailable(all[i].Id))
                    return true;
            }
            return false;
        }

        private bool AllConnectedPlayersVoted()
        {
            int expected = GetConnectedPlayerClientIds().Count;
            return expected > 0 && _votesByClient.Count >= expected;
        }

        private void ResolveRequisitionVote()
        {
            if (!_voteActive) return;

            int winnerIndex = 0;
            int bestVotes = -1;
            int[] counts = CountVotes();
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] <= bestVotes) continue;
                winnerIndex = i;
                bestVotes = counts[i];
            }

            ShipUpgradeId winner = _voteOptions[Mathf.Clamp(winnerIndex, 0, _voteOptions.Length - 1)];
            ApplyUpgrade(winner);
            SaveUpgradeState();

            _voteActive = false;
            _quotaVoteQueued = false;
            _orbitFallbackArmed = false;
            _orbitFallbackAt = 0f;
            _localVoteSubmitted = false;

            BroadcastVoteCounts(counts);
            BroadcastVoteResult(winner);
            BroadcastUpgradeState();
            BroadcastPowerState();
            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Requisition resolved: {winner}.");
        }

        private void ApplyUpgrade(ShipUpgradeId upgrade)
        {
            int current = GetUpgradeLevel(upgrade);
            _upgradeLevels[upgrade] = Mathf.Clamp(current + 1, 1, 99);

            if (upgrade == ShipUpgradeId.BackupCapacitor)
            {
                float oldCapacity = Mathf.Max(1f, _power);
                float oldFraction = Mathf.Clamp01(_power / oldCapacity);
                _power = Mathf.Max(_power, GetPowerCapacity() * Mathf.Max(0.5f, oldFraction));
            }

            if (upgrade == ShipUpgradeId.WiderShip || upgrade == ShipUpgradeId.TwoStoryShip)
            {
                ShipLayoutType pending = GetComputedLayout();
                if (pending != ShipLayoutType.Vanilla && pending != _appliedLayoutThisSession)
                {
                    _pendingLayout = pending;
                    SavePendingLayout();
                    ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Layout upgrade {upgrade} purchased; pending {pending} will apply on next clean ship load.");
                    HUDManager.Instance?.DisplayTip("SHIP REFIT AUTHORISED", "Pull the start lever to run the refit before departure.", isWarning: false);
                }
            }

            if (upgrade == ShipUpgradeId.CCTVTerminal)
                ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] CCTV Terminal purchased; vanilla monitor station access unlocked.");
        }

        private ShipUpgradePurchaseResult ServerPurchaseUpgrade(
            ShipUpgradeId upgrade,
            Terminal terminal,
            out int cost)
        {
            cost = GetUpgradePurchaseCost(upgrade);
            if (!IsServer()) return ShipUpgradePurchaseResult.NetworkUnavailable;

            EnsureSaveLoaded(force: true);
            if (!IsUpgradeAvailable(upgrade))
            {
                // Distinguish "not in orbit" and "mod not installed" for layout upgrades so the
                // terminal can show the right message.
                if ((upgrade == ShipUpgradeId.WiderShip || upgrade == ShipUpgradeId.TwoStoryShip) && !IsInOrbit())
                    return ShipUpgradePurchaseResult.NotInOrbit;
                if (upgrade == ShipUpgradeId.WiderShip && !ShipLayoutModIntegration.WiderShipInstalled)
                    return ShipUpgradePurchaseResult.ModNotInstalled;
                if (upgrade == ShipUpgradeId.TwoStoryShip && !ShipLayoutModIntegration.TwoStoryShipInstalled)
                    return ShipUpgradePurchaseResult.ModNotInstalled;
                return ShipUpgradePurchaseResult.NotAvailable;
            }

            if (terminal == null)
                terminal = FindObjectOfType<Terminal>();
            if (terminal == null)
                return ShipUpgradePurchaseResult.NoTerminal;

            if (terminal.groupCredits < cost)
                return ShipUpgradePurchaseResult.NotEnoughCredits;

            try
            {
                terminal.groupCredits = Mathf.Max(0, terminal.groupCredits - cost);
                try
                {
                    // Vanilla's own replication step, same as the host-authoritative store path
                    // (#421, StorePurchaseNetwork.BroadcastCredits). SyncGroupCreditsServerRpc is
                    // declared [ServerRpc] with default ownership, so NGO drops it for anyone but
                    // the Terminal's owner; the host broadcasts with the ClientRpc instead. Solo /
                    // offline needs no replication - the local write above is already the truth.
                    NetworkManager creditsManager = NetworkManager.Singleton;
                    if (terminal.IsSpawned
                        && creditsManager != null
                        && creditsManager.IsListening
                        && creditsManager.IsServer)
                    {
                        terminal.SyncGroupCreditsClientRpc(terminal.groupCredits, terminal.numberOfItemsInDropship);
                    }
                }
                catch (Exception syncEx)
                {
                    LogVerbose($"Credit sync after ship upgrade purchase failed: {syncEx.Message}");
                }

                ApplyUpgrade(upgrade);
                SaveUpgradeState();
                BroadcastUpgradeState();
                BroadcastPowerState();
                ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Purchased ship upgrade {upgrade} for ${cost}.");
                return ShipUpgradePurchaseResult.Success;
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Upgrade purchase failed: {ex.Message}");
                return ShipUpgradePurchaseResult.UnknownError;
            }
        }

        private int[] CountVotes()
        {
            int[] counts = new int[_voteOptions.Length];
            foreach (int vote in _votesByClient.Values)
            {
                if (vote < 0 || vote >= counts.Length) continue;
                counts[vote]++;
            }
            _latestVoteCounts = counts;
            return counts;
        }

        private void SubmitLocalVote(int optionIndex)
        {
            if (!_voteActive && (_voteOptions == null || _voteOptions.Length == 0)) return;
            if (optionIndex < 0 || optionIndex >= _voteOptions.Length) return;
            if (_localVoteSubmitted) return;

            _localVoteSubmitted = true;
            _voteUi?.SetLocalVote(optionIndex);

            NetworkManager nm = NetworkManager.Singleton;
            ulong localClientId = nm != null ? nm.LocalClientId : 0;
            if (IsServer())
            {
                RegisterVote(localClientId, optionIndex);
                return;
            }

            SendVote(optionIndex);
        }

        private void RegisterVote(ulong senderClientId, int optionIndex)
        {
            if (!_voteActive || optionIndex < 0 || optionIndex >= _voteOptions.Length) return;
            _votesByClient[senderClientId] = optionIndex;
            BroadcastVoteCounts(CountVotes());
        }

        private void ResetRunState(bool fullPower)
        {
            // A new round rebuilds the ship world, so nothing we applied last
            // round is still on screen: forget the change-guard caches first so
            // the ApplyEmergencyProtocol(false) below always re-applies once.
            _appliedPowerVisualOnline = null;
            _appliedEmergencyProtocolActive = null;
            _lastReceivedPowerOnline = null;
            _lastReceivedBatteryBroken = null;
            _nextPowerDeltaBroadcastAt = 0f;
            _quotaVoteQueued = false;
            _voteActive = false;
            _orbitFallbackArmed = false;
            _orbitFallbackAt = 0f;
            _localVoteSubmitted = false;
            _votesByClient.Clear();
            _voteOptions = Array.Empty<ShipUpgradeId>();
            _latestVoteCounts = Array.Empty<int>();
            _batteryBroken = false;
            _shipPowerOnline = true;
            _restoreObjectiveActive = false;
            _restoreUsesSpareBattery = false;
            _spareBatterySpawnedForEmergency = false;
            _spawnedSpareBatteryNetworkObject = null;
            _nextRestoreItemFallbackCheckAt = 0f;
            _nextInteractionBlockTipAt = 0f;
            _lastBatteryFeedbackAt = 0f;
            StopBatteryFailureSequences();
            SetShipAlarmAnimation(active: false);
            _criticalAlert.Hide();
            if (fullPower || _power <= 0f)
                _power = GetPowerCapacity();
            MarkPowerDisplayDirty();
            ApplyEmergencyProtocol(active: false);
            BatterySabotageDirector.ClearAllBatteryTargets();
            _batteryStation?.ResetStation();
        }

        private void TrackShipPhaseReset()
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null) return;

            bool inShipPhase = sor.inShipPhase;
            if (inShipPhase && !_lastInShipPhase)
            {
                ResetRunState(fullPower: true);
                // Rising edge into the ship phase is the safe window a mid-round layout
                // snapshot was waiting for (issue #436).
                ApplyDeferredReplicatedLayout();
            }
            _lastInShipPhase = inShipPhase;
        }

        private void EnsureWorldSystems()
        {
            if (!IsShipWorldReady())
                return;

            if (_monitorFaceMap == null)
                _monitorFaceMap = new MonitorWallFaceMap();
            // The explicit world-ready probe may retry the one transient
            // bootstrap failure: vanilla quota/deadline references not yet
            // being assigned. Structural geometry failures remain latched.
            _monitorFaceMap.Ensure(retryTransientFailure: true);
            // Rebuild retries the face map's cooldown skipped are the same class
            // of suppressed maintenance work this counter already reports, and
            // they are what keeps the moon-load window off the GPU (issue #447).
            _stableWorldEnsureCallsSuppressed += _monitorFaceMap.ConsumeSuppressedRebuildRetries();

            if (ShipSystemsBootstrap.MonitorRowEnabled?.Value == true)
            {
                if (_monitorRowDirector == null)
                {
                    _monitorRowDirector = new MonitorRowDirector(this, _monitorFaceMap);
                    _monitorRowDirector.SetPowered(!_shipScreenPowerOff);
                    if (_externalMonitorTakeoverActive)
                    {
                        _monitorRowDirector.SetExternalTakeoverActive(
                            true,
                            _externalMonitorTakeoverTexture);
                    }
                }
            }
            else if (_monitorRowDirector != null)
            {
                _monitorRowDirector.Destroy();
                _monitorRowDirector = null;
            }

            // Built whatever the fuel config says. This display is the only
            // claimant of the reference row's far-right face, and every ship-wide
            // event — the takeover and the quota ceremony alike — reaches that
            // face through its claim. Destroying it left the face unclaimed and
            // therefore skipped, i.e. one dead screen in the middle of an
            // otherwise coordinated wall (issue #564). The config now gates the
            // face's *content*, not its existence.
            bool createdPowerDisplay = false;
            if (_powerDisplay == null)
            {
                _powerDisplay = new ShipPowerDisplay(this, _monitorFaceMap);
                createdPowerDisplay = true;
                // Same power-state seeding the styler gets below: a display
                // built during a blackout must come up dark, not lit.
                _powerDisplay.SetPoweredVisual(!_shipScreenPowerOff);
                if (_externalMonitorTakeoverActive)
                    _powerDisplay.SetExternalTakeoverActive(true, _externalMonitorTakeoverTexture);
            }
            _powerDisplay.SetContentEnabled(FuelMonitorDisplayContentEnabled);
            if (createdPowerDisplay && !_externalMonitorTakeoverActive)
            {
                _powerDisplay.Ensure();
            }
            else if (!createdPowerDisplay && !_externalMonitorTakeoverActive)
            {
                _stableWorldEnsureCallsSuppressed++;
                if (!_loggedPowerDisplayEnsureGate)
                {
                    _loggedPowerDisplayEnsureGate = true;
                    ShipSystemsBootstrap.Log.LogWarning(
                        "[LGUShipSystems.Perf] Stable ShipPowerDisplay maintenance gate fired: " +
                        "recurring Ensure calls are suppressed; its Tick repair probe remains active.");
                }
            }

            bool createdMonitorStyler = false;
            if (_monitorStyler == null)
            {
                _monitorStyler = new ShipMonitorStyler(_monitorFaceMap);
                createdMonitorStyler = true;
                _monitorStyler.SetPoweredVisual(!_shipScreenPowerOff);
                if (_externalMonitorTakeoverActive)
                    _monitorStyler.SetExternalTakeoverActive(true);
            }
            if (!_externalMonitorTakeoverActive)
            {
                if (createdMonitorStyler || !_monitorStyler.IsReady)
                {
                    _monitorStyler.Ensure();
                }
                else
                {
                    _stableWorldEnsureCallsSuppressed++;
                    if (!_loggedMonitorStylerEnsureGate)
                    {
                        _loggedMonitorStylerEnsureGate = true;
                        ShipSystemsBootstrap.Log.LogWarning(
                            "[LGUShipSystems.Perf] Stable ShipMonitorStyler maintenance gate fired: " +
                            "recurring Ensure calls and forced quota/deadline camera renders are suppressed; " +
                            "its Tick repair probe remains active.");
                    }
                }
            }

            if (_floodlight == null)
                _floodlight = new FloodlightController(this);
            _floodlight.Ensure();

            if (_batteryStation == null)
                _batteryStation = new ExternalBatteryStation(this);
            _batteryStation.Ensure();

            EnsureFuelChute();

            // CCTV Terminal now unlocks access to the vanilla monitor station instead
            // of spawning a separate furniture monitor.
        }

        private void EnsureFuelChute()
        {
            if (!FuelSystemEnabled)
                return;
            if (_fuelChute != null || StartOfRound.Instance?.elevatorTransform == null)
                return;

            float fuelLevel01 = Fuel / Mathf.Max(1f, FuelCapacity);
            FuelChuteFurnitureRegistry.EnsureRegistered();
            if (FuelChuteFurnitureRegistry.TryEnsureSpawned(this, _fuelChuteOpen, fuelLevel01, out FuelChuteController furnitureChute))
            {
                _fuelChute = furnitureChute;
                return;
            }

            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null && manager.IsListening && !manager.IsServer)
                return;

            if (manager != null && manager.IsListening && manager.IsServer && manager.ConnectedClientsList != null && manager.ConnectedClientsList.Count > 1)
                ShipSystemsBootstrap.Log.LogError("[LGUShipSystems.Fuel] Fuel chute furniture spawn failed; using local factory fallback, but connected clients will not see the fuel chute. Probable vanilla signature drift in StartOfRound.SpawnUnlockable.");

            GameObject chute = FuelChuteControllerFactory.Create();
            chute.transform.SetParent(StartOfRound.Instance.elevatorTransform, false);
            chute.transform.localPosition = new Vector3(-2.65f, 0.02f, -4.1f);
            chute.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _fuelChute = chute.GetComponent<FuelChuteController>();
            FuelChuteFurnitureRegistry.ConfigureSpawnedChute(chute, _fuelChute);
            _fuelChute?.Configure(this, _fuelChuteOpen, fuelLevel01);
        }

        private void TryUnlockCctvTerminalFurniture(Terminal terminal)
        {
            if (!IsServer())
                return;

            try
            {
                // Probe order matters. The type is folded back into this assembly on any
                // build that has not split CCTV out, it lives in LethalCCTV since #393 with
                // its namespace preserved, and the third name is the pre-fold standalone
                // plugin that some profiles still carry.
                Type type = Type.GetType("Y4NGZCompany.ShipSystems.Surveillance.CCTVTerminalUnlockable, Y4NGZCompany", throwOnError: false)
                            ?? Type.GetType("Y4NGZCompany.ShipSystems.Surveillance.CCTVTerminalUnlockable, LethalCCTV", throwOnError: false)
                            ?? Type.GetType("LethalCCTV.MonitorWall.CCTVTerminalUnlockable, LethalCCTV", throwOnError: false);
                System.Reflection.MethodInfo method = type?.GetMethod(
                    "UnlockFromShipUpgrade",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (method == null)
                    return;

                method.Invoke(null, new object[] { terminal });
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to unlock CCTV terminal furniture: {ex.Message}");
            }
        }

        private static bool IsShipWorldReady()
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null)
                return false;

            GameObject elevator = sor.elevatorTransform.gameObject;
            return elevator != null
                && elevator.scene.IsValid()
                && elevator.scene.isLoaded
                && elevator.activeInHierarchy;
        }

        private void SetPowerOffline(string reason)
        {
            _shipPowerOnline = false;
            _power = 0f;
            MarkPowerDisplayDirty();
            ApplyShipPowerVisualState(powerOnline: false);
        }

        internal bool TrySpendTerminalBootPower()
        {
            if (!IsLandedOnMoon()) return true;

            float amount = Mathf.Max(0f, ShipSystemsBootstrap.TerminalBootPowerCost != null ? ShipSystemsBootstrap.TerminalBootPowerCost.Value : 0f);
            if (amount <= 0f) return true;
            if (EmergencyProtocolActive) return false;

            if (IsServer())
                return TrySpendPower(amount, "terminal boot");

            RequestPowerSpend(amount, "terminal boot");
            return _power + 0.001f >= amount;
        }

        internal void OnShipDoorsToggled(bool closed, bool previousClosed)
        {
            if (!IsServer()) return;
            if (closed == previousClosed) return;
            if (!IsLandedOnMoon()) return;
            if (EmergencyProtocolActive) return;

            float amount = Mathf.Max(0f, ShipSystemsBootstrap.HangarDoorPowerCost != null ? ShipSystemsBootstrap.HangarDoorPowerCost.Value : 0f);
            if (amount <= 0f) return;

            TrySpendPower(amount, closed ? "hangar doors closed" : "hangar doors opened");
        }

        internal bool ShouldBlockShipInteraction(Transform target)
        {
            if (!EmergencyProtocolActive) return false;

            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController;
            if (player == null || player.isPlayerDead || !player.isInHangarShipRoom)
                return false;

            if (target == null)
                return true;

            StartOfRound sor = StartOfRound.Instance;
            if (sor == null)
                return true;

            if (sor.shipInnerRoomBounds != null && sor.shipInnerRoomBounds.bounds.Contains(target.position))
                return true;

            if (sor.shipBounds != null && sor.shipBounds.bounds.Contains(target.position))
                return true;

            return sor.elevatorTransform != null && target.IsChildOf(sor.elevatorTransform);
        }

        internal void NotifyBlockedShipInteraction()
        {
            if (Time.unscaledTime < _nextInteractionBlockTipAt) return;
            _nextInteractionBlockTipAt = Time.unscaledTime + 4f;
            HUDManager.Instance?.DisplayTip("EMERGENCY PROTOCOL", "Ship controls are locked until the apparatus restores power.", isWarning: true);
        }

        // Task E: while the battery is critical every landed hit blips the ship
        // lights + monitors off for a beat on every client.
        private void StartCriticalHitFlicker()
        {
            if (_criticalHitFlickerCoroutine != null || _batteryFailureLocalEffectsCoroutine != null)
                return;

            _criticalHitFlickerCoroutine = StartCoroutine(RunCriticalHitFlicker());
        }

        private IEnumerator RunCriticalHitFlicker()
        {
            SetShipPowerVisualStateLocal(powerOnline: false);
            yield return new WaitForSecondsRealtime(0.22f);
            // Never flicker back on if power actually failed in the meantime.
            if (!_batteryBroken && _shipPowerOnline && _batteryFailureLocalEffectsCoroutine == null)
                SetShipPowerVisualStateLocal(powerOnline: true);
            _criticalHitFlickerCoroutine = null;
        }

        private void StartBatteryFailureLocalEffects()
        {
            if (_batteryFailureLocalEffectsCoroutine != null)
                return;

            _batteryFailureLocalEffectsCoroutine = StartCoroutine(RunBatteryFailureLocalEffects());
        }

        private void StopBatteryFailureSequences()
        {
            if (_batteryFailureServerCoroutine != null)
            {
                StopCoroutine(_batteryFailureServerCoroutine);
                _batteryFailureServerCoroutine = null;
            }

            if (_batteryFailureLocalEffectsCoroutine != null)
            {
                StopCoroutine(_batteryFailureLocalEffectsCoroutine);
                _batteryFailureLocalEffectsCoroutine = null;
            }
        }

        private IEnumerator RunBatteryFailureLocalEffects()
        {
            EnsureBatteryAudioClips();
            _batteryStation?.ShowBrokenState();
            _criticalAlert.Hide();
            // Overwrite a still-visible "critical condition" HUD tip: the vanilla
            // tip panel cannot be cancelled, only replaced.
            HUDManager.Instance?.DisplayTip("SHIP BATTERY", "Battery destroyed — power lost.", isWarning: true);
            SetShipAlarmAnimation(active: true);
            PlayShipAudibleOneShot(_batteryAlarmClip, 0.9f);
            PlayShipAudibleOneShot(_batteryPowerDownClip != null ? _batteryPowerDownClip : _batteryFaultClip, 0.85f);
            TriggerBatteryFailureLightEffects();

            bool lightsOn = false;
            float[] flickerCadence = { 0.08f, 0.10f, 0.07f, 0.16f, 0.09f, 0.13f, 0.18f, 0.12f };
            for (int i = 0; i < flickerCadence.Length; i++)
            {
                SetShipPowerVisualStateLocal(lightsOn);
                lightsOn = !lightsOn;
                yield return new WaitForSecondsRealtime(flickerCadence[i]);
            }

            SetShipPowerVisualStateLocal(powerOnline: false);
            SetShipAlarmAnimation(active: false);
            _batteryFailureLocalEffectsCoroutine = null;
        }

        private void TriggerBatteryFailureLightEffects()
        {
            try
            {
                StartOfRound.Instance?.PowerSurgeShip();
            }
            catch (Exception ex)
            {
                LogVerbose($"Ship power surge effect skipped: {ex.Message}");
            }

            try
            {
                RoundManager round = RoundManager.Instance;
                if (round == null) return;

                if (round.allPoweredLightsAnimators == null || round.allPoweredLightsAnimators.Count == 0)
                    round.RefreshLightsList();

                round.FlickerLights(flickerFlashlights: true);
            }
            catch (Exception ex)
            {
                LogVerbose($"Powered light flicker skipped: {ex.Message}");
            }
        }

        private void SetShipPowerVisualStateLocal(bool powerOnline)
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null) return;

            if (DeferPowerVisualDuringTakeover(powerOnline)) return;

            // Same ordering constraint as ApplyShipPowerVisualState: the swap's
            // original-material cache must never record the ceremony clone.
            if (!powerOnline)
                _ceremonyCameraBinding.Release();

            try
            {
                ApplyPrimaryMapScreenPower(sor, powerOnline);
                sor.shipRoomLights?.SetShipLightsOnLocalClientOnly(setLightsOn: powerOnline);
                _powerDisplay?.SetPoweredVisual(powerOnline);
                _monitorStyler?.SetPoweredVisual(powerOnline);
                _monitorRowDirector?.SetPowered(powerOnline);
                SetVanillaShipScreensPoweredLocal(powerOnline);
            }
            catch (Exception ex)
            {
                LogVerbose($"Local ship power visual sync failed: {ex.Message}");
            }
        }

        private static void SetShipAlarmAnimation(bool active)
        {
            try
            {
                NetworkObject alarmObject = StartOfRound.Instance?.shipAnimatorObject;
                Animator animator = alarmObject != null ? alarmObject.GetComponent<Animator>() : null;
                animator?.SetBool("AlarmRinging", active);
            }
            catch (Exception ex)
            {
                LogVerbose($"Ship alarm animation sync failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Starts the objective chime loading before anything can need it. The
        /// clip comes off disk asynchronously, and the first completion of a run
        /// is the one moment where arriving late would be silent.
        /// </summary>
        internal void PrewarmObjectiveChime()
        {
            if (_objectiveChimeRequested)
                return;

            _objectiveChimeRequested = true;
            FacilityAudioClipLoader.Request(
                this,
                ObjectiveChimeClipFile,
                clip => _objectiveChimeClip = clip);
        }

        /// <summary>
        /// The objective-completion chime, ship speakers only. It shipped with a
        /// 2D UI copy so the crew member inside the facility would hear their
        /// own completion, and playtesting overturned that: a chime that follows
        /// players everywhere reads as an annoying UI beep, not a ship
        /// broadcast. Whoever is in the facility learns it from the row instead.
        /// </summary>
        internal void PlayObjectiveChime()
        {
            PrewarmObjectiveChime();
            PlayShipAudibleOneShot(_objectiveChimeClip, 0.85f, includeUiLayer: false);
        }

        private void EnsureBatteryAudioClips()
        {
            if (_batteryAlarmClip == null)
                _batteryAlarmClip = FindLoadedAlarmClip() ?? CreateKlaxonClip();
            if (_batteryThudClip == null)
                _batteryThudClip = CreateImpactThudClip();
            if (_batteryFaultClip == null)
                _batteryFaultClip = CreateElectricalFaultClip();

            if (!_batteryAudioLoadStarted)
            {
                _batteryAudioLoadStarted = true;
                StartCoroutine(LoadBatteryAudioClipFromDisk("BatteryHit.mp3", clip => _batteryThudClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("ShipPowerDown.mp3", clip => _batteryPowerDownClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("BatteryCritical.mp3", clip => _batteryCriticalClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("PowerRestored.mp3", clip => _batteryRestoredClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("BatteryRepair.mp3", clip => _batteryRepairClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("BatteryDock.mp3", clip => _batteryDockClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("WorkingBatteryLoop.mp3", clip => _batteryWorkingLoopClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("BrokenBatteryLoop.mp3", clip => _batteryBrokenLoopClip = clip));
                StartCoroutine(LoadBatteryAudioClipFromDisk("BatteryHitMonster.mp3", clip => _batteryHitMonsterClip = clip));
            }
        }

        internal AudioClip BatteryWorkingLoopClip => _batteryWorkingLoopClip;
        internal AudioClip BatteryBrokenLoopClip => _batteryBrokenLoopClip;
        internal void RequestBatteryAudioClips() => EnsureBatteryAudioClips();

        private IEnumerator LoadBatteryAudioClipFromDisk(string fileName, Action<AudioClip> assign)
        {
            string path = ResolveBatteryAudioPath(fileName);
            if (string.IsNullOrEmpty(path))
            {
                ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Battery audio missing: {fileName}; keeping procedural fallback.");
                yield break;
            }

            using (UnityEngine.Networking.UnityWebRequest request =
                UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
                {
                    ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Failed loading battery audio '{path}': {request.error}");
                    yield break;
                }

                AudioClip clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                    yield break;

                clip.name = "LGUShipSystems_" + fileName;
                assign(clip);
            }
        }

        private static string ResolveBatteryAudioPath(string fileName)
        {
            string assemblyDir = System.IO.Path.GetDirectoryName(typeof(ShipSystemsBootstrap).Assembly.Location) ?? string.Empty;
            string[] candidates =
            {
                !string.IsNullOrWhiteSpace(assemblyDir) ? System.IO.Path.Combine(assemblyDir, "Audio", fileName) : null,
                System.IO.Path.Combine(BepInEx.Paths.PluginPath, "y4ngz-Y4NGZCompany", "Audio", fileName),
                System.IO.Path.Combine(BepInEx.Paths.PluginPath, "Audio", fileName),
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string candidate = candidates[i];
                if (!string.IsNullOrWhiteSpace(candidate) && System.IO.File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        private static AudioClip FindLoadedAlarmClip()
        {
            try
            {
                string[] names =
                {
                    "ShipAlarmHornConstant",
                    "FireAlarm",
                    "DeadlineAlarm",
                    "0DaysLeftAlert",
                    "ShipAlarm",
                    "RedAlarmSFX",
                    "ShipAlarmSFX"
                };

                AudioClip[] clips = Resources.FindObjectsOfTypeAll<AudioClip>();
                for (int n = 0; n < names.Length; n++)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        AudioClip clip = clips[i];
                        if (clip != null &&
                            clip.length >= 1.0f &&
                            string.Equals(clip.name, names[n], StringComparison.OrdinalIgnoreCase))
                        {
                            return clip;
                        }
                    }
                }
            }
            catch
            {
                // Runtime-generated fallback below is always available.
            }

            return null;
        }

        private static void PlayShipAudibleOneShot(
            AudioClip clip,
            float volume,
            bool includeUiLayer = true)
        {
            if (clip == null) return;

            StartOfRound sor = StartOfRound.Instance;
            AudioSource source = null;
            if (sor != null)
                source = sor.shipDoorAudioSource != null ? sor.shipDoorAudioSource : sor.speakerAudioSource;

            if (source != null)
                source.PlayOneShot(clip, Mathf.Clamp01(volume));

            // The UI layer exists for the battery emergencies, which have to
            // reach a crew member deep in the facility. Routine sounds skip it:
            // hearing the ship from everywhere reads as a bug, not a broadcast.
            if (!includeUiLayer)
                return;

            AudioSource ui = HUDManager.Instance != null ? HUDManager.Instance.UIAudio : null;
            if (ui != null && ui != source)
                ui.PlayOneShot(clip, Mathf.Clamp01(volume * 0.45f));
        }

        private void PlayWorldOneShot(AudioClip clip, Vector3 position, float volume, float maxDistance)
        {
            if (clip == null) return;

            GameObject go = new GameObject("LGUShipSystems_BatteryImpactAudio");
            go.transform.position = position;
            AudioSource source = go.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4f;
            source.maxDistance = Mathf.Max(12f, maxDistance);
            source.volume = Mathf.Clamp01(volume);
            source.PlayOneShot(clip);
            Destroy(go, clip.length + 0.25f);
        }

        private void ApplyEmergencyProtocol(bool active)
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null) return;

            // Guard on the applied value: the TV lookup below is a
            // FindObjectOfType and the lever/door writes are pure state, so an
            // unchanged request has nothing to do. The visual call keeps its own
            // guard, so an invalidated visual cache still re-applies through it.
            if (_appliedEmergencyProtocolActive == active)
            {
                ApplyShipPowerVisualState(powerOnline: !active);
                return;
            }

            _appliedEmergencyProtocolActive = active;
            ApplyShipPowerVisualState(powerOnline: !active);

            if (active && IsServer())
            {
                try
                {
                    TVScript tv = FindObjectOfType<TVScript>();
                    if (tv != null && tv.tvOn)
                        tv.TurnOffTVServerRpc();
                }
                catch (Exception ex)
                {
                    LogVerbose($"Ship TV power-down skipped: {ex.Message}");
                }
            }

            try
            {
                StartMatchLever lever = FindObjectOfType<StartMatchLever>();
                if (lever != null && lever.triggerScript != null)
                {
                    lever.triggerScript.interactable = !active;
                    if (active)
                        lever.triggerScript.disabledHoverTip = "Emergency protocol active";
                }

                HangarShipDoor hangarDoor = FindObjectOfType<HangarShipDoor>();
                if (hangarDoor != null)
                {
                    hangarDoor.SetDoorButtonsEnabled(doorButtonsEnabled: !active);
                }
            }
            catch (Exception ex)
            {
                LogVerbose($"Emergency protocol sync failed: {ex.Message}");
            }
        }

        // Held while the full-wall takeover owns the monitors. Deliberately NOT
        // gated on _primaryMonitorTakeoverActive — CCTV scopes itself to the two
        // large lower monitors and expects these power visuals to keep running.
        private bool DeferPowerVisualDuringTakeover(bool powerOnline)
        {
            if (!_externalMonitorTakeoverActive) return false;

            _powerVisualDeferred = true;
            _deferredPowerVisualOnline = powerOnline;
            // The takeover repaints the monitor faces itself, so whatever we
            // last applied is no longer what is on screen. Forget it, or the
            // replay once the takeover ends would be swallowed by the guard.
            _appliedPowerVisualOnline = null;
            LogVerbose($"Ship power visual deferred during external monitor takeover (online={powerOnline}).");
            return true;
        }

        private void ApplyPrimaryMapScreenPower(StartOfRound sor, bool powerOnline)
        {
            if (_primaryMonitorTakeoverActive)
            {
                _primaryMapScreenPowerDeferred = true;
                _deferredPrimaryMapScreenPowerOnline = powerOnline;
                LogVerbose($"Primary map-screen power deferred during monitor takeover (online={powerOnline}).");
                return;
            }

            sor?.mapScreen?.SwitchScreenOn(on: powerOnline);
        }

        private void ApplyShipPowerVisualState(bool powerOnline)
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null) return;

            // Defer check first: it invalidates the applied cache, so a takeover
            // that matches the currently applied state still replays afterwards.
            if (DeferPowerVisualDuringTakeover(powerOnline)) return;

            // Change-guard (issue #500). Everything below is idempotent world
            // state, and SetShipLightsServerRpc is a network call that vanilla
            // also persists — re-issuing it on every drain broadcast was the
            // RPC storm. A null cache (fresh round, post-takeover) applies once.
            if (_appliedPowerVisualOnline == powerOnline) return;
            _appliedPowerVisualOnline = powerOnline;

            // Before the vanilla screen swap below: its original-material cache
            // is built on the first power-off and must record the vanilla
            // camera slot, not a ceremony clone that will be destroyed. A
            // still-open presentation rebinds through the maintenance pass once
            // power returns.
            if (!powerOnline)
                _ceremonyCameraBinding.Release();

            try
            {
                ApplyPrimaryMapScreenPower(sor, powerOnline);
                if (sor.IsServer)
                    sor.shipRoomLights?.SetShipLightsServerRpc(setLightsOn: powerOnline);
                else
                    sor.shipRoomLights?.SetShipLightsOnLocalClientOnly(setLightsOn: powerOnline);
                _powerDisplay?.SetPoweredVisual(powerOnline);
                _monitorStyler?.SetPoweredVisual(powerOnline);
                _monitorRowDirector?.SetPowered(powerOnline);
                SetVanillaShipScreensPoweredLocal(powerOnline);
                if (!powerOnline)
                    LogMonitorWallStateOnce();
            }
            catch (Exception ex)
            {
                LogVerbose($"Ship power visual sync failed: {ex.Message}");
            }
        }

        // Round-4 census identified the screens that stay lit after power-off:
        // vanilla 'Cube' slot ShipScreen1Mat and 'SingleScreen' ShipScreen2Mat
        // (both emissive). Swap those slots to a black material while power is
        // off — swap references only, never mutate the vanilla materials.
        private void SetVanillaShipScreensPoweredLocal(bool powerOnline)
        {
            bool off = !powerOnline;
            if (_shipScreenPowerOff == off)
                return;
            _shipScreenPowerOff = off;

            try
            {
                if (off)
                    BuildShipScreenPowerCacheIfNeeded();

                for (int i = 0; i < _shipScreenRenderers.Count; i++)
                {
                    MeshRenderer renderer = _shipScreenRenderers[i];
                    if (renderer == null)
                        continue;
                    renderer.sharedMaterials = off ? _shipScreenBlackMaterials[i] : _shipScreenOriginalMaterials[i];
                }
            }
            catch (Exception ex)
            {
                LogVerbose($"Vanilla ship screen power swap failed: {ex.Message}");
            }
        }

        private void BuildShipScreenPowerCacheIfNeeded()
        {
            bool valid = _shipScreenRenderers.Count > 0;
            for (int i = 0; valid && i < _shipScreenRenderers.Count; i++)
            {
                if (_shipScreenRenderers[i] == null)
                    valid = false;
            }

            if (valid)
                return;

            _shipScreenRenderers.Clear();
            _shipScreenOriginalMaterials.Clear();
            _shipScreenBlackMaterials.Clear();

            if (_shipScreenBlackMaterial == null)
            {
                Shader shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Standard");
                _shipScreenBlackMaterial = new Material(shader) { name = "LGUShipSystems_ScreenOffBlack" };
                _shipScreenBlackMaterial.color = Color.black;
                if (_shipScreenBlackMaterial.HasProperty("_UnlitColor"))
                    _shipScreenBlackMaterial.SetColor("_UnlitColor", Color.black);
                if (_shipScreenBlackMaterial.HasProperty("_BaseColor"))
                    _shipScreenBlackMaterial.SetColor("_BaseColor", Color.black);
            }

            GameObject wall = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall");
            if (wall == null)
                return;

            MeshRenderer[] renderers = wall.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer renderer = renderers[i];
                if (renderer == null)
                    continue;
                string rendererName = renderer.gameObject.name;
                if (rendererName != "Cube" && rendererName != "SingleScreen")
                    continue;

                Material[] original = renderer.sharedMaterials;
                Material[] black = (Material[])original.Clone();
                bool any = false;
                for (int m = 0; m < black.Length; m++)
                {
                    string materialName = black[m] != null ? black[m].name ?? string.Empty : string.Empty;
                    if (materialName.StartsWith("ShipScreen", StringComparison.OrdinalIgnoreCase))
                    {
                        black[m] = _shipScreenBlackMaterial;
                        any = true;
                    }
                }

                if (!any)
                    continue;

                _shipScreenRenderers.Add(renderer);
                _shipScreenOriginalMaterials.Add(original);
                _shipScreenBlackMaterials.Add(black);
            }
        }

        // One-shot power-off census of the monitor wall so the next Player.log
        // identifies which screen (the beige neighbour) stays lit in the dark.
        private void LogMonitorWallStateOnce()
        {
            if (_loggedMonitorWallState)
                return;
            _loggedMonitorWallState = true;

            try
            {
                GameObject wall = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall");
                if (wall == null)
                {
                    ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems.PowerOff] MonitorWall not found for census.");
                    return;
                }

                MeshRenderer[] renderers = wall.GetComponentsInChildren<MeshRenderer>(includeInactive: false);
                for (int i = 0; i < renderers.Length; i++)
                {
                    MeshRenderer r = renderers[i];
                    if (r == null || !r.enabled) continue;
                    Material[] mats = r.sharedMaterials;
                    string matNames = string.Empty;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (mat == null) continue;
                        bool emissive = mat.HasProperty("_EmissiveColor") && mat.GetColor("_EmissiveColor").maxColorComponent > 0.01f;
                        matNames += $"{mat.name}(emissive={emissive}); ";
                    }
                    ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems.PowerOff] MonitorWall renderer '{r.gameObject.name}': {matNames}");
                }
            }
            catch (Exception ex)
            {
                LogVerbose($"Monitor wall census failed: {ex.Message}");
            }
        }

        private float GetPowerCapacity()
        {
            int capacitorLevel = GetUpgradeLevel(ShipUpgradeId.BackupCapacitor);
            return Mathf.Max(10f, ShipSystemsBootstrap.BasePowerCapacity.Value + capacitorLevel * 25f);
        }

        private void EnsureSaveLoaded(bool force = false)
        {
            string saveName = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.currentSaveFileName
                : null;

            if (!force && _loadedSaveThisSession && _loadedSaveName == saveName)
                return;

            _loadedSaveThisSession = true;
            _loadedSaveName = saveName;
            LoadPendingLayout();

            // On a client every upgrade level (and therefore the computed layout) is
            // host state delivered by MsgUpgradeState. Loading the client's own solo
            // save over it would briefly show that client's private ship build.
            if (!IsServerRuntime()) return;

            _upgradeLevels.Clear();

            if (string.IsNullOrEmpty(saveName)) return;

            try
            {
                string raw = ES3.Load<string>(SaveKey, saveName, defaultValue: string.Empty);
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    string[] entries = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < entries.Length; i++)
                    {
                        string[] pair = entries[i].Split(':');
                        if (pair.Length != 2) continue;
                        if (!int.TryParse(pair[0], out int idValue)) continue;
                        if (!int.TryParse(pair[1], out int level)) continue;
                        ShipUpgradeId id = (ShipUpgradeId)idValue;
                        if (id == ShipUpgradeId.None || level <= 0) continue;
                        _upgradeLevels[id] = level;
                    }
                }
                LogVerbose($"Loaded upgrade state: {raw}");
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to load upgrade state: {ex.Message}");
            }
        }

        private void SaveUpgradeState()
        {
            string saveName = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.currentSaveFileName
                : null;
            if (string.IsNullOrEmpty(saveName)) return;

            try
            {
                string raw = string.Join(";", _upgradeLevels
                    .Where(pair => pair.Value > 0)
                    .OrderBy(pair => (int)pair.Key)
                    .Select(pair => $"{(int)pair.Key}:{pair.Value}"));
                ES3.Save(SaveKey, raw, saveName);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to save upgrade state: {ex.Message}");
            }
        }

        private void SavePendingLayout()
        {
            // A client's currentSaveFileName is their own solo slot. Persisting the
            // host's layout there would resurrect it the next time they host.
            if (!IsServerRuntime()) return;

            string saveName = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.currentSaveFileName
                : null;
            if (string.IsNullOrEmpty(saveName)) return;

            try
            {
                ES3.Save(PendingLayoutSaveKey, (int)_pendingLayout, saveName);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to save pending layout: {ex.Message}");
            }
        }

        private void LoadPendingLayout()
        {
            // Clients take their layout state from the host snapshot only. Reading
            // their own solo save here is what let a client rebuild ship geometry in
            // a lobby where the host never refitted (issue #426).
            if (!IsServerRuntime())
            {
                _pendingLayout = ShipLayoutType.Vanilla;
                return;
            }

            string saveName = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.currentSaveFileName
                : null;
            if (string.IsNullOrEmpty(saveName)) return;

            try
            {
                int raw = ES3.Load<int>(PendingLayoutSaveKey, saveName, defaultValue: 0);
                _pendingLayout = (ShipLayoutType)Mathf.Clamp(raw, 0, 3);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to load pending layout: {ex.Message}");
                _pendingLayout = ShipLayoutType.Vanilla;
            }
        }

        private void ClearPendingLayout()
        {
            _pendingLayout = ShipLayoutType.Vanilla;
            _refitTransitionQueued = false;
            SavePendingLayout();
        }

        private bool TryBeginQueuedRefitTransition()
        {
            // Only the host may author a refit. A client running this would start a
            // local-only rebuild and block its own start lever.
            if (!IsServerRuntime()) return false;

            LoadPendingLayout();

            if (_pendingLayout == ShipLayoutType.Vanilla) return false;
            if (_pendingLayout == _appliedLayoutThisSession) return false;

            if (_refitTransitionQueued || ShipRefitTransition.IsRunning)
                return true;

            _refitTransitionQueued = true;
            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Starting ship refit transition for pending layout {_pendingLayout}.");
            HUDManager.Instance?.DisplayTip("SHIP REFIT", "Structural retrofit in progress. Departure paused.", isWarning: false);

            BroadcastRefitTransition(_pendingLayout);
            StartLocalRefitTransition(_pendingLayout);
            return true;
        }

        internal void TryApplyPendingLayout()
        {
            if (!IsServerRuntime()) return;
            if (_pendingLayout == ShipLayoutType.Vanilla) return;
            if (_pendingLayout == _appliedLayoutThisSession) return;

            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null)
            {
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply skipped: StartOfRound unavailable.");
                return;
            }

            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Applying pending layout {_pendingLayout} during orbit arrival.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(_pendingLayout, sor))
            {
                _appliedLayoutThisSession = _pendingLayout;
                ClearPendingLayout();
                StartCoroutine(DelayedLayoutObjectRefresh(_appliedLayoutThisSession));
                ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] Pending layout applied successfully.");
            }
            else
            {
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply failed; will retry on next departure.");
            }
        }

        internal void ApplyPendingLayoutAtAwake(StartOfRound sor)
        {
            // ShipSystemsController is DontDestroyOnLoad, so _appliedLayoutThisSession
            // persists across main-menu transitions. Reset it here because each
            // StartOfRound.Awake represents a fresh scene load.
            _appliedLayoutThisSession = ShipLayoutType.Vanilla;
            _deferLayoutApply = false;
            _nextReplicatedLayoutApplyAt = 0f;
            _deferredReplicatedLayout = ShipLayoutType.Vanilla;
            _replicatedLayoutBlockedByMissingMod = ShipLayoutType.Vanilla;
            // The scene reloaded with vanilla ship geometry, so the cached layout id has
            // to follow it back to Vanilla or a host-after-client session keeps reporting
            // the previous session's layout to the wall/monitor placement code.
            ShipLayoutManager.CurrentLayout = ShipLayoutType.Vanilla;

            // A client's ship geometry is whatever the host replicates. Never seed it
            // from the client's own save (issue #426): wait for the layout snapshot.
            if (!IsServerRuntime())
            {
                _pendingLayout = ShipLayoutType.Vanilla;
                _refitTransitionQueued = false;
                // Drop upgrade levels carried over from a previous solo session on this
                // machine; the host's snapshot repopulates them within one tick.
                _upgradeLevels.Clear();
                return;
            }

            if (sor == null || sor.elevatorTransform == null)
            {
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] StartOfRound not ready at Awake; will retry at Start.");
                _deferLayoutApply = true;
                return;
            }

            LoadPendingLayout();
            if (_pendingLayout == ShipLayoutType.Vanilla) return;

            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Applying pending layout {_pendingLayout} at Awake.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(_pendingLayout, sor))
            {
                _appliedLayoutThisSession = _pendingLayout;
                ClearPendingLayout();
                StartCoroutine(DelayedLayoutObjectRefresh(_appliedLayoutThisSession));
            }
            else
            {
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply failed at Awake; will retry at Start.");
                _deferLayoutApply = true;
            }
        }

        internal void ApplyPendingLayoutAtStart(StartOfRound sor)
        {
            if (!_deferLayoutApply) return;
            _deferLayoutApply = false;
            if (!IsServerRuntime()) return;

            if (sor == null || sor.elevatorTransform == null)
            {
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] StartOfRound not ready at Start; layout application aborted.");
                return;
            }

            LoadPendingLayout();
            if (_pendingLayout == ShipLayoutType.Vanilla) return;

            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Retrying pending layout {_pendingLayout} at Start.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(_pendingLayout, sor))
            {
                _appliedLayoutThisSession = _pendingLayout;
                ClearPendingLayout();
                StartCoroutine(DelayedLayoutObjectRefresh(_appliedLayoutThisSession));
            }
            else
            {
                ShipSystemsBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply failed at Start.");
            }
        }

        internal void ApplyPendingLayoutAtStartGame(StartOfRound sor)
        {
            // Do not structurally mutate the ship from StartGame. The latest
            // crash happened after enabling the two-story prefab/catwalk here,
            // while other mods and Unity were already entering moon generation.
            // Leave the pending layout saved so Awake/Start can apply it on a
            // clean StartOfRound scene load instead.
            if (_pendingLayout != ShipLayoutType.Vanilla && _pendingLayout != _appliedLayoutThisSession)
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Pending layout {_pendingLayout} left queued; StartGame is too late for a safe structural refit.");
        }

        private void EnsureNetworkHandlers()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null || !nm.IsListening) return;
            if (_networkHandlersRegistered && ReferenceEquals(_registeredNetworkManager, nm)) return;
            if (_networkHandlersRegistered) UnregisterNetworkHandlers();

            try
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgVoteStart, OnReceiveVoteStart);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgVoteSubmit, OnReceiveVoteSubmit);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgVoteCounts, OnReceiveVoteCounts);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgVoteResult, OnReceiveVoteResult);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgPowerState, OnReceivePowerState);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgFuelState, OnReceiveFuelState);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgFuelRouteDenied, OnReceiveFuelRouteDenied);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgFuelChuteFeedback, OnReceiveFuelChuteFeedback);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgFuelChuteToggleRequest, OnReceiveFuelChuteToggleRequest);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgFuelChuteState, OnReceiveFuelChuteState);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgUpgradeState, OnReceiveUpgradeState);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgPowerSpend, OnReceivePowerSpend);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgAbilityEvent, OnReceiveAbilityEvent);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgBatteryRestore, OnReceiveBatteryRestore);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgTechnicianRepair, OnReceiveTechnicianRepair);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgUpgradePurchaseRequest, OnReceiveUpgradePurchaseRequest);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgUpgradePurchaseResult, OnReceiveUpgradePurchaseResult);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgRefitTransition, OnReceiveRefitTransition);
                _networkHandlersRegistered = true;
                _registeredNetworkManager = nm;
                LogVerbose("Network handlers registered.");
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] RegisterNamedMessageHandler failed: {ex.Message}");
            }
        }

        private void UnregisterNetworkHandlers()
        {
            if (!_networkHandlersRegistered || _registeredNetworkManager == null || _registeredNetworkManager.CustomMessagingManager == null)
            {
                _networkHandlersRegistered = false;
                _registeredNetworkManager = null;
                return;
            }

            NetworkManager nm = _registeredNetworkManager;

            string[] messages =
            {
                MsgVoteStart, MsgVoteSubmit, MsgVoteCounts, MsgVoteResult, MsgPowerState,
                MsgFuelState, MsgFuelRouteDenied, MsgFuelChuteFeedback, MsgFuelChuteToggleRequest, MsgFuelChuteState, MsgUpgradeState, MsgPowerSpend, MsgAbilityEvent, MsgBatteryRestore,
                MsgTechnicianRepair, MsgUpgradePurchaseRequest, MsgUpgradePurchaseResult, MsgRefitTransition
            };

            for (int i = 0; i < messages.Length; i++)
            {
                try
                {
                    nm.CustomMessagingManager.UnregisterNamedMessageHandler(messages[i]);
                }
                catch
                {
                    // Netcode may already have torn down the transport.
                }
            }

            _networkHandlersRegistered = false;
            _registeredNetworkManager = null;
        }

        private void BroadcastVoteStart(ShipUpgradeId[] options, float seconds)
        {
            int payloadSize = sizeof(int) + sizeof(float) + sizeof(int) * options.Length;
            using (FastBufferWriter writer = new FastBufferWriter(payloadSize, Allocator.Temp))
            {
                writer.WriteValueSafe(options.Length);
                writer.WriteValueSafe(seconds);
                for (int i = 0; i < options.Length; i++)
                {
                    int id = (int)options[i];
                    writer.WriteValueSafe(id);
                }
                SendToAll(MsgVoteStart, writer);
            }
        }

        private void BroadcastVoteCounts(int[] counts)
        {
            int payloadSize = sizeof(int) + sizeof(int) * counts.Length;
            using (FastBufferWriter writer = new FastBufferWriter(payloadSize, Allocator.Temp))
            {
                writer.WriteValueSafe(counts.Length);
                for (int i = 0; i < counts.Length; i++)
                    writer.WriteValueSafe(counts[i]);
                SendToAll(MsgVoteCounts, writer);
            }
        }

        private void BroadcastVoteResult(ShipUpgradeId winner)
        {
            using (FastBufferWriter writer = new FastBufferWriter(sizeof(int), Allocator.Temp))
            {
                int id = (int)winner;
                writer.WriteValueSafe(id);
                SendToAll(MsgVoteResult, writer);
            }
        }

        private void BroadcastPowerState()
        {
            MarkPowerDisplayDirty();
            if (!IsServer()) return;
            int payloadSize = sizeof(float) * 2 + sizeof(bool) * 4;
            using (FastBufferWriter writer = new FastBufferWriter(payloadSize, Allocator.Temp))
            {
                writer.WriteValueSafe(_power);
                writer.WriteValueSafe(GetPowerCapacity());
                writer.WriteValueSafe(_shipPowerOnline);
                writer.WriteValueSafe(_batteryBroken);
                writer.WriteValueSafe(_restoreObjectiveActive);
                writer.WriteValueSafe(_restoreUsesSpareBattery);
                SendToAll(MsgPowerState, writer);
            }
        }

        private void BroadcastFuelState()
        {
            EnsureFuelInitialized();
            MarkPowerDisplayDirty();
            _fuelChute?.SetFuelLevel01(_fuel / Mathf.Max(1f, FuelCapacity));
            if (!IsServer()) return;
            int payloadSize = sizeof(float) * 3 + sizeof(int) + sizeof(bool) * 2 + 96;
            using (FastBufferWriter writer = new FastBufferWriter(payloadSize, Allocator.Temp))
            {
                FixedString64Bytes constellationKey = _currentFuelConstellationKey ?? string.Empty;
                writer.WriteValueSafe(ConfiguredFuelSystemEnabled);
                writer.WriteValueSafe(_fuel);
                writer.WriteValueSafe(FuelCapacity);
                writer.WriteValueSafe(_reservedRouteFuel);
                writer.WriteValueSafe(_reservedFuelRoute.RouteIndex);
                writer.WriteValueSafe(!string.IsNullOrWhiteSpace(_currentFuelConstellationKey));
                writer.WriteValueSafe(constellationKey);
                SendToAll(MsgFuelState, writer);
            }
        }

        private void BroadcastFuelRouteDenied(string denialText)
        {
            if (!IsServer())
                return;

            FixedString128Bytes message = string.IsNullOrWhiteSpace(denialText)
                ? "Insufficient ship fuel for that route."
                : denialText;
            using (FastBufferWriter writer = new FastBufferWriter(160, Allocator.Temp))
            {
                writer.WriteValueSafe(message);
                SendToAll(MsgFuelRouteDenied, writer);
            }
        }

        private void BroadcastUpgradeState()
        {
            if (!IsServer()) return;
            List<KeyValuePair<ShipUpgradeId, int>> entries = _upgradeLevels
                .Where(pair => pair.Value > 0)
                .ToList();
            // The upgrade snapshot doubles as the ship-layout snapshot. It repeats every
            // 2.5s (ServerTickPeriodicState) and is also sent on the orbit/save events,
            // so a late joiner converges on the host's geometry without ever having seen
            // the one-shot MsgRefitTransition (issue #426). The moons-visited count
            // rides the same snapshot for the same reason (issue #444).
            int payloadSize = sizeof(int) + entries.Count * sizeof(int) * 2 + sizeof(int) * 3 + sizeof(bool);
            using (FastBufferWriter writer = new FastBufferWriter(payloadSize, Allocator.Temp))
            {
                writer.WriteValueSafe(entries.Count);
                for (int i = 0; i < entries.Count; i++)
                {
                    int id = (int)entries[i].Key;
                    int level = entries[i].Value;
                    writer.WriteValueSafe(id);
                    writer.WriteValueSafe(level);
                }

                writer.WriteValueSafe((int)_appliedLayoutThisSession);
                writer.WriteValueSafe((int)_pendingLayout);
                writer.WriteValueSafe(_refitTransitionQueued || ShipRefitTransition.IsRunning);
                writer.WriteValueSafe(MonitorRowMoonsVisited.Count);
                SendToAll(MsgUpgradeState, writer);
            }
        }

        private void BroadcastAbilityEvent(int ability)
        {
            if (!IsServer()) return;
            using (FastBufferWriter writer = new FastBufferWriter(sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(ability);
                SendToAll(MsgAbilityEvent, writer);
            }
        }

        private void BroadcastRefitTransition(ShipLayoutType layout)
        {
            if (!IsServer()) return;

            using (FastBufferWriter writer = new FastBufferWriter(sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe((int)layout);
                SendToAll(MsgRefitTransition, writer);
            }
        }

        private void SendVote(int optionIndex)
        {
            using (FastBufferWriter writer = new FastBufferWriter(sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(optionIndex);
                SendToServer(MsgVoteSubmit, writer);
            }
        }

        private void RequestPowerSpend(float amount, string reason)
        {
            using (FastBufferWriter writer = new FastBufferWriter(sizeof(float), Allocator.Temp))
            {
                writer.WriteValueSafe(amount);
                SendToServer(MsgPowerSpend, writer);
            }
        }

        private void SendBatteryRestoreRequest(bool usedApparatus)
        {
            using (FastBufferWriter writer = new FastBufferWriter(sizeof(bool), Allocator.Temp))
            {
                writer.WriteValueSafe(usedApparatus);
                SendToServer(MsgBatteryRestore, writer);
            }
        }

        private void SendUpgradePurchaseRequest(ShipUpgradeId upgrade)
        {
            using (FastBufferWriter writer = new FastBufferWriter(sizeof(int), Allocator.Temp))
            {
                int id = (int)upgrade;
                writer.WriteValueSafe(id);
                SendToServer(MsgUpgradePurchaseRequest, writer);
            }
        }

        private void SendUpgradePurchaseResult(
            ulong targetClientId,
            ShipUpgradePurchaseResult result,
            ShipUpgradeId upgrade,
            int cost,
            int credits)
        {
            using (FastBufferWriter writer = new FastBufferWriter(sizeof(int) * 4, Allocator.Temp))
            {
                writer.WriteValueSafe((int)result);
                writer.WriteValueSafe((int)upgrade);
                writer.WriteValueSafe(cost);
                writer.WriteValueSafe(credits);
                SendToClient(MsgUpgradePurchaseResult, targetClientId, writer);
            }
        }

        private void SendToAll(string messageName, FastBufferWriter writer)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null || !nm.IsServer) return;
            nm.CustomMessagingManager.SendNamedMessageToAll(messageName, writer);
        }

        private void SendToServer(string messageName, FastBufferWriter writer)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null || !nm.IsClient) return;
            nm.CustomMessagingManager.SendNamedMessage(messageName, NetworkManager.ServerClientId, writer);
        }

        private void SendToClient(string messageName, ulong targetClientId, FastBufferWriter writer)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null || !nm.IsServer) return;
            nm.CustomMessagingManager.SendNamedMessage(messageName, targetClientId, writer);
        }

        private void OnReceiveVoteStart(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                int count;
                float seconds;
                reader.ReadValueSafe(out count);
                reader.ReadValueSafe(out seconds);
                count = Mathf.Clamp(count, 0, 8);

                ShipUpgradeId[] options = new ShipUpgradeId[count];
                for (int i = 0; i < count; i++)
                {
                    int id;
                    reader.ReadValueSafe(out id);
                    options[i] = (ShipUpgradeId)id;
                }

                _voteOptions = options;
                _latestVoteCounts = new int[count];
                _voteActive = count > 0;
                _localVoteSubmitted = false;
                _voteEndsAt = Time.realtimeSinceStartup + seconds;

                EnsureVoteUi();
                _voteUi.Show(options, seconds, SubmitLocalVote);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed vote start: {ex.Message}");
            }
        }

        private void OnReceiveVoteSubmit(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer()) return;
            int optionIndex;
            reader.ReadValueSafe(out optionIndex);
            RegisterVote(senderClientId, optionIndex);
        }

        private void OnReceiveVoteCounts(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                int count;
                reader.ReadValueSafe(out count);
                count = Mathf.Clamp(count, 0, 8);
                int[] counts = new int[count];
                for (int i = 0; i < count; i++)
                    reader.ReadValueSafe(out counts[i]);
                _latestVoteCounts = counts;
                _voteUi?.SetVoteCounts(counts);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed vote counts: {ex.Message}");
            }
        }

        private void OnReceiveVoteResult(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                int id;
                reader.ReadValueSafe(out id);
                ShipUpgradeId winner = (ShipUpgradeId)id;
                _voteActive = false;
                _quotaVoteQueued = false;
                _localVoteSubmitted = false;
                _voteUi?.ShowResult(winner);
                HUDManager.Instance?.DisplayTip("REQUISITION APPROVED", ShipUpgradeCatalog.Get(winner).Title, isWarning: false);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed vote result: {ex.Message}");
            }
        }

        private void OnReceivePowerState(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                float power;
                float capacity;
                bool online;
                bool broken;
                bool objective;
                bool spareBattery;

                reader.ReadValueSafe(out power);
                reader.ReadValueSafe(out capacity);
                reader.ReadValueSafe(out online);
                reader.ReadValueSafe(out broken);
                reader.ReadValueSafe(out objective);
                reader.ReadValueSafe(out spareBattery);

                _power = Mathf.Clamp(power, 0f, Mathf.Max(1f, capacity));
                _shipPowerOnline = online;
                _batteryBroken = broken;
                _restoreObjectiveActive = objective;
                _restoreUsesSpareBattery = spareBattery;
                MarkPowerDisplayDirty();
                // Only the binary flags drive the emergency protocol; the power
                // float alone must not re-run it. Nulls on first receipt mean a
                // late joiner's opening payload always applies full state.
                if (_lastReceivedPowerOnline != online || _lastReceivedBatteryBroken != broken)
                {
                    _lastReceivedPowerOnline = online;
                    _lastReceivedBatteryBroken = broken;
                    ApplyEmergencyProtocol(active: !online || broken);
                }
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed power state: {ex.Message}");
            }
        }

        private void OnReceiveFuelChuteToggleRequest(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer())
                return;

            SetFuelChuteOpen(!FuelChuteOpen, broadcast: true, resetIdleTimer: true);
        }

        private void OnReceiveFuelChuteState(ulong senderClientId, FastBufferReader reader)
        {
            try
            {
                bool open;
                reader.ReadValueSafe(out open);
                _fuelChuteOpen = open;
                _fuelChute?.SetOpenLocal(open, immediate: false);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed chute state: {ex.Message}");
            }
        }
        private void OnReceiveFuelState(ulong senderClientId, FastBufferReader reader)
        {
            try
            {
                bool fuelSystemEnabled;
                float fuel;
                float capacity;
                float reserved;
                int reservedRouteIndex;
                bool hasConstellation;
                FixedString64Bytes constellationKey;

                reader.ReadValueSafe(out fuelSystemEnabled);
                reader.ReadValueSafe(out fuel);
                reader.ReadValueSafe(out capacity);
                reader.ReadValueSafe(out reserved);
                reader.ReadValueSafe(out reservedRouteIndex);
                reader.ReadValueSafe(out hasConstellation);
                reader.ReadValueSafe(out constellationKey);

                _fuelSystemEnabled = fuelSystemEnabled;
                _fuelSystemEnabledReplicated = true;
                _fuelInitialized = true;
                _fuel = Mathf.Clamp(fuel, 0f, Mathf.Max(1f, capacity));
                _reservedRouteFuel = Mathf.Max(0f, reserved);
                if (_reservedRouteFuel <= 0f || reservedRouteIndex < 0)
                    _reservedFuelRouteKey = string.Empty;
                _currentFuelConstellationKey = hasConstellation ? ShipFuelConfig.NormalizeKey(constellationKey.ToString()) : string.Empty;
                MarkPowerDisplayDirty();
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed fuel state: {ex.Message}");
            }
        }

        private void OnReceiveFuelRouteDenied(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                FixedString128Bytes message;
                reader.ReadValueSafe(out message);
                HUDManager.Instance?.DisplayTip("SHIP FUEL LOW", message.ToString(), isWarning: true);

                Terminal terminal = FindObjectOfType<Terminal>();
                if (terminal != null)
                    terminal.useCreditsCooldown = false;
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed fuel denial: {ex.Message}");
            }
        }

        private void OnReceiveFuelChuteFeedback(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                int added;
                int requested;
                reader.ReadValueSafe(out added);
                reader.ReadValueSafe(out requested);
                _fuelChute?.PlaySwallowLocal(added, requested);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed chute feedback: {ex.Message}");
            }
        }

        private void OnReceiveUpgradeState(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                int count;
                reader.ReadValueSafe(out count);
                count = Mathf.Clamp(count, 0, 64);
                _upgradeLevels.Clear();
                for (int i = 0; i < count; i++)
                {
                    int idValue;
                    int level;
                    reader.ReadValueSafe(out idValue);
                    reader.ReadValueSafe(out level);
                    if (level > 0)
                        _upgradeLevels[(ShipUpgradeId)idValue] = level;
                }

                int activeRaw;
                int pendingRaw;
                bool hostRefitActive;
                reader.ReadValueSafe(out activeRaw);
                reader.ReadValueSafe(out pendingRaw);
                reader.ReadValueSafe(out hostRefitActive);

                ApplyReplicatedLayoutState(
                    (ShipLayoutType)Mathf.Clamp(activeRaw, 0, 3),
                    (ShipLayoutType)Mathf.Clamp(pendingRaw, 0, 3),
                    hostRefitActive);

                // Read last on purpose: the layout is the load-bearing half of this
                // snapshot, and a monitor number must never be what stops it landing.
                int moonsVisited;
                reader.ReadValueSafe(out moonsVisited);
                MonitorRowMoonsVisited.ApplyReplicated(moonsVisited);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed upgrade state: {ex.Message}");
            }
        }

        /// <summary>
        /// Client-side convergence on the host's ship layout. Idempotent: the applied
        /// layout for this scene load is tracked in <see cref="_appliedLayoutThisSession"/>
        /// (reset in StartOfRound.Awake), so a repeated snapshot carrying the same layout
        /// id is a no-op and never rebuilds geometry twice.
        /// </summary>
        private void ApplyReplicatedLayoutState(ShipLayoutType hostActive, ShipLayoutType hostPending, bool hostRefitActive)
        {
            // The host authored this state; it must not re-apply its own broadcast.
            if (IsServerRuntime()) return;

            // Mirrored purely so the lock/queued HUD text reads the same on every machine.
            _pendingLayout = hostPending;

            if (hostActive == ShipLayoutType.Vanilla || hostActive == _appliedLayoutThisSession)
            {
                // Nothing outstanding for the orbit hook to drain: either the host has no
                // layout to replicate or this machine already matches it.
                _deferredReplicatedLayout = ShipLayoutType.Vanilla;
                return;
            }

            // An in-lobby refit owns the apply: it runs under the blackout transition
            // started by MsgRefitTransition. Let it finish rather than rebuilding
            // geometry underneath it.
            if (hostRefitActive || _refitTransitionQueued || ShipRefitTransition.IsRunning) return;

            // Permanent failure, not a transient one: this machine does not have the mod
            // whose bundle the layout is built from, so no number of retries will ever
            // build it. Warn once, keep the vanilla ship, and stop attempting (issue #436).
            if (ShipLayoutManager.TryGetMissingLayoutMod(hostActive, out string missingModName))
            {
                if (_replicatedLayoutBlockedByMissingMod != hostActive)
                {
                    _replicatedLayoutBlockedByMissingMod = hostActive;
                    ShipSystemsBootstrap.Log.LogWarning(
                        $"[LGUShipSystems] The host is running ship layout {hostActive}, which requires \"{missingModName}\". " +
                        "That mod is not installed on this client, so the vanilla ship layout is kept here. " +
                        $"Install {missingModName} to match the host's ship.");
                }
                return;
            }
            _replicatedLayoutBlockedByMissingMod = ShipLayoutType.Vanilla;

            // Every host-side apply path runs at a scene load or on orbit arrival, never
            // mid-round: TryApplyLayoutWithSafeguards teleports the crew 30 m above the
            // ship and disables their CharacterController, which is catastrophic while
            // they are on a moon. A snapshot that lands mid-round (e.g. after a missed
            // one-shot MsgRefitTransition) is held until the next ship phase (issue #436).
            if (!IsInOrbit())
            {
                if (_deferredReplicatedLayout != hostActive)
                {
                    _deferredReplicatedLayout = hostActive;
                    ShipSystemsBootstrap.Log.LogInfo(
                        $"[LGUShipSystems] Replicated host layout {hostActive} deferred: the ship is not in orbit. " +
                        "It will be applied when the ship next returns to orbit.");
                }
                return;
            }

            if (Time.realtimeSinceStartup < _nextReplicatedLayoutApplyAt) return;

            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null)
            {
                _nextReplicatedLayoutApplyAt = Time.realtimeSinceStartup + 2f;
                return;
            }

            _deferredReplicatedLayout = ShipLayoutType.Vanilla;
            _nextReplicatedLayoutApplyAt = Time.realtimeSinceStartup + 5f;
            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Applying replicated host layout {hostActive} on this client.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(hostActive, sor))
            {
                _appliedLayoutThisSession = hostActive;
                ShipLayoutManager.CurrentLayout = hostActive;
                ShipLayoutRefresh.RefreshAllLguReferences();
                StartCoroutine(DelayedLayoutObjectRefresh(hostActive));
                ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Replicated layout {hostActive} applied.");
            }
            else
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Replicated layout {hostActive} failed to apply; retrying on the next snapshot.");
            }
        }

        /// <summary>
        /// Drains the layout snapshot that <see cref="ApplyReplicatedLayoutState"/> held back
        /// because it arrived mid-round. Called on the rising edge into the ship phase, which
        /// is the same window the host's own orbit apply path uses (issue #436). Runs the apply
        /// immediately rather than waiting for the next 2.5s snapshot repeat.
        /// </summary>
        private void ApplyDeferredReplicatedLayout()
        {
            if (IsServerRuntime()) return;

            ShipLayoutType deferred = _deferredReplicatedLayout;
            if (deferred == ShipLayoutType.Vanilla) return;
            if (deferred == _appliedLayoutThisSession)
            {
                _deferredReplicatedLayout = ShipLayoutType.Vanilla;
                return;
            }

            _nextReplicatedLayoutApplyAt = 0f;
            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Ship reached orbit; applying deferred host layout {deferred}.");
            ApplyReplicatedLayoutState(deferred, _pendingLayout, hostRefitActive: false);
        }

        private void OnReceivePowerSpend(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer()) return;
            float amount;
            reader.ReadValueSafe(out amount);
            TrySpendPower(Mathf.Max(0f, amount), "remote client request");
        }

        private void OnReceiveAbilityEvent(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            int ability;
            reader.ReadValueSafe(out ability);
            switch (ability)
            {
                case AbilityBatteryFailureSequence:
                    _batteryStation?.ShowBrokenState();
                    StartBatteryFailureLocalEffects();
                    break;
                case AbilityBatteryBroken:
                    _batteryStation?.ShowBrokenState();
                    _criticalAlert.Hide();
                    ForceHangarDoorOpenLocal();
                    break;
                case AbilityBatteryCritical:
                    PlayBatteryCriticalLocal();
                    break;
                case AbilityBatteryRestoredSpare:
                    OnBatteryRestoredLocal(usedApparatus: false);
                    SetShipAlarmAnimation(active: false);
                    break;
                case AbilityBatteryDropRepaired:
                    OnBatteryDropRepairedLocal();
                    break;
                case AbilityBatterySabotageHit:
                    Vector3 sourcePosition;
                    if (!TryGetBatterySocketPosition(out sourcePosition))
                    {
                        StartOfRound sor = StartOfRound.Instance;
                        sourcePosition = sor != null && sor.elevatorTransform != null
                            ? sor.elevatorTransform.position
                            : Vector3.zero;
                    }
                    PlayBatterySabotageFeedbackLocal(sourcePosition, 1);
                    break;
                case AbilityBatteryRestored:
                    OnBatteryRestoredLocal(usedApparatus: true);
                    SetShipAlarmAnimation(active: false);
                    break;
                case AbilityBatterySabotageHitCritical:
                    Vector3 criticalSourcePosition;
                    if (!TryGetBatterySocketPosition(out criticalSourcePosition))
                    {
                        StartOfRound criticalSor = StartOfRound.Instance;
                        criticalSourcePosition = criticalSor != null && criticalSor.elevatorTransform != null
                            ? criticalSor.elevatorTransform.position
                            : Vector3.zero;
                    }
                    PlayBatterySabotageFeedbackLocal(criticalSourcePosition, 1, critical: true);
                    break;
            }
        }

        private void OnReceiveBatteryRestore(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer()) return;

            bool usedApparatus = false;
            try
            {
                reader.ReadValueSafe(out usedApparatus);
            }
            catch
            {
                // Older payloads carried no item flag; treat as apparatus dock.
                usedApparatus = true;
            }

            PlayerControllerB player = FindPlayerByClientId(senderClientId);
            if (TryGetHeldRestoreItem(player, out GrabbableObject restoreItem))
            {
                usedApparatus = IsApparatusObject(restoreItem);
                ConsumeRestoreItem(player, restoreItem);
            }
            else
            {
                LogVerbose($"Battery restore request from {senderClientId} had no server-visible restore item; restoring anyway to avoid a stale held-item desync.");
            }

            RestoreBatteryPower(usedApparatus, player);
        }

        private void OnReceiveTechnicianRepair(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer()) return;
            ServerPerformTechnicianRepair(FindPlayerByClientId(senderClientId));
        }

        private void OnReceiveUpgradePurchaseRequest(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServer()) return;

            int idValue;
            reader.ReadValueSafe(out idValue);
            ShipUpgradeId upgrade = (ShipUpgradeId)idValue;

            Terminal terminal = FindObjectOfType<Terminal>();
            int cost;
            ShipUpgradePurchaseResult result = ServerPurchaseUpgrade(upgrade, terminal, out cost);
            int credits = terminal != null ? terminal.groupCredits : 0;
            SendUpgradePurchaseResult(senderClientId, result, upgrade, cost, credits);
        }

        private void OnReceiveUpgradePurchaseResult(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                int resultValue;
                int idValue;
                int cost;
                int credits;
                reader.ReadValueSafe(out resultValue);
                reader.ReadValueSafe(out idValue);
                reader.ReadValueSafe(out cost);
                reader.ReadValueSafe(out credits);

                ShipUpgradePurchaseResult result = (ShipUpgradePurchaseResult)resultValue;
                ShipUpgradeId upgrade = (ShipUpgradeId)idValue;
                bool success = result == ShipUpgradePurchaseResult.Success;
                HUDManager.Instance?.DisplayTip(
                    success ? "UPGRADE INSTALLED" : "UPGRADE DENIED",
                    FormatPurchaseResult(result, upgrade, cost, credits),
                    isWarning: !success);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed purchase result: {ex.Message}");
            }
        }

        private void OnReceiveRefitTransition(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsServerMessage(senderClientId)) return;

            try
            {
                int raw;
                reader.ReadValueSafe(out raw);
                ShipLayoutType layout = (ShipLayoutType)Mathf.Clamp(raw, 0, 3);
                _refitTransitionQueued = true;
                StartLocalRefitTransition(layout);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] malformed refit transition message: {ex.Message}");
            }
        }

        private void StartLocalRefitTransition(ShipLayoutType layout)
        {
            ShipRefitTransition.Begin(layout, () => RunLocalRefit(layout));
        }

        private IEnumerator RunLocalRefit(ShipLayoutType layout)
        {
            yield return new WaitForSecondsRealtime(0.1f);

            if (layout == ShipLayoutType.Vanilla)
            {
                ShipSystemsBootstrap.Log.LogWarning("[ShipRefit] Refit transition requested vanilla layout; nothing to apply.");
                _refitTransitionQueued = false;
                yield break;
            }

            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null)
            {
                ShipSystemsBootstrap.Log.LogWarning("[ShipRefit] Refit aborted: StartOfRound or elevatorTransform unavailable.");
                _refitTransitionQueued = false;
                yield return new WaitForSecondsRealtime(1.0f);
                yield break;
            }

            _pendingLayout = layout;
            SavePendingLayout();

            bool success = false;
            try
            {
                ShipSystemsBootstrap.Log.LogInfo($"[ShipRefit] Applying layout {layout} under blackout without scene reload.");
                success = ShipLayoutManager.TryApplyLayoutWithSafeguards(layout, sor);
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log.LogError($"[ShipRefit] Refit layout apply threw: {ex.Message}");
                ShipSystemsBootstrap.Log.LogError(ex.StackTrace);
            }

            RestorePlayersAfterRefit(sor);

            if (success)
            {
                _appliedLayoutThisSession = layout;
                ShipLayoutManager.CurrentLayout = layout;
                ClearPendingLayout();
                ShipLayoutRefresh.RefreshAllLguReferences();
                StartCoroutine(DelayedLayoutObjectRefresh(layout));
                HUDManager.Instance?.DisplayTip("SHIP REFIT COMPLETE", "Structural retrofit installed. Pull the lever again to depart.", isWarning: false);
                ShipSystemsBootstrap.Log.LogInfo($"[ShipRefit] Layout {layout} applied successfully without scene reload.");
                yield return new WaitForSecondsRealtime(0.75f);
            }
            else
            {
                _refitTransitionQueued = false;
                HUDManager.Instance?.DisplayTip("SHIP REFIT FAILED", "Structural retrofit failed. The previous layout remains active.", isWarning: true);
                ShipSystemsBootstrap.Log.LogWarning($"[ShipRefit] Layout {layout} failed; pending layout left queued.");
                yield return new WaitForSecondsRealtime(1.25f);
            }
        }

        private IEnumerator DelayedLayoutObjectRefresh(ShipLayoutType layout)
        {
            yield return null;
            RefreshLayoutObjectPlacements(layout);

            yield return new WaitForSecondsRealtime(0.35f);
            RefreshLayoutObjectPlacements(layout);

            yield return new WaitForSecondsRealtime(1.0f);
            RefreshLayoutObjectPlacements(layout);

            yield return new WaitForSecondsRealtime(2.0f);
            RefreshLayoutObjectPlacements(layout);

            yield return new WaitForSecondsRealtime(3.0f);
            RefreshLayoutObjectPlacements(layout);
        }

        private static void RefreshLayoutObjectPlacements(ShipLayoutType layout)
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null) return;
            ShipLayoutManager.RefreshLayoutObjectPlacements(layout, sor);
        }

        private static void RestorePlayersAfterRefit(StartOfRound sor)
        {
            PlayerControllerB[] players = sor != null ? sor.allPlayerScripts : null;
            if (players == null) return;

            PlayerControllerB localPlayer = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null || player.isPlayerDead) continue;

                try
                {
                    CharacterController cc = player.GetComponent<CharacterController>();
                    if (cc != null)
                    {
                        cc.detectCollisions = true;
                        cc.enabled = true;
                    }

                    if (player.thisController != null)
                    {
                        player.thisController.detectCollisions = true;
                        player.thisController.enabled = true;
                    }

                    if (player == localPlayer || player.IsOwner)
                    {
                        player.disableMoveInput = false;
                        player.inSpecialInteractAnimation = false;
                        player.isMovementHindered = 0;
                    }
                }
                catch (Exception ex)
                {
                    ShipSystemsBootstrap.Log.LogWarning($"[ShipRefit] Player restore failed for {player.playerUsername}: {ex.Message}");
                }
            }
        }

        private static AudioClip CreateToneClip(string name, float duration, float startHz, float endHz, float volume)
        {
            int sampleRate = 44100;
            int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float hz = Mathf.Lerp(startHz, endHz, t);
                phase += hz / sampleRate;
                float envelope = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                data[i] = Mathf.Sin(phase * Mathf.PI * 2f) * envelope * volume;
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, stream: false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateKlaxonClip()
        {
            int sampleRate = 44100;
            float cycleSeconds = 0.48f;
            int cycleSamples = Mathf.Max(1, Mathf.RoundToInt(sampleRate * cycleSeconds));
            int totalSamples = cycleSamples * 4;
            float[] data = new float[totalSamples];
            float phase1 = 0f;
            float phase2 = 0f;

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (i % cycleSamples) / (float)cycleSamples;
                float hz = t < 0.5f
                    ? Mathf.Lerp(420f, 760f, t * 2f)
                    : Mathf.Lerp(760f, 420f, (t - 0.5f) * 2f);

                phase1 += hz / sampleRate;
                phase2 += (hz * 2f) / sampleRate;
                float square = Mathf.Sin(phase1 * Mathf.PI * 2f) > 0f ? 1f : -1f;
                float harmonic = Mathf.Sin(phase2 * Mathf.PI * 2f);
                float attack = Mathf.Clamp01(i / (sampleRate * 0.015f));
                data[i] = (square * 0.62f + harmonic * 0.22f) * attack * 0.78f;
            }

            AudioClip clip = AudioClip.Create("LGUShipSystems_BatteryAlarm", totalSamples, 1, sampleRate, stream: false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateImpactThudClip()
        {
            int sampleRate = 44100;
            float duration = 0.34f;
            int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
            float[] data = new float[samples];
            float phase = 0f;
            float filteredNoise = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float hz = Mathf.Lerp(78f, 38f, t);
                phase += hz / sampleRate;
                float envelope = Mathf.Exp(-t * 10.5f);
                filteredNoise += 0.12f * ((UnityEngine.Random.value * 2f - 1f) - filteredNoise);
                float body = Mathf.Sin(phase * Mathf.PI * 2f) * 0.95f;
                data[i] = (body + filteredNoise * 0.35f) * envelope * 0.9f;
            }

            AudioClip clip = AudioClip.Create("LGUShipSystems_BatteryImpact", samples, 1, sampleRate, stream: false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateElectricalFaultClip()
        {
            int sampleRate = 44100;
            float duration = 1.35f;
            int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
            float[] data = new float[samples];
            float lowPass = 0f;
            float thumpPhase = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float white = UnityEngine.Random.value * 2f - 1f;
                lowPass += 0.06f * (white - lowPass);
                thumpPhase += 45f / sampleRate;
                float thump = Mathf.Sin(thumpPhase * Mathf.PI * 2f) * Mathf.Exp(-t * 7.5f) * 0.62f;
                float crackle = lowPass * (1.2f + Mathf.Sin(t * Mathf.PI * 36f) * 0.2f);
                float envelope = Mathf.Clamp01(1f - t * t);
                data[i] = (crackle * 0.45f + thump) * envelope * 0.68f;
            }

            AudioClip clip = AudioClip.Create("LGUShipSystems_BatteryFailure", samples, 1, sampleRate, stream: false);
            clip.SetData(data, 0);
            return clip;
        }

        private void EnsureVoteUi()
        {
            if (_voteUi != null) return;
            _voteUi = new RequisitionVoteUI();
        }

        private List<ulong> GetConnectedPlayerClientIds()
        {
            List<ulong> ids = new List<ulong>();
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.allPlayerScripts == null)
            {
                NetworkManager nm = NetworkManager.Singleton;
                if (nm != null) ids.Add(nm.LocalClientId);
                return ids;
            }

            for (int i = 0; i < sor.allPlayerScripts.Length; i++)
            {
                PlayerControllerB player = sor.allPlayerScripts[i];
                if (player == null || !player.isPlayerControlled) continue;
                ids.Add(player.actualClientId);
            }

            if (ids.Count == 0 && NetworkManager.Singleton != null)
                ids.Add(NetworkManager.Singleton.LocalClientId);

            return ids.Distinct().ToList();
        }

        private static bool IsServer()
        {
            NetworkManager nm = NetworkManager.Singleton;
            return nm != null && nm.IsServer;
        }

        /// <summary>
        /// True when this machine owns ship-layout state: the host in a live session, or
        /// any offline/test-harness process where no netcode session is running at all.
        /// Clients must never read, write or act on their own saved layout state; the
        /// host replicates the authoritative layout through the periodic snapshot.
        /// </summary>
        internal static bool IsServerRuntime()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening)
                return true;
            return nm.IsServer;
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 17;
                value = value ?? string.Empty;
                for (int i = 0; i < value.Length; i++)
                    hash = hash * 31 + value[i];
                return hash;
            }
        }

        private static bool IsServerMessage(ulong senderClientId)
        {
            return senderClientId == NetworkManager.ServerClientId;
        }

        private static bool IsLandedOnMoon()
        {
            StartOfRound sor = StartOfRound.Instance;
            return sor != null && sor.shipHasLanded && !sor.inShipPhase;
        }

        private static bool IsCompanyMoon()
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.currentLevel == null) return false;
            if (sor.currentLevel.levelID == 3) return true;

            string name = sor.currentLevel.PlanetName ?? string.Empty;
            return name.IndexOf("company", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsInOrbit()
        {
            StartOfRound sor = StartOfRound.Instance;
            return sor != null && sor.inShipPhase;
        }

        internal static string FormatPurchaseResult(
            ShipUpgradePurchaseResult result,
            ShipUpgradeId upgrade,
            int cost,
            int credits)
        {
            string title = ShipUpgradeCatalog.Get(upgrade).Title;
            switch (result)
            {
                case ShipUpgradePurchaseResult.Success:
                    return $"{title} installed for ${cost}. Credits remaining: ${credits}.";
                case ShipUpgradePurchaseResult.RequestSent:
                    return $"Purchase request sent for {title}.";
                case ShipUpgradePurchaseResult.NotEnoughCredits:
                    return $"Insufficient credits for {title}. Required: ${cost}.";
                case ShipUpgradePurchaseResult.NotAvailable:
                    return $"{title} is already installed or at maximum level.";
                case ShipUpgradePurchaseResult.NotInOrbit:
                    return $"{title} can only be purchased while the ship is in orbit.";
                case ShipUpgradePurchaseResult.ModNotInstalled:
                    return upgrade == ShipUpgradeId.TwoStoryShip
                        ? "REQUIRES 2 STORY SHIP MOD."
                        : "REQUIRES WIDER SHIP MOD.";
                case ShipUpgradePurchaseResult.NoTerminal:
                    return "Terminal unavailable.";
                case ShipUpgradePurchaseResult.NetworkUnavailable:
                    return "Company purchasing relay is unavailable.";
                default:
                    return $"Purchase failed for {title}.";
            }
        }

        private static bool RequisitionVotesEnabled()
        {
            return ShipSystemsBootstrap.EnableRequisitionVotes != null && ShipSystemsBootstrap.EnableRequisitionVotes.Value;
        }

        private static void LogVerbose(string message)
        {
            if (ShipSystemsBootstrap.VerboseLogging != null && ShipSystemsBootstrap.VerboseLogging.Value)
                ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] " + message);
        }
    }
}
