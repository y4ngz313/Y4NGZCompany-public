namespace Y4NGZUI
{
    /// <summary>
    /// <c>[Theme] HUD Opacity</c>, the hit dip, the insanity HUD dropout's faulty bulb and the fear flicker: one multiplier m
    /// over the always-on HUD in every theme, the setting in [<see cref="Min"/>, <see cref="Max"/>] times the lowest of the
    /// dip in [<see cref="DipMin"/>, <see cref="Max"/>], which is 1 but for the brief dip after a local hit
    /// (<c>HudHitFlicker</c>), the dropout factor in [<see cref="DropoutMin"/>, <see cref="Max"/>], which is 1 but for a
    /// stock-route dropout's lead-in (<c>HudDropout</c>), and the flicker factor in [<see cref="DipMin"/>,
    /// <see cref="Max"/>], which is 1 but for a stock-route fear flicker's dips (<c>HudFlicker</c>); the stronger dip wins
    /// and none stacks on another. It adds no CanvasGroup: m is multiplied in where an absolute
    /// alpha is already written, so each element takes it exactly once. Under the Vanilla theme that is the stock element's
    /// target (<c>HUDElement.targetAlpha</c> and a hold's snapshot of it, HudOpacity.Stock.cs), and a change of m rescales
    /// the group's displayed alpha with it in the same step; under Hairline it is the
    /// layer alpha each surface computes from vanilla's recorded intent (vitals, hotbar, clock and compass, the status
    /// lane, the control-tip lines), and a change of m rescales those layers and their writers' eased values with it
    /// (HudOpacity.Carriers.cs, <see cref="Carry"/>). A surface that mirrors a stock group's live alpha already carries m
    /// and never takes it again. Vanilla's recorded intent (<c>VanillaHudElementAlpha</c>) stays without m.
    ///
    /// <para>At m == 1 every <see cref="Apply(float)"/> returns its argument itself, bit for bit, so the default is the
    /// HUD as it was. Pop-ups, scan markers, the reticle, the cursor tip and hold ring, the planet card and the visor
    /// are never multiplied. Client-local presentation: no network state.</para>
    ///
    /// <para>Engine-free, so the test projects link it; HudOpacity.Stock.cs is the stock-target half and
    /// HudOpacity.Install.cs the plugin-only wiring.</para>
    /// </summary>
    internal static partial class HudOpacity
    {
        internal const float Min = 0.2f;
        internal const float Max = 1f;
        /// <summary>The lowest hit dip: the heaviest hit's flicker takes the HUD down to this share of what the setting shows.</summary>
        internal const float DipMin = 0.15f;
        /// <summary>The lowest dropout factor: a cut of the dropout's faulty bulb; with <see cref="Min"/>, m's floor.</summary>
        internal const float DropoutMin = 0.02f;

        // The cached setting, kept current by HudOpacity.Install.cs.
        private static float _setting = Max;
        // The hit dip, 1 but while one runs.
        private static float _dip = Max;
        // The dropout factor, 1 but during a stock-route dropout's lead-in.
        private static float _dropout = Max;
        // The fear flicker's factor on the stock route, 1 but during one of its dips.
        private static float _flicker = Max;
        // m, the setting times the lowest of the dip, the dropout factor and the flicker factor; per-frame writers read only this.
        private static float _multiplier = Max;

        internal static float Multiplier => _multiplier;

        /// <summary>
        /// <paramref name="alpha"/> × m for a layer that takes m once (a Hairline surface's own alpha, the control-tip
        /// lines); <paramref name="alpha"/> itself at m == 1.
        /// </summary>
        internal static float Apply(float alpha) => _multiplier == Max ? alpha : alpha * _multiplier;

        /// <summary>
        /// An eased alpha that carries m, brought to today's m before it eases on: <paramref name="eased"/> × m /
        /// <paramref name="carried"/> (the m it carries, then set to m), clamped to 0..1, when m changed since; itself when
        /// m did not (always at m == 1) and when nothing is eased yet (NaN). So a layer takes a new m at once and an ease in
        /// flight runs between values that both carry it; the ratio is the one <c>Set</c> rescales a held value by.
        /// </summary>
        internal static float Carry(float eased, ref float carried)
        {
            float m = _multiplier;
            if (m == carried)
                return eased;

            // m and carried are never below Min × DropoutMin, so the ratio is finite.
            float ratio = m / carried;
            carried = m;
            if (float.IsNaN(eased))
                return eased;
            float scaled = eased * ratio;
            return scaled < 0f ? 0f : scaled > 1f ? 1f : scaled;
        }

        /// <summary>A stored or typed value inside [<see cref="Min"/>, <see cref="Max"/>]; not a number is the default.</summary>
        internal static float Clamp(float value) =>
            float.IsNaN(value) ? Max : value < Min ? Min : value > Max ? Max : value;

        /// <summary>
        /// Stores the clamped setting; false when m stays as it was. A Hairline layer reads m on its next frame; the stock
        /// targets take it through <c>Set</c> (HudOpacity.Stock.cs), which stores and then rescales them.
        /// </summary>
        internal static bool Store(float value)
        {
            _setting = Clamp(value);
            return Compose();
        }

        // The hit dip clamped to [DipMin, Max] (not a number is 1); false when m stays as it was. SetDip
        // (HudOpacity.Stock.cs) stores it and then rescales.
        private static bool StoreDip(float dip)
        {
            _dip = float.IsNaN(dip) ? Max : dip < DipMin ? DipMin : dip > Max ? Max : dip;
            return Compose();
        }

        // The dropout factor clamped to [DropoutMin, Max] (not a number is 1); false when m stays as it was. SetDropout
        // (HudOpacity.Stock.cs) stores it and then rescales.
        private static bool StoreDropout(float factor)
        {
            _dropout = float.IsNaN(factor) ? Max : factor < DropoutMin ? DropoutMin : factor > Max ? Max : factor;
            return Compose();
        }

        // The flicker factor clamped to [DipMin, Max] (not a number is 1); false when m stays as it was. SetFlicker
        // (HudOpacity.Stock.cs) stores it and then rescales.
        private static bool StoreFlicker(float factor)
        {
            _flicker = float.IsNaN(factor) ? Max : factor < DipMin ? DipMin : factor > Max ? Max : factor;
            return Compose();
        }

        // m from the setting and the lowest of the dip, the dropout factor and the flicker factor; false when it is already
        // m. With every factor at 1 m is the setting itself, bit for bit.
        private static bool Compose()
        {
            float lowest = _dip < _dropout ? _dip : _dropout;
            if (_flicker < lowest)
                lowest = _flicker;
            float next = _setting * lowest;
            if (next == _multiplier)
                return false;
            _multiplier = next;
            return true;
        }
    }
}
