using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// R6-F (#1882): vanilla's helmet condensation sprite is hidden while the visor fog or rain stage draws
    /// (<see cref="VisorCondensationSuppression"/>). On a frame a stage is due to draw, the host's tick, after vanilla's
    /// HUD update and before the frame renders, asks <see cref="VisorCondensationSuppression.PlanDraw"/> and, when the
    /// plan holds, calls <see cref="HideBeforeRender"/>, so the sprite is hidden from the frame a stage first draws. While
    /// a stage drew this frame or the previous one, the prefix on vanilla's HUD update clears
    /// <c>increaseHelmetCondensation</c> before vanilla consumes it, whoever set it (a valve, the look-up rule), so vanilla
    /// takes its fade branch, and the postfix, after vanilla's <c>HelmetCondensationDrops</c>, overwrites that update's
    /// fade step. Both set the alpha of <c>helmetCondensationMaterial.color</c> to 0 through one write, skipped when the
    /// alpha is 0 already. With vanilla as the only other writer of that alpha and the flag cleared every update,
    /// vanilla's fade then finds 0 and writes nothing, so while a stage draws every frame we write once, on its first
    /// frame. Updates hidden without a draw: a plan that does not draw hides exactly its own frame; directly after a
    /// stamp's one-update tail that makes two consecutive hidden updates without a draw, the most there can be, plus one
    /// for each stage reset in between. After such a broken plan nothing is hidden ahead until a stage really draws or
    /// the stages are reset (round reset, session reset, teardown), so that first draw can show with the sprite for its
    /// one frame. Alpha 0 is vanilla's own resting value, so nothing is stored and nothing is restored: once neither
    /// stage is selected the host's tick does nothing here, the prefix and postfix act on one more update (the tail,
    /// after a draw) and then vanilla's own rise brings the sprite back when something asks for it. The write goes
    /// to whatever material the field holds at that moment (another mod may swap it), as vanilla's fade does; no
    /// renderer, GameObject or other material property is touched. Installed by <see cref="VisorFogStage.Install"/>.
    /// Client-local.
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), "Update")]
    internal static class VisorCondensationPatch
    {
        [HarmonyPrefix]
        private static void Prefix(HUDManager __instance, out bool __state)
        {
            __state = VisorCondensationSuppression.ShouldSuppress(Time.frameCount);
            if (__state)
                __instance.increaseHelmetCondensation = VisorCondensationSuppression.Request(true, __instance.increaseHelmetCondensation);
        }

        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance, bool __state)
        {
            if (__state)
                Hide(__instance);
        }

        /// <summary>The host's tick, when <see cref="VisorCondensationSuppression.PlanDraw"/> says so: the sprite to 0 before the frame renders.</summary>
        internal static void HideBeforeRender()
        {
            HUDManager hud = HUDManager.Instance;
            if (hud != null)
                Hide(hud);
        }

        // The one write: the alpha of the material the field holds now to 0, only when it is not 0 already.
        private static void Hide(HUDManager hud)
        {
            Material material = hud.helmetCondensationMaterial;
            if (material == null)
                return;

            Color color = material.color;
            float alpha = VisorCondensationSuppression.SpriteAlpha(true, color.a);
            if (alpha != color.a)
            {
                color.a = alpha;
                material.color = color;
            }
        }
    }
}
