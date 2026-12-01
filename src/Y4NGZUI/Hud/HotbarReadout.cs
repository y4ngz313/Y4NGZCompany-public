using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>A hotbar view that can draw the ammo provider's readout (spare rounds, pull prompt, throwable slot).</summary>
    internal interface IHotbarReadoutView
    {
        /// <summary>True while every part the readout draws on is present.</summary>
        bool DrawsReadout { get; }
    }

    /// <summary>
    /// Whether Y4NGZUI draws the hotbar ammo provider's readout right now, behind
    /// <see cref="HotbarAmmoProvider.OwnsAmmoReadout"/>. The view that draws it claims itself with the renderer that built
    /// it and releases itself when it stops drawing. Read on demand: the renderer compare makes a theme switch read false
    /// before the old view is torn down, and the surface owner makes another mod taking the Hotbar read false at once.
    /// Alpha (idle fade, hidden HUD) does not enter it. Engine-free.
    /// </summary>
    internal static class HotbarReadout
    {
        private static IHotbarReadoutView _view;
        private static object _renderer;

        /// <summary>Makes <paramref name="view"/>, built by <paramref name="renderer"/>, the view that draws the readout.</summary>
        internal static void Claim(IHotbarReadoutView view, object renderer)
        {
            _view = view;
            _renderer = renderer;
        }

        /// <summary>Drops <paramref name="view"/> when it is the claimed one; any other view changes nothing.</summary>
        internal static void Release(IHotbarReadoutView view)
        {
            if (_view == null || !ReferenceEquals(_view, view))
                return;
            _view = null;
            _renderer = null;
        }

        internal static void Reset()
        {
            _view = null;
            _renderer = null;
        }

        /// <summary>
        /// True while the provider binds the readout (<paramref name="feedBound"/>), the local player is not holding a
        /// utility-slot item the provider answers for (<paramref name="utilityFed"/>: the hotbar draws no readout for that
        /// slot, so the provider's own counter does), the claimed view draws it, its renderer is the Hotbar's current
        /// renderer and Y4NGZUI owns the Hotbar.
        /// </summary>
        internal static bool Owns(bool feedBound, bool utilityFed)
        {
            IHotbarReadoutView view = _view;
            object renderer = _renderer;
            return feedBound && !utilityFed && view != null && renderer != null && view.DrawsReadout
                && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), renderer)
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Hotbar);
        }
    }
}
