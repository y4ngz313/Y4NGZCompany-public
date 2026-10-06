using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCore.Modules.Net;

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>
    /// The command controller (#666): the vote/upgrade/refit half of the pre-split
    /// <c>ShipCommandController</c>, split out of Y4NGZShipSystems with the systems that
    /// speak its eight wire names. The fuel/power half kept the original class in
    /// Y4NGZShipSystems; the two exchange nothing directly — every cross read goes through
    /// the Y4NGZCore seams (<c>ShipUpgradeState</c>, <c>ShipStatusSignals</c>,
    /// <c>ShipPresentationScopes</c>).
    /// </summary>
    internal sealed class ShipCommandController : MonoBehaviour
    {

        // #666: the eight vote/upgrade/refit wire names, unchanged and frozen. The ten
        // fuel/power names stayed in Y4NGZShipSystems' ShipCommandController.
        private const string MsgVoteStart = "LGUShipSystems.RequisitionStart";
        private const string MsgVoteSubmit = "LGUShipSystems.RequisitionVote";
        private const string MsgVoteCounts = "LGUShipSystems.RequisitionCounts";
        private const string MsgVoteResult = "LGUShipSystems.RequisitionResult";
        private const string MsgUpgradeState = "LGUShipSystems.UpgradeState";
        private const string MsgUpgradePurchaseRequest = "LGUShipSystems.UpgradePurchaseRequest";
        private const string MsgUpgradePurchaseResult = "LGUShipSystems.UpgradePurchaseResult";
        private const string MsgRefitTransition = "LGUShipSystems.RefitTransition";
        private const float WorldProbeReadyIntervalSeconds = 0.4f;
        private const float WorldProbeMissingShipIntervalSeconds = 1.5f;
        private const float SlowTickIntervalSeconds = 0.1f;
        private const string SaveKey = "LGUShipSystems.Upgrades";
        private const string PendingLayoutSaveKey = "LGUShipSystems.PendingLayout";

        internal static ShipCommandController Instance { get; private set; }

        private readonly Dictionary<ShipUpgradeId, int> _upgradeLevels = new Dictionary<ShipUpgradeId, int>();
        private readonly Dictionary<ulong, int> _votesByClient = new Dictionary<ulong, int>();

        /// <summary>
        /// The eight vote/upgrade/refit named-message handlers and their #435 latch. See
        /// <see cref="BuildNetworkHandlers"/> for what this replaced and why.
        ///
        /// <para>Built lazily rather than in a field initialiser: the handler list is eight
        /// instance method groups, which a field initialiser may not reference, and a
        /// <c>MonoBehaviour</c> constructor is the wrong place to do work Unity may run on the
        /// loading thread.</para>
        /// </summary>
        private NamedMessageRegistration _networkHandlers;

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

        private RequisitionVoteUI _voteUi;
        private MonitorWallFaceMap _monitorFaceMap;
        private MonitorRowDirector _monitorRowDirector;
        // The last power-visual signal received from the fuel/power plugin, so a monitor
        // row created later starts in the right powered state. True with no power plugin
        // installed: nothing can cut power, so the row is lit.
        private bool _lastPowerVisualOnline = true;

        internal static void EnsureInstance()
        {
            if (Instance != null) return;

            GameObject go = new GameObject("LGUShipSystems_CommandController");
            DontDestroyOnLoad(go);
            go.AddComponent<ShipCommandController>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            ResetRunState();

            // #666: the presentation scopes and power signals are Core seams now. The row
            // stands down for takeovers and follows the power visuals, exactly as it did
            // when one controller called it directly.
            Y4NGZCore.Modules.ShipSystems.ShipPresentationScopes.ExternalTakeoverChanged +=
                OnExternalTakeoverScopeChanged;
            Y4NGZCore.Modules.ShipSystems.ShipPresentationScopes.ExternalTakeoverTextureChanged +=
                OnExternalTakeoverTextureChanged;
            Y4NGZCore.Modules.ShipSystems.ShipStatusSignals.PowerVisualChanged += OnPowerVisualChanged;
            Y4NGZCore.Modules.ShipSystems.ShipStatusSignals.StatusDisplayDirty += OnStatusDisplayDirty;
        }

        internal void Shutdown()
        {
            UnregisterNetworkHandlers();
            Y4NGZCore.Modules.ShipSystems.ShipPresentationScopes.ExternalTakeoverChanged -=
                OnExternalTakeoverScopeChanged;
            Y4NGZCore.Modules.ShipSystems.ShipPresentationScopes.ExternalTakeoverTextureChanged -=
                OnExternalTakeoverTextureChanged;
            Y4NGZCore.Modules.ShipSystems.ShipStatusSignals.PowerVisualChanged -= OnPowerVisualChanged;
            Y4NGZCore.Modules.ShipSystems.ShipStatusSignals.StatusDisplayDirty -= OnStatusDisplayDirty;
            _voteUi?.HideImmediate();
            _monitorRowDirector?.Destroy();
            _monitorRowDirector = null;
            _monitorFaceMap?.Destroy();
            _monitorFaceMap = null;
            if (Instance == this) Instance = null;
        }

        // #716 D3: disabling or destroying this component stops DelayedLayoutObjectRefresh
        // without running its finally, so the refit scope has to be closed from here too.
        // Aborting an in-flight scope is harmless on its own - the remaining lookups simply
        // go uncached - and it is the only thing standing between a scene unload and a cache
        // full of destroyed objects.
        private void OnDisable()
        {
            ShipLayoutManager.ResetRefitScopeState();
        }

        private void OnDestroy()
        {
            ShipLayoutManager.ResetRefitScopeState();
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
            }

            _voteUi?.Tick();
            if (_shipWorldReady)
            {
                _monitorRowDirector?.TickFrame();
            }
        }

        private void OnExternalTakeoverScopeChanged(bool active, object takeoverTexture)
        {
            _monitorRowDirector?.SetExternalTakeoverActive(active, takeoverTexture as Texture);
        }

        private void OnExternalTakeoverTextureChanged(object takeoverTexture)
        {
            if (takeoverTexture is Texture texture)
                _monitorRowDirector?.UpdateExternalTakeoverTexture(texture);
        }

        private void OnPowerVisualChanged(bool powered)
        {
            _lastPowerVisualOnline = powered;
            _monitorRowDirector?.SetPowered(powered);
        }

        private void OnStatusDisplayDirty()
        {
            _monitorRowDirector?.MarkFeedDirty();
        }

        private void RunSlowTick()
        {
            EnsureNetworkHandlers();
            EnsureSaveLoaded();
            TrackShipPhaseReset();

            // Resolved once here for the whole ship. Every face that carries the
            // flight-state colour is told in this one pass.
            if (ShipFlightState.Poll())
            {
                // Recorded from the shared poll rather than from the row's own tick: the
                // row only ticks while someone is looking at the wall, and the
                // moons-visited count has to follow the save file, not the camera.
                // Host-only inside; a true result means the host's ledger grew, so push
                // the snapshot now rather than leaving the wall up to 2.5s behind the
                // landing everyone just felt (issue #444).
                if (MonitorRowMoonsVisited.OnPhaseChanged(ShipFlightState.Current))
                    BroadcastUpgradeState();
            }

            if (IsServer())
            {
                ServerTickPeriodicState();
            }

            bool shipWorldReady = IsShipWorldReady();
            _shipWorldReady = shipWorldReady;
            if (Time.unscaledTime >= _nextWorldProbeAt)
            {
                _nextWorldProbeAt = Time.unscaledTime + (shipWorldReady
                    ? WorldProbeReadyIntervalSeconds
                    : WorldProbeMissingShipIntervalSeconds);

                if (shipWorldReady)
                    EnsureWorldSystems();
            }

            if (shipWorldReady)
            {
                // The row keeps its pre-#659 cadence: it ran on one of three display
                // phases, and the budget guard's 0.5ms sample is calibrated against
                // that rate.
                _slowTickDisplayPhase = (_slowTickDisplayPhase + 1) % 3;
                if (_slowTickDisplayPhase == 2 &&
                    TerminalUpgradesBootstrap.MonitorRowEnabled?.Value == true)
                {
                    long stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    _monitorRowDirector?.TickSlow();
                    double tickerElapsed = SlowTickElapsedMilliseconds(stepStart);
                    _monitorRowDirector?.RecordSlowTickCost(tickerElapsed);
                }
            }
        }

        private static double SlowTickElapsedMilliseconds(long startTicks)
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0 /
                System.Diagnostics.Stopwatch.Frequency;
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

        internal void ForceRebindMonitorWall()
        {
            _monitorRowDirector?.Destroy();
            _monitorRowDirector = null;
            _monitorFaceMap?.Invalidate("ship layout changed");
            TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems.MonitorRow] Full monitor-wall rebind scheduled.");
        }

        internal MonitorWallFaceMap MonitorFaceMap => _monitorFaceMap;
        internal MonitorRowDirector MonitorRowDirector => _monitorRowDirector;

        internal void OnProfitQuotaRolledOver(bool armOrbitFallback)
        {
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
                TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] Quota rollover armed orbit fallback requisition.");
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
                TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] Company sale completed quota, but no requisition upgrades remain.");
                return;
            }

            _companySaleQuotaArmed = true;
            _companySaleProfit = profit;
            TerminalUpgradesBootstrap.Log.LogInfo(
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
            _orbitFallbackAt = Time.realtimeSinceStartup + Mathf.Max(0f, TerminalUpgradesBootstrap.RequisitionPopupDelay.Value);
            TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] Company acceptance displayed. Requisition vote queued.");
        }

        internal void OnShipReadyToLand()
        {
            EnsureSaveLoaded(force: true);
            bool armOrbitFallback = RequisitionVotesEnabled() && _orbitFallbackArmed;
            ResetRunState();
            if (armOrbitFallback)
            {
                _orbitFallbackArmed = true;
                _quotaVoteQueued = true;
                _orbitFallbackAt = Time.realtimeSinceStartup + Mathf.Max(2f, TerminalUpgradesBootstrap.OrbitFallbackDelay.Value);
                TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] Ship reached orbit. Delayed requisition fallback queued.");
            }
            BroadcastUpgradeState();

            if (_pendingLayout != ShipLayoutType.Vanilla && _pendingLayout != _appliedLayoutThisSession)
            {
                HUDManager.Instance?.DisplayTip(
                    "SHIP REFIT QUEUED",
                    "Structural changes will apply when you next depart for a moon.",
                    isWarning: false);
            }
        }

        internal void OnDisconnected()
        {
            // #716 D3: DelayedLayoutObjectRefresh closes the refit scope in a coroutine
            // finally, and Unity skips those when a coroutine is aborted. Disconnecting
            // inside the ~6.7s placement window is exactly that case, so clear the scope
            // here rather than let the next session inherit an index of dead objects.
            ShipLayoutManager.ResetRefitScopeState();
            _quotaVoteQueued = false;
            _voteActive = false;
            _companySaleQuotaArmed = false;
            _companySaleProfit = 0;
            _orbitFallbackArmed = false;
            _orbitFallbackAt = 0f;
            _localVoteSubmitted = false;
            _votesByClient.Clear();
            _voteUi?.HideImmediate();
            UnregisterNetworkHandlers();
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
            // #666: the dead-battery hold moved with the power plugin's own patch.
            return RequisitionVotesEnabled() && (_voteActive || _quotaVoteQueued);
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
            return "Ship systems are not cleared.";
        }

        internal bool HasUpgrade(ShipUpgradeId upgrade)
        {
            return GetUpgradeLevel(upgrade) > 0;
        }

        internal int GetUpgradeLevel(ShipUpgradeId upgrade)
        {
            if (!ShipUpgradeCatalog.IsActive(upgrade))
                return 0;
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
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] Wider Ship upgrade purchased but Wider Ship Mod is not installed; layout degraded to vanilla.");
            }

            if (twoStoryPurchased && !t && !_twoStoryShipModMissingWarned)
            {
                _twoStoryShipModMissingWarned = true;
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] 2-Story Ship upgrade purchased but 2 Story Ship is not installed; layout degraded to vanilla.");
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
                    return Mathf.Max(0, TerminalUpgradesBootstrap.WiderShipUpgradeCost != null ? TerminalUpgradesBootstrap.WiderShipUpgradeCost.Value : 500);
                case ShipUpgradeId.TwoStoryShip:
                    return Mathf.Max(0, TerminalUpgradesBootstrap.TwoStoryShipUpgradeCost != null ? TerminalUpgradesBootstrap.TwoStoryShipUpgradeCost.Value : 600);
                case ShipUpgradeId.Turret:
                    return Mathf.Max(0, TerminalUpgradesBootstrap.TurretUpgradeCost != null ? TerminalUpgradesBootstrap.TurretUpgradeCost.Value : 300);
                default:
                    return Mathf.Max(0, TerminalUpgradesBootstrap.ShipUpgradeCost != null ? TerminalUpgradesBootstrap.ShipUpgradeCost.Value : 300);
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


        private void ServerTickPeriodicState()
        {
            if (Time.realtimeSinceStartup < _nextStateBroadcastAt) return;
            _nextStateBroadcastAt = Time.realtimeSinceStartup + 2.5f;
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
            _voteEndsAt = Time.realtimeSinceStartup + Mathf.Max(8f, TerminalUpgradesBootstrap.RequisitionVoteSeconds.Value);

            BroadcastVoteStart(_voteOptions, TerminalUpgradesBootstrap.RequisitionVoteSeconds.Value);
            TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] Requisition vote started.");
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

            int count = Mathf.Clamp(TerminalUpgradesBootstrap.RequisitionOptionCount.Value, 2, 4);
            return candidates.Take(count).ToArray();
        }

        private bool IsUpgradeAvailable(ShipUpgradeId id)
        {
            if (!ShipUpgradeCatalog.IsActive(id)) return false;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            int completedQuotas = TimeOfDay.Instance != null ? Mathf.Max(0, TimeOfDay.Instance.timesFulfilledQuota) : 0;
            if (!Y4NGZCore.Modules.Quota.QuotaUnlockGates.IsFeatureUnlocked(
                    Y4NGZCore.Modules.Quota.QuotaUnlockCategories.ShipUpgrade,
                    id.ToString(),
                    completedQuotas))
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
            TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Requisition resolved: {winner}.");
        }

        private void ApplyUpgrade(ShipUpgradeId upgrade)
        {
            int current = GetUpgradeLevel(upgrade);
            _upgradeLevels[upgrade] = Mathf.Clamp(current + 1, 1, 99);

            // #666: the BackupCapacitor power-floor raise the pre-split code performed here
            // now runs in the power plugin, reacting to the LevelsChanged signal raised by
            // NotifyUpgradeLevelsChanged's callers.

            if (upgrade == ShipUpgradeId.WiderShip || upgrade == ShipUpgradeId.TwoStoryShip)
            {
                ShipLayoutType pending = GetComputedLayout();
                if (pending != ShipLayoutType.Vanilla && pending != _appliedLayoutThisSession)
                {
                    _pendingLayout = pending;
                    SavePendingLayout();
                    TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Layout upgrade {upgrade} purchased; pending {pending} will apply on next clean ship load.");
                    HUDManager.Instance?.DisplayTip("SHIP REFIT AUTHORISED", "Pull the start lever to run the refit before departure.", isWarning: false);
                }
            }

            if (upgrade == ShipUpgradeId.CCTVTerminal)
                TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] CCTV Terminal purchased; vanilla monitor station access unlocked.");

            // #666: the power plugin recomputes its capacity (and raises the
            // BackupCapacitor floor) off this signal.
            Y4NGZCore.Modules.ShipSystems.ShipUpgradeState.NotifyLevelsChanged();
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
                TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Purchased ship upgrade {upgrade} for ${cost}.");
                return ShipUpgradePurchaseResult.Success;
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Upgrade purchase failed: {ex.Message}");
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

        private void ResetRunState()
        {
            // A refit cannot still be placing objects across a round boundary; if the scope
            // is somehow still open its caches point at the previous round's scene (#716 D3).
            ShipLayoutManager.ResetRefitScopeState();
            _quotaVoteQueued = false;
            _voteActive = false;
            _orbitFallbackArmed = false;
            _orbitFallbackAt = 0f;
            _localVoteSubmitted = false;
            _votesByClient.Clear();
            _voteOptions = Array.Empty<ShipUpgradeId>();
            _latestVoteCounts = Array.Empty<int>();
        }

        private void TrackShipPhaseReset()
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null) return;

            bool inShipPhase = sor.inShipPhase;
            if (inShipPhase && !_lastInShipPhase)
            {
                ResetRunState();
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
            _monitorFaceMap.ConsumeSuppressedRebuildRetries();

            if (TerminalUpgradesBootstrap.MonitorRowEnabled?.Value == true)
            {
                if (_monitorRowDirector == null)
                {
                    _monitorRowDirector = new MonitorRowDirector(this, _monitorFaceMap);
                    _monitorRowDirector.SetPowered(_lastPowerVisualOnline);
                    if (Y4NGZCore.Modules.ShipSystems.ShipPresentationScopes.ExternalTakeoverActive)
                    {
                        _monitorRowDirector.SetExternalTakeoverActive(
                            true,
                            Y4NGZCore.Modules.ShipSystems.ShipPresentationScopes.ExternalTakeoverTexture as Texture);
                    }
                }
            }
            else if (_monitorRowDirector != null)
            {
                _monitorRowDirector.Destroy();
                _monitorRowDirector = null;
            }

            // CCTV Terminal now unlocks access to the vanilla monitor station instead
            // of spawning a separate furniture monitor.
        }

        private void TryUnlockCctvTerminalFurniture(Terminal terminal)
        {
            if (!IsServer())
                return;

            try
            {
                // #611 task 1.3: the "…, Y4NGZCompany" probe that led this chain was removed.
                // CCTVTerminalUnlockable moved to LethalCCTV in #393 and no longer exists in
                // this assembly under any build, so that probe could only ever return null —
                // it was dead weight that also read as an intra-monolith assembly reference in
                // the dependency scan. Both surviving names target LethalCCTV: the namespace
                // it kept across the move, and the pre-fold standalone name some profiles
                // still carry.
                Type type = Type.GetType("Y4NGZCompany.ShipSystems.Surveillance.CCTVTerminalUnlockable, LethalCCTV", throwOnError: false)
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to unlock CCTV terminal furniture: {ex.Message}");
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
                        if (!ShipUpgradeCatalog.IsActive(id) || level <= 0) continue;
                        _upgradeLevels[id] = level;
                    }
                }
                LogVerbose($"Loaded upgrade state: {raw}");
                Y4NGZCore.Modules.ShipSystems.ShipUpgradeState.NotifyLevelsChanged();
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to load upgrade state: {ex.Message}");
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
                    .Where(pair => pair.Value > 0 && ShipUpgradeCatalog.IsActive(pair.Key))
                    .OrderBy(pair => (int)pair.Key)
                    .Select(pair => $"{(int)pair.Key}:{pair.Value}"));
                ES3.Save(SaveKey, raw, saveName);
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to save upgrade state: {ex.Message}");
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to save pending layout: {ex.Message}");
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Failed to load pending layout: {ex.Message}");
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
            TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Starting ship refit transition for pending layout {_pendingLayout}.");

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
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply skipped: StartOfRound unavailable.");
                return;
            }

            TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Applying pending layout {_pendingLayout} during orbit arrival.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(_pendingLayout, sor))
            {
                _appliedLayoutThisSession = _pendingLayout;
                ClearPendingLayout();
                StartCoroutine(DelayedLayoutObjectRefresh(_appliedLayoutThisSession));
                TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] Pending layout applied successfully.");
            }
            else
            {
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply failed; will retry on next departure.");
            }
        }

        internal void ApplyPendingLayoutAtAwake(StartOfRound sor)
        {
            // ShipCommandController is DontDestroyOnLoad, so _appliedLayoutThisSession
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
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] StartOfRound not ready at Awake; will retry at Start.");
                _deferLayoutApply = true;
                return;
            }

            LoadPendingLayout();
            if (_pendingLayout == ShipLayoutType.Vanilla) return;

            TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Applying pending layout {_pendingLayout} at Awake.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(_pendingLayout, sor))
            {
                _appliedLayoutThisSession = _pendingLayout;
                ClearPendingLayout();
                StartCoroutine(DelayedLayoutObjectRefresh(_appliedLayoutThisSession));
            }
            else
            {
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply failed at Awake; will retry at Start.");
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
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] StartOfRound not ready at Start; layout application aborted.");
                return;
            }

            LoadPendingLayout();
            if (_pendingLayout == ShipLayoutType.Vanilla) return;

            TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Retrying pending layout {_pendingLayout} at Start.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(_pendingLayout, sor))
            {
                _appliedLayoutThisSession = _pendingLayout;
                ClearPendingLayout();
                StartCoroutine(DelayedLayoutObjectRefresh(_appliedLayoutThisSession));
            }
            else
            {
                TerminalUpgradesBootstrap.Log.LogWarning("[LGUShipSystems] Pending layout apply failed at Start.");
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Pending layout {_pendingLayout} left queued; StartGame is too late for a safe structural refit.");
        }

        /// <summary>
        /// Builds this controller's named-message latch. Eighteen handlers, every wire name
        /// unchanged and frozen (<c>LGUShipSystems.*</c> — an older peer reads them).
        ///
        /// <para><b>#613 task 2.2 — this replaces a latch on the wrong object.</b> The previous
        /// implementation kept a "registered" bool plus a <see cref="NetworkManager"/> reference
        /// and returned early when the live <c>NetworkManager</c> was the one it had already
        /// registered against. That is exactly the #435 bug: NGO builds a <em>fresh</em>
        /// <see cref="CustomMessagingManager"/> on every <c>StartHost</c>/<c>StartClient</c> while
        /// <c>NetworkManager.Singleton</c> lives for the whole process, so on the <em>second</em>
        /// lobby of a session the guard said "already registered", nothing re-attached, and all
        /// eighteen of these messages silently stopped arriving — power state, fuel state, the
        /// requisition vote, upgrade purchases and refit transitions, with no error anywhere. The
        /// hand-written unregister half had the same fault from the other end: it read the
        /// messaging manager off that remembered <see cref="NetworkManager"/>, which by then was
        /// the new one, so it would have unregistered the handlers it had just attached.</para>
        ///
        /// <para><see cref="NamedMessageRegistration"/> is the single copy of that latch and keys
        /// on the messaging manager, which is where handlers actually live.</para>
        /// </summary>
        private NamedMessageRegistration BuildNetworkHandlers()
        {
            var registration = new NamedMessageRegistration(
                "ship command",
                new NamedMessageHandler(MsgVoteStart, OnReceiveVoteStart),
                new NamedMessageHandler(MsgVoteSubmit, OnReceiveVoteSubmit),
                new NamedMessageHandler(MsgVoteCounts, OnReceiveVoteCounts),
                new NamedMessageHandler(MsgVoteResult, OnReceiveVoteResult),
                new NamedMessageHandler(MsgUpgradeState, OnReceiveUpgradeState),
                new NamedMessageHandler(MsgUpgradePurchaseRequest, OnReceiveUpgradePurchaseRequest),
                new NamedMessageHandler(MsgUpgradePurchaseResult, OnReceiveUpgradePurchaseResult),
                new NamedMessageHandler(MsgRefitTransition, OnReceiveRefitTransition));

            registration.Registered += _ => LogVerbose("Network handlers registered.");
            registration.Unregistering += _ => ResetReplicatedStateShadows();
            return registration;
        }

        /// <summary>
        /// Safe to call every frame; the latch decides whether anything happens.
        /// </summary>
        private NamedMessageRegistration NetworkHandlers =>
            _networkHandlers ?? (_networkHandlers = BuildNetworkHandlers());

        private void EnsureNetworkHandlers()
        {
            NetworkHandlers.EnsureRegistered();
        }

        private void UnregisterNetworkHandlers()
        {
            NetworkHandlers.Detach();
        }

        /// <summary>
        /// Drops the client-side de-duplication shadows of host-replicated state when a session
        /// ends (#608's reconnect discipline).
        ///
        /// <para>Each of these fields exists to suppress a redundant visual re-apply: "the last
        /// power state I was told was online, so don't rebuild the lights". Carried across a
        /// disconnect they suppress the <em>first</em> message of the next lobby whenever the new
        /// host's value happens to equal the old one's, and the ship then sits on last session's
        /// visuals until something changes. They are pure shadows of replicated state, so
        /// forgetting them is always safe: the worst case is one redundant re-apply.</para>
        /// </summary>
        private void ResetReplicatedStateShadows()
        {
            _votesByClient.Clear();
            _localVoteSubmitted = false;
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

        private void BroadcastUpgradeState()
        {
            if (!IsServer()) return;
            List<KeyValuePair<ShipUpgradeId, int>> entries = _upgradeLevels
                .Where(pair => pair.Value > 0 && ShipUpgradeCatalog.IsActive(pair.Key))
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] malformed vote start: {ex.Message}");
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] malformed vote counts: {ex.Message}");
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] malformed vote result: {ex.Message}");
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
                    ShipUpgradeId id = (ShipUpgradeId)idValue;
                    if (level > 0 && ShipUpgradeCatalog.IsActive(id))
                        _upgradeLevels[id] = level;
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
                // #666: a replicated snapshot is the client's only source of levels; the
                // power plugin follows the same signal the host-side apply raises.
                Y4NGZCore.Modules.ShipSystems.ShipUpgradeState.NotifyLevelsChanged();
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] malformed upgrade state: {ex.Message}");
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
                    TerminalUpgradesBootstrap.Log.LogWarning(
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
                    TerminalUpgradesBootstrap.Log.LogInfo(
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
            TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Applying replicated host layout {hostActive} on this client.");
            if (ShipLayoutManager.TryApplyLayoutWithSafeguards(hostActive, sor))
            {
                _appliedLayoutThisSession = hostActive;
                ShipLayoutManager.CurrentLayout = hostActive;
                ShipLayoutRefresh.RefreshAllLguReferences();
                StartCoroutine(DelayedLayoutObjectRefresh(hostActive));
                TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Replicated layout {hostActive} applied.");
            }
            else
            {
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] Replicated layout {hostActive} failed to apply; retrying on the next snapshot.");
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
            TerminalUpgradesBootstrap.Log.LogInfo($"[LGUShipSystems] Ship reached orbit; applying deferred host layout {deferred}.");
            ApplyReplicatedLayoutState(deferred, _pendingLayout, hostRefitActive: false);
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] malformed purchase result: {ex.Message}");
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
                TerminalUpgradesBootstrap.Log.LogWarning($"[LGUShipSystems] malformed refit transition message: {ex.Message}");
            }
        }

        private void StartLocalRefitTransition(ShipLayoutType layout)
        {
            // #716 G2: this tip used to sit in TryBeginQueuedRefitTransition, below its
            // server-only return, so only the host was told the departure was paused while
            // every client just watched the lever stop working. It belongs on the local
            // start path, which the host reaches directly and clients reach through
            // OnReceiveRefitTransition, alongside the COMPLETE/FAILED tips that already
            // fire on both.
            HUDManager.Instance?.DisplayTip("SHIP REFIT", "Structural retrofit in progress. Departure paused.", isWarning: false);
            ShipRefitTransition.Begin(layout, () => RunLocalRefit(layout));
        }

        private IEnumerator RunLocalRefit(ShipLayoutType layout)
        {
            yield return new WaitForSecondsRealtime(0.1f);

            if (layout == ShipLayoutType.Vanilla)
            {
                TerminalUpgradesBootstrap.Log.LogWarning("[ShipRefit] Refit transition requested vanilla layout; nothing to apply.");
                _refitTransitionQueued = false;
                yield break;
            }

            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null)
            {
                TerminalUpgradesBootstrap.Log.LogWarning("[ShipRefit] Refit aborted: StartOfRound or elevatorTransform unavailable.");
                _refitTransitionQueued = false;
                yield return new WaitForSecondsRealtime(1.0f);
                yield break;
            }

            _pendingLayout = layout;
            SavePendingLayout();

            bool success = false;
            try
            {
                TerminalUpgradesBootstrap.Log.LogInfo($"[ShipRefit] Applying layout {layout} under blackout without scene reload.");
                success = ShipLayoutManager.TryApplyLayoutWithSafeguards(layout, sor);
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log.LogError($"[ShipRefit] Refit layout apply threw: {ex.Message}");
                TerminalUpgradesBootstrap.Log.LogError(ex.StackTrace);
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
                TerminalUpgradesBootstrap.Log.LogInfo($"[ShipRefit] Layout {layout} applied successfully without scene reload.");
                yield return new WaitForSecondsRealtime(0.75f);
            }
            else
            {
                _refitTransitionQueued = false;
                HUDManager.Instance?.DisplayTip("SHIP REFIT FAILED", "Structural retrofit failed. The previous layout remains active.", isWarning: true);
                TerminalUpgradesBootstrap.Log.LogWarning($"[ShipRefit] Layout {layout} failed; pending layout left queued.");
                yield return new WaitForSecondsRealtime(1.25f);
            }
        }

        private IEnumerator DelayedLayoutObjectRefresh(ShipLayoutType layout)
        {
            // #716 D3: the five passes share one resolve scope, so each ship object is looked
            // up once per pass and the heap scan behind a miss runs once for the whole refit
            // instead of once per missing name per pass. The scope also collapses the
            // per-object placement chatter into a single summary line when it closes.
            ShipLayoutManager.BeginRefitScope();
            try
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
            finally
            {
                ShipLayoutManager.EndRefitScope();
            }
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
                    TerminalUpgradesBootstrap.Log.LogWarning($"[ShipRefit] Player restore failed for {player.playerUsername}: {ex.Message}");
                }
            }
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
            return TerminalUpgradesBootstrap.EnableRequisitionVotes != null && TerminalUpgradesBootstrap.EnableRequisitionVotes.Value;
        }

        private static void LogVerbose(string message)
        {
            if (TerminalUpgradesBootstrap.VerboseLogging != null && TerminalUpgradesBootstrap.VerboseLogging.Value)
                TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems] " + message);
        }
    }
}
