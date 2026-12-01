using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S3, G2): the Hotbar prefab's row state, replayed whole on every refresh so a fresh
    /// attachment gets every value at once; each setter skips an unchanged value. Only unlocked slots
    /// show: <see cref="HotbarSlotCounts"/> takes Y4NGZUpgrades' count when it reports one (clamped to
    /// vanilla's live frame count, which Deeper Pockets extends) and every frame otherwise, the view
    /// activates exactly those, and no slot at or past them is given an icon or a selection. A slot's
    /// icon is the stock sprite while vanilla shows it, and slot 50 (the utility slot) selects no row
    /// slot. Engine-free apart from <see cref="Sprite"/>, so HudCoreCompatibilityRegression drives it
    /// against the real Core attachment.
    /// </summary>
    internal static class HotbarPrefabRow
    {
        /// <param name="upgradesUnlocked">Y4NGZUpgrades' unlocked count; null when it is absent or unresolved.</param>
        internal static void Replay(IHudHotbarView view, HotbarViewModel<Sprite> vm, int? upgradesUnlocked)
        {
            HotbarSlotCounts.Resolve(vm.SlotCount, upgradesUnlocked, out _, out int unlocked);
            view.SetSlotCount(unlocked);

            int drawn = Math.Min(unlocked, HudPrefabContract.HotbarPath.SlotCount);
            for (int i = 0; i < drawn; i++)
            {
                HotbarSlotView<Sprite> slot = vm.GetSlot(i);
                view.SetSlot(i, slot.Sprite, slot.Selected);
            }

            view.SetHandsFull(vm.HandsFullShown);
        }
    }
}
