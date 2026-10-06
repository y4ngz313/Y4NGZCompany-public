using DunGen;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    public sealed class InteriorPlacementRequest
    {
        /// <summary>
        /// Default for <see cref="MinSeparationFromOtherFixturesMeters"/>. 25 m is roughly two
        /// large tiles: enough that the mainframe, stashes, and incinerator land in different
        /// rooms on every observed interior, small enough that a mid-size dungeon can still
        /// honor it in the strict tier. Direct-search placers reuse it so Engine A and the
        /// contract probes agree on what "spread apart" means.
        /// </summary>
        public const float DefaultMinSeparationFromOtherFixturesMeters = 25f;

        public InteriorPlacementRole Role { get; set; }
        public FixtureFootprint Footprint { get; set; }
        public Tile PreferredTile { get; set; }
        public bool ForcePreferredTile { get; set; }
        public Tile ExcludedTile { get; set; }
        public IReadOnlyCollection<Tile> ExcludedTiles { get; set; }
        public Tile MustDifferFromTile { get; set; }
        public Vector3? PreferredTarget { get; set; }
        public float MinEntranceDistance { get; set; } = 24f;

        /// <summary>
        /// Minimum horizontal distance a candidate may sit from any live
        /// <see cref="FixtureReservationRegistry"/> claim: a hard reject in the strict tier and
        /// a shortfall-proportional score penalty in the relaxed tier, so a dungeon too small
        /// to honor the radius still places every fixture as far apart as its geometry allows.
        /// 0 disables the rule.
        /// </summary>
        public float MinSeparationFromOtherFixturesMeters { get; set; } = DefaultMinSeparationFromOtherFixturesMeters;
        /// <summary>Keep fixture spacing mandatory while relaxing other geometric preferences.</summary>
        public bool RequireFixtureSeparation { get; set; }
        public bool AllowEntranceRoom { get; set; }
        public bool RequireWallContact { get; set; } = true;
        /// <summary>Require a real, flat structural patch; never synthesize a wall from tile bounds.</summary>
        public bool RequireStructuralWallPatch { get; set; }
        /// <summary>Require a complete doorway NavMesh route within the directness limit and a clear fixture-front endpoint.</summary>
        public bool RequireDoorwayApproachPath { get; set; }
        /// <summary>Opt procedural mainframes into the dead-end room ladder and explicit unsafe last resort.</summary>
        public bool PreferDeadEndRoom { get; set; }
        public bool RequireFloorContact { get; set; }
        public bool RequireCctvLineOfSight { get; set; }
        public bool PreferImportantRoom { get; set; }
        public bool RequireImportantRoomWhenReviewed { get; set; }
        public bool DisallowHallway { get; set; } = true;
        public bool RequireBodyClearance { get; set; } = true;
        public bool RequireReachableInteractionPoint { get; set; } = true;
        public int VariantIndex { get; set; }
        public string DebugLabel { get; set; }

        // A search changes only its local copy when releasing the garage override or
        // entering the unsafe rung. Never mutate the caller's request across yields.
        internal InteriorPlacementRequest Copy() => (InteriorPlacementRequest)MemberwiseClone();
    }
}
