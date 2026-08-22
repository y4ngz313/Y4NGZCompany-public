using DunGen;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    public sealed class InteriorPlacementRequest
    {
        public InteriorPlacementRole Role { get; set; }
        public FixtureFootprint Footprint { get; set; }
        public Tile PreferredTile { get; set; }
        public bool ForcePreferredTile { get; set; }
        public Tile ExcludedTile { get; set; }
        public IReadOnlyCollection<Tile> ExcludedTiles { get; set; }
        public Tile MustDifferFromTile { get; set; }
        public Vector3? PreferredTarget { get; set; }
        public float MinEntranceDistance { get; set; } = 24f;
        public bool AllowEntranceRoom { get; set; }
        public bool RequireWallContact { get; set; } = true;
        public bool RequireFloorContact { get; set; }
        public bool RequireCctvLineOfSight { get; set; }
        public bool PreferImportantRoom { get; set; }
        public bool RequireImportantRoomWhenReviewed { get; set; }
        public bool DisallowHallway { get; set; } = true;
        public bool RequireBodyClearance { get; set; } = true;
        public bool RequireReachableInteractionPoint { get; set; } = true;
        public int VariantIndex { get; set; }
        public string DebugLabel { get; set; }
    }
}
