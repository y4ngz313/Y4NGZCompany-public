using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S3): HUDAnimator's SmallHit, CriticalHit and HealFromCritical (HUDManager.UpdateHealthUI,
    /// HUDManager.cs:1025, 1039, 1050), forwarded to the Vitals prefab as vanilla sets them. UpdateHealthUI
    /// is the HUD's own health writer, called for the local player only; the trigger itself is unchanged.
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.UpdateHealthUI))]
    internal static class VitalsHealthCuePatch
    {
        /// <summary>True once the transpiler has replaced a trigger call in <c>UpdateHealthUI</c>: the cues, CriticalHit among them, then reach the HUD.</summary>
        internal static bool CueHookApplied { get; private set; }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            IEnumerable<CodeInstruction> code =
                VitalsTriggerHook.Replace(instructions, typeof(VitalsHealthCuePatch), "HUDManager.UpdateHealthUI", out bool replaced);
            CueHookApplied = replaced;
            return code;
        }

        private static void SetTrigger(Animator animator, string name)
        {
            animator.SetTrigger(name);
            if (string.Equals(name, "SmallHit", StringComparison.Ordinal))
                NativePlayerHudController.ForwardVanillaCue(HudMotionCue.SmallHit);
            else if (string.Equals(name, "CriticalHit", StringComparison.Ordinal))
                NativePlayerHudController.ForwardVanillaCue(HudMotionCue.CriticalHit);
            else if (string.Equals(name, "HealFromCritical", StringComparison.Ordinal))
                NativePlayerHudController.ForwardVanillaCue(HudMotionCue.HealFromCritical);
        }
    }

    /// <summary>
    /// #1523 (S3): the slot frame's GetItem (PlayerControllerB.SwitchToItemSlot, PlayerControllerB.cs:1935),
    /// set only for the owner when an item fills a slot, forwarded to the Vitals prefab's weight bump. The
    /// pocket-animation triggers in the same method pass through untouched.
    /// </summary>
    [HarmonyPatch(typeof(PlayerControllerB), "SwitchToItemSlot")]
    internal static class VitalsGetItemCuePatch
    {
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
            VitalsTriggerHook.Replace(instructions, typeof(VitalsGetItemCuePatch), "PlayerControllerB.SwitchToItemSlot", out _);

        private static void SetTrigger(Animator animator, string name)
        {
            animator.SetTrigger(name);
            if (string.Equals(name, "GetItem", StringComparison.Ordinal))
                NativePlayerHudController.ForwardVanillaCue(HudMotionCue.GetItem);
        }
    }

    /// <summary>
    /// Swaps each <c>Animator.SetTrigger(string)</c> call for the patch's static <c>SetTrigger(Animator, string)</c>,
    /// which takes the same stack. A method without one is left as it is, with one warning, so a game update
    /// costs the prefab its cues and nothing else.
    /// </summary>
    internal static class VitalsTriggerHook
    {
        private static readonly MethodInfo AnimatorSetTrigger =
            AccessTools.Method(typeof(Animator), nameof(Animator.SetTrigger), new[] { typeof(string) });

        internal static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions, Type patch, string target, out bool found)
        {
            MethodInfo hook = AccessTools.Method(patch, "SetTrigger", new[] { typeof(Animator), typeof(string) });
            var code = new List<CodeInstruction>(instructions);
            found = false;
            foreach (CodeInstruction instruction in code)
            {
                if (!instruction.Calls(AnimatorSetTrigger))
                    continue;
                // Labels and exception blocks stay on the instruction.
                instruction.opcode = OpCodes.Call;
                instruction.operand = hook;
                found = true;
            }

            if (!found)
                UiPlugin.Log?.LogWarning($"Y4NGZ vitals: {target} sets no Animator trigger; the Vitals prefab misses its cues.");
            return code;
        }
    }
}
