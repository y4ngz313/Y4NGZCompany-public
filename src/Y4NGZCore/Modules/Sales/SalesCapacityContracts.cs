using System;

namespace Y4NGZCore.Modules.Sales
{
    /// <summary>
    /// Published by mandatory Core at startup, under
    /// <see cref="ModuleCapabilities.SalesCapacity"/>.
    ///
    /// <para><b>What this is for.</b> The vanilla terminal keeps its sale percentages in one
    /// flat array laid out as <em>items first, then vehicles</em>, sized once in
    /// <c>InitializeItemSalesPercentages</c> and never re-sized while it is non-empty. Any
    /// feature that appends a shop item afterwards leaves the array short, and the next day that
    /// actually rolls a sale throws out of <c>Terminal.SetItemSales</c> — inside the
    /// <c>EndOfGame</c> coroutine, which then never reaches <c>SetShipReadyToLand</c>, so the
    /// ship never returns to orbit. Sales roll on roughly a quarter of days, which is why the
    /// symptom looks random. The array belongs to the terminal's owner; the features that append
    /// items live in other assemblies, so the fix has to be reachable through a neutral seam.</para>
    ///
    /// <para><b>The vehicle block is why this is not just "grow the array".</b> Because vehicles
    /// live after items in the same array, inserting an item at index <c>i</c> must shift every
    /// vehicle percentage up by one, not merely extend the tail — otherwise the vehicles keep
    /// their slots and silently inherit the wrong percentages. That is what
    /// <see cref="EnsureCapacityForAppendedItem"/> expresses and
    /// <see cref="EnsureCapacity"/> does not.</para>
    ///
    /// <para><b>Absent: every call is a no-op that returns false, and the caller carries on.</b>
    /// The shipped call order is <em>append the item, then ensure</em> — the caller has already
    /// written <c>buyableItemsList</c> by the time it gets here, so "refuse to append" is not an
    /// option this contract can offer. A caller that gets false should log that the item was
    /// delivered without a sale-percentage slot and continue; Core's own
    /// last-line-of-defence guard on <c>SetItemSales</c> is what actually keeps the array from
    /// throwing, and it runs whether or not this service exists.</para>
    ///
    /// <para><b>Implementation seam.</b> Core's runtime sales layer owns the provider,
    /// arithmetic and rollover guard, whether or not Ship Systems' custom terminal is
    /// installed or enabled. The absent path remains valid before Core startup and in
    /// off-engine consumers.</para>
    /// </summary>
    public interface ISalesCapacityService
    {
        /// <summary>
        /// Current length of the sale-percentage table, or a negative value when there is no
        /// terminal to read. Counts items <em>and</em> vehicles, because they share one array.
        /// </summary>
        int CurrentCapacity { get; }

        /// <summary>
        /// Widens the table to cover <paramref name="itemCount"/> items followed by
        /// <paramref name="vehicleCount"/> vehicles — a required length of
        /// <c>itemCount + vehicleCount</c> — preserving every existing percentage and defaulting
        /// new slots to full price.
        ///
        /// <para>Returns true <b>only when the table was actually resized</b>. An array that
        /// already covered the required length returns false, and so does the no-terminal case.
        /// The return is "did something change", not "is it big enough": the terminal owner's
        /// guard logs the new size off this value, and a true on every no-op call would log
        /// once per sale roll forever.</para>
        ///
        /// <para>Use this when the item count changed without a specific insertion point — a
        /// re-scan, or an item another mod appended. Use
        /// <see cref="EnsureCapacityForAppendedItem"/> when this caller is the one that
        /// appended.</para>
        /// </summary>
        bool EnsureCapacity(int itemCount, int vehicleCount);

        /// <summary>
        /// Inserts a full-price slot for an item this caller just appended at
        /// <paramref name="newItemIndex"/>, shifting the trailing vehicle block up by one so the
        /// <paramref name="vehicleCount"/> vehicles keep their own percentages.
        ///
        /// <para>The resulting length is
        /// <c>max(newItemIndex + 1 + vehicleCount, currentLength + 1)</c>. The second term
        /// matters: when the existing array is already longer than the new item's own position
        /// requires — a longer vehicle block, or another mod's slots — the table must still grow
        /// by exactly one, or the shift would drop the last percentage off the end.</para>
        ///
        /// <para>Returns true when the table was rewritten. This member always rewrites when a
        /// terminal exists, because an insertion is never a no-op; false means only that there
        /// was no terminal to write to.</para>
        ///
        /// <para>Exists as its own member because the caller knows the index it wrote and not
        /// the resulting list length, and because the shift cannot be expressed as a length at
        /// all. Deriving one from the other at each call site is how the two drift apart.</para>
        /// </summary>
        bool EnsureCapacityForAppendedItem(int newItemIndex, int vehicleCount);
    }

    /// <summary>
    /// Consumer-side facade for <see cref="ISalesCapacityService"/>.
    ///
    /// Every member returns false with no provider registered — meaning "nothing was resized",
    /// which a caller that has already appended its item treats as degraded delivery and logs,
    /// not as a reason to undo the append. See the interface for the full absence doctrine.
    /// </summary>
    public static class SalesCapacity
    {
        /// <summary>True when a provider is registered.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.SalesCapacity);

        /// <summary>
        /// Table length, or <c>-1</c> when no provider is registered or the provider threw.
        /// </summary>
        public static int CurrentCapacity
        {
            get
            {
                if (!ModuleCapabilityRegistry.TryGet(
                        ModuleCapabilities.SalesCapacity, out ISalesCapacityService service))
                {
                    return -1;
                }

                try
                {
                    return service.CurrentCapacity;
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "sales.currentCapacity",
                        $"[Sales] Capacity read failed: {ex.GetType().Name}: {ex.Message}");
                    return -1;
                }
            }
        }

        /// <summary>
        /// <see cref="ISalesCapacityService.EnsureCapacity"/>, or false when no provider is
        /// registered, the counts are nonsensical, or the provider threw. False means "not
        /// resized".
        /// </summary>
        public static bool EnsureCapacity(int itemCount, int vehicleCount)
        {
            if (itemCount < 0 || vehicleCount < 0 || itemCount + vehicleCount <= 0)
                return false;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.SalesCapacity, out ISalesCapacityService service))
            {
                return false;
            }

            try
            {
                return service.EnsureCapacity(itemCount, vehicleCount);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "sales.ensureCapacity",
                    $"[Sales] EnsureCapacity({itemCount}, {vehicleCount}) failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// <see cref="ISalesCapacityService.EnsureCapacityForAppendedItem"/>, or false when no
        /// provider is registered, the arguments are negative, or the provider threw. False
        /// means "not resized" — the caller's item is already appended either way.
        /// </summary>
        public static bool EnsureCapacityForAppendedItem(int newItemIndex, int vehicleCount)
        {
            if (newItemIndex < 0 || vehicleCount < 0)
                return false;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.SalesCapacity, out ISalesCapacityService service))
            {
                return false;
            }

            try
            {
                return service.EnsureCapacityForAppendedItem(newItemIndex, vehicleCount);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "sales.ensureCapacityForAppendedItem",
                    $"[Sales] EnsureCapacityForAppendedItem({newItemIndex}, {vehicleCount}) " +
                    $"failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// The required table length after appending an item at
        /// <paramref name="newItemIndex"/> to a table of <paramref name="currentLength"/> with
        /// <paramref name="vehicleCount"/> trailing vehicle slots:
        /// <c>max(newItemIndex + 1 + vehicleCount, currentLength + 1)</c>.
        ///
        /// <para>Stated here, in the contract, so the rule a provider must satisfy is executable
        /// and testable without a terminal — and so a second implementation cannot quietly
        /// disagree with the first about the vehicle shift. Negative inputs are clamped to
        /// zero.</para>
        /// </summary>
        public static int RequiredLengthForAppendedItem(int currentLength, int newItemIndex, int vehicleCount)
        {
            int index = Math.Max(0, newItemIndex);
            int vehicles = Math.Max(0, vehicleCount);
            int current = Math.Max(0, currentLength);
            return Math.Max(index + 1 + vehicles, current + 1);
        }
    }
}
