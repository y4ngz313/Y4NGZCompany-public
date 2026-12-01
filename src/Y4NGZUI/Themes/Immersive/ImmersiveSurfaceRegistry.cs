using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// A renderer of a surface the Immersive frame draws. <see cref="HasLiveAttachment"/> answers as a prefab renderer's
    /// <c>HasLiveAttachment</c> does, so the hide-only claim on a carried surface (the clock's compass) follows the
    /// frame's carrier.
    /// </summary>
    internal abstract class VisorFrameRenderer : HudSurfaceRenderer
    {
        /// <summary>True while an attachment it made is not disposed and its objects were not destroyed with the glass layer.</summary>
        internal abstract bool HasLiveAttachment { get; }
    }

    /// <summary>
    /// Registers the <see cref="VisorFrameRenderer"/> it marks for <see cref="Surface"/>. <see cref="Carries"/> names a
    /// surface its view draws as well (the clock's compass): no other renderer may register or carry that surface, and
    /// the theme package hides its stock view while the carrier holds a live attachment.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    internal sealed class ImmersiveSurfaceAttribute : Attribute
    {
        /// <summary><see cref="Carries"/> of a renderer that carries nothing: no <see cref="HudSurface"/> value.</summary>
        internal const HudSurface Nothing = (HudSurface)(-1);

        internal ImmersiveSurfaceAttribute(HudSurface surface)
        {
            Surface = surface;
        }

        internal HudSurface Surface { get; }

        public HudSurface Carries { get; set; } = Nothing;
    }

    /// <summary>
    /// The Immersive frame's renderers, each registered by its <see cref="ImmersiveSurfaceAttribute"/>, and the gate
    /// <see cref="ImmersiveThemePackage"/> hands them out under: while <c>draws</c> reads true the package resolves each
    /// of its frame surfaces here. Engine-free, so the package's switch runs off-engine; the plugin's one instance scans
    /// its own assembly (<see cref="Scan"/>) and reads <c>ImmersiveFrame.Draws</c>. Lookups allocate nothing.
    /// </summary>
    internal sealed class ImmersiveSurfaceRegistry
    {
        private readonly Func<bool> _draws;
        private readonly VisorFrameRenderer[] _renderers = new VisorFrameRenderer[HudSurfaces.Count]; // by surface
        private readonly VisorFrameRenderer[] _owners = new VisorFrameRenderer[HudSurfaces.Count]; // registered or carried
        private Assembly _pending; // scanned on the first For while the frame draws

        /// <summary>Registers <paramref name="renderers"/>, each by its attribute.</summary>
        /// <exception cref="ArgumentNullException">An argument or a renderer is null.</exception>
        /// <exception cref="ArgumentException">A renderer's type has no <see cref="ImmersiveSurfaceAttribute"/>, or it names no <see cref="HudSurface"/>.</exception>
        /// <exception cref="InvalidOperationException">Two renderers register or carry one surface; the message names both types.</exception>
        internal ImmersiveSurfaceRegistry(Func<bool> draws, IEnumerable<VisorFrameRenderer> renderers)
            : this(draws)
        {
            Add(renderers ?? throw new ArgumentNullException(nameof(renderers)));
        }

        private ImmersiveSurfaceRegistry(Func<bool> draws)
        {
            _draws = draws ?? throw new ArgumentNullException(nameof(draws));
        }

        /// <summary>
        /// A registry of one instance of every attributed, non-abstract <see cref="VisorFrameRenderer"/> type in
        /// <paramref name="assembly"/> with a parameterless constructor, found on the first <see cref="For"/> while
        /// <paramref name="draws"/> reads true, so it never scans while the frame does not draw. A partly loadable
        /// assembly gives the types that loaded. Any other failure logs one error and leaves the registry empty, so
        /// Vanilla draws every surface; the scan logs one line naming what it found.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        internal static ImmersiveSurfaceRegistry Scan(Func<bool> draws, Assembly assembly) =>
            new ImmersiveSurfaceRegistry(draws) { _pending = assembly ?? throw new ArgumentNullException(nameof(assembly)) };

        /// <summary>The renderer registered for <paramref name="surface"/> while the frame draws; null otherwise and for every other surface.</summary>
        internal VisorFrameRenderer For(HudSurface surface) => Drawn() ? Of(_renderers, surface) : null;

        /// <summary>True while the frame draws; the package gates the surfaces it holds itself (the player menu) on it.</summary>
        internal bool Draws => Drawn();

        /// <summary>
        /// True while the renderer registered for <paramref name="surface"/> holds a live attachment; false for every
        /// other surface. Never scans: before the scan nothing is made, so nothing is live.
        /// </summary>
        internal bool Carries(HudSurface surface)
        {
            VisorFrameRenderer renderer = Of(_renderers, surface);
            return renderer != null && renderer.HasLiveAttachment;
        }

        private bool Drawn()
        {
            if (!_draws())
                return false;
            if (_pending != null)
                Load();
            return true;
        }

        private static VisorFrameRenderer Of(VisorFrameRenderer[] bySurface, HudSurface surface) =>
            (uint)surface < (uint)bySurface.Length ? bySurface[(int)surface] : null;

        private void Load()
        {
            Assembly assembly = _pending;
            _pending = null;
            Stopwatch watch = Stopwatch.StartNew();
            try
            {
                Add(Discover(assembly));
            }
            catch (Exception e)
            {
                Array.Clear(_renderers, 0, _renderers.Length);
                Array.Clear(_owners, 0, _owners.Length);
                UiPlugin.Log?.LogError("Immersive surfaces: the scan failed, so Vanilla draws every surface: " + e);
                return;
            }

            string line = $"Immersive surfaces: {Describe()} in {watch.Elapsed.TotalMilliseconds:F1} ms";
            if (Array.Exists(_renderers, renderer => renderer != null))
                UiPlugin.Log?.LogInfo(line);
            else
                UiPlugin.Log?.LogError(line + ", so Vanilla draws every surface");
        }

        private static List<VisorFrameRenderer> Discover(Assembly assembly)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e) when (e.Types != null)
            {
                types = e.Types;
                Exception first = e.LoaderExceptions != null ? Array.Find(e.LoaderExceptions, loader => loader != null) : null;
                UiPlugin.Log?.LogWarning("Immersive surfaces: some types did not load, so the scan uses those that did; the first "
                    + "loader exception: " + (first != null ? first.GetType().FullName + ": " + first.Message : "none given"));
            }

            var found = new List<VisorFrameRenderer>(4);
            foreach (Type type in types)
            {
                if (type == null || type.IsAbstract || type.ContainsGenericParameters
                    || !typeof(VisorFrameRenderer).IsAssignableFrom(type) || Registration(type) == null)
                    continue;
                ConstructorInfo constructor = type.GetConstructor(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (constructor != null)
                    found.Add((VisorFrameRenderer)constructor.Invoke(null));
            }

            return found;
        }

        private void Add(IEnumerable<VisorFrameRenderer> renderers)
        {
            foreach (VisorFrameRenderer renderer in renderers)
            {
                if (renderer == null)
                    throw new ArgumentNullException(nameof(renderers), "A renderer is null.");
                ImmersiveSurfaceAttribute registration = Registration(renderer.GetType())
                    ?? throw new ArgumentException(renderer.GetType().FullName + " has no [ImmersiveSurface].", nameof(renderers));
                Own(registration.Surface, renderer);
                _renderers[(int)registration.Surface] = renderer;
                if (registration.Carries != ImmersiveSurfaceAttribute.Nothing)
                    Own(registration.Carries, renderer);
            }
        }

        private void Own(HudSurface surface, VisorFrameRenderer renderer)
        {
            if ((uint)surface >= (uint)_owners.Length)
                throw new ArgumentException(renderer.GetType().FullName + " names no HUD surface: " + (int)surface + ".");
            VisorFrameRenderer owner = _owners[(int)surface];
            if (owner != null)
                throw new InvalidOperationException(
                    $"Immersive surface {surface}: {owner.GetType().FullName} and {renderer.GetType().FullName} both draw it.");
            _owners[(int)surface] = renderer;
        }

        private static ImmersiveSurfaceAttribute Registration(Type type) =>
            type.GetCustomAttribute<ImmersiveSurfaceAttribute>(false);

        // "Clock (+Compass), Hotbar": each registered surface with what it carries, by name; "none" when empty.
        private string Describe()
        {
            var names = new List<string>(4);
            for (int surface = 0; surface < _renderers.Length; surface++)
            {
                VisorFrameRenderer renderer = _renderers[surface];
                if (renderer == null)
                    continue;
                string name = ((HudSurface)surface).ToString();
                for (int carried = 0; carried < _owners.Length; carried++)
                {
                    if (carried != surface && ReferenceEquals(_owners[carried], renderer))
                        name += " (+" + (HudSurface)carried + ")";
                }

                names.Add(name);
            }

            names.Sort(StringComparer.Ordinal);
            return names.Count > 0 ? string.Join(", ", names) : "none";
        }
    }
}
