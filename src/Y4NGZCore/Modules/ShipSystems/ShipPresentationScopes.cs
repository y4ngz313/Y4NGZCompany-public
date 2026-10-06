using System;

namespace Y4NGZCore.Modules.ShipSystems
{
    /// <summary>
    /// The ship-wide presentation scopes — full-wall external takeover, primary-monitor
    /// takeover, quota presentation — held in Core rather than in either feature plugin
    /// (#666).
    ///
    /// <para><b>Why the state moved here.</b> Until the #666 split one controller owned all
    /// three flags and both of their consumers: the power visuals that must defer while a
    /// takeover owns the wall, and the monitor row that must stand down. The split sends the
    /// row to Y4NGZTerminalUpgrades while the power visuals stay in Y4NGZShipSystems, and a
    /// takeover must keep coordinating both <em>whichever subset of the two is installed</em>.
    /// A scope held by either feature would vanish with it; a scope held here outlives both,
    /// exactly like the tick registry.</para>
    ///
    /// <para><b>What this is not.</b> Not the arbitration — who may take the wall is still
    /// <c>Y4NGZCore.Modules.Monitor.MonitorArbiter</c>'s decision — and not a renderer:
    /// nothing here touches a screen. It is the shared latch plus its change events, and the
    /// thin capability implementations over it that
    /// <see cref="RegisterCapabilities"/> installs under
    /// <see cref="ModuleCapabilities.ExternalMonitorTakeover"/> and
    /// <see cref="ModuleCapabilities.ShipPresentation"/>.</para>
    ///
    /// <para><b>Feature answers stay with their features.</b> The presentation coordinator's
    /// three feature-flavored reads are delegated through the probe hooks below: the fuel
    /// flag is installed by the fuel/power plugin, the two monitor descriptions by the
    /// monitor-row owner. Absent hooks answer false / "unavailable", which are the pre-split
    /// facade defaults.</para>
    /// </summary>
    public static class ShipPresentationScopes
    {
        private static readonly object Gate = new object();

        private static bool _externalTakeoverActive;
        private static object _externalTakeoverTexture;
        private static bool _primaryTakeoverActive;
        private static bool _quotaPresentationActive;
        private static int _quotaPresentationQuota;
        private static bool _capabilitiesRegistered;

        /// <summary>True while a full-wall external takeover owns the monitor wall.</summary>
        public static bool ExternalTakeoverActive
        {
            get { lock (Gate) { return _externalTakeoverActive; } }
        }

        /// <summary>
        /// The texture the external takeover is painting, or null. A
        /// <c>UnityEngine.Texture</c>, typed as <see cref="object"/> to keep this layer
        /// engine-free.
        /// </summary>
        public static object ExternalTakeoverTexture
        {
            get { lock (Gate) { return _externalTakeoverTexture; } }
        }

        /// <summary>True while a primary-monitor (two large lower screens) takeover is up.</summary>
        public static bool PrimaryTakeoverActive
        {
            get { lock (Gate) { return _primaryTakeoverActive; } }
        }

        /// <summary>True while a quota presentation holds every claim-owned monitor surface.</summary>
        public static bool QuotaPresentationActive
        {
            get { lock (Gate) { return _quotaPresentationActive; } }
        }

        /// <summary>The quota the active presentation announces; 0 when none is active.</summary>
        public static int QuotaPresentationQuota
        {
            get { lock (Gate) { return _quotaPresentationQuota; } }
        }

        /// <summary>
        /// Raised after the external takeover scope opens or closes. Arguments: active, and
        /// the takeover texture (null on close). Handlers are isolated — one subscriber's
        /// exception never reaches another's.
        /// </summary>
        public static event Action<bool, object> ExternalTakeoverChanged;

        /// <summary>Raised when a running external takeover swaps its texture.</summary>
        public static event Action<object> ExternalTakeoverTextureChanged;

        /// <summary>Raised after the primary-monitor scope opens or closes.</summary>
        public static event Action<bool> PrimaryTakeoverChanged;

        /// <summary>Raised after the quota-presentation scope opens or closes.</summary>
        public static event Action<bool> QuotaPresentationChanged;

        /// <summary>
        /// Fuel-system flag for <see cref="IShipPresentationCoordinator.IsFuelSystemEnabled"/>,
        /// installed by the fuel/power plugin. Absent: false.
        /// </summary>
        public static Func<bool> FuelSystemEnabledProbe { get; set; }

        /// <summary>
        /// Monitor-row description for the debug dump, installed by the monitor-row owner.
        /// Absent: "unavailable".
        /// </summary>
        public static Func<string> MonitorRowDescriber { get; set; }

        /// <summary>Face-map description for the same dump. Absent: "unavailable".</summary>
        public static Func<string> MonitorFaceMapDescriber { get; set; }

        /// <summary>
        /// Debug-paint toggle for the monitor face map, installed by the monitor-row owner.
        /// Takes the requested enabled state, returns success. Absent: false.
        /// </summary>
        public static Func<bool, bool> MonitorFaceDebugPaintHook { get; set; }

        /// <summary>Invokes <see cref="MonitorFaceDebugPaintHook"/>; false when absent or throwing.</summary>
        public static bool TrySetMonitorFaceDebugPaint(bool enabled)
        {
            Func<bool, bool> hook = MonitorFaceDebugPaintHook;
            if (hook == null)
                return false;

            try
            {
                return hook(enabled);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.scopes.monitorFaceDebugPaint",
                    "[ShipSystems] Face debug paint hook failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        /// <summary>Opens or closes the external takeover scope. Idempotent per state+texture.</summary>
        public static void SetExternalTakeover(bool active, object takeoverTexture)
        {
            lock (Gate)
            {
                if (_externalTakeoverActive == active &&
                    (!active || ReferenceEquals(_externalTakeoverTexture, takeoverTexture)))
                {
                    return;
                }

                _externalTakeoverActive = active;
                _externalTakeoverTexture = active ? takeoverTexture : null;
            }

            RaiseSafely(
                "externalTakeoverChanged",
                ExternalTakeoverChanged,
                handler => handler(active, active ? takeoverTexture : null));
        }

        /// <summary>Swaps the running takeover's texture. A no-op when no takeover is active.</summary>
        public static void UpdateExternalTakeoverTexture(object takeoverTexture)
        {
            lock (Gate)
            {
                if (!_externalTakeoverActive || takeoverTexture == null ||
                    ReferenceEquals(_externalTakeoverTexture, takeoverTexture))
                {
                    return;
                }

                _externalTakeoverTexture = takeoverTexture;
            }

            RaiseSafely(
                "externalTakeoverTextureChanged",
                ExternalTakeoverTextureChanged,
                handler => handler(takeoverTexture));
        }

        /// <summary>Opens or closes the primary-monitor scope. Idempotent.</summary>
        public static void SetPrimaryTakeover(bool active)
        {
            lock (Gate)
            {
                if (_primaryTakeoverActive == active)
                    return;
                _primaryTakeoverActive = active;
            }

            RaiseSafely("primaryTakeoverChanged", PrimaryTakeoverChanged, handler => handler(active));
        }

        /// <summary>Opens or closes the quota-presentation scope. Idempotent.</summary>
        public static void SetQuotaPresentation(bool active, int quota)
        {
            lock (Gate)
            {
                if (_quotaPresentationActive == active)
                    return;
                _quotaPresentationActive = active;
                _quotaPresentationQuota = active ? quota : 0;
            }

            RaiseSafely("quotaPresentationChanged", QuotaPresentationChanged, handler => handler(active));
        }

        /// <summary>
        /// Installs the thin capability implementations over this state. Called once from
        /// Core's plugin Awake; idempotent. Registration lives here rather than in a feature
        /// plugin so a takeover keeps coordinating whichever subset of the two split ship
        /// plugins is installed.
        /// </summary>
        public static void RegisterCapabilities()
        {
            lock (Gate)
            {
                if (_capabilitiesRegistered)
                    return;
                _capabilitiesRegistered = true;
            }

            ModuleCapabilityRegistry.Register(
                ModuleCapabilities.ExternalMonitorTakeover, new ScopeTakeoverSink());
            ModuleCapabilityRegistry.Register(
                ModuleCapabilities.ShipPresentation, new ScopePresentationCoordinator());
        }

        /// <summary>Test-only reset: state, hooks, events, and the registration latch.</summary>
        public static void ResetForTests()
        {
            lock (Gate)
            {
                _externalTakeoverActive = false;
                _externalTakeoverTexture = null;
                _primaryTakeoverActive = false;
                _quotaPresentationActive = false;
                _quotaPresentationQuota = 0;
                _capabilitiesRegistered = false;
            }

            ExternalTakeoverChanged = null;
            ExternalTakeoverTextureChanged = null;
            PrimaryTakeoverChanged = null;
            QuotaPresentationChanged = null;
            FuelSystemEnabledProbe = null;
            MonitorRowDescriber = null;
            MonitorFaceMapDescriber = null;
            MonitorFaceDebugPaintHook = null;
        }

        private static void RaiseSafely<T>(string key, T handlers, Action<T> invoke)
            where T : Delegate
        {
            if (handlers == null)
                return;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    invoke((T)handler);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "shipsystems.scopes." + key,
                        $"[ShipSystems] Presentation scope '{key}' subscriber failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        private static bool ReadProbe(string key, Func<bool> probe)
        {
            if (probe == null)
                return false;

            try
            {
                return probe();
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.scopes." + key,
                    $"[ShipSystems] Presentation probe '{key}' failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        private static string ReadDescriber(string key, Func<string> describe)
        {
            if (describe == null)
                return string.Empty;

            try
            {
                return describe() ?? string.Empty;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.scopes." + key,
                    $"[ShipSystems] Presentation describer '{key}' failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return string.Empty;
            }
        }

        private sealed class ScopeTakeoverSink : IExternalMonitorTakeoverSink
        {
            public void BeginTakeover(object takeoverTexture) =>
                SetExternalTakeover(true, takeoverTexture);

            public void UpdateTakeoverTexture(object takeoverTexture) =>
                UpdateExternalTakeoverTexture(takeoverTexture);

            public void EndTakeover() => SetExternalTakeover(false, null);
        }

        private sealed class ScopePresentationCoordinator : IShipPresentationCoordinator
        {
            public bool IsPrimaryMonitorTakeoverActive => PrimaryTakeoverActive;

            public bool IsExternalMonitorTakeoverActive => ExternalTakeoverActive;

            public bool IsFuelSystemEnabled =>
                ReadProbe("fuelSystemEnabledProbe", FuelSystemEnabledProbe);

            public void SetQuotaPresentationActive(bool active, int quota) =>
                SetQuotaPresentation(active, quota);

            public void SetPrimaryMonitorTakeoverActive(bool active) =>
                SetPrimaryTakeover(active);

            public string DescribeMonitorRow() =>
                ReadDescriber("monitorRowDescriber", MonitorRowDescriber);

            public string DescribeMonitorFaceMap() =>
                ReadDescriber("monitorFaceMapDescriber", MonitorFaceMapDescriber);
        }
    }
}
