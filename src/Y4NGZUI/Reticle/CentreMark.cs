namespace Y4NGZUI
{
    /// <summary>
    /// The always-on centre crosshair (<c>[Elements] Show Crosshair</c>): when the reticle asks for it. It draws only
    /// while the setting is on, the reticle's gate is open, no weapon reticle is drawn or still fading out, and the
    /// game's own interaction icon is not on screen, so there is never a second mark at the centre.
    /// </summary>
    internal static class CentreMark
    {
        /// <summary>The mark's alpha, the weapon reticle's rest level; it never eases, fades with idle or flickers.</summary>
        internal const float Alpha = 0.78f;

        internal static bool Requested<TSource>(in TSource gate, bool weaponShown, bool cursorIconShowing)
            where TSource : struct, IReticleGateSource =>
            ReticleSettings.ShowCrosshair
            && !weaponShown
            && !cursorIconShowing
            && ReticleGate.Open(in gate);
    }
}
