using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// G1. Y4NGZUI hooked no session boundary at all: the reticle reset on
    /// <c>StartOfRound.EndOfGame</c> and nothing else did anything. Leaving a lobby — quit to
    /// menu, host disconnect, kicked — never raises EndOfGame, so every piece of session state in
    /// this assembly survived into the next lobby: the reticle's cached target and weapon, the
    /// prompt stack's persistent prompts and producer blocks registered by objects that no longer
    /// exist, the shared HUD offset, and the visibility gate's cached scene handle and terminal
    /// flag (a terminal that is never closed because it was destroyed mid-session leaves the whole
    /// gameplay HUD switched off in the next round).
    ///
    /// <para><c>GameNetworkManager.Disconnect</c> is the boundary every other plugin in this repo
    /// uses for the same purpose (LethalCCTV, Ship Systems, Monitor Takeover, Terminal Upgrades,
    /// BloodFX and Contracted all postfix it), so this follows that pattern rather than inventing
    /// a second one. It is a postfix: the reset must run after vanilla has finished tearing the
    /// session down, and it must never be able to prevent that teardown.</para>
    ///
    /// <para>It also owns the other vanilla-lifecycle edge the gameplay UI has to observe rather
    /// than poll: <c>HUDManager.HideHUD</c>. Both are "vanilla just changed something the shared
    /// gate depends on, tell the gate", which is why they live together.</para>
    /// </summary>
    [HarmonyPatch]
    internal static class GameplayUiSessionPatches
    {
        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.Disconnect))]
        [HarmonyPostfix]
        private static void PostDisconnect()
        {
            ResetSessionState();
        }

        /// <summary>
        /// E1. <c>GameplayUiVisibility</c> reads <c>hudHidden</c>, but every consumer that follows
        /// <c>VisibilityChanged</c> rather than polling <c>IsVisible</c> — <c>GameplayHudHost</c>
        /// is event-only, so the whole native HUD layer is one of them — only learns about a flip
        /// when something publishes. Nothing did: vanilla's <c>HideHUD</c> is not a state anyone
        /// else observes. So the native layer stayed lit through the ship-leaving/death sequence,
        /// and a publish that happened to land while hidden left those consumers switched off
        /// until the next unrelated publish.
        ///
        /// <para>One postfix covers both directions, because <c>HideHUD</c> takes the bool and has
        /// already written the field by the time this runs. The publish is unforced: it is a no-op
        /// when the gate did not actually change, which is the case for a repeated
        /// <c>HideHUD(true)</c> or for a hide that arrives while the HUD is already gated off for
        /// another reason.</para>
        /// </summary>
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.HideHUD))]
        [HarmonyPostfix]
        private static void PostHideHUD()
        {
            GameplayUiVisibility.PublishCurrentState();
        }

        internal static void ResetSessionState()
        {
            // Ordered outward: the surfaces first, then the coordination they read, so no surface
            // is ever published to while it still holds state from the session being left.
            TryReset("reticle", CombatReticlePlayerPatch.Reset);
            TryReset("prompt overlay", Y4ngzPromptOverlay.ResetForSession);
            TryReset("hud motion", GameplayHudMotion.ResetForSession);

            // The terminal signal is an input to the visibility gate, so it has to be false before
            // the gate's own reset republishes — but not before the surfaces above, because
            // clearing it synchronously drives SetTerminalInUse and a forced publish straight back
            // out to them. Disconnecting with the terminal open never raises QuitTerminal, and
            // TerminalUseSignal.Set is idempotent, so a latched flag would make the next lobby's
            // BeginUsingTerminal publish nothing at all.
            TryReset("terminal signal", Y4NGZCore.Modules.Hud.TerminalUseSignal.Reset);

            // Last: the gate itself, so the final publish of the session describes fully reset
            // surfaces.
            TryReset("visibility gate", GameplayUiVisibility.ResetForSession);
        }

        /// <summary>
        /// One failing surface must not leave the rest of the UI holding dead session state; a
        /// disconnect is exactly the moment a half-destroyed object is likely to throw.
        /// </summary>
        private static void TryReset(string what, System.Action reset)
        {
            try
            {
                reset();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Y4NGZUI] Session reset of the {what} failed: {e}");
            }
        }
    }
}
