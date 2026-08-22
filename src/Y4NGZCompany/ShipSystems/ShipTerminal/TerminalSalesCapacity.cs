using System;
using HarmonyLib;

using Y4NGZCompany.Bootstrap;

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
                TerminalBootstrap.Log?.LogInfo(
                    "[Terminal] Grew itemSalesPercentages before SetItemSales to " +
                    $"{__instance.itemSalesPercentages.Length} slots " +
                    $"(items={__instance.buyableItemsList.Length}, vehicles={vehicleCount}).");
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Terminal] SetItemSales capacity guard failed: {e.Message}");
            }
        }
    }
}
