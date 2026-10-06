using System;

namespace Y4NGZCore.Modules.Monitor
{
    /// <summary>
    /// Stable IDs for the ship display surfaces the arbiter leases.
    ///
    /// <para>A surface ID names a piece of physical hardware — <em>where</em> — and never the
    /// feature that happens to be drawing on it. It appears in logs and in ownership
    /// diagnostics, so renaming one is a compatibility break.</para>
    ///
    /// <para><b>Relationship to <c>Modules.Presentation.PresentationSurfaces</c>.</b> That file
    /// answers "please show this here" and explicitly disclaims ownership. This one is the
    /// ownership layer: a lease taken here decides who wins the surface when two features want
    /// it at once. The two ID sets are deliberately separate — a presentation surface is a
    /// request target, a monitor surface is a leasable resource, and collapsing them would make
    /// every <c>Present</c> call look like a claim.</para>
    /// </summary>
    public static class MonitorSurfaces
    {
        /// <summary>
        /// The small-screen ticker row above the monitor wall — the face-only overlay meshes,
        /// or the General Improvements screens standing in for them.
        /// </summary>
        public const string MonitorRow = "monitor.row";

        /// <summary>
        /// The whole monitor wall as one surface: what a full-screen takeover paints and what a
        /// General Improvements whole-wall property-block lease binds.
        /// </summary>
        public const string MonitorWall = "monitor.wall";

        /// <summary>
        /// The large announcement screens — the subset of the wall a quota-unlock announcement
        /// binds when it does not take the whole wall.
        /// </summary>
        public const string AnnouncementScreens = "monitor.announcement";

        /// <summary>The ship-systems power/status monitor face.</summary>
        public const string PowerMonitor = "monitor.power";

        /// <summary>
        /// Every surface ID this file declares, in no significant order. For diagnostics that
        /// want to dump the whole ownership table without knowing the names.
        /// </summary>
        public static readonly string[] All =
        {
            MonitorRow,
            MonitorWall,
            AnnouncementScreens,
            PowerMonitor
        };

        /// <summary>
        /// Trims and lower-cases a surface ID so <c>"Monitor.Row"</c> and <c>" monitor.row "</c>
        /// name the same surface. A blank ID normalizes to the empty string, which no surface
        /// ever registers under, so it can never accidentally match.
        /// </summary>
        public static string Normalize(string surfaceId) =>
            string.IsNullOrWhiteSpace(surfaceId)
                ? string.Empty
                : surfaceId.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// What kind of hardware currently backs a surface. Neutral metadata: the arbiter does not
    /// act on it, and no feature semantics are attached to any value.
    ///
    /// <para><b>Why the arbiter carries this at all.</b> General Improvements' Better Monitors
    /// replaces the vanilla monitor wall with its own screen group, and the group is rebuilt at
    /// runtime — renderer identities change underneath a holder. A holder that knows its surface
    /// is GI-backed re-resolves on a cadence instead of caching; a holder on the vanilla wall
    /// binds once. That is a property of the hardware, not of the content, so it belongs beside
    /// the surface registration rather than in six copies of a GI probe.</para>
    /// </summary>
    public enum MonitorSurfaceBacking
    {
        /// <summary>No registration has said. Treated as <see cref="Vanilla"/> by consumers.</summary>
        Unknown = 0,

        /// <summary>The stock game meshes, or Y4NGZ overlay meshes parented to them.</summary>
        Vanilla = 1,

        /// <summary>
        /// General Improvements' Better Monitors screen group. Renderer identity is not stable
        /// across a group rebuild; a holder must re-resolve rather than retain.
        /// </summary>
        GeneralImprovements = 2
    }

    /// <summary>
    /// Neutral per-surface hardware metadata, published by whoever registers the surface and
    /// read by anything that needs to know how stable its renderers are.
    /// </summary>
    public readonly struct MonitorSurfaceInfo
    {
        private readonly string _surfaceId;
        private readonly string _detail;

        /// <summary>A <see cref="MonitorSurfaces"/> ID, already normalized.</summary>
        public string SurfaceId => _surfaceId ?? string.Empty;

        /// <summary>What hardware is behind it right now.</summary>
        public readonly MonitorSurfaceBacking Backing;

        /// <summary>
        /// True when the surface's renderers may be replaced underneath a holder, so a holder
        /// must re-resolve on a cadence. Always true for
        /// <see cref="MonitorSurfaceBacking.GeneralImprovements"/>.
        /// </summary>
        public readonly bool RenderersAreVolatile;

        /// <summary>
        /// Short human-readable note for ownership dumps, e.g. <c>"GI whole wall, 14 screens"</c>.
        /// Never parsed.
        /// </summary>
        public string Detail => _detail ?? string.Empty;

        public MonitorSurfaceInfo(
            string surfaceId,
            MonitorSurfaceBacking backing,
            bool renderersAreVolatile = false,
            string detail = null)
        {
            _surfaceId = MonitorSurfaces.Normalize(surfaceId);
            Backing = backing;
            RenderersAreVolatile =
                renderersAreVolatile || backing == MonitorSurfaceBacking.GeneralImprovements;
            _detail = string.IsNullOrWhiteSpace(detail) ? string.Empty : detail.Trim();
        }

        /// <inheritdoc />
        public override string ToString() =>
            Detail.Length > 0
                ? $"{SurfaceId} [{Backing}{(RenderersAreVolatile ? ", volatile" : string.Empty)}] {Detail}"
                : $"{SurfaceId} [{Backing}{(RenderersAreVolatile ? ", volatile" : string.Empty)}]";
    }
}
