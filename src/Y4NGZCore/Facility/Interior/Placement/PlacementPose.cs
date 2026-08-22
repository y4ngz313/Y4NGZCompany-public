using DunGen;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    public readonly struct PlacementPose
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly Vector3 Forward;
        public readonly Vector3 WallNormal;
        public readonly Vector3 InteractionPoint;
        public readonly Tile Tile;
        public readonly string TileName;
        public readonly string Source;
        public readonly float Score;
        public readonly float EntrancePathDistance;

        public PlacementPose(
            Vector3 position,
            Quaternion rotation,
            Vector3 wallNormal,
            Vector3 interactionPoint,
            Tile tile,
            string source,
            float score,
            float entrancePathDistance)
            : this(position, rotation, wallNormal, interactionPoint, tile, source, score, entrancePathDistance, null)
        {
        }

        public PlacementPose(
            Vector3 position,
            Quaternion rotation,
            Vector3 wallNormal,
            Vector3 interactionPoint,
            Tile tile,
            string source,
            float score,
            float entrancePathDistance,
            Vector3? logicalForward = null)
        {
            Position = position;
            Rotation = rotation;
            Forward = SafeForward(logicalForward.HasValue ? logicalForward.Value : rotation * Vector3.forward, rotation);
            WallNormal = wallNormal;
            InteractionPoint = interactionPoint;
            Tile = tile;
            TileName = tile != null ? tile.name : "<null>";
            Source = source ?? "unknown";
            Score = score;
            EntrancePathDistance = entrancePathDistance;
        }

        private static Vector3 SafeForward(Vector3 forward, Quaternion rotation)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude >= 1e-6f) return forward.normalized;

            Vector3 fallback = rotation * Vector3.forward;
            fallback.y = 0f;
            if (fallback.sqrMagnitude >= 1e-6f) return fallback.normalized;

            return Vector3.forward;
        }
    }
}
