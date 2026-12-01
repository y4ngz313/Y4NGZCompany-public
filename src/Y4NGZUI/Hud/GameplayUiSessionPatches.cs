using HarmonyLib;
using UnityEngine;

using Y4NGZCompany.Experience.UITheme;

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
    /// uses for the same purpose (LethalCCTV, Ship Systems, Monitor Takeover,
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
        /// already written the field by the time this runs. The publish is unforced: it raises no
        /// visibility event when the gate did not actually change, which is the case for a repeated
        /// <c>HideHUD(true)</c> or for a hide that arrives while the HUD is already gated off for
        /// another reason. That second case still reaches the gameplay HUD host as a change of term
        /// (#1631, <see cref="GameplayUiOverlayChannel"/>), so a death during a competing modal's
        /// fade-out snaps the layers to hidden.</para>
        /// </summary>
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.HideHUD))]
        [HarmonyPostfix]
        private static void PostHideHUD()
        {
            GameplayUiVisibility.PublishCurrentState();
        }

        /// <summary>
        /// #1523: round start. Re-resolves HUD surface ownership on every client as the ship
        /// lands. Vanilla runs this from <c>openingDoorsSequence</c>, which every peer starts
        /// from <c>RoundManager.FinishGeneratingNewLevelClientRpc</c>, so host and clients alike
        /// reach it. Client-local and idempotent: an unchanged answer raises nothing. A moving
        /// helmet rig eases to rest and starts the round from there; one that is off or already
        /// resting is set to rest.
        /// </summary>
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.OnShipLandedMiscEvents))]
        [HarmonyPostfix]
        private static void PostShipLanded()
        {
            HudSurfaceOwnership.Resolve();
            HelmetRig.ResetRound();
        }

        /// <summary>
        /// #1789 (S1): a revive starts the danger overlays fresh. The flash and an arc mid-fade belong to the life
        /// that ended; with the row on, the next tick rebuilds the vignette on the current edge layer and the next
        /// hit the arc. The helmet rig goes back to rest: a moving one eases there, one that is off
        /// (a dead player's) or already resting is set there. The HUD flicker and the insanity HUD dropout start over, and the
        /// death cue stops.
        /// </summary>
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ReviveDeadPlayers))]
        [HarmonyPostfix]
        private static void PostReviveDeadPlayers()
        {
            PlayerDangerHud.DestroyInstance();
            DirectionalDamageHud.DestroyInstance();
            HelmetRig.ResetRound();
            HudFlicker.Clear();
            HudDropout.Reset(publish: true);
            DeathScreenHud.StopCue();
        }

        /// <summary>
        /// Round end: <c>StartOfRound.ShipLeave</c> runs on every client; a moving helmet rig eases
        /// back to rest, one that is off or already resting is set there. The HUD flicker and the insanity HUD dropout
        /// start over. The death cue plays on: the last living player's death sends the ship off at once, within its cue.
        /// </summary>
        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        [HarmonyPostfix]
        private static void PostShipLeave()
        {
            HelmetRig.ResetRound();
            HudFlicker.Clear();
            HudDropout.Reset(publish: true);
        }

        internal static void ResetSessionState()
        {
            // Ordered outward: the surfaces first, then the coordination they read, so no surface
            // is ever published to while it still holds state from the session being left.
            TryReset("notification queue", NotificationRenderer.ResetForSession);
            TryReset("clock chrome", ClockRenderer.ResetForSession);
            TryReset("compass visibility", CompassCoverage.ResetForSession);
            TryReset("reticle", CombatReticlePlayerPatch.Reset);
            TryReset("prompt overlay", Y4ngzPromptOverlay.ResetForSession);
            TryReset("hud motion", GameplayHudMotion.ResetForSession);
            // The hit dip and its sound end, with HUD opacity back on the setting, before the hide holds hand back what they saved.
            TryReset("hud hit flicker", HudHitFlicker.Clear);
            TryReset("hud flicker", HudFlicker.Clear);
            // The insanity HUD dropout ends with its hold, gate term, factor and silence; the gate's own reset below publishes.
            TryReset("hud dropout", () => HudDropout.Reset(publish: false));
            // #1631 (SB1): the [Hide HUD] rows' holds. Before the gate's reset, whose forced publish then
            // describes the window closed; a terminal left by disconnecting never raised QuitTerminal.
            TryReset("hud hide holds", HudHideHolds.ResetForSession);
            // #1631 (SB1): the visor rows give back what they hid; destroyed parts get no write.
            TryReset("visor rows", VisorDriver.ResetForSession);
            // #1789 (S1): the danger overlays hang off the host's edge layer; the next lobby rebuilds them on its own.
            TryReset("danger vignette", PlayerDangerHud.DestroyInstance);
            TryReset("danger arc", DirectionalDamageHud.DestroyInstance);
            // #1789 (W5-A, W5-F): the visor post-process stages reset (the visor fog's simulation among them), its
            // CustomPass lease goes back and its volume is disabled.
            TryReset("visor postfx", VisorPostFxHost.ResetForSession);
            TryReset("helmet audio", HelmetAudio.ResetForSession);
            // The helmet rig rests, gives the visor back vanilla's pose and turns off.
            TryReset("helmet rig", HelmetRig.ResetForSession);
            // #1523 G3d: a load cut short by the disconnect leaves no cover and nothing armed.
            TryReset("loading cover", LoadingScreenHud.Reset);
            TryReset("pick-up rows", PickupRowsHud.ResetForSession);

            // The terminal signal is an input to the visibility gate, so it has to be false before
            // the gate's own reset republishes — but not before the surfaces above, because
            // clearing it synchronously drives SetTerminalInUse and a forced publish straight back
            // out to them. Disconnecting with the terminal open never raises QuitTerminal, and
            // TerminalUseSignal.Set is idempotent, so a latched flag would make the next lobby's
            // BeginUsingTerminal publish nothing at all.
            TryReset("terminal signal", Y4NGZCore.Modules.Hud.TerminalUseSignal.Reset);
            // #1560 (U2): the same for the turret console's focus. A console destroyed with the session never publishes
            // its exit, and a latched flag would keep the HUD dimmed into the next lobby and swallow the next focus edge.
            TryReset("turret signal", Y4NGZCore.Modules.Hud.TurretFocusSignal.Reset);

            // Last: the gate itself, so the final publish of the session describes fully reset
            // surfaces.
            TryReset("visibility gate", GameplayUiVisibility.ResetForSession);
            TryReset("desk and loot surfaces", DeskSaleSurfaces.ResetRound);
            TryReset("death screen and cue", DeathScreenHud.Reset);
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
