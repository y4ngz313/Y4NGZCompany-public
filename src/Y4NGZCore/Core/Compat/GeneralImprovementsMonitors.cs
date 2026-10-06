using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// Single soft bridge to GeneralImprovements' monitor replacement
    /// ("UseBetterMonitors"). Everything in this assembly that paints, hides or
    /// measures a ship monitor surface asks this class first; before #599 three
    /// separate copies of the same reflection probe existed and each of them
    /// answered a slightly different question.
    ///
    /// What GI does with UseBetterMonitors on (verified against GI 1.5.5):
    ///  - it instantiates <c>MonitorWall/MonitorGroup(Clone)/Monitors/...</c>,
    ///    one MeshRenderer per screen, each with exactly ONE material (index 0);
    ///  - it disables the vanilla <c>Cube.001</c> and big-monitor MeshRenderers
    ///    and their colliders, but keeps the GameObjects alive - so a path lookup
    ///    still succeeds and painting the result is invisible;
    ///  - it repoints the vanilla ManualCameraRenderers, so
    ///    <c>StartOfRound.mapScreen.mesh</c> is GI's BigMiddle *frame* and the
    ///    actual map surface is its <c>MScreen</c> child;
    ///  - it adopts a foreign <c>sharedMaterial</c> on one of its screens as an
    ///    "OverwrittenMaterial" and re-applies it across power toggles and
    ///    rebuilds. Unity's <c>renderer.materials</c> getter also installs unique
    ///    material instances on the renderer, so transient presentations use
    ///    renderer-local property blocks and never change material identity.
    ///
    /// Two consequences drive the API below. First, the active probe must be
    /// <c>GetMonitorAtIndex(0)?.MeshRenderer != null</c>: the
    /// <c>NewMonitorMeshActive</c> property the old copies read misreports
    /// before GI 1.5.4. Second, GI destroys and rebuilds MonitorGroup on every
    /// <c>StartOfRound.Start</c> and on the client-join SyncMonitorsFromOtherHost,
    /// so no renderer resolved here may be cached - only the reflection handles
    /// are.
    /// </summary>
    internal static class GeneralImprovementsMonitors
    {
        internal const string PluginGuid = "ShaosilGaming.GeneralImprovements";

        private const string MonitorsApiTypeName =
            "GeneralImprovements.API.MonitorsAPI, GeneralImprovements";

        // GI's screen count is a config value; the loop that walks it stops at
        // the first null, and this only bounds a pathological answer.
        private const int MaxMonitorProbeCount = 64;

        private static bool _resolved;
        private static MethodInfo _getMonitorAtIndex;
        private static MemberInfo _meshRendererMember;
        private static MemberInfo _screenMaterialIndexMember;
        private static MemberInfo _poweredOnMember;
        private static int _activeProbeFrame = -1;
        private static bool _activeProbeResult;

        private static readonly HashSet<string> _standDownLogged =
            new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// True when GeneralImprovements' replacement monitor meshes are the
        /// ones actually on screen. Never cached: GI rebuilds the group on
        /// every <c>StartOfRound.Start</c> and on client join.
        /// </summary>
        internal static bool BetterMonitorsActive
        {
            get
            {
                int frame = Time.frameCount;
                if (_activeProbeFrame == frame)
                    return _activeProbeResult;

                _activeProbeFrame = frame;
                _activeProbeResult = TryGetScreen(0, out _, out _);
                return _activeProbeResult;
            }
        }

        /// <summary>
        /// Resolves GI's screen at <paramref name="index"/>. Returns false when
        /// GI is absent, the replacement meshes are off, or the index is past
        /// the configured screen count.
        /// </summary>
        internal static bool TryGetScreen(int index, out MeshRenderer renderer, out int materialIndex)
        {
            renderer = null;
            materialIndex = 0;
            if (index < 0) return false;

            Resolve();
            if (_getMonitorAtIndex == null || _meshRendererMember == null)
                return false;

            try
            {
                object info = _getMonitorAtIndex.Invoke(null, new object[] { index });
                if (info == null) return false;

                renderer = ReadMember(_meshRendererMember, info) as MeshRenderer;
                if (renderer == null) return false;

                // ScreenMaterialIndex is always 0 on GI's screens today; read it
                // anyway so a future multi-slot screen does not get slot 0 painted.
                if (ReadMember(_screenMaterialIndexMember, info) is int slot && slot >= 0)
                    materialIndex = slot;

                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                {
                    renderer = null;
                    materialIndex = 0;
                    return false;
                }
                if (materialIndex >= materials.Length)
                    materialIndex = 0;

                return true;
            }
            catch
            {
                renderer = null;
                materialIndex = 0;
                return false;
            }
        }

        /// <summary>
        /// Every GI screen renderer currently in the scene, in index order.
        /// Resolved fresh on each call - see the class remarks on rebuilds.
        /// </summary>
        internal static List<MeshRenderer> EnumerateScreens()
        {
            var screens = new List<MeshRenderer>();
            for (int i = 0; i < MaxMonitorProbeCount; i++)
            {
                if (!TryGetScreen(i, out MeshRenderer renderer, out _))
                    break;
                screens.Add(renderer);
            }
            return screens;
        }

        internal readonly struct ResolvedSurface
        {
            internal ResolvedSurface(
                int apiIndex,
                MeshRenderer renderer,
                int materialIndex,
                GeneralImprovementsMonitorDescriptor descriptor)
            {
                ApiIndex = apiIndex;
                Renderer = renderer;
                MaterialIndex = materialIndex;
                Descriptor = descriptor;
            }

            internal int ApiIndex { get; }
            internal MeshRenderer Renderer { get; }
            internal int MaterialIndex { get; }
            internal GeneralImprovementsMonitorDescriptor Descriptor { get; }
        }

        /// <summary>
        /// GI's API wall power. The separate map screen is intentionally not
        /// represented by this value; callers use it only for API small-screen
        /// ribbons which should disappear with GI's own wall content.
        /// </summary>
        internal static bool MonitorsPoweredOn()
        {
            Resolve();
            if (_poweredOnMember == null) return true;
            try
            {
                object value = ReadStaticMember(_poweredOnMember);
                return !(value is bool powered) || powered;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>Map first, followed by every contiguous API screen.</summary>
        internal static List<(MeshRenderer renderer, int materialIndex)> EnumerateAllSurfaces()
        {
            var result = new List<(MeshRenderer, int)>();
            MeshRenderer map = ResolveMapScreenSurface(StartOfRound.Instance?.mapScreen);
            if (map != null && FindMonitorGroupRoot(map.transform) != null)
                result.Add((map, 0));

            for (int i = 0; i < MaxMonitorProbeCount; i++)
            {
                if (!TryGetScreen(i, out MeshRenderer renderer, out int slot)) break;
                if (renderer == null || ContainsRenderer(result, renderer)) continue;
                result.Add((renderer, slot));
            }
            return result;
        }

        /// <summary>
        /// The quota announcement's primary GI surface is BigMiddle/MScreen.
        /// When mirroring is enabled, EVERY remaining large screen joins it —
        /// BigLeft first, then BigRight — so the panel covers the whole lower
        /// row rather than two thirds of it (#668). A future layout without the
        /// map falls back to the first large/API surface instead of dropping
        /// the one-shot reward.
        /// </summary>
        /// <remarks>
        /// Vanilla has one large screen, so <paramref name="mirror"/> is a GI
        /// concept and this method's mirrored form has exactly one caller in
        /// the repository: <c>SurfaceSet.AnnouncementMirrored</c>, taken only
        /// by the quota unlock announcement.
        /// </remarks>
        internal static List<(MeshRenderer renderer, int materialIndex)> EnumerateAnnouncementSurfaces(bool mirror)
        {
            var result = new List<(MeshRenderer, int)>();
            MeshRenderer map = ResolveMapScreenSurface(StartOfRound.Instance?.mapScreen);
            if (map != null && FindMonitorGroupRoot(map.transform) != null)
                result.Add((map, 0));

            List<ResolvedSurface> api = EnumerateResolvedApiSurfaces();
            var large = new List<ResolvedSurface>();
            for (int i = 0; i < api.Count; i++)
            {
                if (GeneralImprovementsMonitorTopology.LooksLikeLargeScreen(api[i].Descriptor.Name))
                    large.Add(api[i]);
            }
            large.Sort((left, right) => LargeScreenRank(left.Descriptor.Name)
                .CompareTo(LargeScreenRank(right.Descriptor.Name)));

            if (result.Count == 0)
            {
                ResolvedSurface fallback = large.Count > 0
                    ? large[0]
                    : api.Count > 0 ? api[0] : default;
                if (fallback.Renderer != null)
                    result.Add((fallback.Renderer, fallback.MaterialIndex));
            }

            if (mirror)
            {
                // No break: the old single-candidate loop left BigRight dark
                // while BigMiddle and BigLeft carried the panel, which is the
                // "2 of the 3 large monitors" symptom in #668. The list is
                // already ranked BigLeft, BigRight, then anything else, and
                // ContainsRenderer keeps the map surface from being added
                // twice when it is itself one of the large screens.
                for (int i = 0; i < large.Count; i++)
                {
                    ResolvedSurface candidate = large[i];
                    if (candidate.Renderer == null || ContainsRenderer(result, candidate.Renderer)) continue;
                    result.Add((candidate.Renderer, candidate.MaterialIndex));
                }
            }
            return result;
        }

        /// <summary>
        /// Resolves ONE GI screen by its mesh name (#676) — "Screen9", "9" and
        /// "screen 9" all select <c>Monitors/TopGroupM/Screen9</c>.
        ///
        /// <para>Additive: the existing enumerators deal in whole sets (the wall, the
        /// announcement row), and neither can express "just this one slot", which is what
        /// a configurable single-slot consumer needs. Matching is on the LAST path segment
        /// of <see cref="GeneralImprovementsMonitorDescriptor.Name"/> because that name is
        /// a path relative to the MonitorGroup root, and the group nesting
        /// (<c>Monitors/TopGroupM/</c>) is a GI layout detail a config value should not
        /// have to spell out.</para>
        /// </summary>
        internal static bool TryResolveScreenByName(
            string screenName,
            out MeshRenderer renderer,
            out int materialIndex)
        {
            renderer = null;
            materialIndex = 0;
            string wanted = NormalizeScreenName(screenName);
            if (wanted.Length == 0) return false;

            List<ResolvedSurface> api = EnumerateResolvedApiSurfaces();
            for (int i = 0; i < api.Count; i++)
            {
                if (api[i].Renderer == null) continue;
                if (!string.Equals(LastPathSegment(api[i].Descriptor.Name), wanted, StringComparison.OrdinalIgnoreCase))
                    continue;
                renderer = api[i].Renderer;
                materialIndex = api[i].MaterialIndex;
                return true;
            }
            return false;
        }

        /// <summary>
        /// The single-surface target list for <see cref="TryResolveScreenByName"/>, shaped
        /// to match the other enumerators so a property-block lease can consume it
        /// unchanged (#676). Empty when the slot is absent or the wall is rebuilding.
        /// </summary>
        internal static List<(MeshRenderer renderer, int materialIndex)> EnumerateNamedScreenSurface(string screenName)
        {
            var result = new List<(MeshRenderer, int)>(1);
            if (TryResolveScreenByName(screenName, out MeshRenderer renderer, out int materialIndex))
                result.Add((renderer, materialIndex));
            return result;
        }

        /// <summary>
        /// Every resolvable GI screen mesh name, in API order — diagnostics for #676, so a
        /// mis-set config slot can log what WAS available instead of failing silently.
        /// </summary>
        internal static List<string> EnumerateScreenNames()
        {
            List<ResolvedSurface> api = EnumerateResolvedApiSurfaces();
            var names = new List<string>(api.Count);
            for (int i = 0; i < api.Count; i++)
            {
                string name = LastPathSegment(api[i].Descriptor.Name);
                if (name.Length > 0) names.Add(name);
            }
            return names;
        }

        private static string LastPathSegment(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            int slash = path.LastIndexOf('/');
            return slash >= 0 && slash + 1 < path.Length ? path.Substring(slash + 1) : path;
        }

        /// <summary>Accepts "Screen9", "screen 9" and a bare "9" alike.</summary>
        private static string NormalizeScreenName(string screenName)
        {
            if (string.IsNullOrWhiteSpace(screenName)) return string.Empty;
            string compact = screenName.Trim().Replace(" ", string.Empty).Replace("_", string.Empty);
            if (compact.Length == 0) return string.Empty;

            bool allDigits = true;
            for (int i = 0; i < compact.Length; i++)
            {
                if (compact[i] >= '0' && compact[i] <= '9') continue;
                allDigits = false;
                break;
            }
            return allDigits ? "Screen" + compact : compact;
        }

        /// <summary>
        /// The upper row of GI small screens in left-to-right order. The pure
        /// topology helper knows both stock layouts and falls back to geometry.
        /// </summary>
        internal static List<ResolvedSurface> EnumerateRibbonRow()
        {
            List<ResolvedSurface> api = EnumerateResolvedApiSurfaces();
            var descriptors = new List<GeneralImprovementsMonitorDescriptor>(api.Count);
            for (int i = 0; i < api.Count; i++) descriptors.Add(api[i].Descriptor);

            int[] selected = GeneralImprovementsMonitorTopology.SelectRibbonRow(descriptors);
            var result = new List<ResolvedSurface>(selected.Length);
            for (int selectedIndex = 0; selectedIndex < selected.Length; selectedIndex++)
            {
                for (int i = 0; i < api.Count; i++)
                {
                    if (api[i].ApiIndex != selected[selectedIndex]) continue;
                    result.Add(api[i]);
                    break;
                }
            }
            return result;
        }

        /// <summary>
        /// Bounds for the GI row before MonitorRowSurface has bound it. This
        /// keeps the director's observability gate cheap without requiring the
        /// hidden vanilla face map to validate first.
        /// </summary>
        internal static bool TryGetRibbonRowBounds(out Bounds bounds)
        {
            bounds = new Bounds();
            List<ResolvedSurface> row = EnumerateRibbonRow();
            bool initialized = false;
            for (int i = 0; i < row.Count; i++)
            {
                MeshRenderer renderer = row[i].Renderer;
                if (renderer == null) continue;
                if (!initialized)
                {
                    bounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return initialized;
        }

        /// <summary>True when <paramref name="renderer"/> is one of GI's screens.</summary>
        internal static bool IsGeneralImprovementsScreen(Renderer renderer)
        {
            if (renderer == null) return false;
            for (int i = 0; i < MaxMonitorProbeCount; i++)
            {
                if (!TryGetScreen(i, out MeshRenderer screen, out _))
                    return false;
                if (ReferenceEquals(screen, renderer))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// The surface the map/radar feed is actually drawn on. Vanilla answers
        /// with <c>mapScreen.mesh</c> itself; under GI that mesh is the BigMiddle
        /// frame and the feed lives on its <c>MScreen</c> child.
        /// </summary>
        internal static MeshRenderer ResolveMapScreenSurface(ManualCameraRenderer mapScreen)
        {
            MeshRenderer mesh = mapScreen != null ? mapScreen.mesh : null;
            Transform screen = mesh != null ? mesh.transform.Find("MScreen") : null;
            MeshRenderer child = screen != null ? screen.GetComponent<MeshRenderer>() : null;
            if (IsBindableMapSurface(child))
                return child;

            List<MeshRenderer> screens = EnumerateScreens();
            Transform group = screens.Count > 0 ? FindMonitorGroupRoot(screens[0].transform) : null;
            screen = group != null ? group.Find("Monitors/BigMiddle/MScreen") : null;
            child = screen != null ? screen.GetComponent<MeshRenderer>() : null;
            if (IsBindableMapSurface(child))
                return child;

            // A GI frame is never a display fallback. In vanilla (including GI
            // installed with better monitors disabled), mapScreen.mesh itself
            // remains the correct surface.
            if (mesh != null && FindMonitorGroupRoot(mesh.transform) != null)
                return null;
            return BetterMonitorsActive ? null : mesh;
        }

        private static bool IsBindableMapSurface(MeshRenderer renderer)
        {
            if (renderer == null || FindMonitorGroupRoot(renderer.transform) == null)
                return false;
            try
            {
                Material[] materials = renderer.sharedMaterials;
                return materials != null && materials.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// True when this renderer would paint nothing: GI keeps the vanilla
        /// monitor GameObjects but disables their MeshRenderers, so a path
        /// lookup still succeeds and the write is silently invisible.
        /// </summary>
        internal static bool IsHiddenByBetterMonitors(Renderer renderer)
        {
            if (renderer == null) return false;
            if (!BetterMonitorsActive) return false;
            return !renderer.enabled || !renderer.gameObject.activeInHierarchy;
        }

        /// <summary>
        /// One line, once per <paramref name="site"/> per session, whenever a
        /// monitor takeover declines to run under GI. Silence here is the failure
        /// mode #599 was filed for: a takeover that paints a disabled mesh looks
        /// exactly like a takeover that never fired.
        /// </summary>
        internal static void LogStandDown(BepInEx.Logging.ManualLogSource log, string site, string reason)
        {
            if (log == null || string.IsNullOrEmpty(site)) return;
            if (!_standDownLogged.Add(site)) return;
            log.LogInfo(
                $"[GeneralImprovements] UseBetterMonitors is active; {site} stood down: {reason}.");
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;

            try
            {
                Type api = Type.GetType(MonitorsApiTypeName, throwOnError: false);
                if (api == null) return;

                _getMonitorAtIndex = api.GetMethod(
                    "GetMonitorAtIndex",
                    BindingFlags.Public | BindingFlags.Static,
                    binder: null,
                    types: new[] { typeof(int) },
                    modifiers: null);
                if (_getMonitorAtIndex == null) return;

                Type info = _getMonitorAtIndex.ReturnType;
                _meshRendererMember = FindMember(info, "MeshRenderer");
                _screenMaterialIndexMember = FindMember(info, "ScreenMaterialIndex");
                _poweredOnMember = FindStaticMember(api, "PoweredOn");
            }
            catch
            {
                _getMonitorAtIndex = null;
                _meshRendererMember = null;
                _screenMaterialIndexMember = null;
                _poweredOnMember = null;
            }
        }

        private static List<ResolvedSurface> EnumerateResolvedApiSurfaces()
        {
            var raw = new List<(int index, MeshRenderer renderer, int materialIndex)>();
            for (int i = 0; i < MaxMonitorProbeCount; i++)
            {
                if (!TryGetScreen(i, out MeshRenderer renderer, out int materialIndex)) break;
                raw.Add((i, renderer, materialIndex));
            }

            Transform group = raw.Count > 0 ? FindMonitorGroupRoot(raw[0].renderer.transform) : null;
            var result = new List<ResolvedSurface>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                var item = raw[i];
                ResolveHorizontalBounds(item.renderer, group, out float minX, out float maxX, out float centerY);
                float centerX = (minX + maxX) * 0.5f;
                string path = GetRelativePath(item.renderer.transform, group);
                var descriptor = new GeneralImprovementsMonitorDescriptor(
                    item.index,
                    path,
                    centerX,
                    centerY,
                    minX,
                    maxX);
                result.Add(new ResolvedSurface(
                    item.index,
                    item.renderer,
                    item.materialIndex,
                    descriptor));
            }
            return result;
        }

        private static void ResolveHorizontalBounds(
            MeshRenderer renderer,
            Transform group,
            out float minX,
            out float maxX,
            out float centerY)
        {
            Bounds bounds = renderer.bounds;
            minX = float.PositiveInfinity;
            maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 world = bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
                Vector3 local = group != null ? group.InverseTransformPoint(world) : world;
                minX = Mathf.Min(minX, local.x);
                maxX = Mathf.Max(maxX, local.x);
                minY = Mathf.Min(minY, local.y);
                maxY = Mathf.Max(maxY, local.y);
            }
            centerY = (minY + maxY) * 0.5f;
        }

        private static Transform FindMonitorGroupRoot(Transform transform)
        {
            for (Transform current = transform; current != null; current = current.parent)
            {
                if (current.name != null &&
                    current.name.StartsWith("MonitorGroup", StringComparison.Ordinal))
                    return current;
            }
            return null;
        }

        private static string GetRelativePath(Transform transform, Transform root)
        {
            if (transform == null) return string.Empty;
            var parts = new List<string>();
            for (Transform current = transform; current != null && current != root; current = current.parent)
                parts.Add(current.name ?? string.Empty);
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static int LargeScreenRank(string path)
        {
            if (path != null && path.IndexOf("BigLeft", StringComparison.OrdinalIgnoreCase) >= 0) return 0;
            if (path != null && path.IndexOf("BigRight", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return 2;
        }

        private static bool ContainsRenderer(
            List<(MeshRenderer renderer, int materialIndex)> list,
            MeshRenderer renderer)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].renderer == renderer) return true;
            }
            return false;
        }

        // MonitorInfo has changed members between property and field across GI
        // releases; accept either rather than pinning one shape.
        private static MemberInfo FindMember(Type type, string name)
        {
            if (type == null) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            MemberInfo member = type.GetProperty(name, flags);
            return member ?? type.GetField(name, flags);
        }

        private static MemberInfo FindStaticMember(Type type, string name)
        {
            if (type == null) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            MemberInfo member = type.GetProperty(name, flags);
            return member ?? type.GetField(name, flags);
        }

        private static object ReadMember(MemberInfo member, object instance)
        {
            switch (member)
            {
                case PropertyInfo property: return property.GetValue(instance);
                case FieldInfo field: return field.GetValue(instance);
                default: return null;
            }
        }

        private static object ReadStaticMember(MemberInfo member)
        {
            switch (member)
            {
                case PropertyInfo property: return property.GetValue(null);
                case FieldInfo field: return field.GetValue(null);
                default: return null;
            }
        }
    }
}
