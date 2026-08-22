using UnityEngine;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Supplies deterministic moon glyphs without creating runtime cameras,
    /// lights, or cloned planet prefabs.
    /// </summary>
    internal sealed class MonitorRowMoonThumbnailCache
    {
        internal bool HasPendingRender => false;
        internal long RenderCount => 0L;

        internal Texture Request(SelectableLevel level)
        {
            return MonitorRowGlyphs.Get(
                MonitorRowGlyph.Moon,
                level != null ? level.PlanetName : "unknown");
        }

        internal bool RenderOneQueued()
        {
            return false;
        }

        internal void Destroy()
        {
        }
    }
}
