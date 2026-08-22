using System;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Everything that can want the whole row at once. The director used to
    /// resolve these as nested conditionals inside TickFrame, which worked
    /// while there were three of them; the alert belts take it to nine, where
    /// the order stops being readable from the control flow. It lives here as
    /// data so it can be asserted rather than traced.
    /// </summary>
    [Flags]
    internal enum MonitorRowClaimant
    {
        None = 0,
        ExternalTakeover = 1 << 0,
        QuotaPresentation = 1 << 1,
        BatteryBanner = 1 << 2,
        Danger = 1 << 3,
        Seraphim = 1 << 4,
        Escalation = 1 << 5,
        FlightWipe = 1 << 6,
        Objective = 1 << 7,
        Pages = 1 << 8
    }

    /// <summary>
    /// Pure precedence arithmetic for the row. Deliberately Unity-free: the
    /// order is the part of this feature most likely to be got wrong quietly,
    /// so it is a tested function rather than a reading of TickFrame.
    /// </summary>
    internal static class MonitorRowClaims
    {
        /// <summary>
        /// Highest priority first, as resolved on 2026-08-10.
        ///
        /// An external takeover and the quota presentation are ship-wide
        /// presentations and outrank everything local. The battery-critical
        /// banner sits directly beneath them because it fires on the battery
        /// actually breaking, which is strictly more urgent than the DANGER
        /// belt that warns a saboteur is still working on it. DANGER outranks
        /// Seraphim because a saboteur at the battery is actionable and the
        /// scramble is atmosphere. The wipe outranks the objective belt because
        /// the ship is between phases and the objective describes the phase it
        /// is leaving.
        /// </summary>
        private static readonly MonitorRowClaimant[] Precedence =
        {
            MonitorRowClaimant.ExternalTakeover,
            MonitorRowClaimant.QuotaPresentation,
            MonitorRowClaimant.BatteryBanner,
            MonitorRowClaimant.Danger,
            MonitorRowClaimant.Seraphim,
            MonitorRowClaimant.Escalation,
            MonitorRowClaimant.FlightWipe,
            MonitorRowClaimant.Objective,
            MonitorRowClaimant.Pages
        };

        /// <summary>
        /// The travelling belts. None of these survives the return to space:
        /// every one of them describes something happening on a surface the
        /// ship has left.
        /// </summary>
        internal const MonitorRowClaimant Belts =
            MonitorRowClaimant.Danger |
            MonitorRowClaimant.Seraphim |
            MonitorRowClaimant.Escalation |
            MonitorRowClaimant.Objective;

        internal static int Count => Precedence.Length;

        internal static MonitorRowClaimant At(int rank)
        {
            if (rank < 0 || rank >= Precedence.Length)
                return MonitorRowClaimant.None;
            return Precedence[rank];
        }

        /// <summary>
        /// The single claimant that owns the row this pass. Unknown bits are
        /// ignored rather than winning by accident.
        /// </summary>
        internal static MonitorRowClaimant Resolve(MonitorRowClaimant active)
        {
            for (int i = 0; i < Precedence.Length; i++)
            {
                if ((active & Precedence[i]) != 0)
                    return Precedence[i];
            }
            return MonitorRowClaimant.None;
        }

        /// <summary>
        /// Everything that wanted the row and lost. A loser is suppressed
        /// rather than cancelled: it keeps its travel and resumes from it,
        /// which is how the battery-critical banner has always treated the
        /// wipe underneath it.
        /// </summary>
        internal static MonitorRowClaimant Suppressed(MonitorRowClaimant active)
        {
            MonitorRowClaimant winner = Resolve(active);
            if (winner == MonitorRowClaimant.None)
                return MonitorRowClaimant.None;
            return active & ~winner;
        }

        /// <summary>
        /// Rank of a single claimant, lower being higher priority. Anything not
        /// in the order ranks last so an unrecognised bit can never displace a
        /// real claimant.
        /// </summary>
        internal static int Rank(MonitorRowClaimant claimant)
        {
            for (int i = 0; i < Precedence.Length; i++)
            {
                if (Precedence[i] == claimant)
                    return i;
            }
            return int.MaxValue;
        }

        internal static bool Outranks(MonitorRowClaimant left, MonitorRowClaimant right)
        {
            return Rank(left) < Rank(right);
        }

        /// <summary>
        /// Drops every belt, for the return to space. The wipe is not included:
        /// it is bounded by the flight phase that owns it and ends with it.
        /// </summary>
        internal static MonitorRowClaimant ClearBelts(MonitorRowClaimant active)
        {
            return active & ~Belts;
        }

        internal static bool IsBelt(MonitorRowClaimant claimant)
        {
            return claimant != MonitorRowClaimant.None && (claimant & Belts) == claimant;
        }
    }
}
