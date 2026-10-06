using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    [HarmonyPatch(typeof(Terminal), "BeginUsingTerminal")]
    internal static class BeginUsingTerminalPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Terminal __instance)
        {
            try
            {
                Y4NGZCore.Modules.Hud.TerminalUseSignal.Set(true);
                if (!TerminalBootstrap.CustomPresentationEnabled)
                {
                    TerminalSession.ClearFor(__instance);
                    return;
                }

                if (__instance != null)
                    __instance.StartCoroutine(OpenNextFrame(__instance));
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Terminal] BeginUsingTerminal patch failed: {e.Message}");
            }
        }

        private static IEnumerator OpenNextFrame(Terminal terminal)
        {
            yield return new WaitForSeconds(0.15f);
            if (terminal != null && terminal.terminalInUse)
                TerminalSession.Open(terminal);
        }
    }

    [HarmonyPatch(typeof(Terminal), "QuitTerminal")]
    internal static class QuitTerminalPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Terminal __instance)
        {
            Y4NGZCore.Modules.Hud.TerminalUseSignal.Set(false);
            TerminalSession.ClearFor(__instance);
        }
    }

    [HarmonyPatch(typeof(Terminal), "Update")]
    internal static class TerminalUpdatePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Terminal __instance)
        {
            if (TerminalSession.IsActiveFor(__instance))
                TerminalSession.Active.HandleFrameInput();
        }
    }

    [HarmonyPatch(typeof(Terminal), "OnSubmit")]
    internal static class TerminalSubmitPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Terminal __instance)
        {
            if (!TerminalSession.IsActiveFor(__instance))
                return true;

            TerminalSession.Active.HandleEnter();
            return false;
        }
    }

    [HarmonyPatch(typeof(Terminal), "TextChanged")]
    internal static class TerminalTextChangedPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Terminal __instance)
        {
            if (!TerminalSession.IsActiveFor(__instance))
                return true;

            if (TerminalSession.Active.IsRendering)
                return false;

            TerminalSession.Active.RestoreText();
            return false;
        }
    }
}
