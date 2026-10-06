using System;
using HarmonyLib;

using Y4NGZCore;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Sales;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    /// <summary>
    /// Keeps <see cref="Terminal.itemSalesPercentages"/> wide enough for the
    /// current <see cref="Terminal.buyableItemsList"/> + <see cref="Terminal.buyableVehicles"/>.
    ///
    /// Vanilla only sizes that array once, in <c>InitializeItemSalesPercentages</c>,
    /// and <c>SetItemSales</c> re-runs it only when the array is null or empty. Any
    /// mod that appends a shop item afterwards leaves the array short, and the next
    /// day that actually rolls a sale throws IndexOutOfRangeException inside
    /// <c>SetItemSales</c>. That call sits in <c>StartOfRound.PassTimeToNextDay</c>,
    /// inside the <c>EndOfGame</c> coroutine, so the throw kills the coroutine before
    /// <c>SetShipReadyToLand</c> runs: <c>inShipPhase</c> never returns to true and the
    /// terminal answers every route with "The ship cannot change route right now."
    ///
    /// Sales only roll on ~27% of days (vanilla gates on
    /// <c>Mathf.Max(random.Next(-10, 5), 0) &gt; 0</c>, seeded from the map seed), which
    /// is why the symptom looks random.
    /// </summary>
    internal static class TerminalSalesCapacity
    {
        private static Harmony _harmony;

        internal static void Initialize()
        {
            if (_harmony != null)
                return;

            var harmony = new Harmony(CorePlugin.PluginGuid + ".sales");
            harmony.PatchAll(typeof(TerminalSetItemSalesCapacityPatch));
            EnsureProviderRegistered();
            _harmony = harmony;
            CorePlugin.Log?.LogInfo("[Sales] Core sales-capacity provider and SetItemSales guard active (independent of TerminalUpgrades).");
        }

        /// <summary>
        /// Grows the sales array to cover every buyable item and vehicle. Returns true
        /// when the array was actually resized.
        /// </summary>
        internal static bool Ensure(Terminal terminal)
        {
            if (terminal == null || terminal.buyableItemsList == null)
                return false;

            int[] expanded = TerminalSalesMath.BuildExpanded(
                terminal.itemSalesPercentages,
                terminal.buyableItemsList.Length,
                terminal.buyableVehicles != null ? terminal.buyableVehicles.Length : 0);
            if (expanded == null)
                return false;

            terminal.itemSalesPercentages = expanded;
            return true;
        }

        /// <summary>
        /// Grows the sales array and inserts a full-price slot for a buyable item that
        /// was just appended at <paramref name="newItemIndex"/>.
        /// </summary>
        internal static void EnsureForAppendedItem(Terminal terminal, int newItemIndex)
        {
            if (terminal == null)
                return;

            terminal.itemSalesPercentages = TerminalSalesMath.BuildWithAppendedItem(
                terminal.itemSalesPercentages,
                newItemIndex,
                terminal.buyableVehicles != null ? terminal.buyableVehicles.Length : 0);
        }

        /// <summary>
        /// Publishes <see cref="Provider"/> under
        /// <see cref="ModuleCapabilities.SalesCapacity"/>. Idempotent; called from
        /// Core startup before any dependent plugin registers shop items.
        /// </summary>
        internal static void EnsureProviderRegistered()
        {
            if (_provider != null)
                return;

            _provider = new Provider();
            ModuleCapabilityRegistry.Register(ModuleCapabilities.SalesCapacity, _provider);
        }

        private static Provider _provider;

        /// <summary>
        /// The <see cref="ISalesCapacityService"/> implementation, owned by mandatory Core.
        ///
        /// <para>Features in other assemblies append shop items — the Shadow Raid drill, the
        /// fuel pump — and each of them used to call <see cref="TerminalSalesCapacity"/>
        /// directly, which is a compile-time dependency on the terminal's assembly. They now
        /// call <c>Y4NGZCore.Modules.Sales.SalesCapacity</c>, which reaches this, and which is
        /// available even when the custom terminal owner is not installed (#165).</para>
        ///
        /// <para><b>The terminal is resolved here, not passed in.</b> The contract is
        /// deliberately engine-free and cannot carry a <c>Terminal</c>; the owner is the side
        /// that already knows how to find one. The reference is cached and revalidated against
        /// Unity's lifetime check, because a scene reload destroys the old terminal while a
        /// plain C# field keeps pointing at it.</para>
        /// </summary>
        private sealed class Provider : ISalesCapacityService
        {
            private Terminal _terminal;

            public int CurrentCapacity
            {
                get
                {
                    Terminal terminal = Resolve();
                    return terminal?.itemSalesPercentages == null
                        ? -1
                        : terminal.itemSalesPercentages.Length;
                }
            }

            public bool EnsureCapacity(int itemCount, int vehicleCount)
            {
                // itemCount/vehicleCount are what the caller believes; the terminal's own
                // arrays are the truth, and Ensure reads them. Disagreeing with the caller
                // here would size the table to a count nothing else agrees with.
                Terminal terminal = Resolve();
                return terminal != null && Ensure(terminal);
            }

            public bool EnsureCapacityForAppendedItem(int newItemIndex, int vehicleCount)
            {
                Terminal terminal = Resolve();
                if (terminal == null)
                    return false;

                EnsureForAppendedItem(terminal, newItemIndex);
                // An insertion always rewrites when a terminal exists; see the contract.
                return true;
            }

            private Terminal Resolve()
            {
                if (_terminal != null)
                    return _terminal;

                _terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
                return _terminal;
            }
        }
    }

    /// <summary>
    /// Last line of defence: resize before vanilla indexes the array, so a shop item
    /// added by any mod (ours or a third party) cannot abort <c>EndOfGame</c>.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.SetItemSales))]
    internal static class TerminalSetItemSalesCapacityPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Terminal __instance)
        {
            try
            {
                if (!TerminalSalesCapacity.Ensure(__instance))
                    return;

                int vehicleCount = __instance.buyableVehicles != null ? __instance.buyableVehicles.Length : 0;
                CorePlugin.Log?.LogInfo(
                    "[Terminal] Grew itemSalesPercentages before SetItemSales to " +
                    $"{__instance.itemSalesPercentages.Length} slots " +
                    $"(items={__instance.buyableItemsList.Length}, vehicles={vehicleCount}).");
            }
            catch (Exception e)
            {
                CorePlugin.Log?.LogWarning($"[Terminal] SetItemSales capacity guard failed: {e.Message}");
            }
        }
    }
}
