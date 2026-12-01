using System;

namespace Y4NGZCore.Modules.ShipSystems
{
    /// <summary>
    /// Ship upgrade state, published by Ship Systems under
    /// <see cref="ModuleCapabilities.ShipUpgradeState"/>.
    ///
    /// <para><b>Why string keys.</b> The upgrade id enum is a feature type and this layer is
    /// feature-neutral; the keys are the enum member names (<c>"WiderShip"</c>,
    /// <c>"TwoStoryShip"</c>), compared case-insensitively by the provider. They are also
    /// exactly the strings the reflected <c>ShipSystemsApi.HasUpgrade(string)</c> surface
    /// has always taken, so nothing new is invented here.</para>
    ///
    /// <para><b>Absent: level 0, vanilla layout.</b> With no Ship Systems installed nothing
    /// was ever purchased, so "no levels" is the true answer.</para>
    /// </summary>
    public interface IShipUpgradeStateProvider
    {
        /// <summary>
        /// The owned level of <paramref name="upgradeKey"/>: 0 when not owned (or unknown), else
        /// 1 up to that upgrade's catalogue MaxLevel. One-shot upgrades report 0 or 1.
        /// </summary>
        int GetUpgradeLevel(string upgradeKey);

        /// <summary>
        /// The computed ship layout's name (<c>"Vanilla"</c>, <c>"Wider"</c>,
        /// <c>"TwoStory"</c>, <c>"WiderAndTwoStory"</c>). Never null.
        /// </summary>
        string CurrentLayoutName { get; }
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IShipUpgradeStateProvider"/>, plus the change
    /// signal its owner raises so a consumer holding derived state can react to a purchase
    /// the moment it lands.
    /// </summary>
    public static class ShipUpgradeState
    {
        /// <summary>
        /// Raised by the upgrade owner after the level ledger changes (purchase,
        /// replicated snapshot, save load). Handlers are isolated.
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
}
