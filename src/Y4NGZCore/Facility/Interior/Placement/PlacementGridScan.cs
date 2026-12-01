using System.Collections.Generic;
using DunGen;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// What the Payload cart and Shadow Raid container scans both read off a finished
    /// <see cref="TileClearanceGrid"/> before their fit searches. The engine-free grid pieces are
    /// in <see cref="PlacementGridMath"/>.
    /// </summary>
    internal static class PlacementGridScan
    {
        /// <summary>
        /// The clear-cell mask of a finished grid, one entry per cell, true where the cell is
        /// <see cref="TileClearanceCellState.Clear"/>. False, with no mask, when the grid has no
        /// cells or no voted floor plane: such a grid has nothing to fit on.
        /// </summary>
        internal static bool TryBuildClearMask(TileClearanceGrid grid, out bool[] clear)
        {
            clear = null;
            if (grid.CellCount <= 0 || !grid.HasFloorPlane)
                return false;

            clear = new bool[grid.CellCount];
            for (int index = 0; index < grid.CellCount; index++)
                clear[index] = grid.States[index] == TileClearanceCellState.Clear;
            return true;
        }

        /// <summary>
        /// The tile's used doorways in fractional cell coordinates of <paramref name="grid"/>
        /// (i along <see cref="TileClearanceGrid.Right"/>, j along <see cref="TileClearanceGrid.Forward"/>);
        /// empty when the tile or its doorway list is null. A destroyed doorway is skipped.
        /// </summary>
        internal static List<TDoorway> ProjectDoorways<TDoorway>(Tile tile, TileClearanceGrid grid)
            where TDoorway : struct, IPlacementDoorwayCell<TDoorway>
        {
            var doorways = new List<TDoorway>();
            if (tile?.UsedDoorways == null)
                return doorways;

            for (int i = 0; i < tile.UsedDoorways.Count; i++)
            {
                Doorway doorway = tile.UsedDoorways[i];
                if (doorway == null || doorway.transform == null)
                    continue;

                Vector3 offset = doorway.transform.position - grid.Pivot;
                doorways.Add(default(TDoorway).At(
                    Vector3.Dot(offset, grid.Right) / TileClearanceGrid.CellSizeMeters,
                    Vector3.Dot(offset, grid.Forward) / TileClearanceGrid.CellSizeMeters));
            }

            return doorways;
        }
    }
}
