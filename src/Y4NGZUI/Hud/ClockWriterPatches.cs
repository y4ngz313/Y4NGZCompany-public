using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523: the quota visibility writes live inside these coroutines, after their waits. Patching
    /// the iterator factory or observing SetClockVisible would miss the actual landing/round-end edge.
    /// A coroutine that is missing or sets no Animator bool is left as it is, with one warning, and
    /// <see cref="Installed"/> stays false; <see cref="ClockRenderer"/> then polls the bool instead.
    /// </summary>
    [HarmonyPatch]
    internal static class ClockQuotaVisibleWriterPatch
    {
        // openingDoorsSequence and EndOfGame's MoveNext.
        private const int WriterCount = 2;
        private static readonly HashSet<MethodBase> Hooked = new HashSet<MethodBase>();
        private static readonly HashSet<MethodBase> Warned = new HashSet<MethodBase>();

        /// <summary>True once both quota visibility writers are hooked.</summary>
        internal static bool Installed => Hooked.Count == WriterCount;

        /// <summary>Forgets every hook after a failed install, so the consumer polls.</summary>
        internal static void NotInstalled() => Hooked.Clear();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo opening = AccessTools.Method(typeof(StartOfRound), "openingDoorsSequence");
            MethodInfo ending = AccessTools.Method(typeof(StartOfRound), "EndOfGame");
            MethodInfo openingStep = opening != null ? AccessTools.EnumeratorMoveNext(opening) : null;
            MethodInfo endingStep = ending != null ? AccessTools.EnumeratorMoveNext(ending) : null;
            if (openingStep == null || endingStep == null)
                UiPlugin.Log?.LogWarning("Y4NGZ HUD: a quota visibility writer is missing from StartOfRound; "
                    + "the Clock prefab reads quotaAnimator's visible bool each frame instead.");
            if (openingStep != null)
                yield return openingStep;
            if (endingStep != null)
                yield return endingStep;
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            MethodInfo writer = AccessTools.Method(typeof(Animator), nameof(Animator.SetBool),
                new[] { typeof(string), typeof(bool) });
            MethodInfo capture = AccessTools.Method(typeof(ClockQuotaVisibleWriterPatch), nameof(SetBool));
            var code = new List<CodeInstruction>(instructions);
            bool found = false;
            foreach (CodeInstruction instruction in code)
            {
                if (!instruction.Calls(writer))
                    continue;
                // Mutated in place, so the call's labels and exception blocks stay.
                instruction.opcode = OpCodes.Call;
                instruction.operand = capture;
                found = true;
            }

            if (found)
            {
                Hooked.Add(__originalMethod);
            }
            else
            {
                Hooked.Remove(__originalMethod);
                if (Warned.Add(__originalMethod))
                    UiPlugin.Log?.LogWarning($"Y4NGZ HUD: {__originalMethod} sets no Animator bool; "
                        + "the Clock prefab reads quotaAnimator's visible bool each frame instead.");
            }
            // Unchanged unless a call was found.
            return code;
        }

        private static void SetBool(Animator animator, string name, bool value)
        {
            animator.SetBool(name, value);
            HUDManager hud = HUDManager.Instance;
            if (hud != null && animator == hud.quotaAnimator && name == "visible")
            {
                ClockRenderer.OnQuotaVisibleSet(hud, value);
                // #1631 (SB1): the clock intro (StartOfRound.cs:2914) ends a landing hold in this same call.
                HudHideHolds.OnQuotaVisibleSet(value);
            }
        }
    }
}
