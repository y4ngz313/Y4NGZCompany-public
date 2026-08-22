using System;
using System.Collections.Generic;
using DunGen;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    [Serializable]
    public sealed class AuthoredInteriorPlacementProfile
    {
        public int schemaVersion = 1;
        public List<AuthoredInteriorPlacementRecord> placements = new List<AuthoredInteriorPlacementRecord>();
        public List<string> legacyLocalImportKeys = new List<string>();
    }

    [Serializable]
    public sealed class AuthoredInteriorPlacementRecord
    {
        public string objectKind;
        public string objectId;
        public string timestampUtc;
        public string flowName;
        public string dungeonName;
        public string dungeonFingerprint;
        public string tileName;
        public int tileSourceIndex = -1;
        public Vector3 tileWorldCenter;
        public Vector3 tileBoundsSize;
        public int tileDoorwayCount;
        public float normalizedPathDepth;
        public float normalizedBranchDepth;
        public bool isOnMainPath;
        public string containerSize;
        public Vector3 tileLocalPosition;
        public Vector3 tileLocalEuler;
        public string metadataJson;
    }

    public readonly struct AuthoredInteriorPlacementPose
    {
        public readonly Tile Tile;
        public readonly Vector3 WorldPosition;
        public readonly Quaternion WorldRotation;
        public readonly string Source;
        public readonly AuthoredInteriorPlacementRecord Record;

        public AuthoredInteriorPlacementPose(
            Tile tile,
            Vector3 worldPosition,
            Quaternion worldRotation,
            string source,
            AuthoredInteriorPlacementRecord record)
        {
            Tile = tile;
            WorldPosition = worldPosition;
            WorldRotation = worldRotation;
            Source = source ?? string.Empty;
            Record = record;
        }
    }

    internal readonly struct AuthoredInteriorRecordEntry
    {
        internal readonly AuthoredInteriorPlacementRecord Record;
        internal readonly bool IsLocal;
        internal readonly string Source;

        internal AuthoredInteriorRecordEntry(AuthoredInteriorPlacementRecord record, bool isLocal, string source)
        {
            Record = record;
            IsLocal = isLocal;
            Source = source ?? string.Empty;
        }
    }

    internal readonly struct AuthoredInteriorTileMatch
    {
        internal readonly Tile Tile;
        internal readonly int Index;
        internal readonly float Score;

        internal AuthoredInteriorTileMatch(Tile tile, int index, float score)
        {
            Tile = tile;
            Index = index;
            Score = score;
        }
    }

    public sealed class AuthoredInteriorTileMarker : MonoBehaviour
    {
        public string FlowName;
        public string TileName;
        public string TileRequestKey;
    }
}
