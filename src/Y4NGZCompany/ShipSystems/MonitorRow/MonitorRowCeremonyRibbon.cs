using UnityEngine;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// The middle-row half of the rewards ceremony, published by the row
    /// director for the claim-owned faces below it. The texture is a
    /// wrap-repeat tile; a face samples its own arc slice of it through
    /// <see cref="MonitorRowCeremonyMath.ComputeRibbonFaceTransform"/>, so
    /// every consumer fed the same offset shows one continuous marquee.
    /// A default value means no ribbon: consumers fall back to the static
    /// presentation face texture.
    /// </summary>
    internal readonly struct MonitorRowCeremonyRibbon
    {
        internal MonitorRowCeremonyRibbon(Texture texture, float offset, float periodWorldLength)
        {
            Texture = texture;
            Offset = offset;
            PeriodWorldLength = periodWorldLength;
        }

        internal Texture Texture { get; }

        /// <summary>Current travel, measured in tile periods.</summary>
        internal float Offset { get; }

        /// <summary>World arc length one tile period covers on the row.</summary>
        internal float PeriodWorldLength { get; }
    }
}
