using System;

namespace Y4NGZCore.Modules.Routes
{
    /// <summary>
    /// The final-quota ending's authority over the moon catalogue: which routes the crew may
    /// see, and which they may take.
    ///
    /// <para><b>Why this contract exists (#613 task 2.1).</b> The custom terminal's moon and
    /// constellation catalogue is Ship Systems'. The finale that hides most of that catalogue is
    /// Monitor Takeover's. Before the split, <c>MoonDataProvider</c> called
    /// <c>Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy</c> directly at ten sites — the one
    /// remaining hard call from Ship Systems into another feature's internals. Ship Systems must
    /// load with Core and nothing else, so the call had to become a question Core can answer.</para>
    ///
    /// <para><b>Shape.</b> The old surface was fifteen members including a generic
    /// <c>FilterCatalogue&lt;T&gt;(source, routeIndexSelector, levelSelector)</c>. That generic is
    /// a <em>consumer-side</em> LINQ convenience, not a policy question: the policy only ever
    /// answers "is this one route visible". It is expressed here as
    /// <see cref="IsRouteVisibleInCatalogue"/>, per route, and the caller keeps its own
    /// <c>Where</c>. Nothing about the shipped filtering changes — the same three predicates run
    /// in the same order — but the contract now names decisions instead of collections.</para>
    ///
    /// <para><b>Engine types.</b> <paramref name="level"/> parameters are the engine's
    /// <c>SelectableLevel</c>, typed as <see cref="object"/> because this layer is plain BCL so
    /// the off-engine harnesses can execute it; the provider casts at its own boundary. An
    /// argument of an unexpected runtime type, or null, must be answered rather than thrown on.</para>
    ///
    /// <para><b>Host-authoritative, but read locally.</b> Every answer derives from save state
    /// and the host's config, which the vanilla save sync has already replicated by the time a
    /// terminal catalogue is built. Nothing here replicates on its own.</para>
    /// </summary>
    public interface IFinaleRoutePolicy
    {
        /// <summary>
        /// True while the final ending is armed and the ship is locked to one destination.
        /// </summary>
        bool IsFinaleActive { get; }

        /// <summary>
        /// One-shot installation of any catalogue filter this policy needs in a third-party
        /// moon registry (today: Dawn's moon-grouping algorithm). Must be idempotent and must
        /// never throw — it is called from catalogue construction, on whatever tick the player
        /// happened to open the terminal.
        /// </summary>
        void EnsureCatalogueFilterInstalled();

        /// <summary>
        /// While <see cref="IsFinaleActive"/>, the single route the catalogue collapses to, and
        /// the display name of the synthetic constellation that carries it. Returns false when
        /// the finale is not active, or when it is active but its configured target moon is not
        /// installed — the fail-open case, which must leave the catalogue untouched rather than
        /// empty, or a bad config traps the save.
        /// </summary>
        bool TryGetForcedRoute(out int routeIndex, out string constellationName);

        /// <summary>
        /// True when <paramref name="routeIndex"/> (or <paramref name="level"/>) may appear in
        /// the moon catalogue at all. This is the hide half — the finale's target selection is
        /// <see cref="TryGetForcedRoute"/>.
        /// </summary>
        bool IsRouteVisibleInCatalogue(int routeIndex, object level);

        /// <summary>
        /// True when a constellation whose display name is <paramref name="displayName"/> is one
        /// this policy owns and is currently hiding, so an empty shell of it must not be shown.
        /// </summary>
        bool IsHiddenConstellationName(string displayName);

        /// <summary>
        /// True when a moon named <paramref name="moonName"/> is one this policy owns and is
        /// currently hiding.
        /// </summary>
        bool IsHiddenMoonName(string moonName);

        /// <summary>
        /// True when a route attempt to <paramref name="requestedLevelIndex"/> must be refused.
        /// </summary>
        bool ShouldBlockRouteAttempt(int requestedLevelIndex);

        /// <summary>
        /// The player-facing reason a route to <paramref name="requestedLevelIndex"/> was
        /// refused. Only called after <see cref="ShouldBlockRouteAttempt"/> returned true.
        /// </summary>
        string GetRouteDenialText(int requestedLevelIndex);
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IFinaleRoutePolicy"/>.
    ///
    /// <para><b>Absent:</b> the catalogue is unfiltered and every route is takeable. Correct
    /// rather than merely safe — with no ending owner installed there is no finale to lock the
    /// ship to and no bundled finale moon to hide, so the full vanilla-plus-mods catalogue is
    /// the truth about that profile. A "fail closed" default here would empty the moon list on
    /// a Ship-Systems-only install and strand the crew in orbit.</para>
    ///
    /// <para>Every member swallows a throwing provider and answers the absent default, reported
    /// once through <see cref="ModuleDiagnostics"/>, so a faulty ending can never take the
    /// terminal's moon list down with it.</para>
    /// </summary>
    public static class FinaleRoutes
    {
        /// <summary>True when a policy is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.FinaleRoutePolicy);

        /// <summary><see cref="IFinaleRoutePolicy.IsFinaleActive"/>; false when absent.</summary>
        public static bool IsFinaleActive => Read("isFinaleActive", p => p.IsFinaleActive, false);

        /// <summary>
        /// <see cref="IFinaleRoutePolicy.EnsureCatalogueFilterInstalled"/>; a no-op when absent.
        /// </summary>
        public static void EnsureCatalogueFilterInstalled()
        {
            if (!TryGet(out IFinaleRoutePolicy policy))
                return;

            try
            {
                policy.EnsureCatalogueFilterInstalled();
            }
            catch (Exception ex)
            {
                Warn("ensureCatalogueFilter", ex);
            }
        }

        /// <summary>
        /// <see cref="IFinaleRoutePolicy.TryGetForcedRoute"/>; false with
        /// <paramref name="routeIndex"/> = -1 and an empty name when absent.
        /// </summary>
        public static bool TryGetForcedRoute(out int routeIndex, out string constellationName)
        {
            routeIndex = -1;
            constellationName = string.Empty;

            if (!TryGet(out IFinaleRoutePolicy policy))
                return false;

            try
            {
                if (!policy.TryGetForcedRoute(out int index, out string name))
                    return false;

                routeIndex = index;
                constellationName = name ?? string.Empty;
                return routeIndex >= 0;
            }
            catch (Exception ex)
            {
                Warn("tryGetForcedRoute", ex);
                routeIndex = -1;
                constellationName = string.Empty;
                return false;
            }
        }

        /// <summary>
        /// <see cref="IFinaleRoutePolicy.IsRouteVisibleInCatalogue"/>; <c>true</c> when absent —
        /// nothing is hidden.
        /// </summary>
        public static bool IsRouteVisibleInCatalogue(int routeIndex, object level) =>
            Read("isRouteVisible", p => p.IsRouteVisibleInCatalogue(routeIndex, level), true);

        /// <summary>
        /// <see cref="IFinaleRoutePolicy.IsHiddenConstellationName"/>; false when absent.
        /// </summary>
        public static bool IsHiddenConstellationName(string displayName) =>
            Read("isHiddenConstellation", p => p.IsHiddenConstellationName(displayName), false);

        /// <summary><see cref="IFinaleRoutePolicy.IsHiddenMoonName"/>; false when absent.</summary>
        public static bool IsHiddenMoonName(string moonName) =>
            Read("isHiddenMoon", p => p.IsHiddenMoonName(moonName), false);

        /// <summary>
        /// <see cref="IFinaleRoutePolicy.ShouldBlockRouteAttempt"/>; false when absent — every
        /// route is takeable.
        /// </summary>
        public static bool ShouldBlockRouteAttempt(int requestedLevelIndex) =>
            Read("shouldBlockRoute", p => p.ShouldBlockRouteAttempt(requestedLevelIndex), false);

        /// <summary>
        /// <see cref="IFinaleRoutePolicy.GetRouteDenialText"/>, or an empty string when absent or
        /// when the provider returned nothing. A caller that gets an empty string supplies its
        /// own wording; it must never print the empty string.
        /// </summary>
        public static string GetRouteDenialText(int requestedLevelIndex) =>
            Read(
                "routeDenialText",
                p => p.GetRouteDenialText(requestedLevelIndex) ?? string.Empty,
                string.Empty)
            ?? string.Empty;

        private static bool TryGet(out IFinaleRoutePolicy policy) =>
            ModuleCapabilityRegistry.TryGet(ModuleCapabilities.FinaleRoutePolicy, out policy);

        private static T Read<T>(string warnKey, Func<IFinaleRoutePolicy, T> read, T absent)
        {
            if (!TryGet(out IFinaleRoutePolicy policy))
                return absent;

            try
            {
                return read(policy);
            }
            catch (Exception ex)
            {
                Warn(warnKey, ex);
                return absent;
            }
        }

        private static void Warn(string warnKey, Exception ex)
        {
            ModuleDiagnostics.WarnOnce(
                "finaleRoutes." + warnKey,
                $"[FinaleRoutes] '{warnKey}' failed: {ex.GetType().Name}: {ex.Message}. "
                + "Answering as though no finale policy were installed.");
        }
    }
}
