using HarmonyLib;

using Y4NGZCompany.Facility.Lockdown;
namespace Y4NGZCompany.Contracts.ContainmentBreach
{
    [HarmonyPatch(typeof(EntranceTeleport), "TeleportPlayer")]
    internal static class ContainmentExitBlockPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(EntranceTeleport __instance)
        {
            return !LockdownGates.Active;
        }
    }

    // The main-entrance leaf stays shut behind a closed lockdown gate. Fire exits have no
    // animated leaf, and vanilla's network receivers are deliberately left unpatched.
    [HarmonyPatch(typeof(EntranceTeleport), nameof(EntranceTeleport.StartOpeningEntrance))]
    internal static class ContainmentEntranceOpenBlockPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(EntranceTeleport __instance)
        {
            return __instance == null
                || ContainmentEntranceLeafLatch.AllowOpen(__instance.entranceId, LockdownGates.Active);
        }
    }
}
