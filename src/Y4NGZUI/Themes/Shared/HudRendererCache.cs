using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 (H1): one renderer instance per <see cref="HudSurface"/>, made on first request from a
    /// factory map and reused after. <see cref="HudThemePackages"/> compares renderers by reference,
    /// so a package that hands out the same instance never forces a re-attach. Engine-free: only
    /// Core's surface and renderer types.
    /// </summary>
    internal sealed class HudRendererCache
    {
        private readonly Func<HudSurfaceRenderer>[] _factories = new Func<HudSurfaceRenderer>[HudSurfaces.Count];
        private readonly HudSurfaceRenderer[] _renderers = new HudSurfaceRenderer[HudSurfaces.Count];

        /// <summary>Copies <paramref name="factories"/>; a null factory leaves that surface vanilla.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="factories"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A key is not a defined surface.</exception>
        internal HudRendererCache(IReadOnlyDictionary<HudSurface, Func<HudSurfaceRenderer>> factories)
        {
            if (factories == null)
                throw new ArgumentNullException(nameof(factories));

            foreach (KeyValuePair<HudSurface, Func<HudSurfaceRenderer>> entry in factories)
            {
                uint index = (uint)entry.Key;
                if (index >= (uint)_factories.Length)
                    throw new ArgumentOutOfRangeException(nameof(factories), entry.Key, "Not a defined HUD surface.");
                _factories[index] = entry.Value;
            }
        }

        /// <summary>True when a factory is mapped for <paramref name="surface"/>.</summary>
        internal bool Has(HudSurface surface)
        {
            uint index = (uint)surface;
            return index < (uint)_factories.Length && _factories[index] != null;
        }

        /// <summary>
        /// The cached renderer for <paramref name="surface"/>, made by its factory on the first call.
        /// Null for an unmapped or undefined surface, and for a factory that returned null (asked
        /// again next time). A throwing factory propagates and caches nothing.
        /// </summary>
        internal HudSurfaceRenderer Get(HudSurface surface)
        {
            uint index = (uint)surface;
            if (index >= (uint)_renderers.Length)
                return null;

            HudSurfaceRenderer renderer = _renderers[index];
            if (renderer != null)
                return renderer;

            Func<HudSurfaceRenderer> factory = _factories[index];
            if (factory == null)
                return null;

            renderer = factory();
            _renderers[index] = renderer;
            return renderer;
        }
    }
}
