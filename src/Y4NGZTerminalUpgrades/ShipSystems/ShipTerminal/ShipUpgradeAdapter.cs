using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class ShipUpgradeAdapter
    {
        private static bool _resolved;
        private static Type _controllerType;
        private static Type _catalogType;
        private static MethodInfo _ensureInstanceMethod;
        private static PropertyInfo _instanceProperty;
        private static PropertyInfo _allProperty;
        private static MethodInfo _refreshMethod;
        private static MethodInfo _getLevelMethod;
        private static MethodInfo _getCostMethod;
        private static MethodInfo _isAvailableMethod;
        private static MethodInfo _tryPurchaseMethod;
        private static MethodInfo _formatResultMethod;
        private static MethodInfo _isRepeatableMethod;
        private static PropertyInfo _widerShipInstalledProperty;
        private static PropertyInfo _twoStoryShipInstalledProperty;

        internal static bool Available
        {
            get
            {
                Resolve();
                return _controllerType != null && _catalogType != null;
            }
        }

        internal static List<ShipUpgradeRow> GetUpgrades(Terminal terminal)
        {
            Resolve();
            var rows = new List<ShipUpgradeRow>();
            var externalRows = DiscoverTerminalShipUpgrades(terminal);
            if (!Available)
                return externalRows;

            object controller = GetController();
            try
            {
                _refreshMethod?.Invoke(controller, null);
                IEnumerable all = _allProperty?.GetValue(null) as IEnumerable;
                if (all == null)
                    return rows;

                foreach (object definition in all)
                {
                    object id = GetValue(definition, "Id");

                    // #429: Wider Ship / 2-Story Ship simply do not appear in the terminal
                    // listing when their real mod is absent, rather than showing LOCKED like
                    // the other gated reasons (not-in-orbit, quota-gated, max-level). This is a
                    // listing-only filter - IsUpgradeAvailable stays the purchase/vote authority.
                    if (IsHiddenForMissingShipMod(id))
                        continue;

                    string title = GetValue(definition, "Title") as string ?? "UNKNOWN";
                    string shortDescription = GetValue(definition, "ShortDescription") as string ?? string.Empty;
                    string flavor = GetValue(definition, "Flavor") as string ?? string.Empty;
                    string icon = GetValue(definition, "IconCode") as string ?? "UP";
                    int level = InvokeInt(_getLevelMethod, controller, id, 0);
                    int cost = InvokeInt(_getCostMethod, controller, id, 300);
                    bool available = InvokeBool(_isAvailableMethod, controller, id, false);
                    bool repeatable = InvokeBool(_isRepeatableMethod, null, id, false);

                    rows.Add(new ShipUpgradeRow
                    {
                        Id = id,
                        Title = title,
                        ShortDescription = shortDescription,
                        Flavor = flavor,
                        IconCode = icon,
                        Level = level,
                        MaxLevel = repeatable ? 3 : 1,
                        Available = available,
                        Cost = cost,
                        Category = ClassifyCategory(title, id?.ToString(), false),
                    });
                }
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[ShipUpgrades] Failed to read upgrades: {e.Message}");
            }

            AppendExternalRows(rows, externalRows);
            return rows;
        }

        internal static string Purchase(Terminal terminal, ShipUpgradeRow upgrade)
        {
            Resolve();
            if (upgrade != null && upgrade.IsVehicle)
                return PurchaseVehicle(terminal, upgrade);

            if (!Available || upgrade == null)
            {
                if (upgrade != null && upgrade.IsTerminalUnlockable)
                    return PurchaseTerminalUnlockable(terminal, upgrade);

                return "Ship systems unavailable.";
            }

            if (upgrade.IsTerminalUnlockable)
                return PurchaseTerminalUnlockable(terminal, upgrade);

            object controller = GetController();
            if (controller == null || _tryPurchaseMethod == null)
                return "Company purchasing relay is unavailable.";

            int cost = upgrade.Cost;
            try
            {
                object[] args = { upgrade.Id, terminal, cost };
                object result = _tryPurchaseMethod.Invoke(controller, args);
                if (args.Length > 2 && args[2] is int updatedCost)
                    cost = updatedCost;

                if (_formatResultMethod != null)
                {
                    object text = _formatResultMethod.Invoke(
                        null,
                        new[] { result, upgrade.Id, cost, terminal != null ? terminal.groupCredits : 0 });
                    if (text is string formatted && !string.IsNullOrWhiteSpace(formatted))
                        return formatted;
                }

                return result == null ? "Purchase failed." : result.ToString();
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[ShipUpgrades] Purchase failed: {e.Message}");
                return "Purchase failed.";
            }
        }

        private static object GetController()
        {
            try
            {
                _ensureInstanceMethod?.Invoke(null, null);
                return _instanceProperty?.GetValue(null);
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[ShipUpgrades] Controller unavailable: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// <see cref="Assembly.GetType(string)"/> that answers null instead of throwing. A
        /// dynamic or partially-loaded assembly can throw here, and an assembly that cannot be
        /// inspected simply is not the one holding the ship-systems types.
        /// </summary>
        private static Type SafeGetType(Assembly assembly, string fullName)
        {
            try
            {
                return assembly?.GetType(fullName);
            }
            catch
            {
                return null;
            }
        }

        private static void Resolve()
        {
            if (_resolved)
                return;
            _resolved = true;

            try
            {
                // #611 task 1.3 (review H2): resolved by TYPE, not by assembly name.
                //
                // The old scan gated on GetName().Name being "Y4NGZCompany" or "LGUShipSystems".
                // Every type below lives in the same future assembly as this adapter, so once
                // Ship Systems is its own DLL neither name matches, the resolver latches its
                // failure, and the terminal's whole ship-upgrade page goes silently inert. The
                // adapter's own assembly is tried first - which is what actually holds these
                // types, whatever it ends up being called - then the legacy standalone name,
                // then an unrestricted scan for the type itself. Same shape as ShipFuelAdapter.
                const string ControllerTypeName = "Y4NGZCompany.ShipSystems.Layout.ShipCommandController";
                Assembly asm = typeof(ShipUpgradeAdapter).Assembly;
                if (SafeGetType(asm, ControllerTypeName) == null)
                {
                    asm = AppDomain.CurrentDomain.GetAssemblies()
                              .FirstOrDefault(a => a.GetName().Name == "LGUShipSystems"
                                  && SafeGetType(a, ControllerTypeName) != null)
                          ?? AppDomain.CurrentDomain.GetAssemblies()
                              .FirstOrDefault(a => SafeGetType(a, ControllerTypeName) != null);
                }

                if (asm == null)
                    return;

                BindingFlags staticFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                BindingFlags instanceFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

                _controllerType = asm.GetType("Y4NGZCompany.ShipSystems.Layout.ShipCommandController");
                _catalogType = asm.GetType("Y4NGZCompany.ShipSystems.Layout.ShipUpgradeCatalog");
                Type resultType = asm.GetType("Y4NGZCompany.ShipSystems.Layout.ShipUpgradePurchaseResult");

                _ensureInstanceMethod = _controllerType?.GetMethod("EnsureInstance", staticFlags);
                _instanceProperty = _controllerType?.GetProperty("Instance", staticFlags);
                _allProperty = _catalogType?.GetProperty("All", staticFlags);
                _refreshMethod = _controllerType?.GetMethod("RefreshUpgradeStateForTerminal", instanceFlags);
                _getLevelMethod = _controllerType?.GetMethod("GetUpgradeLevel", instanceFlags);
                _getCostMethod = _controllerType?.GetMethod("GetUpgradePurchaseCost", instanceFlags);
                _isAvailableMethod = _controllerType?.GetMethod("IsUpgradeAvailableForPurchase", instanceFlags);
                _tryPurchaseMethod = _controllerType?.GetMethod("TryPurchaseUpgradeFromTerminal", instanceFlags);
                _isRepeatableMethod = _catalogType?.GetMethod("IsRepeatable", staticFlags);
                _formatResultMethod = _controllerType?.GetMethod("FormatPurchaseResult", staticFlags);

                // #429: absent from the older "LGUShipSystems" fallback assembly, which never
                // shipped the soft-dependency integration - IsHiddenForMissingShipMod's null
                // check on these falls back to "not hidden" in that case.
                Type layoutIntegrationType = asm.GetType("Y4NGZCompany.ShipSystems.Layout.ShipLayoutModIntegration");
                _widerShipInstalledProperty = layoutIntegrationType?.GetProperty("WiderShipInstalled", staticFlags);
                _twoStoryShipInstalledProperty = layoutIntegrationType?.GetProperty("TwoStoryShipInstalled", staticFlags);

                if (resultType == null)
                    TerminalBootstrap.Log?.LogDebug("[ShipUpgrades] Purchase result enum not found; formatted fallback may be limited.");

                TerminalBootstrap.Log?.LogInfo("[ShipUpgrades] Y4NGZ ship systems reflection bridge resolved.");
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[ShipUpgrades] Reflection resolve failed: {e.Message}");
            }
        }

        private static List<ShipUpgradeRow> DiscoverTerminalShipUpgrades(Terminal terminal)
        {
            var rows = new List<ShipUpgradeRow>();
            var seenUnlockables = new HashSet<int>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            TerminalKeyword buyKeyword = TerminalStoreClassifier.FindBuyKeyword(terminal);
            CompatibleNoun[] compatibleNouns = buyKeyword?.compatibleNouns;
            if (compatibleNouns != null)
            {
                foreach (CompatibleNoun compatible in compatibleNouns)
                {
                    TerminalNode node = compatible?.result;
                    if (node == null)
                        continue;

                    Item item = TerminalStoreClassifier.ResolveItem(terminal, node);
                    int unlockableId;
                    UnlockableItem unlockable = TerminalStoreClassifier.ResolveUnlockable(node, out unlockableId);
                    int vehicleId;
                    BuyableVehicle vehicle = TerminalStoreClassifier.ResolveVehicle(terminal, node, out vehicleId);
                    string displayName = TerminalStoreClassifier.UnlockableDisplayName(unlockable, node, compatible.noun?.word);
                    string vehicleDisplayName = TerminalStoreClassifier.VehicleDisplayName(vehicle, node, displayName);
                    StoreEntryKind kind = TerminalStoreClassifier.Classify(
                        node,
                        item,
                        unlockable,
                        displayName,
                        vehicleDisplayName,
                        compatible.noun?.word,
                        node.creatureName);
                    if (kind == StoreEntryKind.Vehicle)
                    {
                        AddTerminalVehicleRow(rows, seenNames, terminal, node, vehicle, vehicleId, vehicleDisplayName);
                        continue;
                    }

                    if (kind != StoreEntryKind.ShipUpgrade)
                        continue;

                    AddTerminalUnlockableRow(rows, seenUnlockables, seenNames, terminal, node, unlockable, unlockableId, displayName);
                }
            }

            var unlockables = StartOfRound.Instance?.unlockablesList?.unlockables;
            if (unlockables != null)
            {
                for (int i = 0; i < unlockables.Count; i++)
                {
                    UnlockableItem unlockable = unlockables[i];
                    TerminalNode node = unlockable?.shopSelectionNode;
                    if (node == null)
                        continue;

                    string displayName = TerminalStoreClassifier.UnlockableDisplayName(unlockable, node, unlockable.unlockableName);
                    int vehicleId;
                    BuyableVehicle vehicle = TerminalStoreClassifier.ResolveVehicle(terminal, node, out vehicleId);
                    string vehicleDisplayName = TerminalStoreClassifier.VehicleDisplayName(vehicle, node, displayName);
                    StoreEntryKind kind = TerminalStoreClassifier.Classify(
                        node,
                        null,
                        unlockable,
                        displayName,
                        vehicleDisplayName,
                        node.creatureName,
                        unlockable.unlockableName);
                    if (kind == StoreEntryKind.Vehicle)
                    {
                        AddTerminalVehicleRow(rows, seenNames, terminal, node, vehicle, vehicleId, vehicleDisplayName);
                        continue;
                    }

                    if (kind != StoreEntryKind.ShipUpgrade)
                        continue;

                    int unlockableId = node.shipUnlockableID >= 0 ? node.shipUnlockableID : i;
                    AddTerminalUnlockableRow(rows, seenUnlockables, seenNames, terminal, node, unlockable, unlockableId, displayName);
                }
            }

            DiscoverTerminalVehicles(rows, seenNames, terminal);
            return rows;
        }

        private static void AddTerminalUnlockableRow(
            List<ShipUpgradeRow> rows,
            HashSet<int> seenUnlockables,
            HashSet<string> seenNames,
            Terminal terminal,
            TerminalNode node,
            UnlockableItem unlockable,
            int unlockableId,
            string displayName)
        {
            string key = !string.IsNullOrWhiteSpace(displayName)
                ? displayName
                : (unlockableId >= 0 ? "unlockable:" + unlockableId : node?.name ?? string.Empty);
            if (unlockableId >= 0 && !seenUnlockables.Add(unlockableId))
                return;
            if (!seenNames.Add(key))
                return;

            bool owned = unlockable != null && (unlockable.hasBeenUnlockedByPlayer || unlockable.alreadyUnlocked);
            int cost = Mathf.Max(0, node?.itemCost ?? 0);

            rows.Add(new ShipUpgradeRow
            {
                Id = "unlockable:" + (unlockableId >= 0 ? unlockableId.ToString() : key),
                Title = CleanTitle(displayName),
                ShortDescription = "Terminal ship unlockable routed from the vanilla store.",
                Flavor = "Purchased through the normal ship unlockable path.",
                IconCode = "UP",
                Level = owned ? 1 : 0,
                MaxLevel = 1,
                Available = !owned,
                Cost = cost,
                Category = ClassifyCategory(displayName, node?.creatureName, false),
                ShipUnlockableId = unlockableId,
                TriggerNode = node,
                Unlockable = unlockable,
                IsTerminalUnlockable = true,
            });
        }

        private static void DiscoverTerminalVehicles(
            List<ShipUpgradeRow> rows,
            HashSet<string> seenNames,
            Terminal terminal)
        {
            BuyableVehicle[] vehicles = terminal?.buyableVehicles;
            if (vehicles == null)
                return;

            for (int i = 0; i < vehicles.Length; i++)
            {
                BuyableVehicle vehicle = vehicles[i];
                if (vehicle == null)
                    continue;

                string displayName = TerminalStoreClassifier.VehicleDisplayName(vehicle, null, "Vehicle " + (i + 1));
                AddTerminalVehicleRow(rows, seenNames, terminal, null, vehicle, i, displayName);
            }
        }

        private static void AddTerminalVehicleRow(
            List<ShipUpgradeRow> rows,
            HashSet<string> seenNames,
            Terminal terminal,
            TerminalNode node,
            BuyableVehicle vehicle,
            int vehicleId,
            string displayName)
        {
            if (vehicleId < 0)
                return;

            string key = "vehicle:" + vehicleId;
            if (!seenNames.Add(key))
                return;

            int cost = Mathf.Max(0, node?.itemCost ?? 0);
            if (cost <= 0)
                cost = Mathf.Max(0, vehicle?.creditsWorth ?? 0);

            bool vehicleBusy = terminal != null && (terminal.vehicleInDropship || terminal.orderedVehicleFromTerminal != -1);
            rows.Add(new ShipUpgradeRow
            {
                Id = key,
                Title = CleanTitle(displayName),
                ShortDescription = "Terminal vehicle purchase routed from the vanilla requisition list.",
                Flavor = "Uses normal vehicle delivery and warranty behavior.",
                IconCode = "VEH",
                Level = 0,
                MaxLevel = 1,
                Available = !vehicleBusy,
                Cost = cost,
                Category = ShipUpgradeCategory.Vehicles,
                VehicleId = vehicleId,
                TriggerNode = node,
                IsVehicle = true,
            });
        }

        private static void AppendExternalRows(List<ShipUpgradeRow> rows, List<ShipUpgradeRow> externalRows)
        {
            var existing = new HashSet<string>(rows.Select(row => NormalizeKey(row.Title)), StringComparer.OrdinalIgnoreCase);
            foreach (ShipUpgradeRow row in externalRows)
            {
                if (row == null)
                    continue;

                if (existing.Add(NormalizeKey(row.Title)))
                    rows.Add(row);
            }
        }

        private static string PurchaseTerminalUnlockable(Terminal terminal, ShipUpgradeRow upgrade)
        {
            if (terminal == null)
                return "Terminal not available.";
            if (upgrade == null)
                return "Ship upgrade unavailable.";

            int unlockableId = upgrade.ShipUnlockableId;
            var unlockables = StartOfRound.Instance?.unlockablesList?.unlockables;
            if (unlockables == null || unlockableId < 0 || unlockableId >= unlockables.Count)
                return "Ship upgrade unavailable.";

            UnlockableItem unlockable = unlockables[unlockableId];
            if (unlockable.hasBeenUnlockedByPlayer || unlockable.alreadyUnlocked)
                return $"{upgrade.Title} is already installed.";

            int cost = Mathf.Max(0, upgrade.Cost);
            if (terminal.groupCredits < cost)
                return $"Insufficient credits to purchase {upgrade.Title}.";

            terminal.groupCredits = Mathf.Max(0, terminal.groupCredits - cost);
            terminal.SyncGroupCreditsServerRpc(terminal.groupCredits, terminal.numberOfItemsInDropship);
            StartOfRound.Instance.BuyShipUnlockableServerRpc(unlockableId, terminal.groupCredits);
            return $"Purchased {upgrade.Title} for ${cost}.";
        }

        private static string PurchaseVehicle(Terminal terminal, ShipUpgradeRow upgrade)
        {
            if (terminal == null)
                return "Terminal not available.";
            if (upgrade == null)
                return "Vehicle unavailable.";

            int vehicleId = upgrade.VehicleId >= 0
                ? upgrade.VehicleId
                : upgrade.TriggerNode?.buyVehicleIndex ?? -1;
            BuyableVehicle[] vehicles = terminal.buyableVehicles;
            if (vehicles == null || vehicleId < 0 || vehicleId >= vehicles.Length)
                return "Vehicle unavailable.";

            if (terminal.vehicleInDropship || terminal.orderedVehicleFromTerminal != -1)
                return "Vehicle delivery is already active.";

            int cost = Mathf.Max(0, upgrade.Cost);
            if (cost <= 0)
                cost = Mathf.Max(0, vehicles[vehicleId]?.creditsWorth ?? 0);

            if (terminal.groupCredits < cost)
                return $"Insufficient credits to purchase {upgrade.Title}.";

            int newCredits = Mathf.Max(0, terminal.groupCredits - cost);
            try
            {
                terminal.groupCredits = newCredits;
                terminal.BuyVehicleServerRpc(vehicleId, newCredits, useWarranty: false);
                return $"Purchased {upgrade.Title} for ${cost}.";
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[ShipUpgrades] Vehicle purchase failed: {e.Message}");
                return "Vehicle purchase failed.";
            }
        }

        private static ShipUpgradeCategory ClassifyCategory(string title, string secondaryName, bool vehicle)
        {
            if (vehicle)
                return ShipUpgradeCategory.Vehicles;

            string key = NormalizeKey((title ?? string.Empty) + " " + (secondaryName ?? string.Empty));
            if (key.Contains("batteryplating")
                || key.Contains("batteryreinforcement")
                || key.Contains("backupcapacitor")
                || key.Contains("shipalarm"))
            {
                return ShipUpgradeCategory.Power;
            }

            if (key.Contains("widership")
                || key.Contains("2storyship")
                || key.Contains("twostoryship"))
            {
                return ShipUpgradeCategory.Refits;
            }

            return ShipUpgradeCategory.Systems;
        }

        private static string CleanTitle(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "UNKNOWN";

            return value.Trim().ToUpperInvariant();
        }

        private static string NormalizeKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        private static object GetValue(object obj, string propertyName)
        {
            if (obj == null)
                return null;

            return obj.GetType()
                .GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(obj);
        }

        private static int InvokeInt(MethodInfo method, object instance, object id, int fallback)
        {
            try
            {
                object value = method?.Invoke(instance, new[] { id });
                return value is int i ? i : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private static bool InvokeBool(MethodInfo method, object instance, object id, bool fallback)
        {
            try
            {
                object value = method?.Invoke(instance, new[] { id });
                return value is bool b ? b : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        // #429: listing-only filter. WiderShip/TwoStoryShip must not appear at all when their
        // real mod is absent, unlike every other lock reason which still renders as LOCKED.
        private static bool IsHiddenForMissingShipMod(object id)
        {
            string idName = id?.ToString();
            if (string.Equals(idName, "WiderShip", StringComparison.Ordinal))
                return !ReadStaticBool(_widerShipInstalledProperty, fallback: true);
            if (string.Equals(idName, "TwoStoryShip", StringComparison.Ordinal))
                return !ReadStaticBool(_twoStoryShipInstalledProperty, fallback: true);
            return false;
        }

        private static bool ReadStaticBool(PropertyInfo property, bool fallback)
        {
            try
            {
                object value = property?.GetValue(null);
                return value is bool b ? b : fallback;
            }
            catch
            {
                return fallback;
            }
        }
    }
}
