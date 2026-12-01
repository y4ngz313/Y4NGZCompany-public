using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    // #1523 (S2): the vanilla hotbar writers the renderer mirrors. Each postfix runs at priority
    // Last, after vanilla and any other mod has written the slot, and only tells the renderer which
    // writer ran (the drop/place pulse starts there); what is drawn is still read from the live HUD.
    // Signatures checked against the v81 decompile of PlayerControllerB and HUDManager.
    //
    // Deliberately not patched: GrabObject() is a coroutine with no HUD write (the grab fill is
    // SwitchToItemSlot's fillSlotWithItem path, from GrabObjectClientRpc); DiscardHeldObject disables
    // the icon and ends in SetObjectAsNoLongerHeld or PlaceGrabbableObject, both covered;
    // DespawnHeldObject, DropAllHeldItems and HUDManager.SetUtilitySlotKeyText change only what the
    // renderer's per-frame sample reads, so they start no pulse; BeltBagItem writes no hotbar field.

    /// <summary><c>private void SwitchToItemSlot(int slot, GrabbableObject fillSlotWithItem = null)</c>.</summary>
    [HarmonyPatch(typeof(PlayerControllerB), "SwitchToItemSlot", new[] { typeof(int), typeof(GrabbableObject) })]
    internal static class HotbarSwitchToItemSlotPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PlayerControllerB __instance, GrabbableObject fillSlotWithItem)
        {
            // The former VanillaUiThemeHotbarSlotPatch, unchanged: every player, ungated here.
            VanillaUiThemePolish.ApplyHotbarAfterSlotChange();
            if (HotbarRenderer.IsLocalPlayer(__instance))
                HotbarRenderer.NotifyWriter(fillSlotWithItem != null ? HotbarWriter.Grab : HotbarWriter.Switch);
        }
    }

    /// <summary>
    /// <c>public void SetObjectAsNoLongerHeld(bool droppedInElevator, bool droppedInShipRoom,
    /// Vector3 targetFloorPosition, GrabbableObject dropObject, int floorYRot = -1)</c>.
    /// </summary>
    [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.SetObjectAsNoLongerHeld),
        new[] { typeof(bool), typeof(bool), typeof(Vector3), typeof(GrabbableObject), typeof(int) })]
    internal static class HotbarSetObjectAsNoLongerHeldPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PlayerControllerB __instance)
        {
            if (HotbarRenderer.IsLocalPlayer(__instance))
                HotbarRenderer.NotifyWriter(HotbarWriter.Drop);
        }
    }

    /// <summary>
    /// <c>public void PlaceGrabbableObject(Transform parentObject, Vector3 positionOffset,
    /// bool matchRotationOfParent, GrabbableObject placeObject)</c>.
    /// </summary>
    [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.PlaceGrabbableObject),
        new[] { typeof(Transform), typeof(Vector3), typeof(bool), typeof(GrabbableObject) })]
    internal static class HotbarPlaceGrabbableObjectPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PlayerControllerB __instance)
        {
            if (HotbarRenderer.IsLocalPlayer(__instance))
                HotbarRenderer.NotifyWriter(HotbarWriter.Place);
        }
    }

    /// <summary><c>public void DestroyItemInSlot(int itemSlot)</c>.</summary>
    [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.DestroyItemInSlot), new[] { typeof(int) })]
    internal static class HotbarDestroyItemInSlotPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PlayerControllerB __instance)
        {
            if (HotbarRenderer.IsLocalPlayer(__instance))
                HotbarRenderer.NotifyWriter(HotbarWriter.Destroy);
        }
    }

    /// <summary>
    /// <c>private void HUDManager.Start()</c>. Last, so it sees the ownership NativePlayerHudStartPatch
    /// resolved and any slot arrays a slot mod's own Start postfix put in place.
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class HotbarHudStartPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance)
        {
            HotbarRenderer.Ensure(__instance);
        }
    }
}
