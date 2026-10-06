using System;

namespace Y4NGZCore.Modules.ShipSystems
{
    /// <summary>
    /// Ship upgrade state, published by whichever assembly owns the upgrade ledger under
    /// <see cref="ModuleCapabilities.ShipUpgradeState"/> (#666: Y4NGZTerminalUpgrades).
    ///
    /// <para><b>Why string keys.</b> The upgrade id enum is a feature type and this layer is
    /// feature-neutral; the keys are the enum member names (<c>"Turret"</c>,
    /// <c>"BackupCapacitor"</c>, <c>"Floodlight"</c>, <c>"CCTVTerminal"</c>, …), compared
    /// case-insensitively by the provider. They are also exactly the strings the reflected
    /// <c>ShipSystemsApi.HasUpgrade(string)</c> surface has always taken, so nothing new is
    /// invented here.</para>
    ///
    /// <para><b>Absent: level 0, vanilla layout.</b> With no upgrade module installed nothing
    /// was ever purchased, so "no levels" is the true answer, and the power plugin computing
    /// capacity from it lands on its configured base.</para>
    /// </summary>
    public interface IShipUpgradeStateProvider
    {
        /// <summary>The owned level of <paramref name="upgradeKey"/>; 0 when none.</summary>
        int GetUpgradeLevel(string upgradeKey);

        /// <summary>
        /// The computed ship layout's name (<c>"Vanilla"</c>, <c>"Wider"</c>,
        /// <c>"TwoStory"</c>, <c>"WiderAndTwoStory"</c>). Never null.
        /// </summary>
        string CurrentLayoutName { get; }
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IShipUpgradeStateProvider"/>, plus the change
    /// signal its owner raises so a consumer holding derived state (the power plugin's
    /// capacity floor) can react to a purchase the moment it lands.
    /// </summary>
    public static class ShipUpgradeState
    {
        /// <summary>
        /// Raised by the upgrade owner after the level ledger changes (purchase, vote
        /// resolution, replicated snapshot, save load). Handlers are isolated.
        /// </summary>
        public static event Action LevelsChanged;

        /// <summary>True when an upgrade-state provider is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.ShipUpgradeState);

        /// <summary>
        /// <see cref="IShipUpgradeStateProvider.GetUpgradeLevel"/>, or 0 when absent or
        /// throwing.
        /// </summary>
        public static int GetLevel(string upgradeKey)
        {
            if (string.IsNullOrWhiteSpace(upgradeKey) ||
                !ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ShipUpgradeState, out IShipUpgradeStateProvider provider))
            {
                return 0;
            }

            try
            {
                return Math.Max(0, provider.GetUpgradeLevel(upgradeKey));
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.upgrades.getLevel",
                    $"[ShipSystems] Upgrade level read failed: {ex.GetType().Name}: {ex.Message}");
                return 0;
            }
        }

        /// <summary>True when <paramref name="upgradeKey"/> is owned at any level.</summary>
        public static bool Has(string upgradeKey) => GetLevel(upgradeKey) > 0;

        /// <summary>
        /// <see cref="IShipUpgradeStateProvider.CurrentLayoutName"/>, or <c>"Vanilla"</c>
        /// when absent, blank, or throwing. Never null.
        /// </summary>
        public static string CurrentLayoutName
        {
            get
            {
                if (!ModuleCapabilityRegistry.TryGet(
                        ModuleCapabilities.ShipUpgradeState, out IShipUpgradeStateProvider provider))
                {
                    return "Vanilla";
                }

                try
                {
                    string name = provider.CurrentLayoutName;
                    return string.IsNullOrWhiteSpace(name) ? "Vanilla" : name;
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "shipsystems.upgrades.currentLayoutName",
                        $"[ShipSystems] Layout name read failed: {ex.GetType().Name}: {ex.Message}");
                    return "Vanilla";
                }
            }
        }

        /// <summary>
        /// Raises <see cref="LevelsChanged"/> with per-subscriber isolation. Called by the
        /// upgrade owner only.
        /// </summary>
        public static void NotifyLevelsChanged()
        {
            Action handlers = LevelsChanged;
            if (handlers == null)
                return;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "shipsystems.upgrades.levelsChanged",
                        "[ShipSystems] Upgrade change subscriber failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>Test-only: clears every <see cref="LevelsChanged"/> subscriber.</summary>
        public static void ResetForTests()
        {
            LevelsChanged = null;
        }
    }

    /// <summary>
    /// The two one-way status signals the split ship plugins exchange every session (#666):
    /// the power owner publishes, the monitor-row owner (and any other status surface)
    /// subscribes. Before the split these were two direct method calls inside one
    /// controller — <c>_monitorRowDirector.SetPowered(...)</c> and
    /// <c>_monitorRowDirector.MarkFeedDirty()</c>.
    ///
    /// <para>Signals, not state: a subscriber that attaches late asks the power facade for
    /// the current truth (<see cref="ShipSystemsServices"/>) rather than replaying missed
    /// events, exactly as the row already re-reads state on creation.</para>
    /// </summary>
    public static class ShipStatusSignals
    {
        /// <summary>Raised when the ship's power visuals turn on or off.</summary>
        public static event Action<bool> PowerVisualChanged;

        /// <summary>
        /// Raised when a status number a display may be showing (power, fuel, reservation)
        /// changed. Cheap and frequent; subscribers only mark themselves dirty.
        /// </summary>
        public static event Action StatusDisplayDirty;

        /// <summary>Publishes a power-visual flip with per-subscriber isolation.</summary>
        public static void PublishPowerVisual(bool powered)
        {
            Action<bool> handlers = PowerVisualChanged;
            if (handlers == null)
                return;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)handler)(powered);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "shipsystems.signals.powerVisual",
                        "[ShipSystems] Power visual subscriber failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>Publishes a status-display dirty tick with per-subscriber isolation.</summary>
        public static void PublishStatusDisplayDirty()
        {
            Action handlers = StatusDisplayDirty;
            if (handlers == null)
                return;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "shipsystems.signals.statusDirty",
                        "[ShipSystems] Status display subscriber failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>Test-only: clears every subscriber.</summary>
        public static void ResetForTests()
        {
            PowerVisualChanged = null;
            StatusDisplayDirty = null;
        }
    }

    /// <summary>
    /// One route-fuel quote, as plain data. Mirrors the fuel owner's internal quote struct
    /// field for field so the terminal renders identical numbers through the seam.
    /// </summary>
    public sealed class ShipFuelRouteQuote
    {
        public ShipFuelRouteQuote(
            bool fuelSystemAvailable,
            bool isAffordable,
            bool isCurrentConstellation,
            bool hasFuelSource,
            float fuelAvailable,
            float fuelCapacity,
            float reservedFuel,
            float entryFuelCost,
            float moonFuelCost,
            string routeKey,
            string constellationKey,
            string constellationName,
            string denialText)
        {
            FuelSystemAvailable = fuelSystemAvailable;
            IsAffordable = isAffordable;
            IsCurrentConstellation = isCurrentConstellation;
            HasFuelSource = hasFuelSource;
            FuelAvailable = fuelAvailable;
            FuelCapacity = fuelCapacity;
            ReservedFuel = reservedFuel;
            EntryFuelCost = entryFuelCost;
            MoonFuelCost = moonFuelCost;
            RouteKey = routeKey ?? string.Empty;
            ConstellationKey = constellationKey ?? string.Empty;
            ConstellationName = constellationName ?? string.Empty;
            DenialText = denialText ?? string.Empty;
        }

        public bool FuelSystemAvailable { get; }
        public bool IsAffordable { get; }
        public bool IsCurrentConstellation { get; }
        public bool HasFuelSource { get; }
        public float FuelAvailable { get; }
        public float FuelCapacity { get; }
        public float ReservedFuel { get; }
        public float EntryFuelCost { get; }
        public float MoonFuelCost { get; }
        public string RouteKey { get; }
        public string ConstellationKey { get; }
        public string ConstellationName { get; }
        public string DenialText { get; }

        /// <summary>Entry plus moon cost, the number a route is priced at.</summary>
        public float TotalFuelCost => EntryFuelCost + MoonFuelCost;
    }

    /// <summary>
    /// Route-fuel pricing and reservation, published by the fuel owner under
    /// <see cref="ModuleCapabilities.ShipFuelRouting"/> (#666: Y4NGZShipSystems). The
    /// custom terminal's moons and fuel screens consume it through
    /// <see cref="ShipFuelRoutingServices"/>.
    ///
    /// <para><b>Absent: fuel does not gate routing.</b> The quote reports the fuel system
    /// unavailable and affordable, reservations succeed as no-ops, and fractions read
    /// full — a terminal on a profile without the fuel plugin prices and routes exactly as
    /// vanilla does.</para>
    /// </summary>
    public interface IShipFuelRoutingService
    {
        bool IsFuelSystemEnabled { get; }

        float FuelFraction { get; }

        float FuelCapacity { get; }

        ShipFuelRouteQuote GetRouteQuote(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon);

        bool TryReserveRouteFuel(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon,
            out ShipFuelRouteQuote quote);

        bool CommitReservedRoute(int routeIndex);

        void CancelReservedRoute();

        float GetConstellationEntryCost(string constellationName);

        float GetMoonCostForConstellation(string constellationName, bool isCompanyMoon);

        int SourceFillCount { get; }

        int FilledPumpFuelAmount { get; }
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IShipFuelRoutingService"/>. Every member has the
    /// documented absent answer and no provider exception reaches the terminal.
    /// </summary>
    public static class ShipFuelRoutingServices
    {
        /// <summary>True when a fuel-routing provider is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.ShipFuelRouting);

        /// <summary>Provider value, or false when absent or throwing.</summary>
        public static bool IsFuelSystemEnabled =>
            Read("isFuelSystemEnabled", s => s.IsFuelSystemEnabled, false);

        /// <summary>Provider value, or 1 (full) when absent or throwing.</summary>
        public static float FuelFraction => Read("fuelFraction", s => s.FuelFraction, 1f);

        /// <summary>Provider value, or 100 when absent or throwing.</summary>
        public static float FuelCapacity => Read("fuelCapacity", s => s.FuelCapacity, 100f);

        /// <summary>Provider quote, or the unavailable quote when absent or throwing.</summary>
        public static ShipFuelRouteQuote GetRouteQuote(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon)
        {
            return Read(
                "getRouteQuote",
                s => s.GetRouteQuote(
                    routeIndex, levelId, moonName, riskTier,
                    constellationKey, constellationName, isCompanyMoon),
                null) ?? UnavailableQuote();
        }

        /// <summary>
        /// Provider reservation; absent or throwing answers true with the unavailable quote —
        /// fuel that is not installed must never block a route.
        /// </summary>
        public static bool TryReserveRouteFuel(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon,
            out ShipFuelRouteQuote quote)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ShipFuelRouting, out IShipFuelRoutingService service))
            {
                quote = UnavailableQuote();
                return true;
            }

            try
            {
                return service.TryReserveRouteFuel(
                    routeIndex, levelId, moonName, riskTier,
                    constellationKey, constellationName, isCompanyMoon, out quote);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.fuelRouting.tryReserveRouteFuel",
                    $"[ShipSystems] Fuel reservation failed: {ex.GetType().Name}: {ex.Message}");
                quote = UnavailableQuote();
                return true;
            }
        }

        /// <summary>Provider commit, or false when absent or throwing.</summary>
        public static bool CommitReservedRoute(int routeIndex) =>
            Read("commitReservedRoute", s => s.CommitReservedRoute(routeIndex), false);

        /// <summary>Provider cancel; a no-op when absent or throwing.</summary>
        public static void CancelReservedRoute()
        {
            Read<object>("cancelReservedRoute", s => { s.CancelReservedRoute(); return null; }, null);
        }

        /// <summary>Provider value, or 0 when absent or throwing.</summary>
        public static float GetConstellationEntryCost(string constellationName) =>
            Read("getConstellationEntryCost", s => s.GetConstellationEntryCost(constellationName), 0f);

        /// <summary>Provider value, or 0 when absent or throwing.</summary>
        public static float GetMoonCostForConstellation(string constellationName, bool isCompanyMoon) =>
            Read(
                "getMoonCostForConstellation",
                s => s.GetMoonCostForConstellation(constellationName, isCompanyMoon),
                0f);

        /// <summary>Provider value, or 0 when absent or throwing.</summary>
        public static int SourceFillCount => Read("sourceFillCount", s => s.SourceFillCount, 0);

        /// <summary>Provider value, or 0 when absent or throwing.</summary>
        public static int FilledPumpFuelAmount =>
            Read("filledPumpFuelAmount", s => s.FilledPumpFuelAmount, 0);

        private static T Read<T>(string key, Func<IShipFuelRoutingService, T> read, T absentAnswer)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ShipFuelRouting, out IShipFuelRoutingService service))
            {
                return absentAnswer;
            }

            try
            {
                return read(service);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "shipsystems.fuelRouting." + key,
                    $"[ShipSystems] Fuel routing '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return absentAnswer;
            }
        }

        private static ShipFuelRouteQuote UnavailableQuote()
        {
            return new ShipFuelRouteQuote(
                fuelSystemAvailable: false,
                isAffordable: true,
                isCurrentConstellation: true,
                hasFuelSource: false,
                fuelAvailable: 100f,
                fuelCapacity: 100f,
                reservedFuel: 0f,
                entryFuelCost: 0f,
                moonFuelCost: 0f,
                routeKey: string.Empty,
                constellationKey: string.Empty,
                constellationName: string.Empty,
                denialText: string.Empty);
        }
    }
}
