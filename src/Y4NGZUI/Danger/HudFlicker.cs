using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>A frame surface whose alpha takes a <see cref="HudFlicker"/> multiplier; it writes its alpha again when that changes.</summary>
    internal interface IHudFlickerMember
    {
        HudFlickerSurface FlickerSurface { get; }

        /// <summary>True while the surface has objects and its alpha is above 0, before the flicker: a flutter may land on it. A change is told through <see cref="HudFlicker.PresenceChanged"/>.</summary>
        bool FlickerShows { get; }

        void ReapplyFlicker();
    }

    /// <summary>
    /// The HUD flicker's one driver, both routes, all through <see cref="Y4NGZUI.HudFlickerModel"/>. On the Immersive
    /// frame, for every surface the frame draws: the hit's dip while its sound is heard
    /// (<see cref="HudHitFlicker.ModelBrightness"/>), the flutter of the light, the insanity bursts and their sounds,
    /// the stock fear screen effect's loop and its dips and the
    /// insanity HUD dropout's lead-in (<see cref="HudDropout.LeadInFrame"/>). <see cref="Step"/> runs once a frame from HUD
    /// opacity's tick, right after the hit flicker's step, and asks the model for one multiplier per
    /// <see cref="HudFlickerSurface"/>. Each member (<see cref="Join"/>) takes its surface's multiplier in its own alpha
    /// write, once, and writes again when it changes. The surfaces whose member shows
    /// (<see cref="IHudFlickerMember.FlickerShows"/>) are the ones a flutter may dip: the mask is worked out again, once, in
    /// the next step after a member joins, leaves or tells it showing changed. While the frame does not draw
    /// (<see cref="Drives"/>) the stock HUD takes the hit dip through HUD opacity, the flutter and the insanity flicker do not
    /// exist, and the fear loop's dip is the model's stock factor, handed to HUD opacity (<see cref="HudOpacity.SetFlicker"/>)
    /// while helmet immersion is on. The sounds play on <see cref="HudThemeAudio.Out"/>'s fear and burst voices, and every dip
    /// follows where they are heard. It is cleared, both voices stopped, every multiplier and the factor back at 1 and a new
    /// seed, on death, once the HUD hides, when the round stops being live, when the route or the theme changes, on a
    /// revive, at a round's end, at the session reset and at HUD opacity's teardown. Client-local presentation: nothing
    /// replicates. Idle, the step reads the player, the HUD's visibility, the theme, the round and the fear filter and the
    /// model returns at once; nothing allocates.
    /// </summary>
    internal static class HudFlicker
    {
        private static uint _seeds;
        private static readonly HudFlickerModel Model = new HudFlickerModel(NewSeed(), HudThemeAudio.Out);
        private static readonly List<IHudFlickerMember> Members = new List<IHudFlickerMember>(16);
        // The flicker factor HUD opacity holds now.
        private static float _appliedFactor = HudOpacity.Max;
        // The surfaces with a member that shows (a bit each), and whether a member joined, left or changed since it was read.
        private static int _showing;
        private static bool _showingStale = true;
        private static bool _faultLogged;

        /// <summary>True while the Immersive frame draws its surfaces on the glass.</summary>
        internal static bool Drives => ImmersiveFrame.Draws && ImmersiveFrame.Plane != null;

        /// <summary>The multiplier <paramref name="surface"/> takes now, in (0, 1]; 1 for <see cref="HudFlickerSurface.None"/>.</summary>
        internal static float Multiplier(HudFlickerSurface surface) => Model.Multiplier(surface);

        internal static void Join(IHudFlickerMember member)
        {
            Members.Add(member);
            _showingStale = true;
        }

        internal static void Leave(IHudFlickerMember member)
        {
            Members.Remove(member);
            _showingStale = true;
        }

        /// <summary>A member's <see cref="IHudFlickerMember.FlickerShows"/> changed.</summary>
        internal static void PresenceChanged() => _showingStale = true;

        /// <summary>
        /// One frame: the player, the HUD, the theme, the round and the fear filter's weight, and on the frame route the
        /// hit's brightness, the flutter and the insanity flicker, or on the stock route helmet immersion, into the model;
        /// each member whose surface's multiplier changed writes its alpha again, and HUD opacity takes the stock factor when
        /// it changed. The model ends everything while the player is dead or absent or the HUD is hidden.
        /// </summary>
        internal static void Step()
        {
            long cost = VisorFrameCost.Begin();
            PlayerControllerB local = HudManualHideKey.LocalPlayer();
            StartOfRound round = StartOfRound.Instance;
            TimeOfDay time = TimeOfDay.Instance;
            var input = new HudFlickerInput
            {
                Alive = local != null && !local.isPlayerDead,
                HudShown = GameplayUiVisibility.IsVisible,
                FrameRoute = Drives,
                Theme = HudThemePackages.Active?.Theme ?? HudTheme.Vanilla,
                RoundLive = round != null && time != null
                    && HudDropoutModel.RoundLive(round.inShipPhase, round.shipIsLeaving, time.currentDayTimeStarted),
                FearWeight = FearWeight(),
            };
            if (input.Alive && input.HudShown)
            {
                if (input.FrameRoute)
                {
                    RefreshShowing();
                    input.Insanity = InsanityMeterReader.Share(local);
                    input.Light = ImmersiveFrameSettings.Light;
                    input.HitBrightness = HudHitFlicker.ModelBrightness;
                    input.Showing = _showing;
                    input.LeadIn = HudDropout.LeadInFrame;
                }
                else
                {
                    input.Immersion = HudFlickerSwitches.StockFear;
                }
            }

            Model.Step(Time.unscaledTime, input);
            int changed = Model.Changed;
            if (changed != 0)
                Reapply(changed);
            ApplyFactor(Model.StockFactor);
            VisorFrameCost.End(VisorFrameCost.Flicker, cost);
        }

        /// <summary>Ends every dip at once, both flicker voices stopped, every member back on its source alpha and HUD opacity's flicker factor at 1, and starts the model over from a new seed.</summary>
        internal static void Clear()
        {
            int changed = Model.Reset(NewSeed());
            if (changed != 0)
                Reapply(changed);
            ApplyFactor(Model.StockFactor);
        }

        // The surfaces with a member that shows, worked out again after a member joined, left or changed.
        private static void RefreshShowing()
        {
            if (!_showingStale)
                return;

            _showing = 0;
            for (int i = 0; i < Members.Count; i++)
            {
                if (Members[i].FlickerShows)
                    _showing |= HudFlickerModel.Bit(Members[i].FlickerSurface);
            }

            _showingStale = false;
        }

        // HUD opacity takes the stock factor when it is not the one it holds.
        private static void ApplyFactor(float factor)
        {
            if (factor == _appliedFactor)
                return;

            _appliedFactor = factor;
            HudOpacity.SetFlicker(factor, HUDManager.Instance);
        }

        // The weight of vanilla's fear screen filter, 0 without a HUD or the filter. HUDManager.SetScreenFilters (every
        // HUDManager.Update) lerps insanityScreenFilter.weight toward StartOfRound.fearLevel at 5 a second while the level
        // is above 0.4 and toward 0 at 2 a second below it, so the weight is the effect as the player sees it.
        private static float FearWeight()
        {
            HUDManager hud = HUDManager.Instance;
            Volume filter = hud != null ? hud.insanityScreenFilter : null;
            return filter != null ? filter.weight : 0f;
        }

        // Each member in its own try: one that throws must not leave the ones after it at a dipped alpha.
        private static void Reapply(int changed)
        {
            for (int i = 0; i < Members.Count; i++)
            {
                IHudFlickerMember member = Members[i];
                if ((changed & HudFlickerModel.Bit(member.FlickerSurface)) == 0)
                    continue;

                try
                {
                    member.ReapplyFlicker();
                }
                catch (Exception error)
                {
                    if (_faultLogged)
                        continue;
                    _faultLogged = true;
                    UiPlugin.Log?.LogError("[Y4NGZUI] HUD flicker: a surface's alpha write failed, the rest are still written: " + error);
                }
            }
        }

        /// <summary>A fresh seed for a HUD model: the tick count and a running count, so two in one tick differ.</summary>
        internal static uint NewSeed() => unchecked((uint)Environment.TickCount + ++_seeds * 0x9E3779B9u);
    }
}
