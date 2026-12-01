using Unity.Profiling;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The menu bend's profiler markers, one per callback and per tick sub-pass, so a profile shows each one's time and GC Alloc per
    /// call. Each is opened with <c>Auto()</c> in a <c>using</c>, which allocates nothing.
    /// </summary>
    internal static class VisorMenuBendMarkers
    {
        internal static readonly ProfilerMarker Tick = new ProfilerMarker("VisorMenuBend.Tick");
        internal static readonly ProfilerMarker Map = new ProfilerMarker("VisorMenuBend.Map");
        internal static readonly ProfilerMarker Identity = new ProfilerMarker("VisorMenuBend.Identity");
        internal static readonly ProfilerMarker Active = new ProfilerMarker("VisorMenuBend.Active");
        internal static readonly ProfilerMarker Movers = new ProfilerMarker("VisorMenuBend.Movers");
        internal static readonly ProfilerMarker Native = new ProfilerMarker("VisorMenuBend.Native");
        internal static readonly ProfilerMarker Adopt = new ProfilerMarker("VisorMenuBend.Adopt");
        internal static readonly ProfilerMarker Cut = new ProfilerMarker("VisorMenuBend.Cut");
        internal static readonly ProfilerMarker TextHook = new ProfilerMarker("VisorMenuBend.TextHook");
        internal static readonly ProfilerMarker Raycast = new ProfilerMarker("VisorMenuBend.Raycast");
        internal static readonly ProfilerMarker Patch = new ProfilerMarker("VisorMenuBend.Patch");
    }
}
