// TerminalUpgradesModuleProviders.cs — #666.
//
// Terminal + Upgrades' registrations into the Y4NGZCore module contract layer: the upgrade
// ledger the power plugin reads its capacity levels from, the terminal's constellation
// unlock rules for the reward screen, the ship-upgrade catalogue for the milestone owner,
// and the monitor-row describers for the presentation scope holder.

using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.ShipSystems;

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>
    /// Registers the upgrade-state provider and the quota-unlock surfaces this plugin owns.
    /// Called once from <c>TerminalUpgradesBootstrap.Initialize</c>.
    /// </summary>
    internal static class TerminalUpgradesModuleProviders
    {
        private static UpgradeStateProvider _upgradeState;
        private static TerminalConstellationUnlockSource _externalUnlocks;
        private static Func<IReadOnlyList<string>> _upgradeCatalog;

        /// <summary>Idempotent: a second call replaces this module's own registrations.</summary>
        internal static void EnsureRegistered()
        {
            if (_upgradeState != null)
                return;

            _upgradeState = new UpgradeStateProvider();
            _externalUnlocks = new TerminalConstellationUnlockSource();

            ModuleCapabilityRegistry.Register(ModuleCapabilities.ShipUpgradeState, _upgradeState);
            ModuleCapabilityRegistry.Register(
                ModuleCapabilities.ExternalQuotaUnlocks, _externalUnlocks);

            // The milestone owner has to enumerate every ship upgrade to build its authoritative
            // unlock snapshot, and the enum is ours. It reads the catalogue instead of the type.
            _upgradeCatalog = BuildShipUpgradeCatalog;
            QuotaUnlockCatalogs.Register(QuotaUnlockCategories.ShipUpgrade, _upgradeCatalog);

            // The monitor debug dump reads the row through the Core scope holder now that the
            // reflected ShipSystemsApi surface lives in the fuel/power assembly.
            ShipPresentationScopes.MonitorRowDescriber = () =>
                ShipCommandController.Instance?.MonitorRowDirector?.Describe() ?? string.Empty;
            ShipPresentationScopes.MonitorFaceMapDescriber = () =>
                ShipCommandController.Instance?.MonitorFaceMap?.Describe() ?? string.Empty;
            ShipPresentationScopes.MonitorFaceDebugPaintHook = enabled =>
            {
                var map = ShipCommandController.Instance?.MonitorFaceMap;
                if (map == null)
                    return false;

                bool result = map.SetDebugPaint(enabled, out string detail);
                Y4NGZCompany.Bootstrap.TerminalUpgradesBootstrap.Log?.LogInfo(
                    $"[LGUShipSystems.MonitorRow.Debug] {detail} (enabled={enabled}, success={result}).");
                return result;
            };
        }

        /// <summary>
        /// Every active ship-upgrade ID, as the stable strings the milestone configuration
        /// uses — the enum member names, which is what players type into the config file.
        /// <see cref="ShipUpgradeId.None"/> and retired numeric tombstones are excluded:
        /// neither is gateable.
        /// </summary>
        private static IReadOnlyList<string> BuildShipUpgradeCatalog() =>
            ShipUpgradeCatalog.All
                .Select(definition => definition.Id.ToString())
                .ToArray();

        /// <summary>
        /// The upgrade ledger, keyed by the enum member names — the same strings the
        /// reflected <c>ShipSystemsApi.HasUpgrade(string)</c> surface has always taken.
        /// </summary>
        private sealed class UpgradeStateProvider : IShipUpgradeStateProvider
        {
            public int GetUpgradeLevel(string upgradeKey)
            {
                if (string.IsNullOrWhiteSpace(upgradeKey) ||
                    !Enum.TryParse(upgradeKey, ignoreCase: true, out ShipUpgradeId id) ||
                    !ShipUpgradeCatalog.IsActive(id))
                {
                    return 0;
                }

                ShipCommandController controller = ShipCommandController.Instance;
                return controller != null ? controller.GetUpgradeLevel(id) : 0;
            }

            public string CurrentLayoutName
            {
                get
                {
                    // Applied layout when one is known this session, computed otherwise —
                    // the same fallback chain the battery station's two direct reads made
                    // before the split.
                    ShipLayoutType current = ShipLayoutManager.CurrentLayout;
                    if (current != ShipLayoutType.Vanilla)
                        return current.ToString();

                    ShipCommandController controller = ShipCommandController.Instance;
                    return (controller != null ? controller.GetComputedLayout() : ShipLayoutType.Vanilla)
                        .ToString();
                }
            }
        }

        /// <summary>
        /// The terminal's own constellation unlock rules, as an external quota-unlock source.
        ///
        /// <para>These come from a companion mod's config file and can unlock a constellation at
        /// a quota the milestone configuration has never heard of, so the reward screen cannot
        /// derive them — it used to read <c>ConstellationUnlockRules</c> directly, which is the
        /// milestone owner reaching into the terminal. Only the constellation category is
        /// answered; anything else gets an empty list, which is the contract's absent
        /// behaviour.</para>
        /// </summary>
        private sealed class TerminalConstellationUnlockSource : IExternalQuotaUnlockSource
        {
            private static readonly string[] Empty = new string[0];

            public IReadOnlyList<string> GetUnlockedAtQuota(string category, int completedQuotas)
            {
                if (category != QuotaUnlockCategories.Constellation)
                    return Empty;

                return ShipTerminal.ConstellationUnlockRules
                    .ComputeUnlockedAtQuota(completedQuotas)
                    .ToArray();
            }
        }
    }
}
