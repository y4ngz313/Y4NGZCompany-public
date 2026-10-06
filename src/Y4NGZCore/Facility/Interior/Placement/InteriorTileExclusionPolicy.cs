using System;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Tile families of a specific interior that no Y4NGZ placement may use. Applied to every
    /// request the placement and anchor services answer, never per caller.
    /// </summary>
    internal static class InteriorTileExclusionPolicy
    {
        private readonly struct ExcludedFamily
        {
            internal readonly string FlowName;
            internal readonly string TileNamePrefix;

            internal ExcludedFamily(string flowName, string tileNamePrefix)
            {
                FlowName = flowName;
                TileNamePrefix = tileNamePrefix;
            }
        }

        private static readonly ExcludedFamily[] Families =
        {
            // Rubber Rooms (Magic_Wesley-WesleysInteriors): the padded cells are every tile prefab
            // named Rubber*. A fixture or objective inside one is unreachable in practice (#874).
            new ExcludedFamily("RubberRoomsFlow", "Rubber"),
        };

        /// <summary>
        /// True when <paramref name="tileName"/> belongs to a family excluded for the dungeon flow
        /// <paramref name="flowName"/>. The runtime "(Clone)" suffix needs no stripping because
        /// families match on a name prefix.
        /// </summary>
        internal static bool IsExcluded(string flowName, string tileName)
        {
            if (string.IsNullOrEmpty(flowName) || string.IsNullOrEmpty(tileName))
                return false;

            for (int i = 0; i < Families.Length; i++)
            {
                ExcludedFamily family = Families[i];
                if (string.Equals(flowName, family.FlowName, StringComparison.OrdinalIgnoreCase)
                    && tileName.StartsWith(family.TileNamePrefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
