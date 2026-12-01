namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// What the frame's vitals need beyond Core's <c>IHudVitalsView</c>, fed by <c>NativePlayerHudController</c> from the
    /// same per-frame drive. Each setter writes only when its value changed.
    /// </summary>
    internal interface IVisorVitalsView
    {
        /// <summary>The local player holds the utility slot.</summary>
        void SetUtilitySelected(bool selected);

        /// <summary>The gauge of the local player's utility-slot item (<see cref="VisorHotbarGauge.OfItem"/>), drawn as a cell's bar over the slot.</summary>
        void SetUtilityGauge(VisorHotbarGauge gauge);

        /// <summary>
        /// The Oxygen mod's level as a charge (<see cref="VisorHotbarGauge.OfCharge"/>), <see cref="VisorHotbarGauge.None"/>
        /// while its meter reader does not answer, drawn as the oxygen row beside the utility slot.
        /// </summary>
        void SetOxygen(VisorHotbarGauge gauge);

        /// <summary>The carried weight in pounds (<see cref="VitalsWake.Pounds"/>), whichever unit the weight text shows.</summary>
        void SetLoad(int pounds);

        /// <summary>The vitals' alpha 0..1 as the controller eases and holds it, HUD opacity included.</summary>
        void SetAlpha(float alpha);
    }
}
