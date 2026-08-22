using System.Collections;
using HarmonyLib;
using UnityEngine;

using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
namespace Y4NGZCompany.Contracts._Shared
{
    internal static class StartOfRoundPatches
    {
        [HarmonyPatch(typeof(StartOfRound), "openingDoorsSequence")]
        [HarmonyPostfix]
        static void AfterOpeningDoorsSequence(ref IEnumerator __result)
        {
            __result = WrapWithContractHUD(__result);
        }

        private static IEnumerator WrapWithContractHUD(IEnumerator original)
        {
            while (original.MoveNext())
            {
                yield return original.Current;
            }

            yield return new WaitForSeconds(1.5f);

            var start = StartOfRound.Instance;
            if (start == null || start.inShipPhase || start.shipIsLeaving || !start.shipHasLanded)
                yield break;

            ContractHUDManager.EnsureInstance();
            if (ContractHUDManager.Instance != null)
            {
                ContractHUDManager.Instance.ShowContract();
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        [HarmonyPostfix]
        static void OnShipLeave()
        {
            ShadowRaidContract.RemoveReturnedDrillsFromShip("ship leave");
            // #540: monster targeting deliberately survives the departure so a Blacksite squad
            // left on the moon keeps engaging what is hunting it. MoonEscalationState's deferred
            // teardown resets it once vanilla's end-of-round sweep clears the map.
            if (ContractHUDManager.Instance != null)
            {
                ContractHUDManager.Instance.Hide();
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "ShipLeaveAutomatically")]
        [HarmonyPostfix]
        static void OnShipLeaveAutomatically()
        {
            ShadowRaidContract.RemoveReturnedDrillsFromShip("automatic ship leave");
            // #540: monster targeting deliberately survives the departure so a Blacksite squad
            // left on the moon keeps engaging what is hunting it. MoonEscalationState's deferred
            // teardown resets it once vanilla's end-of-round sweep clears the map.
            if (ContractHUDManager.Instance != null)
            {
                ContractHUDManager.Instance.Hide();
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
        [HarmonyPostfix]
        static void OnSetShipReadyToLand()
        {
            ShadowRaidContract.RemoveReturnedDrillsFromShip("ship ready to land");
            BlacksiteMonsterTargeting.Reset();
            if (ContractHUDManager.Instance != null)
            {
                ContractHUDManager.Instance.Hide(immediate: true);
            }
        }

        [HarmonyPatch(typeof(GameNetworkManager), "Disconnect")]
        [HarmonyPostfix]
        static void OnDisconnect()
        {
            BlacksiteMonsterTargeting.Reset();
            if (ContractHUDManager.Instance != null)
            {
                ContractHUDManager.Instance.Hide(immediate: true);
            }
        }
    }
}
