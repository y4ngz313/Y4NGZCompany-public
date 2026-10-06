using System;
using System.Collections.Generic;
using Y4NGZCore.Modules;

namespace Y4NGZCompany.Core
{
    /// <summary>
    /// One route in the custom terminal's moon catalogue, as companion mods see it.
    ///
    /// <para><b>Why this type is in Y4NGZCore under the <c>Y4NGZCompany.Core</c> namespace
    /// (#613 task 2.1).</b> It is the return element of
    /// <c>Y4NGZCompany.Core.RouteFeatureApi.GetRouteCatalog()</c>, which after the split exists
    /// in two assemblies — the real implementation in Y4NGZShipSystems.dll, and the
    /// reflection-compatibility facade Y4NGZUpgrades' Lucky-8 resolves on the Y4NGZCompany
    /// assembly object. If each of those declared its own copy of this class the facade would
    /// have to translate every element, and a consumer holding one would get a different runtime
    /// type depending on which door it came through. One shared declaration in the assembly they
    /// both reference removes the question. The namespace is unchanged from the pre-split
    /// declaration, which is what keeps the versioned API's shape frozen.</para>
    ///
    /// <para>Lucky-8 reads these by property name off <c>item.GetType()</c>, so the names are
    /// the compatibility surface. Do not rename one without updating Y4NGZUpgrades in the same
    /// wave.</para>
    /// </summary>
    public sealed class RouteFeatureInfo
    {
        /// <summary>The vanilla route index this moon is bought with.</summary>
        public int RouteIndex { get; }

        /// <summary>The moon's <c>SelectableLevel.levelID</c>.</summary>
        public int LevelId { get; }

        /// <summary>Display name, never null.</summary>
        public string MoonName { get; }

        /// <summary>Stable key of the constellation the route was found under, never null.</summary>
        public string ConstellationKey { get; }

        /// <summary>Display name of that constellation, never null.</summary>
        public string ConstellationName { get; }

        /// <summary>True for the Company building moon.</summary>
        public bool IsCompanyMoon { get; }

        /// <summary>True for a moon with an interior facility — every moon but the Company's.</summary>
        public bool HasFacility { get; }

        /// <summary>Creates a catalogue entry. Null strings are normalised to empty.</summary>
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

    /// <summary>
    /// Whoever can enumerate the terminal's moon catalogue — Ship Systems, which owns the custom
    /// terminal. Registered under <see cref="ModuleCapabilities.RouteCatalog"/>.
    ///
    /// <para><b>Absent:</b> the catalogue is empty. Correct rather than merely safe — with no
    /// custom terminal installed there is no constellation catalogue to enumerate, and a
    /// consumer that gets nothing back correctly concludes it has no routes to decorate.</para>
    /// </summary>
    public interface IRouteCatalogProvider
    {
        /// <summary>
        /// Every route currently offered, de-duplicated by route index and ordered by it. Called
        /// from companion-mod code on demand; implementations that walk the scene should expect
        /// to be called more than once per frame.
        /// </summary>
        IReadOnlyList<RouteFeatureInfo> GetRouteCatalog();
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IRouteCatalogProvider"/>.
    /// </summary>
    public static class RouteCatalog
    {
        /// <summary>True when a catalogue owner is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.RouteCatalog);

        /// <summary>
        /// <see cref="IRouteCatalogProvider.GetRouteCatalog"/>, or an empty list when no owner is
        /// registered or the owner threw. Never null.
        /// </summary>
        public static IReadOnlyList<RouteFeatureInfo> Get()
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.RouteCatalog, out IRouteCatalogProvider provider))
            {
                return Array.Empty<RouteFeatureInfo>();
            }

            try
            {
                return provider.GetRouteCatalog() ?? (IReadOnlyList<RouteFeatureInfo>)Array.Empty<RouteFeatureInfo>();
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "routes.catalog",
                    $"[RouteCatalog] Provider threw: {ex.GetType().Name}: {ex.Message}");
                return Array.Empty<RouteFeatureInfo>();
            }
        }
    }

    /// <summary>
    /// The terminal's route-marker registry: a companion mod says "route 7 is special to me", and
    /// the terminal decorates it without knowing what the marker means.
    ///
    /// <para><b>Why the registry itself is in Y4NGZCore (#613 task 2.1)</b> rather than beside
    /// either <c>RouteFeatureApi</c>. There are two doors into this API after the split — the
    /// facade on the Y4NGZCompany assembly, which is the one Lucky-8's assembly-scan finds, and
    /// the real one in Y4NGZShipSystems, which is what the terminal session reads. A registry
    /// living behind either door would be invisible through the other: a marker registered by
    /// Lucky-8 would never be seen by the terminal that is supposed to draw it. Both doors share
    /// this one table, so a marker registered through either is active for both.</para>
    ///
    /// <para>Providers are arbitrary companion-mod delegates, so every read contains a throw and
    /// answers "not marked". Marker IDs are matched case-insensitively and trimmed, exactly as
    /// the pre-split implementation matched them.</para>
    /// </summary>
    public static class RouteMarkers
    {
        private static readonly object Gate = new object();

        private static readonly Dictionary<string, Func<int, bool>> Providers =
            new Dictionary<string, Func<int, bool>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Registers <paramref name="provider"/> under <paramref name="markerId"/>, replacing any
        /// provider already registered under it. False for a blank ID or a null provider.
        /// </summary>
        public static bool Register(string markerId, Func<int, bool> provider)
        {
            string key = Normalize(markerId);
            if (key.Length == 0 || provider == null)
                return false;

            lock (Gate)
                Providers[key] = provider;
            return true;
        }

        /// <summary>Withdraws <paramref name="markerId"/>. False when none was registered.</summary>
        public static bool Unregister(string markerId)
        {
            string key = Normalize(markerId);
            lock (Gate)
                return Providers.Remove(key);
        }

        /// <summary>True when a provider is registered for <paramref name="markerId"/>.</summary>
        public static bool HasProvider(string markerId)
        {
            lock (Gate)
                return Providers.ContainsKey(Normalize(markerId));
        }

        /// <summary>
        /// True when <paramref name="markerId"/>'s provider claims <paramref name="routeIndex"/>.
        /// False when nothing is registered for that marker, and false — reported once — when the
        /// provider threw.
        /// </summary>
        public static bool IsActive(string markerId, int routeIndex)
        {
            Func<int, bool> provider;
            lock (Gate)
            {
                if (!Providers.TryGetValue(Normalize(markerId), out provider))
                    return false;
            }

            try
            {
                return provider(routeIndex);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "routes.marker." + Normalize(markerId),
                    $"[RouteMarkers] Marker provider '{markerId}' failed: "
                    + $"{ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        /// <summary>Number of registered markers. Diagnostics and tests only.</summary>
        public static int ProviderCount
        {
            get { lock (Gate) return Providers.Count; }
        }

        /// <summary>
        /// Forgets every marker. For off-engine regression harnesses; the shipped runtime never
        /// calls it, because a marker belongs to its registrant's plugin lifetime.
        /// </summary>
        public static void ResetForTests()
        {
            lock (Gate)
                Providers.Clear();
        }

        private static string Normalize(string markerId) =>
            (markerId ?? string.Empty).Trim().ToLowerInvariant();
    }
}
