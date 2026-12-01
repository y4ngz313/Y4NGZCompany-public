namespace Y4NGZUI
{
    /// <summary>The game side of the insanity HUD dropout's effects (<c>HudDropout</c>); a row's fake stands in for it.</summary>
    internal interface IHudDropoutHud
    {
        /// <summary>Turns <paramref name="hold"/> on at once over the HUD's groups, the quota banner and the stock roots.</summary>
        void TurnHoldOn(HudManualHideHold hold);

        /// <summary>Re-asserts <paramref name="hold"/> at once with the quota banner's group now.</summary>
        void ReassertHold(HudManualHideHold hold);

        /// <summary>The gameplay gate's <see cref="GameplayUiHideReason.InsanityDropout"/> term; <paramref name="publish"/> false only drops the frame's answer.</summary>
        void SetGate(bool active, bool publish);

        /// <summary>Fills <see cref="HudDropoutCues"/> from the HUD's sources and cues, silencing them.</summary>
        void Silence();
    }

    /// <summary>
    /// Applies a <see cref="HudDropoutModel"/>'s outputs. The gone phase's start turns the dropout's own hold on at once
    /// (<see cref="HudManualHideHold.DropoutHolder"/>, stacked with any other holder's), names the gate term and silences
    /// the HUD's cues; each frame while gone re-asserts the hold, and a HUD replaced under it ends the dropout; the gone
    /// phase's end, by time or any other way, releases the hold at once, clears the term and the silence. HUD opacity's
    /// dropout factor follows <see cref="HudDropoutModel.StockFactor"/> on every change, so every end leaves it at 1 and m
    /// on the setting times the hit dip. Each change is applied once, against what was last applied. Engine-free but for
    /// <see cref="IHudDropoutHud"/>; allocation-free per frame. Client-local: nothing replicates.
    /// </summary>
    internal sealed class HudDropoutEffects
    {
        private readonly IHudDropoutHud _game;
        private bool _gone;
        private float _factor = HudOpacity.Max;

        internal HudDropoutEffects(HudDropoutModel model, IHudDropoutHud game)
        {
            Model = model;
            _game = game;
        }

        internal HudDropoutModel Model { get; }

        /// <summary>The dropout's hold on the HUD, under <see cref="HudManualHideHold.DropoutHolder"/>.</summary>
        internal HudManualHideHold Hold { get; } = new HudManualHideHold(HudManualHideHold.DropoutHolder);

        /// <summary>Nothing applied: no hold, no term, no silence, the factor at 1.</summary>
        internal bool Idle => !_gone && _factor == HudOpacity.Max;

        /// <summary>
        /// One frame: a gone dropout whose HUD is replaced (<see cref="HudManualHideHold.Replaced"/>) ends, the model
        /// steps at <paramref name="now"/>, and its outputs apply; then the hold's added groups are removed once free.
        /// </summary>
        internal void Step(float now, in HudDropoutInput input, HUDManager hud)
        {
            if (Hold.Replaced(hud))
                Model.End();
            Model.Step(now, input);
            Apply(hud, publish: true);
            Hold.Pump();
        }

        /// <summary>Ends a running dropout at once, everything back; <paramref name="publish"/> false where something else publishes the gate this frame.</summary>
        internal void End(HUDManager hud, bool publish)
        {
            Model.End();
            Apply(hud, publish);
        }

        /// <summary>Ends a running dropout and starts the model over from <paramref name="seed"/>.</summary>
        internal void Reset(uint seed, HUDManager hud, bool publish)
        {
            Model.Reset(seed);
            Apply(hud, publish);
        }

        /// <summary>The plugin's teardown: ends without a publish and removes each group the hold added that is free.</summary>
        internal void Teardown(HUDManager hud)
        {
            End(hud, publish: false);
            Hold.Teardown();
        }

        private void Apply(HUDManager hud, bool publish)
        {
            bool gone = Model.Gone;
            if (gone != _gone)
            {
                _gone = gone;
                if (gone)
                {
                    _game.TurnHoldOn(Hold);
                    _game.SetGate(true, publish: true);
                    _game.Silence();
                }
                else
                {
                    Hold.Release(0f);
                    _game.SetGate(false, publish);
                    HudDropoutCues.End();
                }
            }
            else if (gone)
            {
                _game.ReassertHold(Hold);
            }

            float factor = Model.StockFactor;
            if (factor != _factor)
            {
                _factor = factor;
                HudOpacity.SetDropout(factor, hud);
            }
        }
    }
}
