using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using UnityEngine;

namespace Y4NGZCompany.Core
{
    /// <summary>Versioned route discovery and terminal-marker API for companion mods.</summary>
    public static class RouteFeatureApi
    {
        public const int ProtocolVersion = 1;

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Func<int, bool>> MarkerProviders =
            new Dictionary<string, Func<int, bool>>(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<RouteFeatureInfo> GetRouteCatalog()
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

        public static bool RegisterMarkerProvider(string markerId, Func<int, bool> provider)
        {
            string key = NormalizeMarkerId(markerId);
            if (key.Length == 0 || provider == null)
                return false;

            lock (Gate)
                MarkerProviders[key] = provider;
            return true;
        }

        public static bool UnregisterMarkerProvider(string markerId)
        {
            string key = NormalizeMarkerId(markerId);
            lock (Gate)
                return MarkerProviders.Remove(key);
        }

        internal static bool IsMarkerActive(string markerId, int routeIndex)
        {
            Func<int, bool> provider;
            lock (Gate)
            {
                if (!MarkerProviders.TryGetValue(NormalizeMarkerId(markerId), out provider))
                    return false;
            }

            try
            {
                return provider(routeIndex);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"[RouteFeatureApi] Marker provider '{markerId}' failed: {e.Message}");
                return false;
            }
        }

        internal static bool HasAnyActiveMarker(string markerId)
        {
            IReadOnlyList<RouteFeatureInfo> routes = GetRouteCatalog();
            for (int i = 0; i < routes.Count; i++)
            {
                if (IsMarkerActive(markerId, routes[i].RouteIndex))
                    return true;
            }
            return false;
        }

        internal static bool HasMarkerProvider(string markerId)
        {
            lock (Gate)
                return MarkerProviders.ContainsKey(NormalizeMarkerId(markerId));
        }

        private static string NormalizeMarkerId(string markerId)
        {
            return (markerId ?? string.Empty).Trim().ToLowerInvariant();
        }
    }

    public sealed class RouteFeatureInfo
    {
        public int RouteIndex { get; }
        public int LevelId { get; }
        public string MoonName { get; }
        public string ConstellationKey { get; }
        public string ConstellationName { get; }
        public bool IsCompanyMoon { get; }
        public bool HasFacility { get; }

        public RouteFeatureInfo(
            int routeIndex,
            int levelId,
            string moonName,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon,
            bool hasFacility)
        {
            RouteIndex = routeIndex;
            LevelId = levelId;
            MoonName = moonName ?? string.Empty;
            ConstellationKey = constellationKey ?? string.Empty;
            ConstellationName = constellationName ?? string.Empty;
            IsCompanyMoon = isCompanyMoon;
            HasFacility = hasFacility;
        }
    }
}
