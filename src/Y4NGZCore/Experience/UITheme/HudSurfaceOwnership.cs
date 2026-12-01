using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The local preference for ownership of a HUD surface.</summary>
    public enum HudSurfaceMode
    {
        /// <summary>Yield to a loaded known owner, otherwise use Y4NGZUI.</summary>
        Auto = 0,

        /// <summary>Use Y4NGZUI regardless of known third-party owners.</summary>
        On = 1,

        /// <summary>Leave the surface stock.</summary>
        Off = 2
    }

    /// <summary>The kind of renderer that owns a HUD surface.</summary>
    public enum HudSurfaceOwnerKind
    {
        /// <summary>The stock HUD owns the surface.</summary>
        Stock = 0,

        /// <summary>Y4NGZUI owns the surface.</summary>
        Y4ngzUi = 1,

        /// <summary>A known third-party plugin owns the surface.</summary>
        ThirdParty = 2
    }

    /// <summary>A resolved surface owner, compared by kind and ordinal plugin id.</summary>
    public readonly struct HudSurfaceOwner : IEquatable<HudSurfaceOwner>
    {
        /// <summary>The kind of renderer that owns this surface.</summary>
        public HudSurfaceOwnerKind Kind { get; }

        /// <summary>The known plugin id for a third-party owner, otherwise null.</summary>
        public string OwnerId { get; }

        /// <summary>The stock HUD owner.</summary>
        public static HudSurfaceOwner Stock => default;

        /// <summary>The Y4NGZUI owner.</summary>
        public static HudSurfaceOwner Y4ngzUi => new HudSurfaceOwner(HudSurfaceOwnerKind.Y4ngzUi, null);

        private HudSurfaceOwner(HudSurfaceOwnerKind kind, string ownerId)
        {
            Kind = kind;
            OwnerId = ownerId;
        }

        /// <summary>Creates an owner for a known third-party plugin id.</summary>
        public static HudSurfaceOwner ThirdParty(string ownerId)
        {
            return new HudSurfaceOwner(HudSurfaceOwnerKind.ThirdParty, ownerId);
        }

        /// <summary>Compares owner kinds and plugin ids using ordinal equality.</summary>
        public bool Equals(HudSurfaceOwner other)
        {
            return Kind == other.Kind && string.Equals(OwnerId, other.OwnerId, StringComparison.Ordinal);
        }

        /// <summary>Compares this owner with another boxed owner.</summary>
        public override bool Equals(object obj)
        {
            return obj is HudSurfaceOwner other && Equals(other);
        }

        /// <summary>Returns a hash consistent with ordinal plugin-id equality.</summary>
        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)Kind * 397) ^ (OwnerId == null ? 0 : StringComparer.Ordinal.GetHashCode(OwnerId));
            }
        }

        /// <summary>Compares two resolved owners.</summary>
        public static bool operator ==(HudSurfaceOwner left, HudSurfaceOwner right) => left.Equals(right);

        /// <summary>Reports whether two resolved owners differ.</summary>
        public static bool operator !=(HudSurfaceOwner left, HudSurfaceOwner right) => !left.Equals(right);

        /// <summary>Names the owner kind and, for third parties, its plugin id.</summary>
        public override string ToString()
        {
            switch (Kind)
            {
                case HudSurfaceOwnerKind.Y4ngzUi:
                    return "Y4ngzUi";
                case HudSurfaceOwnerKind.ThirdParty:
                    return $"ThirdParty({OwnerId})";
                default:
                    return "Stock";
            }
        }
    }

    /// <summary>Client-local arbitration of independently owned HUD surfaces.</summary>
    public static class HudSurfaceOwnership
    {
        private static readonly List<(HudSurfaceOwner Owner, Func<bool> IsLoaded)>[] KnownOwners =
            new List<(HudSurfaceOwner Owner, Func<bool> IsLoaded)>[HudSurfaces.Count];
        private static readonly HudSurfaceOwner[] Owners = new HudSurfaceOwner[HudSurfaces.Count];
        // #1882 C2: the loaded third party each surface's stock-level features yield to (ThirdPartyOwnerOf).
        private static readonly HudSurfaceOwner[] ThirdPartyOwners = new HudSurfaceOwner[HudSurfaces.Count];
        // Surfaces whose ModeProvider call is failing: one warning per surface per failure burst.
        private static readonly bool[] ModeFailing = new bool[HudSurfaces.Count];
        // The active theme (UiThemeState's): requested while its package is available, else Vanilla.
        private static HudTheme _theme = HudTheme.Vanilla;
        private static bool _resolved;

        /// <summary>
        /// Raised once after a resolution changes any owner (<see cref="OwnerOf"/> or
        /// <see cref="ThirdPartyOwnerOf"/>). The first lazy fill is silent;
        /// one throwing subscriber does not prevent the others from observing the change.
        /// </summary>
        public static event Action OwnershipChanged;

        /// <summary>
        /// Provides each surface's preference; null means Auto for every surface. A throwing provider
        /// counts as Auto for that surface, with one warning until it answers again.
        /// </summary>
        public static Func<HudSurface, HudSurfaceMode> ModeProvider { get; set; }

        /// <summary>Checks plugin ids at resolution time; null means no known plugin is loaded.</summary>
        public static Func<string, bool> PluginLoadedProbe { get; set; }

        /// <summary>
        /// Registers a known owner in priority order. Returns false for an invalid surface, a blank id,
        /// or a duplicate surface/id pair (ordinal-ignore-case). Re-resolves only after the first fill.
        /// </summary>
        public static bool RegisterKnownOwner(HudSurface surface, string ownerId, Func<bool> isLoaded = null)
        {
            if ((uint)surface >= HudSurfaces.Count || string.IsNullOrWhiteSpace(ownerId))
                return false;

            int index = (int)surface;
            List<(HudSurfaceOwner Owner, Func<bool> IsLoaded)> registrations = KnownOwners[index];
            if (registrations == null)
            {
                registrations = new List<(HudSurfaceOwner Owner, Func<bool> IsLoaded)>();
                KnownOwners[index] = registrations;
            }
            else
            {
                for (int i = 0; i < registrations.Count; i++)
                {
                    if (string.Equals(registrations[i].Owner.OwnerId, ownerId, StringComparison.OrdinalIgnoreCase))
                        return false;
                }
            }

            registrations.Add((HudSurfaceOwner.ThirdParty(ownerId), isLoaded));
            if (_resolved)
                Resolve();
            return true;
        }

        /// <summary>
        /// Returns the cached owner, silently resolving on first use. Invalid surfaces return Stock.
        /// Subsequent queries are allocation-free array reads.
        /// </summary>
        public static HudSurfaceOwner OwnerOf(HudSurface surface)
        {
            if ((uint)surface >= HudSurfaces.Count)
                return HudSurfaceOwner.Stock;
            if (!_resolved)
                ResolveOwners(false);
            return Owners[(int)surface];
        }

        /// <summary>Whether Y4NGZUI owns the requested surface.</summary>
        public static bool IsOwnedByY4ngzUi(HudSurface surface)
        {
            return OwnerOf(surface).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        }

        /// <summary>
        /// The loaded third party a surface's stock-level features yield to, cached in the same pass as
        /// <see cref="OwnerOf"/>. On a surface the active theme draws it is <see cref="OwnerOf"/> when that is a third
        /// party, else Stock. On every other surface (every surface under Vanilla, and under Immersive each one its
        /// package does not render), where <see cref="OwnerOf"/> is Stock, it is the first loaded registered third
        /// party in registration order (the coverage modes are not consulted), else Stock. Invalid surfaces return
        /// Stock; reads are allocation-free.
        /// </summary>
        public static HudSurfaceOwner ThirdPartyOwnerOf(HudSurface surface)
        {
            if ((uint)surface >= HudSurfaces.Count)
                return HudSurfaceOwner.Stock;
            if (!_resolved)
                ResolveOwners(false);
            return ThirdPartyOwners[(int)surface];
        }

        /// <summary>Recomputes every surface and notifies once if any resolved owner changes.</summary>
        public static void Resolve()
        {
            ResolveOwners(true);
        }

        /// <summary>
        /// Stores the active theme after an active-theme or package change and re-resolves once resolved, raising
        /// <see cref="OwnershipChanged"/> only when an owner moved.
        /// </summary>
        internal static void OnThemeChanged(HudTheme active)
        {
            _theme = active;
            if (_resolved)
                Resolve();
        }

        /// <summary>
        /// Re-resolves after the active package's renderers changed without a package change, once resolved and
        /// only under Immersive, the one theme whose owners read renderers; <see cref="OwnershipChanged"/> is raised
        /// only when an owner moved.
        /// </summary>
        internal static void OnRenderersChanged()
        {
            if (_resolved && _theme == HudTheme.Immersive)
                Resolve();
        }

        private static void ResolveOwners(bool notify)
        {
            bool changed = false;
            for (int i = 0; i < Owners.Length; i++)
            {
                HudSurface surface = (HudSurface)i;
                bool themed = IsThemed(surface);
                HudSurfaceOwner owner = themed ? ResolveOwner(surface) : HudSurfaceOwner.Stock;
                if (Owners[i] != owner)
                {
                    Owners[i] = owner;
                    changed = true;
                }

                HudSurfaceOwner thirdParty = !themed
                    ? FirstLoadedThirdParty(surface)
                    : owner.Kind == HudSurfaceOwnerKind.ThirdParty ? owner : HudSurfaceOwner.Stock;
                if (ThirdPartyOwners[i] != thirdParty)
                {
                    ThirdPartyOwners[i] = thirdParty;
                    changed = true;
                }
            }
            _resolved = true;

            Action handlers = OwnershipChanged;
            if (!notify || !changed || handlers == null)
                return;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback)();
                }
                catch (Exception)
                {
                    // A broken reader cannot block another.
                }
            }
        }

        // Whether the active theme draws the surface: every surface under Hairline, under Immersive only the ones its
        // package renders, none under Vanilla. Every other surface resolves as under Vanilla.
        private static bool IsThemed(HudSurface surface) =>
            _theme != HudTheme.Vanilla
            && (_theme != HudTheme.Immersive || HudThemePackages.RendererFor(surface) != null);

        // The owner of a surface the active theme draws: the coverage mode, then the first loaded third party, else Y4NGZUI.
        private static HudSurfaceOwner ResolveOwner(HudSurface surface)
        {
            HudSurfaceMode mode = ModeOf(surface);
            if (mode == HudSurfaceMode.Off)
                return HudSurfaceOwner.Stock;
            if (mode == HudSurfaceMode.On)
                return HudSurfaceOwner.Y4ngzUi;

            HudSurfaceOwner known = FirstLoadedThirdParty(surface);
            return known.Kind == HudSurfaceOwnerKind.ThirdParty ? known : HudSurfaceOwner.Y4ngzUi;
        }

        // The first registered owner whose check (or, without one, PluginLoadedProbe) says it is loaded, else Stock.
        private static HudSurfaceOwner FirstLoadedThirdParty(HudSurface surface)
        {
            List<(HudSurfaceOwner Owner, Func<bool> IsLoaded)> registrations = KnownOwners[(int)surface];
            if (registrations == null)
                return HudSurfaceOwner.Stock;

            for (int i = 0; i < registrations.Count; i++)
            {
                var registration = registrations[i];
                bool loaded;
                try
                {
                    loaded = registration.IsLoaded != null
                        ? registration.IsLoaded()
                        : PluginLoadedProbe?.Invoke(registration.Owner.OwnerId) == true;
                }
                catch (Exception)
                {
                    loaded = false;
                }
                if (loaded)
                    return registration.Owner;
            }
            return HudSurfaceOwner.Stock;
        }

        private static HudSurfaceMode ModeOf(HudSurface surface)
        {
            Func<HudSurface, HudSurfaceMode> provider = ModeProvider;
            if (provider == null)
                return HudSurfaceMode.Auto;

            int index = (int)surface;
            try
            {
                HudSurfaceMode mode = provider(surface);
                ModeFailing[index] = false;
                return mode;
            }
            catch (Exception ex)
            {
                // A third-party settings reader runs inside every theme change (package Register,
                // Refresh, publish); its failure must not abort the change half-applied.
                if (!ModeFailing[index])
                {
                    ModeFailing[index] = true;
                    Debug.LogWarning($"[Y4NGZCore] HUD surface mode for {surface} failed; treating it as Auto: {ex.Message}");
                }
                return HudSurfaceMode.Auto;
            }
        }

        /// <summary>Clears registrations, providers, subscribers and cached owners for off-engine harnesses.</summary>
        public static void ResetForTests()
        {
            Array.Clear(KnownOwners, 0, KnownOwners.Length);
            Array.Clear(Owners, 0, Owners.Length);
            Array.Clear(ThirdPartyOwners, 0, ThirdPartyOwners.Length);
            Array.Clear(ModeFailing, 0, ModeFailing.Length);
            ModeProvider = null;
            PluginLoadedProbe = null;
            OwnershipChanged = null;
            _theme = HudTheme.Vanilla;
            _resolved = false;
        }
    }
}
