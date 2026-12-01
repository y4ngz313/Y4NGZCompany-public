using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The registry of HUD theme packages and the resolved renderer of every <see cref="HudSurface"/>
    /// for the active theme: the requested theme while its package is available, otherwise Vanilla. Under Immersive
    /// the active package draws its surfaces while <see cref="UiThemeState.CurrentHudTheme"/> reads Vanilla.
    ///
    /// <para><b>Resolve on change, read per frame.</b> Package availability is read on
    /// <see cref="Register"/> and <see cref="Refresh"/>, and renderers are read once per surface when
    /// the active package changes or on <see cref="RefreshRenderers"/>. <see cref="RendererFor"/>, <see cref="Available"/>,
    /// <see cref="IsAvailable"/> and <see cref="Version"/> are cached reads that never allocate, so a
    /// consumer may poll <see cref="Version"/> every frame instead of subscribing to <see cref="Changed"/>.</para>
    ///
    /// <para><b>Fallback.</b> A registry change re-resolves <see cref="UiThemeState.RequestedHudTheme"/>:
    /// the active theme is the requested one while its package is registered and available,
    /// otherwise Vanilla. The requested theme is never rewritten, so a package that registers or
    /// becomes available later takes over without a new publish.</para>
    ///
    /// <para>Main-thread API like <see cref="UiThemeState"/>. Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class HudThemePackages
    {
        private const string VanillaDisplayName = "Vanilla";
        private static readonly IReadOnlyList<HudTheme> VanillaOnly = Array.AsReadOnly(new[] { HudTheme.Vanilla });
        private static readonly HudThemePackage[] Packages = new HudThemePackage[HudThemes.SlotCount];
        private static readonly bool[] Availability = new bool[HudThemes.SlotCount];
        private static readonly HudSurfaceRenderer[] Renderers = new HudSurfaceRenderer[HudSurfaces.Count];
        private static IReadOnlyList<HudTheme> _available = VanillaOnly;
        private static HudThemePackage _active;

        /// <summary>
        /// Raised once after <see cref="Available"/>, the active theme or the active package changes, after
        /// <see cref="UiThemeState.SkinChanged"/>, with <see cref="RendererFor"/> and
        /// <see cref="HudSurfaceOwnership.OwnerOf"/> already answering for the new state, and once after
        /// <see cref="RefreshRenderers"/> caches a renderer that changed, with the owners already re-resolved.
        /// A refused registration, a refresh that flips nothing, a renderer refresh that changes no renderer and a
        /// publish that resolves to the same active theme and package raise nothing.
        /// Each subscriber is isolated so a failed reader cannot stop the others.
        /// </summary>
        public static event Action Changed;

        /// <summary>Increments each time <see cref="Changed"/> is raised; one int for per-frame pollers.</summary>
        public static int Version { get; private set; }

        /// <summary>
        /// Vanilla first, then every registered and available theme in enum order. A new list replaces
        /// this one on each change, so a held list is a stable snapshot.
        /// </summary>
        public static IReadOnlyList<HudTheme> Available => _available;

        /// <summary>
        /// The package drawing the active theme; null under Vanilla. Under Immersive it is Immersive's package while
        /// <see cref="UiThemeState.CurrentHudTheme"/> reads Vanilla.
        /// </summary>
        public static HudThemePackage Active => _active;

        /// <summary>True for Vanilla, and for a theme whose package is registered and available.</summary>
        public static bool IsAvailable(HudTheme theme)
        {
            if (theme == HudTheme.Vanilla)
                return true;
            uint slot = (uint)theme;
            return slot < (uint)Availability.Length && Availability[slot];
        }

        /// <summary>The theme that draws while <paramref name="requested"/> is requested: it while available, otherwise Vanilla.</summary>
        internal static HudTheme ActiveFor(HudTheme requested) => IsAvailable(requested) ? requested : HudTheme.Vanilla;

        /// <summary>"Vanilla" for Vanilla, the registered package's name, otherwise the enum name.</summary>
        public static string DisplayName(HudTheme theme)
        {
            if (theme == HudTheme.Vanilla)
                return VanillaDisplayName;
            uint slot = (uint)theme;
            HudThemePackage package = slot < (uint)Packages.Length ? Packages[slot] : null;
            return package != null ? package.DisplayName : theme.ToString();
        }

        /// <summary>
        /// The active package's renderer for <paramref name="surface"/>. Null means the consumer keeps
        /// its own vanilla drawing; so does an out-of-range surface. An array read.
        /// </summary>
        public static HudSurfaceRenderer RendererFor(HudSurface surface)
        {
            uint index = (uint)surface;
            return index < (uint)Renderers.Length ? Renderers[index] : null;
        }

        /// <summary>
        /// Registers <paramref name="package"/> for its theme, reads its availability and re-resolves the
        /// active theme. Returns false for null, or while a package (this one included) is already
        /// registered for that theme.
        /// </summary>
        public static bool Register(HudThemePackage package)
        {
            if (package == null)
                return false;
            int slot = (int)package.Theme;
            if (Packages[slot] != null)
                return false;

            Packages[slot] = package;
            bool available = ReadAvailability(package);
            Availability[slot] = available;
            if (available)
                RebuildAvailable();
            UiThemeState.ResolveHudTheme(available);
            return true;
        }

        /// <summary>
        /// Removes <paramref name="package"/> and re-resolves the active theme. Returns false unless
        /// this exact instance is the registered one.
        /// </summary>
        public static bool Unregister(HudThemePackage package)
        {
            if (package == null)
                return false;
            int slot = (int)package.Theme;
            if (!ReferenceEquals(Packages[slot], package))
                return false;

            bool wasAvailable = Availability[slot];
            Packages[slot] = null;
            Availability[slot] = false;
            if (wasAvailable)
                RebuildAvailable();
            UiThemeState.ResolveHudTheme(wasAvailable);
            return true;
        }

        /// <summary>
        /// Re-reads every registered package's availability, for a package whose bundle finished or
        /// failed loading. Re-resolves only when one flipped.
        /// </summary>
        public static void Refresh()
        {
            bool flipped = false;
            for (int slot = 0; slot < Packages.Length; slot++)
            {
                HudThemePackage package = Packages[slot];
                if (package == null)
                    continue;
                bool available = ReadAvailability(package);
                if (available == Availability[slot])
                    continue;
                Availability[slot] = available;
                flipped = true;
            }
            if (!flipped)
                return;

            RebuildAvailable();
            UiThemeState.ResolveHudTheme(true);
        }

        /// <summary>
        /// Re-reads every surface's renderer from the active package, for a package whose answer to
        /// <see cref="HudThemePackage.GetRenderer"/> changed without a change of package. When a cached renderer
        /// changed, re-resolves surface ownership and then raises <see cref="Changed"/> once, so every surface
        /// re-syncs to it; nothing under Vanilla or when every renderer is the same instance.
        /// </summary>
        public static void RefreshRenderers()
        {
            HudThemePackage package = _active;
            if (package == null)
                return;

            bool changed = false;
            for (int i = 0; i < Renderers.Length; i++)
            {
                HudSurfaceRenderer renderer = ReadRenderer(package, (HudSurface)i);
                if (ReferenceEquals(renderer, Renderers[i]))
                    continue;
                Renderers[i] = renderer;
                changed = true;
            }
            if (!changed)
                return;

            HudSurfaceOwnership.OnRenderersChanged();
            RaiseChanged();
        }

        /// <summary>
        /// Drops every package, the cached renderers, <see cref="Version"/> and every
        /// <see cref="Changed"/> subscriber, then re-resolves <see cref="UiThemeState"/>. For off-engine
        /// regression harnesses; the shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            Array.Clear(Packages, 0, Packages.Length);
            Array.Clear(Availability, 0, Availability.Length);
            Array.Clear(Renderers, 0, Renderers.Length);
            _available = VanillaOnly;
            _active = null;
            Version = 0;
            Changed = null;
            UiThemeState.ResolveHudTheme(false);
        }

        /// <summary>
        /// Step 2 of <see cref="UiThemeState"/>'s re-resolve: caches the renderers of the package drawing
        /// <paramref name="active"/> when that package instance changed. Returns whether it changed.
        /// A package belongs to one theme, so this also covers a change of the active theme.
        /// </summary>
        internal static bool ResolveActive(HudTheme active)
        {
            HudThemePackage package = active == HudTheme.Vanilla ? null : Packages[(int)active];
            if (ReferenceEquals(package, _active))
                return false;

            _active = package;
            for (int i = 0; i < Renderers.Length; i++)
                Renderers[i] = package != null ? ReadRenderer(package, (HudSurface)i) : null;
            return true;
        }

        /// <summary>Step 5 of <see cref="UiThemeState"/>'s re-resolve: bumps <see cref="Version"/> and notifies.</summary>
        internal static void RaiseChanged()
        {
            Version++;
            Action handlers = Changed;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback)();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Y4NGZCore] HUD theme package reader failed: {ex.Message}");
                }
            }
        }

        private static void RebuildAvailable()
        {
            int count = 1;
            for (int slot = 0; slot < Availability.Length; slot++)
            {
                if (Availability[slot])
                    count++;
            }

            var themes = new HudTheme[count];
            themes[0] = HudTheme.Vanilla;
            int next = 1;
            for (int slot = 0; slot < Availability.Length; slot++)
            {
                if (Availability[slot])
                    themes[next++] = (HudTheme)slot;
            }
            _available = Array.AsReadOnly(themes);
        }

        private static bool ReadAvailability(HudThemePackage package)
        {
            try
            {
                return package.IsAvailable;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Y4NGZCore] HUD theme package '{package.DisplayName}' availability check failed; treating it as unavailable: {ex.Message}");
                return false;
            }
        }

        private static HudSurfaceRenderer ReadRenderer(HudThemePackage package, HudSurface surface)
        {
            try
            {
                return package.GetRenderer(surface);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Y4NGZCore] HUD theme package '{package.DisplayName}' renderer for {surface} failed; keeping vanilla: {ex.Message}");
                return null;
            }
        }
    }
}
