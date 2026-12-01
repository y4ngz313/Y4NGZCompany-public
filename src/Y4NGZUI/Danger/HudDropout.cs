using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// The insanity HUD dropout's game side (<c>[Theme] Insanity HUD Dropout</c>, <see cref="HudDropoutSettings"/>): reads
    /// the game into a <see cref="HudDropoutInput"/> once a frame (<see cref="Step"/>, first in HUD opacity's tick) and
    /// hands it to <see cref="HudDropoutEffects"/>, which steps <see cref="HudDropoutModel"/> and applies it: the lead-in on
    /// the stock route through HUD opacity's dropout factor, on the Immersive frame through <see cref="HudFlicker"/>
    /// (<see cref="LeadInFrame"/>), then the HUD gone under its own hold, gate term and silenced cues
    /// (<see cref="HudDropoutCues"/>). Its hooks end it on the local player's death and start it over on a revive, at the
    /// ship's leaving, on a session reset and at the plugin's teardown; the per-frame inputs back each up. With the toggle
    /// off and nothing running a frame costs a few compares. Client-local presentation: it reads the local player and
    /// sends nothing.
    /// </summary>
    internal static class HudDropout
    {
        private static readonly HudDropoutEffects Effects =
            new HudDropoutEffects(new HudDropoutModel(HudFlicker.NewSeed()), new Game());
        // The toggle was off with nothing running at the last step; the next step with it on starts the model over.
        private static bool _skipped;

        /// <summary>The lead-in runs on the Immersive frame: <see cref="HudFlicker"/> runs it.</summary>
        internal static bool LeadInFrame => Effects.Model.LeadInFrame;

        /// <summary>One frame, first in HUD opacity's tick.</summary>
        internal static void Step()
        {
            if (!HudDropoutSettings.On && Effects.Model.Phase == HudDropoutPhase.Idle && Effects.Idle)
            {
                _skipped = true;
                if (Effects.Hold.Pending)
                    Effects.Hold.Pump();
                return;
            }

            HUDManager hud = HUDManager.Instance;
            if (_skipped)
            {
                _skipped = false;
                Effects.Reset(HudFlicker.NewSeed(), hud, publish: true);
            }

            PlayerControllerB local = HudManualHideKey.LocalPlayer();
            bool hasLocal = local != null;
            StartOfRound round = StartOfRound.Instance;
            TimeOfDay time = TimeOfDay.Instance;
            var input = new HudDropoutInput
            {
                Enabled = HudDropoutSettings.On,
                HasLocal = hasLocal && hud != null,
                Alive = hasLocal && !local.isPlayerDead,
                Controlled = hasLocal && local.isPlayerControlled,
                RoundLive = round != null && time != null
                    && HudDropoutModel.RoundLive(round.inShipPhase, round.shipIsLeaving, time.currentDayTimeStarted),
                OtherTermHides = GameplayUiVisibility.OtherTermHides,
                FrameRoute = HudFlicker.Drives,
                Theme = HudThemePackages.Active?.Theme ?? HudTheme.Vanilla,
                Share = hasLocal ? InsanityMeterReader.Share(local) : 0f,
            };
            Effects.Step(Time.unscaledTime, input, hud);
        }

        /// <summary>The local player died: a running dropout ends at once, everything back.</summary>
        internal static void End() => Effects.End(HUDManager.Instance, publish: true);

        /// <summary>
        /// A revive, the ship's leaving or a session reset: a running dropout ends and the next one is a normal one, each
        /// trigger armed once the share is below its re-arm level. <paramref name="publish"/> false where something else
        /// publishes the gate this frame.
        /// </summary>
        internal static void Reset(bool publish) => Effects.Reset(HudFlicker.NewSeed(), HUDManager.Instance, publish);

        /// <summary>The plugin's teardown: ends without a publish and removes the hold's free added groups.</summary>
        internal static void Teardown()
        {
            Effects.Teardown(HUDManager.Instance);
            _skipped = false;
        }

        private sealed class Game : IHudDropoutHud
        {
            public void TurnHoldOn(HudManualHideHold hold)
            {
                if (HUDManager.Instance != null)
                    HudHideHolds.TurnOn(hold, 0f);
            }

            public void ReassertHold(HudManualHideHold hold) => hold.Reassert(HudHideHolds.QuotaGroup(), 0f);

            public void SetGate(bool active, bool publish) => GameplayUiVisibility.SetInsanityDropout(active, publish);

            public void Silence() => HudDropoutAudioPatch.Silence(HUDManager.Instance);
        }
    }
}
