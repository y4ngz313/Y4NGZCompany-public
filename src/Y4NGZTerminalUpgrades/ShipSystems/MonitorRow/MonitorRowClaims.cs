using System;
using Y4NGZCore.Modules.Monitor;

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

        /// <summary>
        /// Where a row claimant sits in <b>Core's</b> one precedence order.
        ///
        /// <para>#610: the row's own <see cref="Precedence"/> is finer-grained than Core's
        /// table — six of its nine claimants are Ship Systems banners that Core does not need to
        /// tell apart, and the order among those six is a local presentation decision. What is
        /// <em>not</em> local is where the row sits relative to everything outside it: an
        /// external takeover, the quota presentation, and the ambient pages are all things other
        /// assemblies also contend for. Those three read their rank from Core, and
        /// <see cref="AgreesWithCorePriorities"/> asserts the local order never contradicts it.
        /// </para>
        ///
        /// <para>This is the <em>ordering</em> #335 needs, expressed as data: the quota
        /// presentation maps to <see cref="MonitorPriority.QuotaAnnouncement"/> and every
        /// banner to <see cref="MonitorPriority.Banner"/>, so the reward screen outranks a Ship
        /// Systems banner by the same table that decides it everywhere else, rather than by
        /// this array happening to be in the right order.</para>
        ///
        /// <para><b>It is not, by itself, #335 fixed on screen.</b> #335's evidence was the Ship
        /// Fuel overlay covering the reward screen on the large monitor, and the large monitor
        /// is not this row: <c>monitor.wall</c> and <c>monitor.announcement</c> are registered
        /// with the arbiter ownership-only, so it knows who owns them and decides nothing about
        /// what is drawn there. Converting those two bindings to real snapshot/apply is task
        /// 1.3, and #335 closes when that lands and is verified in game.</para>
        /// </summary>
        internal static MonitorPriority PriorityOf(MonitorRowClaimant claimant)
        {
            switch (claimant)
            {
                case MonitorRowClaimant.ExternalTakeover:
                    return MonitorPriority.QuotaTakeover;
                case MonitorRowClaimant.QuotaPresentation:
                    return MonitorPriority.QuotaAnnouncement;
                case MonitorRowClaimant.Pages:
                    return MonitorPriority.Ambient;
                default:
                    // Battery, danger, Seraphim, escalation, wipe and objective are all
                    // temporary Ship Systems banners. Their order relative to each other is
                    // Precedence's business; their order relative to a ceremony is Core's.
                    return MonitorPriority.Banner;
            }
        }

        /// <summary>
        /// True when the local order never puts a claimant ahead of one Core ranks stronger.
        ///
        /// <para>A pure check with no call site in the runtime: it exists so the invariant is
        /// executed by a regression rather than re-derived by reading two files. The failure it
        /// catches is silent and expensive — a row that resolves its own claimants in an order
        /// Core contradicts shows different content depending on which code path got there,
        /// which is how #335 presented.</para>
        /// </summary>
        internal static bool AgreesWithCorePriorities()
        {
            for (int i = 1; i < Precedence.Length; i++)
            {
                int previous = MonitorPriorities.Rank(PriorityOf(Precedence[i - 1]));
                int current = MonitorPriorities.Rank(PriorityOf(Precedence[i]));
                if (previous > current)
                    return false;
            }

            return true;
        }
    }
}
