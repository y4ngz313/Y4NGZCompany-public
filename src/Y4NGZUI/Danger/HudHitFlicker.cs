using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// The HUD's flicker when the local player is hit, under every theme: one flat dip that shows exactly while one of the
    /// three hit sounds is heard (<see cref="HudHitDip"/>, the sound picked at random per hit and played on the HUD sound
    /// driver, <see cref="HudThemeAudio"/>), so it starts with the sound's first heard sample and ends with its last. Each
    /// frame it goes one of two places (<see cref="HudFlicker.Drives"/>, <see cref="Route"/>), and every surface takes it
    /// exactly once, a hand-over in the middle of a dip moving the whole of it at once.
    /// <para>While the Immersive frame draws, every frame surface takes the dip's display brightness
    /// (<see cref="LowestFor"/>) at the same time through the flicker model (<see cref="HudFlicker"/>,
    /// <see cref="ModelBrightness"/>), and HUD opacity's dip stays 1.</para>
    /// <para>Otherwise the dip is 1 - <see cref="Depth"/> of HUD opacity's multiplier (<see cref="HudOpacity.SetDip"/>), the
    /// one seam every always-on layer takes exactly once: the seven stock elements' targets together with their groups'
    /// displayed alpha, so vanilla's per-frame lerp runs between values that both carry it; the Y4NGZUI layers that write
    /// or mirror an alpha with it; and what a Hide HUD, idle or takeover hold saved for any of them. Pop-ups, scan markers,
    /// the reticle, the danger overlays and the visor keep their alpha.</para>
    /// <para>Each hit the flicker takes wakes the idle-faded HUD (<see cref="HudIdleFade.Ping"/> on every element the idle
    /// fade covers but the chat, which wakes for messages only), and the idle fade puts it back to rest on its own timer.
    /// A hit that finds one of those elements resting starts the sound and the dip once every one shows at least
    /// <see cref="WakeShare"/> of its alpha, or <see cref="MaxWakeSeconds"/> after the hit, so the dip lands on a HUD that
    /// is showing rather than inside the wake's fade-in.</para>
    /// <para>A dip ends with its sound and is cleared, the hit sound stopped, on death, once the HUD hides, once helmet
    /// immersion is off, at the session reset and at HUD opacity's teardown, each time with m back on the setting exactly.
    /// None starts while the HUD is hidden, and its one caller starts it only while helmet immersion is on. Unscaled time;
    /// idle, the tick is one test; nothing allocates.</para>
    /// </summary>
    internal static partial class HudHitFlicker
    {
        private static readonly HudHitDip Dip = new HudHitDip();

        // The dip HUD opacity last took from this flicker, and the display brightness the flicker model takes now.
        private static float _appliedDip = HudOpacity.Max;
        private static float _modelBrightness = 1f;

        /// <summary>The display brightness (0..1) the Immersive frame's surfaces show through the flicker model now; 1 while no dip shows or the stock HUD takes the dip.</summary>
        internal static float ModelBrightness => _modelBrightness;

        /// <summary>The hit sound the last hit that started or woke the flicker picked.</summary>
        internal static HudSound Sound => Dip.Sound;

        /// <summary>The strength01 of the running or waiting dip.</summary>
        internal static float Strength => Dip.Strength;

        /// <summary>
        /// A jolting local hit of <paramref name="strength01"/> (0..1, from <see cref="LocalHitFeedback"/>), with
        /// <paramref name="accepted"/> the kick gap's answer: <see cref="HudHitDip.Hit"/> with this frame's route, the HUD's
        /// visibility and whether it shows, after waking the idle-faded HUD for a hit the flicker takes. State only; HUD
        /// opacity's next tick routes the dip.
        /// </summary>
        internal static HudHitStart Trigger(float strength01, bool accepted)
        {
            HUDManager hud = HUDManager.Instance;
            bool shown = hud != null && GameplayUiVisibility.IsVisible;
            bool drives = HudFlicker.Drives;
            if (shown && HudHitDip.Takes(accepted, drives))
            {
                HudIdleFade.Ping(hud.Inventory);
                HudIdleFade.Ping(hud.PlayerInfo);
                HudIdleFade.Ping(hud.Clock);
                HudIdleFade.Ping(hud.Compass);
                HudIdleFade.Ping(hud.Tooltips);
            }

            return Dip.Hit(HudThemeAudio.Out, Time.unscaledTime, strength01, accepted, drives, shown, shown && Showing(hud),
                UnityEngine.Random.value);
        }

        /// <summary>
        /// One frame, from HUD opacity's tick: returns at once while no dip runs and its outputs rest (<see cref="Settled"/>);
        /// otherwise steps it on the hit voice (and the wake) and routes it (HUD opacity's dip, or
        /// <see cref="ModelBrightness"/>, by whether the frame draws now), or clears it on death, outside a lobby, once the
        /// HUD hides or once helmet immersion is off.
        /// </summary>
        internal static void Step()
        {
            if (Settled(Dip.Running, _appliedDip, _modelBrightness))
                return;

            long cost = VisorFrameCost.Begin();
            Advance();
            VisorFrameCost.End(VisorFrameCost.Flicker, cost);
        }

        private static void Advance()
        {
            HUDManager hud = HUDManager.Instance;
            PlayerControllerB local = HudManualHideKey.LocalPlayer();
            if (hud == null || local == null || local.isPlayerDead || !GameplayUiVisibility.IsVisible || !HelmetSettings.Immersion)
            {
                Clear();
                return;
            }

            Dip.Step(HudThemeAudio.Out, Time.unscaledTime, Dip.Waking && Showing(hud));
            Route(HudFlicker.Drives, Dip.Factor, Dip.Brightness, out float opacityDip, out _modelBrightness);
            if (opacityDip != _appliedDip)
            {
                _appliedDip = opacityDip;
                HudOpacity.SetDip(opacityDip, hud);
            }
        }

        // Every element a hit wakes shows at least WakeShare of what vanilla asks for: its idle weight is that low.
        private static bool Showing(HUDManager hud) =>
            HudIdleFade.Effective(hud.Inventory, 1f) >= WakeShare
            && HudIdleFade.Effective(hud.PlayerInfo, 1f) >= WakeShare
            && HudIdleFade.Effective(hud.Clock, 1f) >= WakeShare
            && HudIdleFade.Effective(hud.Compass, 1f) >= WakeShare
            && HudIdleFade.Effective(hud.Tooltips, 1f) >= WakeShare;

        /// <summary>
        /// Ends the flicker at once: the hit sound stops, HUD opacity's m goes back on the setting exactly and the model's
        /// brightness back to 1. The session reset and HUD opacity's teardown call it.
        /// </summary>
        internal static void Clear()
        {
            Dip.Clear(HudThemeAudio.Out);
            _modelBrightness = 1f;
            if (_appliedDip == HudOpacity.Max)
                return;

            _appliedDip = HudOpacity.Max;
            HudOpacity.SetDip(HudOpacity.Max, HUDManager.Instance);
        }
    }
}
