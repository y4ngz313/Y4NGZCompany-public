using System;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>
    /// The one place the ship's flight phase is decided, and the one place the
    /// flight-state colour comes from. Seven faces each resolving the phase for
    /// themselves could disagree for a frame, and a row that disagrees with the
    /// fuel screen beside it reads as a bug rather than as one instrument.
    /// </summary>
    internal static class ShipFlightState
    {
        // Each triple is shaped like the vanilla green it replaces: a full
        // strength accent, a dimmed body colour, and a faint fill.
        private static readonly Color SpaceAccent = new Color(0f, 1f, 0.05f, 1f);
        private static readonly Color SpaceDim = new Color(0f, 0.92f, 0.04f, 0.94f);
        private static readonly Color SpaceFaint = new Color(0f, 0.44f, 0.05f, 0.34f);
        private static readonly Color TransitionAccent = new Color(1f, 0.86f, 0.05f, 1f);
        private static readonly Color TransitionDim = new Color(0.94f, 0.79f, 0.04f, 0.94f);
        private static readonly Color TransitionFaint = new Color(0.44f, 0.36f, 0.03f, 0.34f);
        private static readonly Color SurfaceAccent = new Color(0.16f, 0.72f, 1f, 1f);
        private static readonly Color SurfaceDim = new Color(0.14f, 0.66f, 0.94f, 0.94f);
        private static readonly Color SurfaceFaint = new Color(0.06f, 0.30f, 0.44f, 0.34f);

        internal static ShipFlightPhase Current { get; private set; } = ShipFlightPhase.None;

        /// <summary>
        /// Raised once per phase change from the shared slow tick. Every face
        /// is told in the same pass, so none of them can lag another.
        /// </summary>
        internal static event Action<ShipFlightPhase> PhaseChanged;

        internal static Color Accent => Pick(SpaceAccent, TransitionAccent, SurfaceAccent);

        internal static Color AccentDim => Pick(SpaceDim, TransitionDim, SurfaceDim);

        internal static Color AccentFaint => Pick(SpaceFaint, TransitionFaint, SurfaceFaint);

        internal static bool IsTransition => ShipFlightPhaseMath.IsTransition(Current);

        internal static ShipFlightPhase Resolve(StartOfRound round)
        {
            return ShipFlightPhaseMath.Resolve(
                round != null,
                round != null && round.shipIsLeaving,
                round != null && round.shipHasLanded,
                round != null && round.beganLoadingNewLevel,
                round != null && round.inShipPhase);
        }

        /// <summary>
        /// Resolves once for the whole ship and tells every face at the same
        /// moment. Called from the shared slow tick so no surface has to poll
        /// the round for itself.
        /// </summary>
        internal static bool Poll()
        {
            ShipFlightPhase next = Resolve(StartOfRound.Instance);
            if (next == Current)
                return false;

            Current = next;
            Delegate[] handlers = PhaseChanged?.GetInvocationList();
            if (handlers == null)
                return true;

            // Invoked one at a time: a face that throws while repainting must
            // not stop the faces after it from being told, or the row and the
            // fuel screen would sit on different colours until the next change.
            for (int i = 0; i < handlers.Length; i++)
            {
                try
                {
                    ((Action<ShipFlightPhase>)handlers[i])(next);
                }
                catch (Exception ex)
                {
                    TerminalUpgradesBootstrap.Log.LogWarning(
                        "[LGUShipSystems.FlightState] A phase-change handler failed closed: " +
                        ex.Message);
                }
            }
            return true;
        }

        private static Color Pick(Color space, Color transition, Color surface)
        {
            switch (ShipFlightPhaseMath.AccentFor(Current))
            {
                case ShipFlightAccent.Transition: return transition;
                case ShipFlightAccent.Surface: return surface;
                default: return space;
            }
        }
    }
}
