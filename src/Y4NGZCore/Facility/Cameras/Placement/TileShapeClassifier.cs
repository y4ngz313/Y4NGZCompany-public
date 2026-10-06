using UnityEngine;

namespace Y4NGZCompany.Facility.Cameras.Placement
{
    // Single source of truth for tile-shape / hallway classification.
    // Two complementary rules live here on purpose:
    //   - ClassifyByDoorwaySpans: doorway-position spread in tile-local XZ,
    //     used by CameraSemanticContextBuilder to pick camera aim profiles.
    //   - LooksHallwayLike: bounds aspect + area. Since #686 this is only
    //     the shape FALLBACK inside TileRoomClassifier, reached for tiles
    //     whose name, tile set, and archetype carry no room/transit token;
    //     the placement engines and per-contract placers ask the room
    //     classifier, not this rule, whether a tile is a room.
    // Before this class the bounds rule existed as two drifted copies
    // (InteriorPlacementService: 3.5/3.7 strict, 2.5/5.2 relaxed, area<110;
    // InteriorProbeExporter: 3.0/4.2, area<90), so the same tile could read
    // as a hallway to one system and a room to another.
    internal static class TileShapeClassifier
    {
        // ---- doorway-span rule ----------------------------------------
        private const float LongHallwayAspect = 2.8f;
        private const float LHallwayMinSpanM = 6.0f;

        // ---- bounds rule ----------------------------------------------
        private const float StrictMinSpanM = 3.5f;
        private const float RelaxedMinSpanM = 2.5f;
        private const float StrictAspectRatio = 3.7f;
        private const float RelaxedAspectRatio = 5.2f;
        private const float HallwayMaxAreaM2 = 110f;

        // ---- doorway-count refinement ---------------------------------
        // L/T/X corridor junctions carry square-ish AABBs the bounds rule reads
        // as rooms (and GetTileArea is AABB x*z, which inflates L-corridors past
        // the area cut). Three or more used doorways in a modest AABB is the
        // junction signature; genuine rooms with that many doors are almost
        // always larger than 70 m².
        private const int JunctionMinUsedDoorways = 3;
        private const float JunctionMaxAreaM2 = 70f;

        internal static CameraTileShape ClassifyByDoorwaySpans(float spanX, float spanZ)
        {
            float maxSpan = Mathf.Max(spanX, spanZ);
            float minSpan = Mathf.Max(0.01f, Mathf.Min(spanX, spanZ));
            if (maxSpan > minSpan * LongHallwayAspect)
                return CameraTileShape.LongStraightHallway;
            if (minSpan < LHallwayMinSpanM)
                return CameraTileShape.LShapedHallway;
            return CameraTileShape.Room;
        }

        internal static bool IsHallwayShape(CameraTileShape shape)
        {
            return shape == CameraTileShape.LongStraightHallway
                || shape == CameraTileShape.LShapedHallway;
        }

        internal static bool LooksHallwayLike(Bounds bounds, float area, bool strict)
        {
            float minSpan = Mathf.Min(bounds.size.x, bounds.size.z);
            float maxSpan = Mathf.Max(bounds.size.x, bounds.size.z);
            float minAllowed = strict ? StrictMinSpanM : RelaxedMinSpanM;
            float ratio = strict ? StrictAspectRatio : RelaxedAspectRatio;
            return minSpan < minAllowed || (maxSpan > minSpan * ratio && area < HallwayMaxAreaM2);
        }

        /// <summary>
        /// Doorway-aware variant for callers that have the tile: the bounds rule, OR the
        /// junction signature above. The 3-arg overload stays for callers with no tile
        /// reference (e.g. authored-pose validation working from raw bounds).
        /// </summary>
        internal static bool LooksHallwayLike(Bounds bounds, float area, bool strict, int usedDoorwayCount)
        {
            if (LooksHallwayLike(bounds, area, strict))
                return true;
            return usedDoorwayCount >= JunctionMinUsedDoorways && area < JunctionMaxAreaM2;
        }
    }
}
