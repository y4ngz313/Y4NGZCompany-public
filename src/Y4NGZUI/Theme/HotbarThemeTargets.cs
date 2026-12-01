using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (D6): which hotbar graphics take the Color Theme frame ink (#1882 R4: the role mapping of
    /// <c>StockRoleInk.HotbarFrame</c>). The slot frames and the utility-slot frame do; the item artwork in them
    /// (<c>itemSlotIcons</c>, <c>itemOnlySlotIcon</c>) never does, in any HUD theme, and an ink an earlier
    /// pass left on it is stripped so the icon renders stock again.
    ///
    /// <para>Engine-free and generic over the graphic type on purpose:
    /// <c>GlobalUiToggleRegression</c> links this file and drives the color-preset recolor's
    /// (<c>VanillaUiThemePolish</c>) decisions for stock objects. The hotbar renderer copies
    /// item icons verbatim. <c>attach</c> and <c>strip</c> are static method groups at every
    /// call site, so a pass allocates nothing.</para>
    /// </summary>
    internal static class HotbarThemeTargets
    {
        /// <summary>The slot index the frame ink uses for the utility slot.</summary>
        internal const int UtilitySlotIndex = -1;

        /// <summary>The whole hotbar: every slot frame takes the ink, every item icon is stripped.</summary>
        internal static void Apply<T>(
            T[] slotFrames, T[] slotIcons, T utilityFrame, T utilityIcon, Action<T, int> attach, Action<T> strip)
            where T : class
        {
            if (slotFrames != null)
            {
                for (int i = 0; i < slotFrames.Length; i++)
                {
                    if (slotFrames[i] != null)
                        attach(slotFrames[i], i);
                }
            }

            if (slotIcons != null)
            {
                for (int i = 0; i < slotIcons.Length; i++)
                {
                    if (slotIcons[i] != null)
                        strip(slotIcons[i]);
                }
            }

            ApplyUtilitySlot(utilityFrame, utilityIcon, attach, strip);
        }

        /// <summary>The utility slot alone: its frame takes the ink, its item icon is stripped.</summary>
        internal static void ApplyUtilitySlot<T>(T utilityFrame, T utilityIcon, Action<T, int> attach, Action<T> strip)
            where T : class
        {
            if (utilityFrame != null)
                attach(utilityFrame, UtilitySlotIndex);
            if (utilityIcon != null)
                strip(utilityIcon);
        }

        /// <summary>
        /// True for the item artwork in the hotbar, which no recolor pass may paint: not the
        /// known-field pass, not the HUD palette-family walk, not a themed-canvas sweep.
        /// </summary>
        internal static bool IsItemArtwork<T>(T graphic, T[] slotIcons, T utilityIcon) where T : class
        {
            if (graphic == null)
                return false;
            if (ReferenceEquals(graphic, utilityIcon))
                return true;

            if (slotIcons != null)
            {
                for (int i = 0; i < slotIcons.Length; i++)
                {
                    if (ReferenceEquals(graphic, slotIcons[i]))
                        return true;
                }
            }

            return false;
        }
    }
}
