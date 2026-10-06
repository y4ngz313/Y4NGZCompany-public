using System;

namespace Y4NGZCore.Modules.Objectives
{
    /// <summary>
    /// The neutral round-state numbers a presentation surface needs alongside the objective
    /// list, published by whichever assembly owns objective tracking under
    /// <see cref="ModuleCapabilities.ObjectiveMetrics"/>.
    ///
    /// <para><b>Why these are not on <see cref="IObjectiveDirectory"/>.</b> Neither value is an
    /// objective. They are facts about the round that the objective owner happens to already
    /// compute, and a consumer may want one without wanting the list — the ship monitor row's
    /// orbit page reads the assignment revision and no objectives at all. Keeping them on their
    /// own capability means a future assembly can provide the metrics without claiming to own
    /// objectives, and means a consumer of one is not forced to handle the absence of the
    /// other.</para>
    ///
    /// <para><b>Absent:</b> every value reads zero through <see cref="ObjectiveMetrics"/>.
    /// Correct rather than merely safe — with no objective owner installed there is no
    /// assignment table to have changed, and the scrap total simply is not being tracked, so a
    /// surface that shows <c>$0</c> is showing the truth about this profile rather than a
    /// placeholder.</para>
    /// </summary>
    public interface IObjectiveMetricsProvider
    {
        /// <summary>
        /// Total scrap value currently aboard the ship, in credits. Non-negative.
        ///
        /// <para>Read from presentation code on a cadence rather than every frame, but
        /// implementations that scan the world for it should still cache — the shipped
        /// implementation walks every <c>GrabbableObject</c>.</para>
        /// </summary>
        int ShipScrapValue { get; }

        /// <summary>
        /// A counter that changes whenever the per-moon objective assignment table changes —
        /// which moon has which assignment, and which of those are locked in.
        ///
        /// <para>Same contract as <see cref="IObjectiveDirectory.ObjectiveRevision"/>: it need
        /// only differ across a change and be stable across a non-change. It exists so the
        /// orbit view can cache its rendered page without walking the assignment table, and so
        /// neither side has to expose the table itself.</para>
        /// </summary>
        int AssignmentRevision { get; }
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IObjectiveMetricsProvider"/>. Every member returns
    /// zero with no provider registered or a provider that threw, so no consumer writes the
    /// absence check.
    /// </summary>
    public static class ObjectiveMetrics
    {
        /// <summary>True when a provider is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.ObjectiveMetrics);

        /// <summary>
        /// <see cref="IObjectiveMetricsProvider.ShipScrapValue"/>, or <c>0</c> when absent or
        /// the provider threw. Never negative.
        /// </summary>
        public static int ShipScrapValue => Read("metrics.shipScrapValue", p => p.ShipScrapValue);

        /// <summary>
        /// <see cref="IObjectiveMetricsProvider.AssignmentRevision"/>, or <c>0</c> when absent
        /// or the provider threw.
        /// </summary>
        public static int AssignmentRevision =>
            Read("metrics.assignmentRevision", p => p.AssignmentRevision);

        private static int Read(string warnKey, Func<IObjectiveMetricsProvider, int> read)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ObjectiveMetrics, out IObjectiveMetricsProvider provider))
            {
                return 0;
            }

            try
            {
                return read(provider);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "objectives." + warnKey,
                    $"[Objectives] Metric '{warnKey}' failed: {ex.GetType().Name}: {ex.Message}");
                return 0;
            }
        }
    }
}
