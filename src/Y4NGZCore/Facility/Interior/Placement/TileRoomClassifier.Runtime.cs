using System.Collections.Generic;
using DunGen;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// DunGen-facing side of <see cref="TileRoomClassifier"/>: reads the identity strings off a live
    /// <see cref="Tile"/> and caches the verdict per tile for the round. Kept out of the pure file so
    /// the headless regression can compile the classifier without DunGen.
    /// </summary>
    internal static class TileRoomClassifierRuntime
    {
        private static readonly Dictionary<Tile, TileRoomVerdict> StrictVerdicts = new Dictionary<Tile, TileRoomVerdict>();
        private static readonly Dictionary<Tile, TileRoomVerdict> RelaxedVerdicts = new Dictionary<Tile, TileRoomVerdict>();

        internal static void ResetRunState()
        {
            StrictVerdicts.Clear();
            RelaxedVerdicts.Clear();
        }

        /// <summary>Room-or-not verdict for a live tile. <paramref name="strictShape"/> only affects the bounds fallback.</summary>
        internal static TileRoomVerdict Classify(Tile tile, bool strictShape = true)
        {
            if (tile == null)
                return new TileRoomVerdict(TileRoomKind.Hallway, TileRoomVerdictSource.Shape, "null-tile");

            Dictionary<Tile, TileRoomVerdict> cache = strictShape ? StrictVerdicts : RelaxedVerdicts;
            if (cache.TryGetValue(tile, out TileRoomVerdict cached))
                return cached;

            TileRoomVerdict verdict = TileRoomClassifier.Classify(
                tile.name,
                ResolveTileSetName(tile),
                ResolveArchetypeName(tile),
                tile.Bounds,
                InteriorAnchorService.GetTileArea(tile),
                tile.UsedDoorways != null ? tile.UsedDoorways.Count : 0,
                strictShape);

            // A destroyed dungeon's tiles are dropped with the cache; the placement services
            // already reset per round through InteriorPlacementService.ResetRunState.
            if (cache.Count > 4096)
                cache.Clear();
            cache[tile] = verdict;
            return verdict;
        }

        internal static bool IsRoom(Tile tile, bool strictShape = true)
        {
            return Classify(tile, strictShape).IsRoom;
        }

        internal static string ResolveTileSetName(Tile tile)
        {
            try
            {
                TileSet set = tile?.Placement?.TileSet;
                return set != null ? set.name : null;
            }
            catch
            {
                return null;
            }
        }

        internal static string ResolveArchetypeName(Tile tile)
        {
            try
            {
                DungeonArchetype archetype = tile?.Placement?.Archetype;
                return archetype != null ? archetype.name : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// One-line identity summary for diagnostics: <c>kind/source:token set='...' archetype='...'</c>.
        /// </summary>
        internal static string Describe(Tile tile)
        {
            TileRoomVerdict verdict = Classify(tile);
            return $"{verdict} set='{ResolveTileSetName(tile) ?? "-"}' archetype='{ResolveArchetypeName(tile) ?? "-"}'";
        }
    }
}
