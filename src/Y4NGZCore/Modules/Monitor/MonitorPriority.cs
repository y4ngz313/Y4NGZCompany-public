using System;

namespace Y4NGZCore.Modules.Monitor
{
    /// <summary>
    /// The one precedence order for everything that can want a ship display surface.
    ///
    /// <para><b>Lower value wins.</b> The numbers are the rank, so <c>Safety</c> (1) outranks
    /// <c>Ambient</c> (6). They are declared explicitly rather than left to declaration order
    /// because the order is the part of this system most likely to be got wrong quietly, and a
    /// reordered enum with implicit values would change every decision without changing a line
    /// anyone reads.</para>
    ///
    /// <para><b>Why it lives in Core.</b> After the DLL split the contract report, the takeover,
    /// the announcement and the Ship Systems banners are in different assemblies, and none of
    /// them may name the others. A per-assembly copy of the order would drift the first time one
    /// of them shipped without the others — which is exactly issue #335, where the Ship Fuel
    /// overlay covered the quota reward screen because the two knew nothing of each other. This
    /// enum is the single source of truth; feature code chooses a value, never an ordering.</para>
    /// </summary>
    public enum MonitorPriority
    {
        /// <summary>
        /// Safety and error presentation. Something has gone wrong and the player must be told
        /// even if it interrupts a ceremony. Nothing outranks it.
        /// </summary>
        Safety = 1,

        /// <summary>
        /// The round-end contract performance report. It summarises a round that has already
        /// happened and must not be cut short by a new ceremony starting on top of it.
        /// </summary>
        PerformanceReport = 2,

        /// <summary>
        /// A quota or final-orbit monitor takeover. A ship-wide scripted sequence with audio,
        /// lighting and HUD suppression: it owns the wall for its whole duration.
        /// </summary>
        QuotaTakeover = 3,

        /// <summary>
        /// The quota unlock announcement — the reward screen. Outranks the temporary banners
        /// below it, which is the #335 resolution: the reward screen wins the surface and the
        /// banner underneath it is restored exactly when the announcement releases.
        /// </summary>
        QuotaAnnouncement = 4,

        /// <summary>
        /// Temporary Ship Systems banners — fuel, battery-critical, danger, escalation, the
        /// flight wipe. Short-lived, informational, and always yields to a ceremony.
        /// </summary>
        Banner = 5,

        /// <summary>
        /// Ambient and default content: the idle ticker pages, the crew roster, the camera feed.
        /// The thing a surface shows when nothing else wants it.
        /// </summary>
        Ambient = 6
    }

    /// <summary>
    /// Pure precedence arithmetic over <see cref="MonitorPriority"/>. Deliberately engine-free
    /// and side-effect-free so the ordering can be asserted in a regression rather than traced
    /// through the arbiter.
    /// </summary>
    public static class MonitorPriorities
    {
        /// <summary>Highest priority first. The declared order, as data.</summary>
        private static readonly MonitorPriority[] Order =
        {
            MonitorPriority.Safety,
            MonitorPriority.PerformanceReport,
            MonitorPriority.QuotaTakeover,
            MonitorPriority.QuotaAnnouncement,
            MonitorPriority.Banner,
            MonitorPriority.Ambient
        };

        /// <summary>How many priorities there are.</summary>
        public static int Count => Order.Length;

        /// <summary>
        /// The priority at <paramref name="rank"/>, rank 0 being the highest priority. Out of
        /// range returns <see cref="MonitorPriority.Ambient"/> — the weakest, so a bad index can
        /// never displace a real claimant.
        /// </summary>
        public static MonitorPriority At(int rank) =>
            rank >= 0 && rank < Order.Length ? Order[rank] : MonitorPriority.Ambient;

        /// <summary>
        /// Rank of <paramref name="priority"/>, lower being stronger. An undeclared value ranks
        /// last rather than first, so an out-of-range cast loses instead of winning.
        /// </summary>
        public static int Rank(MonitorPriority priority)
        {
            for (int i = 0; i < Order.Length; i++)
            {
                if (Order[i] == priority)
                    return i;
            }

            return int.MaxValue;
        }

        /// <summary>
        /// True when <paramref name="left"/> beats <paramref name="right"/> outright. Equal
        /// priorities do <b>not</b> outrank each other — the arbiter breaks that tie by
        /// acquisition order, and encoding a tie-break here would hide it.
        /// </summary>
        public static bool Outranks(MonitorPriority left, MonitorPriority right) =>
            Rank(left) < Rank(right);

        /// <summary>
        /// <c>"3 QuotaTakeover"</c> — rank then name, for ownership diagnostics. Stable enough
        /// to grep for.
        /// </summary>
        public static string Describe(MonitorPriority priority)
        {
            int rank = Rank(priority);
            return rank == int.MaxValue
                ? $"? {priority}"
                : $"{rank + 1} {priority}";
        }
    }
}
