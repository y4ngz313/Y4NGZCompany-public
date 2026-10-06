using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using DunGen;
using DunGen.Graph;
using UnityEngine;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    public static class AuthoredInteriorPlacementStore
    {
        private const string LocalFolderName = Core.Y4NGZCompanyPaths.LocalDataDirName;
        private const string LocalFileName = "interior-authored-placements.local.json";
        private const string PackFileName = "interior-authored-placements.json";
        private const string CommunityPackFolderName = "placement-packs";
        private const string PluginAdjacentPackPattern = "*.placement-pack.json";
        private const string CommunityPackSourcePrefix = "community-pack:";
        private const string LegacyLocalInteriorImportKey = "legacy-local-interior";
        private const string LegacyLocalCameraSuppressionImportKey = "legacy-local-camera-suppression";
        private const string LegacyLocalDefuseImportKey = "legacy-local-defuse";
        private const string LegacyLocalBreachImportKey = "legacy-local-breach";
        private const string LegacyBreachFileName = "breach-authored-placements.local.json";
        private const float MaxTilePlacementScore = 35f;
        private const float MaxTilePlacementHorizontalDistance = 3.5f;
        private const float MaxTilePlacementVerticalPenalty = 6f;
        public const float BoundsMismatchScorePenalty = 1000f;
        private const string StableFingerprintMarker = "_fnv1a64_";
        private const ulong Fnv1a64OffsetBasis = 14695981039346656037UL;
        private const ulong Fnv1a64Prime = 1099511628211UL;

        private static readonly Regex TrailingTileInstanceMarker = new Regex(
            @"(?:\s*\(\s*clone\s*\)\s*|\s*\(\s*\d+\s*\)\s*|[_\s-]+\d+\s*)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly List<AuthoredInteriorRecordEntry> PackRecords = new List<AuthoredInteriorRecordEntry>();
        private static readonly List<AuthoredInteriorRecordEntry> CommunityPackRecords = new List<AuthoredInteriorRecordEntry>();
        private static AuthoredInteriorPlacementProfile _localProfile = new AuthoredInteriorPlacementProfile();
        private static bool _loaded;
        private static DateTime _localWriteUtc;
        private static DateTime _packWriteUtc;
        private static Dictionary<string, DateTime> _communityPackWriteUtc =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static int _communityPackFileCount;
        private static readonly object LoadLock = new object();

        public static string LocalProfilePath => Path.Combine(Paths.ConfigPath, LocalFolderName, LocalFileName);
        public static string CommunityPackFolderPath =>
            Path.Combine(Paths.ConfigPath, LocalFolderName, CommunityPackFolderName);

        private static string PackProfilePath =>
            Path.Combine(Path.GetDirectoryName(typeof(AuthoredInteriorPlacementStore).Assembly.Location) ?? string.Empty, PackFileName);

        public static void Load()
        {
            lock (LoadLock)
            {
                List<string> communityPackPaths = DiscoverCommunityPackPaths();
                Dictionary<string, DateTime> communityPackWriteUtc = BuildWriteTimeSnapshot(communityPackPaths);
                DateTime localWrite = GetLastWriteUtc(LocalProfilePath);
                DateTime packWrite = GetLastWriteUtc(PackProfilePath);
                if (_loaded &&
                    localWrite == _localWriteUtc &&
                    packWrite == _packWriteUtc &&
                    WriteTimeSnapshotsMatch(_communityPackWriteUtc, communityPackWriteUtc))
                {
                    return;
                }

                _loaded = true;
                _localWriteUtc = localWrite;
                _packWriteUtc = packWrite;
                _communityPackWriteUtc = communityPackWriteUtc;
                _communityPackFileCount = communityPackPaths.Count;
                PackRecords.Clear();
                CommunityPackRecords.Clear();
                _localProfile = new AuthoredInteriorPlacementProfile();
                EnsureProfileCollections(_localProfile);

                LoadProfile(PackProfilePath, PackRecords, isLocal: false, source: "pack");
                LoadCanonicalLocalProfile();
                ImportLegacyLocalProfiles();
                LoadCommunityPacks(communityPackPaths);

                int legacyFingerprintCount = CountLegacyFingerprintRecords();
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.AuthoredPlacement] FINGERPRINT_MIGRATION legacyRecords={legacyFingerprintCount}; records refresh to FNV-1a after their next successful fallback resolve and persist on the next local save.");
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.AuthoredPlacement] Loaded pack={PackRecords.Count}, communityPacks={_communityPackFileCount}, communityRecords={CommunityPackRecords.Count}, local={(_localProfile.placements != null ? _localProfile.placements.Count : 0)}, localPath='{LocalProfilePath}', communityPath='{CommunityPackFolderPath}'.");
            }
        }

        public static IReadOnlyList<string> GetConfiguredFlowNames(params string[] objectKinds)
        {
            Load();
            HashSet<string> kinds = BuildKindSet(objectKinds);
            return EnumerateMergedRecords()
                .Where(entry => entry.Record != null)
                .Where(entry => kinds.Count == 0 || kinds.Contains(AuthoredInteriorPlacementKinds.Normalize(entry.Record.objectKind)))
                .Select(entry => entry.Record.flowName)
                .Where(flow => !string.IsNullOrWhiteSpace(flow))
                .Select(flow => flow.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(flow => flow, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static IReadOnlyList<AuthoredInteriorPlacementRecord> GetRecordsForFlow(string objectKind, string flowName)
        {
            Load();
            string kind = AuthoredInteriorPlacementKinds.Normalize(objectKind);
            if (string.IsNullOrWhiteSpace(flowName))
                return Array.Empty<AuthoredInteriorPlacementRecord>();

            return EnumerateMergedRecords()
                .Where(entry => entry.Record != null)
                .Where(entry => string.Equals(AuthoredInteriorPlacementKinds.Normalize(entry.Record.objectKind), kind, StringComparison.OrdinalIgnoreCase))
                .Where(entry => string.Equals(entry.Record.flowName ?? string.Empty, flowName, StringComparison.OrdinalIgnoreCase))
                .Select(entry => entry.Record)
                .OrderBy(record => record.objectId ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(record => record.tileName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static bool RecordPlacement(Transform transform, string objectKind, string objectId, string metadataJson, out string message)
        {
            message = string.Empty;
            if (transform == null)
            {
                message = "missing placement transform";
                return false;
            }

            return RecordWorldPose(transform.position, transform.rotation, objectKind, objectId, metadataJson, out message);
        }

        public static bool RecordCameraView(string objectId, Vector3 position, Quaternion rotation, out string message)
        {
            string metadata = AuthoredInteriorPlacementMetadata.CctvCamera(objectId, "debugtools-ghost");
            return RecordWorldPose(position, rotation, AuthoredInteriorPlacementKinds.CctvCamera, objectId, metadata, out message);
        }

        public static bool RecordCameraSuppression(
            Vector3 worldPosition,
            Quaternion worldRotation,
            bool authoredCamera,
            string authoredCameraId,
            out string message)
        {
            Load();
            message = string.Empty;

            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
            {
                message = "load an interior before suppressing a camera";
                return false;
            }

            if (!TryFindBestTileAtPosition(dungeon, worldPosition, out Tile tile, out int tileIndex))
            {
                message = "camera is not inside a generated interior tile";
                return false;
            }

            string kind = authoredCamera
                ? AuthoredInteriorPlacementKinds.CameraDeleted
                : AuthoredInteriorPlacementKinds.CameraDisabled;
            string id = authoredCamera && !string.IsNullOrWhiteSpace(authoredCameraId)
                ? authoredCameraId.Trim()
                : "auto";
            AuthoredInteriorPlacementRecord record = CreateRecord(
                worldPosition,
                worldRotation,
                tile,
                tileIndex,
                kind,
                id,
                string.Empty);

            lock (LoadLock)
            {
                EnsureProfileCollections(_localProfile);
                if (authoredCamera)
                {
                    _localProfile.placements.RemoveAll(existing =>
                        existing != null &&
                        AuthoredInteriorPlacementKinds.IsCctvCamera(existing.objectKind) &&
                        string.Equals(existing.objectId ?? string.Empty, id, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.flowName ?? string.Empty, record.flowName ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(
                            NormalizeTileNameForMatch(existing.tileName),
                            NormalizeTileNameForMatch(record.tileName),
                            StringComparison.OrdinalIgnoreCase));
                }

                _localProfile.placements.RemoveAll(existing => SamePlacementSlot(existing, record));
                _localProfile.placements.Add(record);
                SaveLocalProfile();
            }

            message = authoredCamera
                ? $"deleted authored camera {id}"
                : $"disabled auto camera {tile.name}";
            return true;
        }

        public static bool TryGetAuthoredCameraDeletion(
            AuthoredInteriorPlacementRecord cameraRecord,
            Tile cameraTile,
            out AuthoredInteriorPlacementRecord suppressionRecord,
            out string source)
        {
            suppressionRecord = null;
            source = null;
            if (cameraRecord == null ||
                cameraTile == null ||
                !AuthoredInteriorPlacementKinds.IsCctvCamera(cameraRecord.objectKind))
            {
                return false;
            }

            return TryGetCameraSuppression(
                AuthoredInteriorPlacementKinds.CameraDeleted,
                cameraTile,
                record => string.Equals(
                    record.objectId ?? string.Empty,
                    cameraRecord.objectId ?? string.Empty,
                    StringComparison.OrdinalIgnoreCase),
                out suppressionRecord,
                out source);
        }

        public static bool TryGetCameraTileSuppression(
            Tile tile,
            out AuthoredInteriorPlacementRecord suppressionRecord,
            out string source)
        {
            return TryGetCameraSuppression(
                AuthoredInteriorPlacementKinds.CameraDisabled,
                tile,
                null,
                out suppressionRecord,
                out source);
        }

        public static bool TryResolveFirstPose(string objectKind, out AuthoredInteriorPlacementPose pose)
        {
            pose = default;
            if (!TryResolvePoses(objectKind, out List<AuthoredInteriorPlacementPose> poses) || poses.Count == 0)
                return false;
            pose = poses[0];
            return true;
        }

        public static bool TryResolvePoses(string objectKind, out List<AuthoredInteriorPlacementPose> poses)
        {
            Load();
            poses = new List<AuthoredInteriorPlacementPose>();

            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return false;

            string kind = AuthoredInteriorPlacementKinds.Normalize(objectKind);
            string flow = ResolveFlowName();
            IReadOnlyList<AuthoredInteriorPlacementRecord> records = GetRecordsForFlow(kind, flow);
            bool firstResolutionForKind = AuthoredPlacementRoundReport.BeginResolutionKind(
                flow,
                CountRecordsForOtherFlows(flow),
                kind);
            if (firstResolutionForKind)
                ReportMatchingShadows(dungeon.AllTiles, kind, flow);

            for (int i = 0; i < records.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = records[i];
                string source = ResolveRecordSource(record);
                AuthoredPlacementRoundReport.RecordConsidered(record, source);
                if (!TryFindBestTileForRecord(
                        dungeon.AllTiles,
                        record,
                        out Tile tile,
                        out string reason,
                        out string matchOutcome,
                        out int candidateCount))
                {
                    AuthoredPlacementRoundReport.RecordTileAbsent(record, source, reason);
                    CoreDiagnostics.Log?.LogInfo(
                        $"[Y4NGZ.AuthoredPlacement] RESOLVE_SKIP kind={kind} id='{record?.objectId}' tile='{record?.tileName}' reason={reason}.");
                    continue;
                }

                // #874: nothing Y4NGZ places lands in an excluded tile (the Rubber Rooms padded
                // cells), authored records included. Callers fall through to their procedural path.
                if (InteriorAnchorService.IsTileExcludedFromPlacement(tile))
                {
                    AuthoredPlacementRoundReport.RecordSuppressed(record, "padded-cell");
                    if (firstResolutionForKind)
                        CoreDiagnostics.Log?.LogInfo(
                            $"[Y4NGZ.AuthoredPlacement] RESOLVE_SKIP kind={kind} id='{record?.objectId}' tile='{tile?.name}' reason=padded-cell (authored record skipped: padded cell).");
                    continue;
                }

                AuthoredPlacementRoundReport.RecordMatched(
                    record,
                    source,
                    matchOutcome,
                    candidateCount,
                    tile?.name);
                poses.Add(new AuthoredInteriorPlacementPose(
                    tile,
                    TileLocalToWorld(tile, record.tileLocalPosition),
                    tile.Placement.Rotation * Quaternion.Euler(record.tileLocalEuler),
                    BuildPoseSource(source),
                    record));
            }

            return poses.Count > 0;
        }

        public static string BuildTileRequestKey(AuthoredInteriorPlacementRecord record)
        {
            if (record == null)
                return string.Empty;

            return string.Join("|",
                record.flowName ?? string.Empty,
                record.tileName ?? string.Empty,
                Mathf.RoundToInt(Mathf.Abs(record.tileBoundsSize.x) * 10f).ToString(),
                Mathf.RoundToInt(Mathf.Abs(record.tileBoundsSize.y) * 10f).ToString(),
                Mathf.RoundToInt(Mathf.Abs(record.tileBoundsSize.z) * 10f).ToString());
        }

        public static string DeletePlacement(string objectKind, string objectId)
        {
            Load();
            string kind = AuthoredInteriorPlacementKinds.Normalize(objectKind);
            string id = string.IsNullOrWhiteSpace(objectId) ? kind : objectId.Trim();
            string flow = ResolveFlowName();

            if (_localProfile.placements == null)
                _localProfile.placements = new List<AuthoredInteriorPlacementRecord>();

            int removed = _localProfile.placements.RemoveAll(record =>
                record != null &&
                string.Equals(AuthoredInteriorPlacementKinds.Normalize(record.objectKind), kind, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(record.objectId ?? string.Empty, id, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(record.flowName ?? string.Empty, flow, StringComparison.OrdinalIgnoreCase));

            if (removed > 0)
                SaveLocalProfile();

            return removed > 0
                ? $"deleted {AuthoredInteriorPlacementKinds.DisplayLabel(kind)} {id}"
                : $"no local {AuthoredInteriorPlacementKinds.DisplayLabel(kind)} {id} placement found";
        }

        public static string BuildStatus()
        {
            Load();
            int local = _localProfile.placements != null ? _localProfile.placements.Count : 0;
            return $"Authored placements loaded. local={local}, pack={PackRecords.Count}, communityPacks={_communityPackFileCount}, communityRecords={CommunityPackRecords.Count}, path={LocalProfilePath}";
        }

        public static bool ExportLocalProfile(
            string flowName,
            out string exportPath,
            out int recordCount,
            out string message)
        {
            Load();
            exportPath = null;
            recordCount = 0;
            message = string.Empty;
            string flowFilter = string.IsNullOrWhiteSpace(flowName) ? null : flowName.Trim();

            lock (LoadLock)
            {
                EnsureProfileCollections(_localProfile);
                List<AuthoredInteriorPlacementRecord> exportedRecords = _localProfile.placements
                    .Where(record => record != null)
                    .Where(record =>
                        flowFilter == null ||
                        string.Equals(record.flowName ?? string.Empty, flowFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (exportedRecords.Count == 0)
                {
                    message = flowFilter == null
                        ? "the local profile has no placements to export"
                        : $"the local profile has no placements for flow '{flowFilter}'";
                    return false;
                }

                try
                {
                    Directory.CreateDirectory(CommunityPackFolderPath);
                    string exportBaseName = BuildExportBaseName(flowFilter);
                    exportPath = FindAvailableExportPath(exportBaseName);
                    var exportProfile = new AuthoredInteriorPlacementProfile
                    {
                        schemaVersion = 1,
                        placements = exportedRecords,
                        legacyLocalImportKeys = new List<string>(),
                    };
                    File.WriteAllText(exportPath, WriteProfile(exportProfile));
                    recordCount = exportedRecords.Count;
                    message = $"exported {recordCount} local placement(s) to '{exportPath}'";
                    return true;
                }
                catch (Exception ex)
                {
                    exportPath = null;
                    message = $"failed writing placement pack: {ex.Message}";
                    CoreDiagnostics.Log?.LogWarning(
                        $"[Y4NGZ.AuthoredPlacement] Failed exporting local profile to '{CommunityPackFolderPath}': {ex.Message}");
                    return false;
                }
            }
        }

        private static bool RecordWorldPose(Vector3 worldPosition, Quaternion worldRotation, string objectKind, string objectId, string metadataJson, out string message)
        {
            Load();

            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
            {
                message = "load an interior before saving placement";
                return false;
            }

            if (!TryFindBestTileAtPosition(dungeon, worldPosition, out Tile tile, out int tileIndex))
            {
                message = "move placement inside a generated interior tile";
                return false;
            }

            AuthoredInteriorPlacementRecord record = CreateRecord(worldPosition, worldRotation, tile, tileIndex, objectKind, objectId, metadataJson);
            lock (LoadLock)
            {
                if (_localProfile.placements == null)
                    _localProfile.placements = new List<AuthoredInteriorPlacementRecord>();

                _localProfile.placements.RemoveAll(existing => SamePlacementSlot(existing, record));
                _localProfile.placements.Add(record);
                SaveLocalProfile();
            }
            message = $"saved {AuthoredInteriorPlacementKinds.DisplayLabel(record.objectKind)} {record.objectId} on {record.flowName} / {record.tileName}";
            return true;
        }

        private static AuthoredInteriorPlacementRecord CreateRecord(Vector3 worldPosition, Quaternion worldRotation, Tile tile, int tileIndex, string objectKind, string objectId, string metadataJson)
        {
            string kind = AuthoredInteriorPlacementKinds.Normalize(objectKind);
            string id = string.IsNullOrWhiteSpace(objectId) ? kind : objectId.Trim();
            Quaternion localRot = Quaternion.Inverse(tile.Placement.Rotation) * worldRotation;
            ReadTileDepth(tile, out float pathDepth, out float branchDepth, out bool onMainPath);

            return new AuthoredInteriorPlacementRecord
            {
                objectKind = kind,
                objectId = id,
                timestampUtc = DateTime.UtcNow.ToString("o"),
                flowName = ResolveFlowName(),
                dungeonName = ResolveDungeonName(),
                dungeonFingerprint = BuildDungeonFingerprint(),
                tileName = tile.name ?? "<unnamed>",
                tileSourceIndex = tileIndex,
                tileWorldCenter = tile.Bounds.center,
                tileBoundsSize = tile.Bounds.size,
                tileDoorwayCount = tile.UsedDoorways != null ? tile.UsedDoorways.Count : 0,
                normalizedPathDepth = pathDepth,
                normalizedBranchDepth = branchDepth,
                isOnMainPath = onMainPath,
                tileLocalPosition = WorldToTileLocal(tile, worldPosition),
                tileLocalEuler = localRot.eulerAngles,
                metadataJson = metadataJson ?? string.Empty,
            };
        }

        private static List<string> DiscoverCommunityPackPaths()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Directory.CreateDirectory(CommunityPackFolderPath);
                foreach (string path in Directory.EnumerateFiles(
                             CommunityPackFolderPath,
                             "*.json",
                             SearchOption.TopDirectoryOnly))
                {
                    paths.Add(Path.GetFullPath(path));
                }
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZ.AuthoredPlacement] Failed scanning community pack folder '{CommunityPackFolderPath}': {ex.Message}");
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(Paths.PluginPath) && Directory.Exists(Paths.PluginPath))
                {
                    foreach (string path in Directory.EnumerateFiles(
                                 Paths.PluginPath,
                                 PluginAdjacentPackPattern,
                                 SearchOption.AllDirectories))
                    {
                        string directory = Path.GetDirectoryName(path);
                        if (DirectoryContainsPluginDll(directory))
                            paths.Add(Path.GetFullPath(path));
                    }
                }
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZ.AuthoredPlacement] Failed scanning plugin-adjacent community packs under '{Paths.PluginPath}': {ex.Message}");
            }

            return paths
                .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(path => path, StringComparer.Ordinal)
                .ToList();
        }

        private static bool DirectoryContainsPluginDll(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return false;

            try
            {
                return Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly).Any();
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZ.AuthoredPlacement] Failed checking community pack directory '{directory}' for plugin DLLs: {ex.Message}");
                return false;
            }
        }

        private static Dictionary<string, DateTime> BuildWriteTimeSnapshot(IReadOnlyList<string> paths)
        {
            var snapshot = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            if (paths == null)
                return snapshot;

            for (int i = 0; i < paths.Count; i++)
                snapshot[paths[i]] = GetLastWriteUtc(paths[i]);
            return snapshot;
        }

        private static bool WriteTimeSnapshotsMatch(
            IReadOnlyDictionary<string, DateTime> current,
            IReadOnlyDictionary<string, DateTime> next)
        {
            if (ReferenceEquals(current, next))
                return true;
            if (current == null || next == null || current.Count != next.Count)
                return false;

            foreach (KeyValuePair<string, DateTime> entry in next)
            {
                if (!current.TryGetValue(entry.Key, out DateTime writeUtc) || writeUtc != entry.Value)
                    return false;
            }

            return true;
        }

        private static void LoadCommunityPacks(IReadOnlyList<string> packPaths)
        {
            if (packPaths == null)
                return;

            for (int packIndex = 0; packIndex < packPaths.Count; packIndex++)
            {
                string path = packPaths[packIndex];
                string fileName = Path.GetFileName(path);
                string source = CommunityPackSourcePrefix + path;
                var records = new List<AuthoredInteriorPlacementRecord>();
                bool read = LoadProfile(path, records, source);
                int recordsLoaded = 0;
                int shadowed = 0;
                var flows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (read)
                {
                    for (int recordIndex = 0; recordIndex < records.Count; recordIndex++)
                    {
                        AuthoredInteriorPlacementRecord record = records[recordIndex];
                        if (record == null)
                            continue;

                        if (!string.IsNullOrWhiteSpace(record.flowName))
                            flows.Add(record.flowName.Trim());

                        string shadowedBy = FindCommunityShadowSource(record);
                        if (!string.IsNullOrEmpty(shadowedBy))
                        {
                            shadowed++;
                            CoreDiagnostics.Log?.LogWarning(
                                $"[Y4NGZ.AuthoredPlacement] COMMUNITY_SHADOW pack='{fileName}' kind={AuthoredInteriorPlacementKinds.Normalize(record.objectKind)} id='{record.objectId}' flow='{record.flowName}' shadowedBy='{shadowedBy}'.");
                            continue;
                        }

                        CommunityPackRecords.Add(new AuthoredInteriorRecordEntry(record, false, source));
                        recordsLoaded++;
                    }
                }

                string flowNames = flows.Count == 0
                    ? "<none>"
                    : string.Join(",", flows.OrderBy(flow => flow, StringComparer.OrdinalIgnoreCase));
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.AuthoredPlacement] COMMUNITY_PACK pack='{fileName}' path='{path}' records={records.Count} recordsLoaded={recordsLoaded} shadowed={shadowed} flowsCovered={flows.Count} flows='{flowNames}' status={(read ? "loaded" : "failed")}.");
            }
        }

        private static string FindCommunityShadowSource(AuthoredInteriorPlacementRecord record)
        {
            if (record == null)
                return null;

            if (_localProfile?.placements != null &&
                _localProfile.placements.Any(local => SamePlacementSlot(local, record)))
            {
                return "local profile";
            }

            for (int i = 0; i < PackRecords.Count; i++)
            {
                AuthoredInteriorRecordEntry entry = PackRecords[i];
                if (!SamePlacementSlot(entry.Record, record))
                    continue;

                return string.Equals(entry.Source, "pack", StringComparison.OrdinalIgnoreCase)
                    ? $"shipped pack {PackFileName}"
                    : $"shipped pack {entry.Source}";
            }

            for (int i = 0; i < CommunityPackRecords.Count; i++)
            {
                AuthoredInteriorRecordEntry entry = CommunityPackRecords[i];
                if (SamePlacementSlot(entry.Record, record))
                    return DescribeCommunityPackSource(entry.Source);
            }

            return null;
        }

        private static string DescribeCommunityPackSource(string source)
        {
            if (string.IsNullOrWhiteSpace(source) ||
                !source.StartsWith(CommunityPackSourcePrefix, StringComparison.OrdinalIgnoreCase))
            {
                return "earlier community pack";
            }

            string path = source.Substring(CommunityPackSourcePrefix.Length);
            return $"community pack {Path.GetFileName(path)}";
        }

        private static void LoadCanonicalLocalProfile()
        {
            if (!File.Exists(LocalProfilePath))
                return;

            if (!TryReadProfile(LocalProfilePath, "local", out AuthoredInteriorPlacementProfile profile))
                return;

            _localProfile = profile ?? new AuthoredInteriorPlacementProfile();
            EnsureProfileCollections(_localProfile);
            if (NormalizeAndFilterProfile(_localProfile))
                SaveLocalProfile();
        }

        private static void ImportLegacyLocalProfiles()
        {
            bool changed = false;
            changed |= ImportLegacyInteriorAuthoredProfile(
                Path.Combine(Paths.ConfigPath, "LethalCCTV", "interior-authored-placements.local.json"),
                isLocal: true,
                legacyLocalImportKey: LegacyLocalInteriorImportKey);
            changed |= ImportLegacyInteriorAuthoredProfile(
                Path.Combine(Paths.ConfigPath, "LethalCCTV", "interior-authored-placements.local.json"),
                isLocal: true,
                legacyLocalImportKey: LegacyLocalCameraSuppressionImportKey,
                suppressionOnly: true);
            changed |= ImportLegacyInteriorAuthoredProfile(
                Path.Combine(Paths.ConfigPath, "LethalCCTV", "interior-authored-placements.local.json"),
                isLocal: true,
                legacyLocalImportKey: LegacyLocalDefuseImportKey,
                requiredKind: AuthoredInteriorPlacementKinds.DeadDropBomb);
            // The standalone breach profile now lives in the unified local data
            // directory (#155's startup migration moves it there); the old
            // LGUContractHUD/ home is still checked for pre-migration installs.
            // Same import key: whichever copy is found first wins, once.
            changed |= ImportLegacyBreachProfile(
                Path.Combine(Paths.ConfigPath, LocalFolderName, LegacyBreachFileName),
                isLocal: true,
                legacyLocalImportKey: LegacyLocalBreachImportKey);
            changed |= ImportLegacyBreachProfile(
                Path.Combine(Paths.ConfigPath, "LGUContractHUD", LegacyBreachFileName),
                isLocal: true,
                legacyLocalImportKey: LegacyLocalBreachImportKey);

            string dllDir = Path.GetDirectoryName(typeof(AuthoredInteriorPlacementStore).Assembly.Location) ?? string.Empty;
            ImportLegacyInteriorAuthoredProfile(Path.Combine(dllDir, "interior-authored-placements.json"), isLocal: false, legacyLocalImportKey: null);
            ImportLegacyBreachProfile(Path.Combine(dllDir, "breach-authored-placements.json"), isLocal: false, legacyLocalImportKey: null);

            if (changed)
                SaveLocalProfile();
        }

        private static bool ImportLegacyInteriorAuthoredProfile(
            string path,
            bool isLocal,
            string legacyLocalImportKey,
            string requiredKind = null,
            bool suppressionOnly = false)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;
            if (isLocal && IsLegacyLocalImportComplete(legacyLocalImportKey))
                return false;

            List<AuthoredInteriorPlacementRecord> imported = new List<AuthoredInteriorPlacementRecord>();
            if (!LoadProfile(path, imported, source: isLocal ? "legacy-local-interior" : "legacy-pack-interior"))
                return false;

            bool changed = false;
            for (int i = 0; i < imported.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = imported[i];
                if (record == null)
                    continue;

                string kind = AuthoredInteriorPlacementKinds.Normalize(record.objectKind);
                if (suppressionOnly && !IsCameraSuppressionRecord(record))
                    continue;
                if (!string.IsNullOrWhiteSpace(requiredKind) &&
                    !string.Equals(kind, AuthoredInteriorPlacementKinds.Normalize(requiredKind), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                record.objectKind = kind;
                if (string.Equals(kind, "dead-drop", StringComparison.OrdinalIgnoreCase))
                    record.objectKind = AuthoredInteriorPlacementKinds.DeadDropBomb;

                AddImportedRecord(record, isLocal, isLocal ? "legacy-local-interior" : "legacy-pack-interior", ref changed);
            }

            if (isLocal)
                changed |= MarkLegacyLocalImportComplete(legacyLocalImportKey);

            return changed && isLocal;
        }

        private static bool ImportLegacyBreachProfile(string path, bool isLocal, string legacyLocalImportKey)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;
            if (isLocal && IsLegacyLocalImportComplete(legacyLocalImportKey))
                return false;

            List<AuthoredInteriorPlacementRecord> imported = new List<AuthoredInteriorPlacementRecord>();
            if (!LoadProfile(path, imported, source: isLocal ? "legacy-local-breach" : "legacy-pack-breach"))
                return false;

            bool changed = false;
            for (int i = 0; i < imported.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = imported[i];
                if (record == null)
                    continue;

                string kind = AuthoredInteriorPlacementKinds.Normalize(record.objectKind);
                if (!string.Equals(kind, AuthoredInteriorPlacementKinds.BlacksiteContainer, StringComparison.OrdinalIgnoreCase))
                    continue;

                record.objectKind = AuthoredInteriorPlacementKinds.BlacksiteContainer;
                if (string.IsNullOrWhiteSpace(record.metadataJson))
                    record.metadataJson = AuthoredInteriorPlacementMetadata.Container(ReadLegacyContainerSize(record));

                AddImportedRecord(record, isLocal, isLocal ? "legacy-local-breach" : "legacy-pack-breach", ref changed);
            }

            if (isLocal)
                changed |= MarkLegacyLocalImportComplete(legacyLocalImportKey);

            return changed && isLocal;
        }

        private static void AddImportedRecord(AuthoredInteriorPlacementRecord record, bool isLocal, string source, ref bool changed)
        {
            if (record == null)
                return;

            NormalizeRecord(record);

            if (isLocal)
            {
                if (_localProfile.placements == null)
                    _localProfile.placements = new List<AuthoredInteriorPlacementRecord>();

                if (_localProfile.placements.Any(existing => SamePlacementSlot(existing, record)))
                    return;

                _localProfile.placements.Add(record);
                changed = true;
            }
            else
            {
                if (PackRecords.Any(entry => SamePackRecord(entry.Record, record)))
                    return;

                PackRecords.Add(new AuthoredInteriorRecordEntry(record, false, source));
            }
        }

        private static string ReadLegacyContainerSize(AuthoredInteriorPlacementRecord record)
        {
            if (record == null)
                return "medium";

            try
            {
                System.Reflection.FieldInfo field = record.GetType().GetField("containerSize");
                if (field != null && field.GetValue(record) is string size)
                    return size;
            }
            catch
            {
            }

            return "medium";
        }

        private static bool LoadProfile(string path, List<AuthoredInteriorRecordEntry> destination, bool isLocal, string source)
        {
            var records = new List<AuthoredInteriorPlacementRecord>();
            if (!LoadProfile(path, records, source))
                return false;

            for (int i = 0; i < records.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = records[i];
                if (record == null)
                    continue;

                if (!isLocal && destination.Any(entry => SamePackRecord(entry.Record, record)))
                    continue;

                destination.Add(new AuthoredInteriorRecordEntry(record, isLocal, source));
            }

            return true;
        }

        private static bool LoadProfile(string path, List<AuthoredInteriorPlacementRecord> destination, string source)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || destination == null)
                return false;

            if (!TryReadProfile(path, source, out AuthoredInteriorPlacementProfile profile))
                return false;
            if (profile?.placements == null)
                return true;

            for (int i = 0; i < profile.placements.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = profile.placements[i];
                if (record == null)
                    continue;

                NormalizeRecord(record);

                destination.Add(record);
            }

            return true;
        }

        private static void SaveLocalProfile()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LocalProfilePath));
                _localProfile.schemaVersion = 1;
                EnsureProfileCollections(_localProfile);
                File.WriteAllText(LocalProfilePath, WriteProfile(_localProfile));
                _localWriteUtc = GetLastWriteUtc(LocalProfilePath);
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning($"[Y4NGZ.AuthoredPlacement] Failed writing local profile '{LocalProfilePath}': {ex.Message}");
            }
        }

        private static string BuildExportBaseName(string flowFilter)
        {
            string label = string.IsNullOrWhiteSpace(flowFilter) ? "all-flows" : flowFilter.Trim();
            label = Regex.Replace(label, @"[^A-Za-z0-9._-]+", "-").Trim('-', '.', '_');
            if (string.IsNullOrWhiteSpace(label))
                label = "flow";
            if (label.Length > 80)
                label = label.Substring(0, 80).TrimEnd('-', '.', '_');

            return "y4ngz-placement-pack-" +
                   label +
                   "-" +
                   DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        }

        private static string FindAvailableExportPath(string exportBaseName)
        {
            string candidate = Path.Combine(
                CommunityPackFolderPath,
                exportBaseName + ".placement-pack.json");
            int suffix = 2;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(
                    CommunityPackFolderPath,
                    exportBaseName + "-" + suffix.ToString(CultureInfo.InvariantCulture) + ".placement-pack.json");
                suffix++;
            }

            return candidate;
        }

        private static bool TryReadProfile(string path, string source, out AuthoredInteriorPlacementProfile profile)
        {
            profile = null;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            try
            {
                string json = File.ReadAllText(path);
                profile = ReadProfile(json) ?? new AuthoredInteriorPlacementProfile();
                EnsureProfileCollections(profile);
                return true;
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning($"[Y4NGZ.AuthoredPlacement] Failed loading profile '{path}' source={source}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// #591 — explicit mapping in place of JsonUtility. The shipped authored
        /// placement table and every community pack are read through this, and
        /// JsonUtility returns an empty record for all of them when the
        /// FixPluginTypesSerialization preloader patcher is not active. Field
        /// names and order match the previous output, so packs already on disk
        /// keep loading. Note <c>metadataJson</c> holds a nested JSON document as
        /// a string; it stays an opaque string here, escaped on write and
        /// unescaped on read, exactly as before.
        /// </summary>
        internal static AuthoredInteriorPlacementProfile ReadProfile(string json)
        {
            Core.Y4NGZJsonObject root = Core.Y4NGZJson.Parse(json);
            if (root == null)
                return null;

            AuthoredInteriorPlacementProfile profile = new AuthoredInteriorPlacementProfile
            {
                schemaVersion = root.GetInt("schemaVersion", 1),
                legacyLocalImportKeys = root.GetStringList("legacyLocalImportKeys"),
            };

            Core.Y4NGZJsonArray placements = root.GetArray("placements");
            if (placements == null)
                return profile;

            for (int i = 0; i < placements.Count; i++)
            {
                Core.Y4NGZJsonObject entry = placements.GetObject(i);
                if (entry == null)
                    continue;

                profile.placements.Add(new AuthoredInteriorPlacementRecord
                {
                    objectKind = entry.GetString("objectKind"),
                    objectId = entry.GetString("objectId"),
                    timestampUtc = entry.GetString("timestampUtc"),
                    flowName = entry.GetString("flowName"),
                    dungeonName = entry.GetString("dungeonName"),
                    dungeonFingerprint = entry.GetString("dungeonFingerprint"),
                    tileName = entry.GetString("tileName"),
                    tileSourceIndex = entry.GetInt("tileSourceIndex", -1),
                    tileWorldCenter = entry.GetVector3("tileWorldCenter"),
                    tileBoundsSize = entry.GetVector3("tileBoundsSize"),
                    tileDoorwayCount = entry.GetInt("tileDoorwayCount"),
                    normalizedPathDepth = entry.GetFloat("normalizedPathDepth"),
                    normalizedBranchDepth = entry.GetFloat("normalizedBranchDepth"),
                    isOnMainPath = entry.GetBool("isOnMainPath"),
                    containerSize = entry.GetString("containerSize"),
                    tileLocalPosition = entry.GetVector3("tileLocalPosition"),
                    tileLocalEuler = entry.GetVector3("tileLocalEuler"),
                    metadataJson = entry.GetString("metadataJson"),
                });
            }

            return profile;
        }

        private static string WriteProfile(AuthoredInteriorPlacementProfile profile)
        {
            Core.Y4NGZJsonObject root = new Core.Y4NGZJsonObject();
            root.SetInt("schemaVersion", profile?.schemaVersion ?? 1);
            Core.Y4NGZJsonArray placements = root.SetArray("placements");
            if (profile?.placements != null)
            {
                for (int i = 0; i < profile.placements.Count; i++)
                {
                    AuthoredInteriorPlacementRecord record = profile.placements[i];
                    if (record == null)
                        continue;

                    Core.Y4NGZJsonObject entry = placements.AddObject();
                    entry.SetString("objectKind", record.objectKind);
                    entry.SetString("objectId", record.objectId);
                    entry.SetString("timestampUtc", record.timestampUtc);
                    entry.SetString("flowName", record.flowName);
                    entry.SetString("dungeonName", record.dungeonName);
                    entry.SetString("dungeonFingerprint", record.dungeonFingerprint);
                    entry.SetString("tileName", record.tileName);
                    entry.SetInt("tileSourceIndex", record.tileSourceIndex);
                    entry.SetVector3("tileWorldCenter", record.tileWorldCenter);
                    entry.SetVector3("tileBoundsSize", record.tileBoundsSize);
                    entry.SetInt("tileDoorwayCount", record.tileDoorwayCount);
                    entry.SetFloat("normalizedPathDepth", record.normalizedPathDepth);
                    entry.SetFloat("normalizedBranchDepth", record.normalizedBranchDepth);
                    entry.SetBool("isOnMainPath", record.isOnMainPath);
                    entry.SetString("containerSize", record.containerSize);
                    entry.SetVector3("tileLocalPosition", record.tileLocalPosition);
                    entry.SetVector3("tileLocalEuler", record.tileLocalEuler);
                    entry.SetString("metadataJson", record.metadataJson);
                }
            }

            root.SetStringList("legacyLocalImportKeys", profile?.legacyLocalImportKeys);
            return Core.Y4NGZJson.Write(root);
        }

        private static void EnsureProfileCollections(AuthoredInteriorPlacementProfile profile)
        {
            if (profile == null)
                return;

            if (profile.placements == null)
                profile.placements = new List<AuthoredInteriorPlacementRecord>();
            if (profile.legacyLocalImportKeys == null)
                profile.legacyLocalImportKeys = new List<string>();
        }

        private static bool NormalizeAndFilterProfile(AuthoredInteriorPlacementProfile profile)
        {
            if (profile?.placements == null)
                return false;

            bool changed = false;
            for (int i = profile.placements.Count - 1; i >= 0; i--)
            {
                AuthoredInteriorPlacementRecord record = profile.placements[i];
                if (record == null)
                {
                    profile.placements.RemoveAt(i);
                    changed = true;
                    continue;
                }

                changed |= NormalizeRecord(record);
            }

            return changed;
        }

        private static bool IsLegacyLocalImportComplete(string importKey)
        {
            if (string.IsNullOrWhiteSpace(importKey))
                return false;

            EnsureProfileCollections(_localProfile);
            return _localProfile.legacyLocalImportKeys.Any(
                key => string.Equals(key, importKey, StringComparison.OrdinalIgnoreCase));
        }

        private static bool MarkLegacyLocalImportComplete(string importKey)
        {
            if (string.IsNullOrWhiteSpace(importKey))
                return false;

            EnsureProfileCollections(_localProfile);
            if (IsLegacyLocalImportComplete(importKey))
                return false;

            _localProfile.legacyLocalImportKeys.Add(importKey);
            return true;
        }

        private static IEnumerable<AuthoredInteriorRecordEntry> EnumerateMergedRecords()
        {
            var merged = new List<AuthoredInteriorRecordEntry>(PackRecords);
            merged.AddRange(CommunityPackRecords);
            if (_localProfile?.placements != null)
            {
                for (int i = 0; i < _localProfile.placements.Count; i++)
                {
                    AuthoredInteriorPlacementRecord local = _localProfile.placements[i];
                    if (local == null)
                        continue;

                    string slot = PlacementSlotKey(local);
                    merged.RemoveAll(entry => string.Equals(PlacementSlotKey(entry.Record), slot, StringComparison.OrdinalIgnoreCase));
                    merged.Add(new AuthoredInteriorRecordEntry(local, true, "local"));
                }
            }

            return merged;
        }

        private static int CountRecordsForOtherFlows(string currentFlow)
        {
            int count = 0;
            foreach (AuthoredInteriorRecordEntry entry in EnumerateMergedRecords())
            {
                AuthoredInteriorPlacementRecord record = entry.Record;
                if (record == null)
                    continue;
                if (!string.Equals(record.flowName ?? string.Empty, currentFlow ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    count++;
            }
            return count;
        }

        private static string ResolveRecordSource(AuthoredInteriorPlacementRecord record)
        {
            if (record == null)
                return "unknown";
            if (IsLocalRecord(record))
                return "local";

            for (int i = 0; i < PackRecords.Count; i++)
            {
                AuthoredInteriorRecordEntry entry = PackRecords[i];
                if (ReferenceEquals(entry.Record, record))
                    return string.IsNullOrWhiteSpace(entry.Source) ? "pack" : entry.Source;
            }

            for (int i = 0; i < CommunityPackRecords.Count; i++)
            {
                AuthoredInteriorRecordEntry entry = CommunityPackRecords[i];
                if (ReferenceEquals(entry.Record, record))
                    return string.IsNullOrWhiteSpace(entry.Source) ? "community-pack" : entry.Source;
            }

            return "pack";
        }

        private static string BuildPoseSource(string source)
        {
            if (string.Equals(source, "local", StringComparison.OrdinalIgnoreCase))
                return "authored-local";
            if (!string.IsNullOrWhiteSpace(source) &&
                source.StartsWith(CommunityPackSourcePrefix, StringComparison.OrdinalIgnoreCase))
            {
                return "authored-community-pack";
            }

            return "authored-pack";
        }

        private static void ReportMatchingShadows(
            IReadOnlyList<Tile> tiles,
            string objectKind,
            string currentFlow)
        {
            if (tiles == null || _localProfile?.placements == null || _localProfile.placements.Count == 0)
                return;

            string kind = AuthoredInteriorPlacementKinds.Normalize(objectKind);
            for (int packIndex = 0; packIndex < PackRecords.Count; packIndex++)
            {
                AuthoredInteriorPlacementRecord packRecord = PackRecords[packIndex].Record;
                if (packRecord == null ||
                    !string.Equals(AuthoredInteriorPlacementKinds.Normalize(packRecord.objectKind), kind, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(packRecord.flowName ?? string.Empty, currentFlow ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string packSlot = PlacementSlotKey(packRecord);
                AuthoredInteriorPlacementRecord shadowingLocal = null;
                for (int localIndex = _localProfile.placements.Count - 1; localIndex >= 0; localIndex--)
                {
                    AuthoredInteriorPlacementRecord localRecord = _localProfile.placements[localIndex];
                    if (localRecord != null &&
                        string.Equals(PlacementSlotKey(localRecord), packSlot, StringComparison.OrdinalIgnoreCase))
                    {
                        shadowingLocal = localRecord;
                        break;
                    }
                }

                if (shadowingLocal == null ||
                    !TryFindBestTileForRecord(
                        tiles,
                        packRecord,
                        out Tile matchedTile,
                        out _,
                        out string matchOutcome,
                        out int candidateCount,
                        emitAmbiguityLog: false))
                {
                    continue;
                }

                bool firstShadowReport = AuthoredPlacementRoundReport.RecordShadowedByLocal(
                    packRecord,
                    "pack",
                    shadowingLocal,
                    matchOutcome,
                    candidateCount,
                    matchedTile?.name);
                if (firstShadowReport)
                {
                    CoreDiagnostics.Log?.LogWarning(
                        $"[Y4NGZ.AuthoredPlacement] SHADOW_MATCH kind={kind} id='{packRecord.objectId}' flow='{currentFlow}' packTile='{packRecord.tileName}' matchedTile='{matchedTile?.name}' localTile='{shadowingLocal.tileName}'; local record overrides a pack record that would have matched this generation.");
                }
            }
        }

        private static bool IsLocalRecord(AuthoredInteriorPlacementRecord record)
        {
            if (record == null || _localProfile?.placements == null)
                return false;
            return _localProfile.placements.Contains(record);
        }

        private static HashSet<string> BuildKindSet(string[] objectKinds)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (objectKinds == null)
                return result;

            for (int i = 0; i < objectKinds.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(objectKinds[i]))
                    result.Add(AuthoredInteriorPlacementKinds.Normalize(objectKinds[i]));
            }
            return result;
        }

        private static bool NormalizeRecord(AuthoredInteriorPlacementRecord record)
        {
            if (record == null)
                return false;

            bool changed = false;
            string kind = AuthoredInteriorPlacementKinds.Normalize(record.objectKind);
            changed |= !string.Equals(record.objectKind ?? string.Empty, kind, StringComparison.Ordinal);
            record.objectKind = kind;
            string objectId = string.IsNullOrWhiteSpace(record.objectId) ? kind : record.objectId.Trim();
            changed |= !string.Equals(record.objectId ?? string.Empty, objectId, StringComparison.Ordinal);
            record.objectId = objectId;
            string flowName = record.flowName?.Trim();
            changed |= !string.Equals(record.flowName, flowName, StringComparison.Ordinal);
            record.flowName = flowName;
            string tileName = record.tileName?.Trim();
            changed |= !string.Equals(record.tileName, tileName, StringComparison.Ordinal);
            record.tileName = tileName;
            string metadataJson = record.metadataJson ?? string.Empty;
            changed |= !string.Equals(record.metadataJson, metadataJson, StringComparison.Ordinal);
            record.metadataJson = metadataJson;
            return changed;
        }

        private static bool IsCameraSuppressionRecord(AuthoredInteriorPlacementRecord record)
        {
            if (record == null)
                return false;

            string kind = AuthoredInteriorPlacementKinds.Normalize(record.objectKind);
            return string.Equals(kind, "camera-deleted", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "camera-disabled", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryFindBestTileAtPosition(Dungeon dungeon, Vector3 worldPosition, out Tile tile, out int tileIndex)
        {
            tile = null;
            tileIndex = -1;
            if (dungeon?.AllTiles == null)
                return false;

            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile candidate = dungeon.AllTiles[i];
                if (candidate == null)
                    continue;

                Bounds bounds = candidate.Bounds;
                bool insideXz = worldPosition.x >= bounds.min.x - 0.75f &&
                                worldPosition.x <= bounds.max.x + 0.75f &&
                                worldPosition.z >= bounds.min.z - 0.75f &&
                                worldPosition.z <= bounds.max.z + 0.75f;
                float xzDistance = insideXz ? 0f : HorizontalDistanceToBounds(worldPosition, bounds);
                float yPenalty = worldPosition.y < bounds.min.y - 2f
                    ? bounds.min.y - worldPosition.y
                    : worldPosition.y > bounds.max.y + 2f
                        ? worldPosition.y - bounds.max.y
                        : 0f;
                if (xzDistance > MaxTilePlacementHorizontalDistance || yPenalty > MaxTilePlacementVerticalPenalty)
                    continue;

                float score = xzDistance * 10f + yPenalty;
                if (score >= bestScore)
                    continue;

                bestScore = score;
                tile = candidate;
                tileIndex = i;
            }

            if (tile == null || bestScore > MaxTilePlacementScore)
            {
                tile = null;
                tileIndex = -1;
                return false;
            }

            return true;
        }

        private static bool TryFindBestTileForRecord(
            IReadOnlyList<Tile> tiles,
            AuthoredInteriorPlacementRecord record,
            out Tile tile,
            out string rejectReason,
            out string matchOutcome,
            out int candidateCount,
            bool emitAmbiguityLog = true)
        {
            tile = null;
            rejectReason = null;
            matchOutcome = null;
            candidateCount = 0;
            if (record == null)
            {
                rejectReason = "null-record";
                return false;
            }

            string flow = ResolveFlowName();
            if (!string.IsNullOrEmpty(record.flowName) &&
                !string.Equals(record.flowName, flow, StringComparison.OrdinalIgnoreCase))
            {
                rejectReason = $"flow-mismatch current='{flow}'";
                return false;
            }

            string currentFingerprint = BuildDungeonFingerprint();
            bool sameFingerprint = !string.IsNullOrEmpty(record.dungeonFingerprint) &&
                                   string.Equals(record.dungeonFingerprint, currentFingerprint, StringComparison.Ordinal);

            if (sameFingerprint &&
                record.tileSourceIndex >= 0 &&
                record.tileSourceIndex < tiles.Count &&
                TileMatchesBasic(record, tiles[record.tileSourceIndex]) &&
                TileBoundsMatch(record, tiles[record.tileSourceIndex], out _, out _, out _))
            {
                tile = tiles[record.tileSourceIndex];
                matchOutcome = AuthoredPlacementRoundReport.MatchedExact;
                candidateCount = 1;
                return true;
            }

            string requestKey = BuildTileRequestKey(record);
            var marked = new List<AuthoredInteriorTileMatch>();
            var named = new List<AuthoredInteriorTileMatch>();

            for (int i = 0; i < tiles.Count; i++)
            {
                Tile candidate = tiles[i];
                if (candidate == null)
                    continue;

                if (TileHasMatchingMarker(candidate, requestKey))
                    marked.Add(new AuthoredInteriorTileMatch(candidate, i, ScoreTileMatch(record, candidate, i)));
                if (TileMatchesBasic(record, candidate))
                    named.Add(new AuthoredInteriorTileMatch(candidate, i, ScoreTileMatch(record, candidate, i)));
            }

            if (marked.Count > 0)
            {
                marked.Sort(CompareTileMatches);
                tile = marked[0].Tile;
                matchOutcome = AuthoredPlacementRoundReport.MatchedMarker;
                candidateCount = marked.Count;
                RefreshFingerprintAfterFallback(record, currentFingerprint);
                WarnIfBoundsMismatch(record, tile, matchOutcome);
                return true;
            }

            if (named.Count == 0)
            {
                rejectReason = "tile-not-present";
                return false;
            }

            named.Sort(CompareTileMatches);
            if (emitAmbiguityLog && named.Count > 1 && !IsClearBestMatch(named))
            {
                // Multiple instances of the same tile prefab (or a near-tie
                // on the structural score) used to reject the record
                // outright, which read as "no authored placement" in a
                // generation that plainly contained the authored room. The
                // copies are structurally identical and the pose is
                // tile-local, so the best-scoring instance is always a
                // coherent spot; consumers still physically validate it.
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.AuthoredPlacement] RESOLVE_AMBIGUOUS kind={AuthoredInteriorPlacementKinds.Normalize(record.objectKind)} id='{record.objectId}' tile='{record.tileName}' candidates={named.Count} picked bestScore={named[0].Score:0.00} runnerUp={named[1].Score:0.00}.");
            }

            tile = named[0].Tile;
            matchOutcome = AuthoredPlacementRoundReport.MatchedName;
            candidateCount = named.Count;
            RefreshFingerprintAfterFallback(record, currentFingerprint);
            WarnIfBoundsMismatch(record, tile, matchOutcome);
            return true;
        }

        private static bool TryGetCameraSuppression(
            string suppressionKind,
            Tile targetTile,
            Func<AuthoredInteriorPlacementRecord, bool> predicate,
            out AuthoredInteriorPlacementRecord suppressionRecord,
            out string source)
        {
            Load();
            suppressionRecord = null;
            source = null;
            if (targetTile == null)
                return false;

            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return false;

            string flow = ResolveFlowName();
            IReadOnlyList<AuthoredInteriorPlacementRecord> records = GetRecordsForFlow(suppressionKind, flow);
            for (int i = 0; i < records.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = records[i];
                if (record == null || (predicate != null && !predicate(record)))
                    continue;

                if (!TryFindBestTileForRecord(
                        dungeon.AllTiles,
                        record,
                        out Tile resolvedTile,
                        out _,
                        out string matchOutcome,
                        out int candidateCount,
                        emitAmbiguityLog: false) ||
                    !ReferenceEquals(resolvedTile, targetTile))
                {
                    continue;
                }

                source = ResolveRecordSource(record);
                AuthoredPlacementRoundReport.RecordConsidered(record, source);
                AuthoredPlacementRoundReport.RecordMatched(
                    record,
                    source,
                    matchOutcome,
                    candidateCount,
                    resolvedTile?.name);
                suppressionRecord = record;
                return true;
            }

            return false;
        }

        private static bool TileHasMatchingMarker(Tile tile, string requestKey)
        {
            if (tile == null || string.IsNullOrWhiteSpace(requestKey))
                return false;

            AuthoredInteriorTileMarker marker = tile.GetComponent<AuthoredInteriorTileMarker>()
                                                ?? tile.GetComponentInChildren<AuthoredInteriorTileMarker>(true);
            if (marker == null)
                return false;

            string flow = ResolveFlowName();
            return string.Equals(marker.TileRequestKey ?? string.Empty, requestKey, StringComparison.OrdinalIgnoreCase) &&
                   (string.IsNullOrWhiteSpace(marker.FlowName) || string.Equals(marker.FlowName, flow, StringComparison.OrdinalIgnoreCase));
        }

        private static bool TileMatchesBasic(AuthoredInteriorPlacementRecord record, Tile tile)
        {
            if (record == null || tile == null)
                return false;
            return string.Equals(
                NormalizeTileNameForMatch(record.tileName),
                NormalizeTileNameForMatch(tile.name),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool TileBoundsMatch(
            AuthoredInteriorPlacementRecord record,
            Tile tile,
            out float spanError,
            out float areaError,
            out float heightError)
        {
            spanError = 0f;
            areaError = 0f;
            heightError = 0f;
            if (record == null || tile == null)
                return true;

            return TileBoundsCompatible(record.tileBoundsSize, tile.Bounds, out spanError, out areaError, out heightError);
        }

        /// <summary>
        /// Canonical bounds-compatibility policy (§4 point 5). This is a scoring signal, not an
        /// eligibility gate — a mismatch costs <see cref="BoundsMismatchScorePenalty"/> so a
        /// compatible same-name tile always wins, but it never drops the record outright.
        /// Public so the camera review store shares one threshold set with the canonical store.
        /// </summary>
        public static bool TileBoundsCompatible(
            Vector3 savedBoundsSize,
            Bounds bounds,
            out float spanError,
            out float areaError,
            out float heightError)
        {
            spanError = 0f;
            areaError = 0f;
            heightError = 0f;
            if (savedBoundsSize.sqrMagnitude < 1e-6f)
                return true;

            float savedMin = Mathf.Min(Mathf.Abs(savedBoundsSize.x), Mathf.Abs(savedBoundsSize.z));
            float savedMax = Mathf.Max(Mathf.Abs(savedBoundsSize.x), Mathf.Abs(savedBoundsSize.z));
            float currentMin = Mathf.Min(Mathf.Abs(bounds.size.x), Mathf.Abs(bounds.size.z));
            float currentMax = Mathf.Max(Mathf.Abs(bounds.size.x), Mathf.Abs(bounds.size.z));
            spanError = Mathf.Abs(savedMin - currentMin) + Mathf.Abs(savedMax - currentMax);
            heightError = Mathf.Abs(Mathf.Abs(savedBoundsSize.y) - Mathf.Abs(bounds.size.y));
            float savedArea = savedMin * savedMax;
            float currentArea = currentMin * currentMax;
            areaError = Mathf.Abs(savedArea - currentArea);
            return spanError < 2.25f || (areaError < Mathf.Max(6f, savedArea * 0.08f) && heightError < 2.5f);
        }

        private static float ScoreTileMatch(AuthoredInteriorPlacementRecord record, Tile tile, int index)
        {
            if (record == null || tile == null)
                return float.MaxValue;

            float score = 0f;
            if (record.tileWorldCenter.sqrMagnitude > 1e-6f)
                score += Vector3.Distance(tile.Bounds.center, record.tileWorldCenter) * 0.02f;
            if (record.tileSourceIndex >= 0)
                score += Mathf.Abs(index - record.tileSourceIndex) * 0.15f;

            try
            {
                if (HasPlacementDepthMetadata(record))
                {
                    score += Mathf.Abs(tile.Placement.NormalizedPathDepth - Mathf.Clamp01(record.normalizedPathDepth)) * 8f;
                    score += Mathf.Abs(tile.Placement.NormalizedBranchDepth - Mathf.Clamp01(record.normalizedBranchDepth)) * 3f;
                    if (record.isOnMainPath != tile.Placement.IsOnMainPath)
                        score += 2f;
                }
            }
            catch
            {
            }

            Bounds bounds = tile.Bounds;
            score += Mathf.Abs(bounds.size.x - record.tileBoundsSize.x) * 0.1f;
            score += Mathf.Abs(bounds.size.z - record.tileBoundsSize.z) * 0.1f;
            if (!TileBoundsMatch(record, tile, out _, out _, out _))
                score += BoundsMismatchScorePenalty;
            return score;
        }

        private static void WarnIfBoundsMismatch(
            AuthoredInteriorPlacementRecord record,
            Tile tile,
            string matchOutcome)
        {
            if (TileBoundsMatch(record, tile, out float spanError, out float areaError, out float heightError))
                return;

            CoreDiagnostics.Log?.LogWarning(
                $"[Y4NGZ.AuthoredPlacement] RESOLVE_BOUNDS_MISMATCH kind={AuthoredInteriorPlacementKinds.Normalize(record.objectKind)} id='{record.objectId}' savedTile='{record.tileName}' matchedTile='{tile.name}' pass={matchOutcome} spanError={spanError:0.00}m areaError={areaError:0.00}m2 heightError={heightError:0.00}m penalty={BoundsMismatchScorePenalty:0}.");
        }

        /// <summary>
        /// Canonical tile-name normalizer (§4 point 4): repeatedly strips trailing
        /// <c>(Clone)</c> and instance markers such as <c>(1)</c> / <c>_02</c>. Compare the
        /// results with <see cref="StringComparison.OrdinalIgnoreCase"/>. Public so the camera
        /// review store matches tiles the same way the canonical store does.
        /// </summary>
        public static string NormalizeTileNameForMatch(string value)
        {
            string normalized = (value ?? string.Empty).Trim();
            while (normalized.Length > 0)
            {
                string withoutMarker = TrailingTileInstanceMarker.Replace(normalized, string.Empty, 1).TrimEnd();
                if (string.Equals(withoutMarker, normalized, StringComparison.Ordinal))
                    break;
                normalized = withoutMarker;
            }

            return normalized;
        }

        private static void RefreshFingerprintAfterFallback(
            AuthoredInteriorPlacementRecord record,
            string currentFingerprint)
        {
            if (record == null ||
                string.IsNullOrEmpty(currentFingerprint) ||
                string.Equals(record.dungeonFingerprint, currentFingerprint, StringComparison.Ordinal))
            {
                return;
            }

            record.dungeonFingerprint = currentFingerprint;
        }

        private static bool HasPlacementDepthMetadata(AuthoredInteriorPlacementRecord record)
        {
            return record != null &&
                   (record.normalizedPathDepth > 0.0001f ||
                    record.normalizedBranchDepth > 0.0001f ||
                    record.isOnMainPath);
        }

        private static int CompareTileMatches(AuthoredInteriorTileMatch a, AuthoredInteriorTileMatch b)
        {
            int score = a.Score.CompareTo(b.Score);
            return score != 0 ? score : a.Index.CompareTo(b.Index);
        }

        private static bool IsClearBestMatch(IReadOnlyList<AuthoredInteriorTileMatch> matches)
        {
            if (matches == null || matches.Count == 0)
                return false;
            if (matches.Count == 1)
                return true;
            return matches[1].Score - matches[0].Score >= 0.75f;
        }

        private static float HorizontalDistanceToBounds(Vector3 point, Bounds bounds)
        {
            float dx = point.x < bounds.min.x ? bounds.min.x - point.x : point.x > bounds.max.x ? point.x - bounds.max.x : 0f;
            float dz = point.z < bounds.min.z ? bounds.min.z - point.z : point.z > bounds.max.z ? point.z - bounds.max.z : 0f;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static Vector3 WorldToTileLocal(Tile tile, Vector3 world)
        {
            Matrix4x4 worldToLocal = Matrix4x4.TRS(tile.Placement.Position, tile.Placement.Rotation, Vector3.one).inverse;
            return worldToLocal.MultiplyPoint3x4(world);
        }

        private static Vector3 TileLocalToWorld(Tile tile, Vector3 local)
        {
            return tile.Placement.Position + tile.Placement.Rotation * local;
        }

        private static bool SamePlacementSlot(AuthoredInteriorPlacementRecord a, AuthoredInteriorPlacementRecord b)
        {
            if (a == null || b == null)
                return false;
            return string.Equals(PlacementSlotKey(a), PlacementSlotKey(b), StringComparison.OrdinalIgnoreCase);
        }

        private static bool SamePackRecord(AuthoredInteriorPlacementRecord a, AuthoredInteriorPlacementRecord b)
        {
            if (a == null || b == null)
                return false;

            return string.Equals(PlacementSlotKey(a), PlacementSlotKey(b), StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(BuildTileRequestKey(a), BuildTileRequestKey(b), StringComparison.OrdinalIgnoreCase);
        }

        private static string PlacementSlotKey(AuthoredInteriorPlacementRecord record)
        {
            if (record == null)
                return string.Empty;

            string key = string.Join("|",
                AuthoredInteriorPlacementKinds.Normalize(record.objectKind),
                record.objectId ?? string.Empty,
                record.flowName ?? string.Empty);
            return IsCameraSuppressionRecord(record)
                ? key + "|" + NormalizeTileNameForMatch(record.tileName)
                : key;
        }

        private static void ReadTileDepth(Tile tile, out float pathDepth, out float branchDepth, out bool onMainPath)
        {
            pathDepth = 0f;
            branchDepth = 0f;
            onMainPath = true;
            if (tile?.Placement == null)
                return;

            try
            {
                pathDepth = tile.Placement.NormalizedPathDepth;
                branchDepth = tile.Placement.NormalizedBranchDepth;
                onMainPath = tile.Placement.IsOnMainPath;
            }
            catch
            {
            }
        }

        private static string ResolveFlowName()
        {
            try
            {
                DungeonFlow flow = RoundManager.Instance?.dungeonGenerator?.Generator?.DungeonFlow;
                return flow != null && !string.IsNullOrEmpty(flow.name) ? flow.name : "unknown-flow";
            }
            catch
            {
                return "unknown-flow";
            }
        }

        private static string ResolveDungeonName()
        {
            try
            {
                Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
                return dungeon != null && !string.IsNullOrEmpty(dungeon.name) ? dungeon.name : "unknown-dungeon";
            }
            catch
            {
                return "unknown-dungeon";
            }
        }

        private static string BuildDungeonFingerprint()
        {
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null)
                return "tiles0";

            var input = new StringBuilder();
            input.Append(dungeon.AllTiles.Count.ToString(CultureInfo.InvariantCulture)).Append('|');
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null)
                {
                    input.Append("null;");
                    continue;
                }

                string tileName = tile.name ?? string.Empty;
                Vector3 center = tile.Bounds.center;
                input.Append(tileName.Length.ToString(CultureInfo.InvariantCulture))
                    .Append(':')
                    .Append(tileName)
                    .Append('|')
                    .Append(Mathf.RoundToInt(center.x * 10f).ToString(CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(Mathf.RoundToInt(center.z * 10f).ToString(CultureInfo.InvariantCulture))
                    .Append(';');
            }

            ulong hash = ComputeFnv1a64(input.ToString());
            return "tiles" +
                   dungeon.AllTiles.Count.ToString(CultureInfo.InvariantCulture) +
                   StableFingerprintMarker +
                   hash.ToString("X16", CultureInfo.InvariantCulture);
        }

        private static ulong ComputeFnv1a64(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            ulong hash = Fnv1a64OffsetBasis;
            unchecked
            {
                for (int i = 0; i < bytes.Length; i++)
                {
                    hash ^= bytes[i];
                    hash *= Fnv1a64Prime;
                }
            }

            return hash;
        }

        private static int CountLegacyFingerprintRecords()
        {
            int count = 0;
            for (int i = 0; i < PackRecords.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = PackRecords[i].Record;
                if (record != null && IsLegacyFingerprint(record.dungeonFingerprint))
                    count++;
            }

            for (int i = 0; i < CommunityPackRecords.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = CommunityPackRecords[i].Record;
                if (record != null && IsLegacyFingerprint(record.dungeonFingerprint))
                    count++;
            }

            if (_localProfile?.placements == null)
                return count;

            for (int i = 0; i < _localProfile.placements.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = _localProfile.placements[i];
                if (record != null && IsLegacyFingerprint(record.dungeonFingerprint))
                    count++;
            }

            return count;
        }

        private static bool IsLegacyFingerprint(string fingerprint)
        {
            return string.IsNullOrWhiteSpace(fingerprint) ||
                   fingerprint.IndexOf(StableFingerprintMarker, StringComparison.Ordinal) < 0;
        }

        private static DateTime GetLastWriteUtc(string path)
        {
            try
            {
                return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
            catch
            {
                return DateTime.MinValue;
            }
        }
    }
}
