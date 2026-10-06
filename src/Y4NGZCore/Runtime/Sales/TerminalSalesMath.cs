using System;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    /// <summary>
    /// Core-owned index arithmetic behind <see cref="TerminalSalesCapacity"/>. Kept free of
    /// Unity and Harmony types so the regression project can compile and exercise it
    /// directly - vanilla indexes this array blind, and an off-by-one here throws out
    /// of <c>StartOfRound.EndOfGame</c>.
    ///
    /// Layout matches vanilla's: item percentages first, then vehicle percentages.
    /// </summary>
    internal static class TerminalSalesMath
    {
        internal const int DefaultSalePercentage = 100;

        /// <summary>
        /// Widens <paramref name="existing"/> to cover every item and vehicle,
        /// preserving known percentages and defaulting new slots to full price.
        /// Returns null when the array already has the required length.
        /// </summary>
        internal static int[] BuildExpanded(int[] existing, int itemCount, int vehicleCount)
        {
            int[] current = existing ?? Array.Empty<int>();
            int requiredLength = Math.Max(0, itemCount) + Math.Max(0, vehicleCount);
            if (current.Length >= requiredLength)
                return null;

            int[] expanded = new int[requiredLength];
            for (int i = 0; i < expanded.Length; i++)
                expanded[i] = i < current.Length ? current[i] : DefaultSalePercentage;

            return expanded;
        }

        /// <summary>
        /// Inserts a full-price slot for an item appended at
        /// <paramref name="newItemIndex"/>, shifting the vehicle block after it up by
        /// one so vehicles keep their own percentages.
        /// </summary>
        internal static int[] BuildWithAppendedItem(int[] existing, int newItemIndex, int vehicleCount)
        {
            int[] current = existing ?? Array.Empty<int>();
            int index = Math.Max(0, newItemIndex);
            int vehicles = Math.Max(0, vehicleCount);
            int newLength = Math.Max(index + 1 + vehicles, current.Length + 1);
            int[] expanded = new int[newLength];

            for (int i = 0; i < expanded.Length; i++)
            {
                if (i < index)
                    expanded[i] = i < current.Length ? current[i] : DefaultSalePercentage;
                else if (i == index)
                    expanded[i] = DefaultSalePercentage;
                else
                    expanded[i] = i - 1 < current.Length ? current[i - 1] : DefaultSalePercentage;
            }

            return expanded;
        }
    }
}
