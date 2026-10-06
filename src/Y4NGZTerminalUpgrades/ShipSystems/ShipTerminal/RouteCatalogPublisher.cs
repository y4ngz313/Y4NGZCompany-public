using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Core;
using Y4NGZCore.Modules;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    /// <summary>
    /// Publishes the custom terminal's moon catalogue to Y4NGZCore, so companion mods can read it
    /// without this assembly being on their reference or probe list.
    ///
    /// <para><b>#613 task 2.1 — why this is not called <c>RouteFeatureApi</c>.</b> That is the
    /// name Y4NGZUpgrades' Lucky-8 resolves, and the split plan is explicit that the same full
    /// public type name must never be declared in both the old and the new assembly: a direct
    /// consumer referencing both gets CS0433, and an assembly-agnostic reflection scan gets an
    /// arbitrary one of the two. The plan's sanctioned strategy is instead an old-name Contracted
    /// facade delegating to a <em>differently named</em> canonical API in the new assembly. So
    /// <c>Y4NGZCompany.Core.RouteFeatureApi</c> is declared exactly once, in Y4NGZCompany.dll,
    /// where the probe looks — and this type is the canonical implementation it reaches through
    /// <see cref="RouteCatalog"/>.</para>
    ///
    /// <para><b>Where the shared state lives.</b> Neither here nor in the facade: the catalogue
    /// travels through <see cref="RouteCatalog"/> and the marker table is
    /// <see cref="RouteMarkers"/>, both in Y4NGZCore. That is what makes a marker registered by a
    /// companion mod through the facade the same marker this terminal reads when it decorates a
    /// route — two tables would have looked identical and never agreed.</para>
    /// </summary>
    internal static class RouteCatalogPublisher
    {
        private static bool _registered;

        /// <summary>
        /// Publishes <see cref="BuildCatalog"/> under
        /// <see cref="ModuleCapabilities.RouteCatalog"/>. Idempotent; called from
        /// <c>TerminalBootstrap.Initialize</c> once the custom terminal is known to be running,
        /// because a terminal that returned early has no catalogue to offer.
        /// </summary>
        internal static void EnsureRegistered()
        {
            if (_registered)
                return;

            _registered = ModuleCapabilityRegistry.Register(
                ModuleCapabilities.RouteCatalog, new Provider());
        }

        /// <summary>
        /// Every route the terminal currently offers, de-duplicated by route index and ordered by
        /// it. Empty when there is no <c>Terminal</c> in the scene.
        ///
        /// <para>Body unchanged from the pre-split <c>RouteFeatureApi.GetRouteCatalog</c>,
        /// including the <c>FindObjectOfType&lt;Terminal&gt;</c> — this is called on demand from
        /// companion-mod code, never per frame.</para>
        /// </summary>
        internal static IReadOnlyList<RouteFeatureInfo> BuildCatalog()
        {
            Terminal terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            if (terminal == null)
                return Array.Empty<RouteFeatureInfo>();

            var result = new List<RouteFeatureInfo>();
            foreach (ConstellationInfo constellation in MoonDataProvider.BuildConstellations(terminal))
            {
                if (constellation?.Routes == null)
                    continue;

                foreach (MoonRouteInfo route in constellation.Routes)
                {
                    if (route?.Level == null)
                        continue;

                    result.Add(new RouteFeatureInfo(
                        route.RouteIndex,
                        route.Level.levelID,
                        route.DisplayName,
                        constellation.Key,
                        constellation.Name,
                        MoonDataProvider.IsCompanyMoon(route.Level),
                        !MoonDataProvider.IsCompanyMoon(route.Level)));
                }
            }

            return result
                .GroupBy(route => route.RouteIndex)
                .Select(group => group.First())
                .OrderBy(route => route.RouteIndex)
                .ToArray();
        }

        /// <summary>True when any offered route carries <paramref name="markerId"/>.</summary>
        internal static bool HasAnyActiveMarker(string markerId)
        {
            IReadOnlyList<RouteFeatureInfo> routes = BuildCatalog();
            for (int i = 0; i < routes.Count; i++)
            {
                if (RouteMarkers.IsActive(markerId, routes[i].RouteIndex))
                    return true;
            }

            return false;
        }

        private sealed class Provider : IRouteCatalogProvider
        {
            public IReadOnlyList<RouteFeatureInfo> GetRouteCatalog() => BuildCatalog();
        }
    }
}
