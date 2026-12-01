using System;

namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// The callbacks a contract-owning plugin and the presentation plugin hand each other, hosted
    /// where neither has to reference the other.
    ///
    /// <para><b>Why this exists (#731).</b> #660 moved the theme/visibility/motion substrate into
    /// Y4NGZUI and left three contract-side facts behind that the substrate still needs: whether a
    /// round-end presentation owns the screen, how to theme the performance report, and which
    /// hotbar slots are protected. Contracted used to write them straight onto Y4NGZUI's public
    /// fields, which made Y4NGZUI a compile-time dependency of Contracted. Y4NGZUI is optional for
    /// every Y4NGZ package, so the seams live here instead: Contracted writes them at startup,
    /// Y4NGZUI reads them lazily at each use site, and neither cares whether the other is
    /// installed or which of the two loaded first. <see cref="PerformanceReportRestyle"/> (#1160)
    /// runs the other way — installed by Y4NGZUI, invoked by Contracted — for the same reason and
    /// under the same rules.</para>
    ///
    /// <para><b>Unset:</b> every seam is <c>null</c> and the reader treats that as "nothing to
    /// do" — no round-end presentation, no report theming, no report restyle, no protected slots.
    /// A profile missing either plugin behaves exactly as it did before the seam existed.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class UiPresentationSeams
    {
        /// <summary>
        /// "Does the round-end presentation want the gameplay HUD hidden right now?" True only while
        /// the presentation is on screen and the player keeps the HUD hidden for it. Contracted
        /// installs a probe reading its performance report and Y4NGZUI's <c>[Hide HUD] During Landing,
        /// Takeoff And Report</c> (through <see cref="TransitAndReportHudHideSignal"/>); the gameplay HUD
        /// gate stands down while it answers true. Null means nothing asks for the HUD hidden.
        /// </summary>
        public static Func<bool> RoundEndPresentationActiveProbe;

        /// <summary>
        /// Themes the vanilla performance report. Contract UI is exempt from Y4NGZUI's general-UI
        /// switch, but the report's themed effect lives with the contract code, so Y4NGZUI's
        /// report patch calls back through this. Null means no report theming.
        /// </summary>
        public static Action<HUDManager> PerformanceReportApplicator;

        /// <summary>
        /// Re-runs the presentation plugin's own report restyle. This is the reverse direction of
        /// <see cref="PerformanceReportApplicator"/> and cannot be folded into it: that one is
        /// installed by the contract plugin and invoked by Y4NGZUI, so it carries nothing back the
        /// other way. Y4NGZUI installs this one, and the contract plugin invokes it when its report
        /// apply finally succeeds — which is routinely a later frame than the
        /// <c>FillEndGameStats</c> postfix that drove the first restyle, because the report
        /// hierarchy is not measurable on the frame the panel appears (#1160). Null means no
        /// presentation plugin and nothing to re-run. A handler must not re-enter the contract
        /// report apply.
        /// </summary>
        public static Action<HUDManager> PerformanceReportRestyle;

        /// <summary>
        /// Source of the hotbar protected-slot resolver. A resolver, not a value: an
        /// already-shipped Y4NGZUpgrades writes the resolver onto Contracted's legacy
        /// <c>UiTheme.ProtectedSlotResolver</c> field by reflection at its own pace, so the seam
        /// re-reads that field on every use instead of copying it once at startup. Null, or a
        /// source that returns null, means no slot is protected.
        /// </summary>
        public static Func<Func<int, bool>> ProtectedSlotResolverSource;

        /// <summary>
        /// Forgets every seam. For off-engine regression harnesses; the shipped runtime never
        /// calls it.
        /// </summary>
        public static void ResetForTests()
        {
            RoundEndPresentationActiveProbe = null;
            PerformanceReportApplicator = null;
            PerformanceReportRestyle = null;
            ProtectedSlotResolverSource = null;
        }
    }
}
