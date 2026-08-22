namespace Y4NGZCompany.ShipSystems.Layout
{
    internal enum ShipFlightPhase
    {
        None,
        Orbit,
        Landing,
        Landed,
        Leaving
    }

    /// <summary>Which of the three flight-state colours a phase carries.</summary>
    internal enum ShipFlightAccent
    {
        Space,
        Transition,
        Surface
    }

    /// <summary>
    /// Phase arithmetic for the shared flight state; kept Unity-free for
    /// regression tests. The colour a face shows is a pure function of the
    /// phase, so two faces can only ever disagree by resolving it twice.
    /// </summary>
    internal static class ShipFlightPhaseMath
    {
        internal static ShipFlightPhase Resolve(
            bool hasRound,
            bool shipIsLeaving,
            bool shipHasLanded,
            bool beganLoadingNewLevel,
            bool inShipPhase)
        {
            if (!hasRound)
                return ShipFlightPhase.None;
            if (shipIsLeaving)
                return ShipFlightPhase.Leaving;
            if (!shipHasLanded && (beganLoadingNewLevel || !inShipPhase))
                return ShipFlightPhase.Landing;
            if (inShipPhase)
                return ShipFlightPhase.Orbit;
            if (shipHasLanded)
                return ShipFlightPhase.Landed;
            return ShipFlightPhase.None;
        }

        /// <summary>
        /// Descent and ascent are the only transitions. Confirming a route puts
        /// the ship straight into <see cref="ShipFlightPhase.Landing"/>, so
        /// there is no separate route-travel state left to classify.
        /// </summary>
        internal static bool IsTransition(ShipFlightPhase phase)
        {
            return phase == ShipFlightPhase.Landing || phase == ShipFlightPhase.Leaving;
        }

        /// <summary>
        /// No phase is left without a colour: a row that has not resolved a
        /// round yet reads as in space rather than going dark.
        /// </summary>
        internal static ShipFlightAccent AccentFor(ShipFlightPhase phase)
        {
            if (IsTransition(phase))
                return ShipFlightAccent.Transition;
            return phase == ShipFlightPhase.Landed
                ? ShipFlightAccent.Surface
                : ShipFlightAccent.Space;
        }
    }
}
