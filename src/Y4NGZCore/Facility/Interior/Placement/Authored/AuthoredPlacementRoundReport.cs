using System;
using System.Collections.Generic;
using System.Text;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    public static class AuthoredPlacementRoundReport
    {
        public const string MatchedExact = "matched-exact";
        public const string MatchedMarker = "matched-marker";
        public const string MatchedName = "matched-name";

        private const string TileAbsent = "tile-absent";
        private const string ShadowedByLocal = "shadowed-by-local";
        private const string Suppressed = "suppressed";
        private const string ValidationFailed = "validation-failed";
        private const string Spawned = "spawned";
        private const string ResolvedButUnused = "resolved-but-unused";

        private static readonly List<ReportEntry> Entries = new List<ReportEntry>();
        private static readonly HashSet<string> ResolutionKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static object _roundToken;
        private static string _flowName = "unknown-flow";
        private static string _dungeonName = "unknown-dungeon";
        private static int _otherFlowRecordCount;
        private static bool _cameraPassComplete;
        private static bool _hostFixturePassComplete;
        private static bool _hostPeer;
        private static bool _flushed;

        public static bool CameraPassComplete => _cameraPassComplete;

        public static bool HostFixturePassComplete => _hostFixturePassComplete;

        public static HostFacilityPlacementReadiness HostFacilityPlacementState =>
            new HostFacilityPlacementReadiness(_hostPeer, _cameraPassComplete, _hostFixturePassComplete);

        /// <summary>True only after CCTV and host Mainframe/Stash placement have both settled.</summary>
        public static bool HostFacilityPlacementReady => HostFacilityPlacementState.IsReady;

        public static void ResetRound()
        {
            Entries.Clear();
            ResolutionKinds.Clear();
            _roundToken = null;
            _flowName = "unknown-flow";
            _dungeonName = "unknown-dungeon";
            _otherFlowRecordCount = 0;
            _cameraPassComplete = false;
            _hostFixturePassComplete = false;
            _hostPeer = false;
            _flushed = false;
            PlacementReviewRoundReport.ResetRound();
        }

        public static void PrepareRound(
            object roundToken,
            string flowName,
            string dungeonName,
            int otherFlowRecordCount)
        {
            if (_roundToken != null && !ReferenceEquals(_roundToken, roundToken))
                ResetRound();

            _roundToken = roundToken;
            _flowName = NormalizeLabel(flowName, "unknown-flow");
            _dungeonName = NormalizeLabel(dungeonName, "unknown-dungeon");
            _otherFlowRecordCount = Math.Max(0, otherFlowRecordCount);
        }

        public static bool BeginResolutionKind(
            string flowName,
            int otherFlowRecordCount,
            string objectKind)
        {
            object dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            string dungeonName = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon?.name;
            PrepareRound(dungeon, flowName, dungeonName, otherFlowRecordCount);
            return ResolutionKinds.Add(NormalizeLabel(objectKind, "unknown"));
        }

        public static void RecordConsidered(
            AuthoredInteriorPlacementRecord record,
            string source)
        {
            if (_flushed || record == null)
                return;

            GetOrCreate(record, source);
        }

        public static void RecordMatched(
            AuthoredInteriorPlacementRecord record,
            string source,
            string matchOutcome,
            int candidateCount,
            string resolvedTileName)
        {
            if (_flushed || record == null)
                return;

            ReportEntry entry = GetOrCreate(record, source);
            entry.MatchOutcome = NormalizeLabel(matchOutcome, MatchedName);
            entry.CandidateCount = Math.Max(1, candidateCount);
            entry.ResolvedTileName = NormalizeLabel(resolvedTileName, record.tileName);
        }

        public static void RecordTileAbsent(
            AuthoredInteriorPlacementRecord record,
            string source,
            string reason)
        {
            if (_flushed || record == null)
                return;

            ReportEntry entry = GetOrCreate(record, source);
            SetFinalOutcome(entry, TileAbsent, NormalizeDetail(reason), OutcomePriority.TileAbsent);
        }

        public static bool RecordShadowedByLocal(
            AuthoredInteriorPlacementRecord packRecord,
            string source,
            AuthoredInteriorPlacementRecord localRecord,
            string matchOutcome,
            int candidateCount,
            string resolvedTileName)
        {
            if (_flushed || packRecord == null)
                return false;

            ReportEntry existing = FindEntry(packRecord);
            if (existing != null && string.Equals(existing.FinalOutcome, ShadowedByLocal, StringComparison.Ordinal))
                return false;

            ReportEntry entry = existing ?? GetOrCreate(packRecord, source);
            entry.MatchOutcome = NormalizeLabel(matchOutcome, MatchedName);
            entry.CandidateCount = Math.Max(1, candidateCount);
            entry.ResolvedTileName = NormalizeLabel(resolvedTileName, packRecord.tileName);
            string localTile = localRecord != null
                ? NormalizeLabel(localRecord.tileName, "<unnamed>")
                : "<unknown>";
            SetFinalOutcome(
                entry,
                ShadowedByLocal,
                $"local-tile='{NormalizeDetail(localTile)}'",
                OutcomePriority.Shadowed);
            return true;
        }

        public static void RecordSuppressed(
            AuthoredInteriorPlacementRecord record,
            string reason)
        {
            if (_flushed || record == null)
                return;

            ReportEntry entry = GetOrCreate(record, null);
            SetFinalOutcome(entry, Suppressed, NormalizeDetail(reason), OutcomePriority.Suppressed);
        }

        public static void RecordValidationFailed(
            AuthoredInteriorPlacementRecord record,
            IReadOnlyList<string> reasons)
        {
            if (_flushed || record == null)
                return;

            var details = new StringBuilder();
            details.Append("reasons=[");
            if (reasons == null || reasons.Count == 0)
            {
                details.Append("validator-returned-no-reasons");
            }
            else
            {
                for (int i = 0; i < reasons.Count; i++)
                {
                    if (i > 0)
                        details.Append("; ");
                    details.Append(NormalizeDetail(reasons[i]));
                }
            }
            details.Append(']');

            ReportEntry entry = GetOrCreate(record, null);
            SetFinalOutcome(entry, ValidationFailed, details.ToString(), OutcomePriority.ValidationFailed);
        }

        public static void RecordSpawned(AuthoredInteriorPlacementRecord record)
        {
            if (_flushed || record == null)
                return;

            ReportEntry entry = GetOrCreate(record, null);
            SetFinalOutcome(entry, Spawned, string.Empty, OutcomePriority.Spawned);
        }

        public static void RecordResolvedButUnused(
            AuthoredInteriorPlacementRecord record,
            string reason)
        {
            if (_flushed || record == null)
                return;

            ReportEntry entry = GetOrCreate(record, null);
            SetFinalOutcome(
                entry,
                ResolvedButUnused,
                NormalizeDetail(reason),
                OutcomePriority.ResolvedButUnused);
        }

        public static void NotifyCameraPassComplete(bool isHostPeer)
        {
            if (_flushed)
                return;

            _cameraPassComplete = true;
            _hostPeer = isHostPeer;
            if (!_hostPeer)
            {
                Flush("client-partial");
                return;
            }
        }

        public static void NotifyHostFixturePassComplete()
        {
            if (_flushed)
                return;

            _hostPeer = true;
            _hostFixturePassComplete = true;
        }

        public static void FlushHostIfReady()
        {
            if (_cameraPassComplete && _hostFixturePassComplete)
                Flush("host-full");
        }

        private static void Flush(string scope)
        {
            if (_flushed)
                return;

            _flushed = true;
            PlacementReviewRoundReport.Flush(scope);
            Entries.Sort(CompareEntries);

            int exactMatches = 0;
            int markerMatches = 0;
            int nameMatches = 0;
            int ambiguousNameMatches = 0;
            int spawned = 0;
            int suppressed = 0;
            int validationFailed = 0;
            int shadowed = 0;
            int tileAbsent = 0;
            int resolvedButUnused = 0;

            var builder = new StringBuilder(512 + Entries.Count * 160);
            builder.Append("[Y4NGZ.AuthoredPlacement] ROUND_REPORT");
            builder.Append(" flow='").Append(NormalizeDetail(_flowName)).Append('\'');
            builder.Append(" dungeon='").Append(NormalizeDetail(_dungeonName)).Append('\'');
            builder.Append(" scope=").Append(scope);
            builder.AppendLine();
            builder.Append("  considered-current-flow=").Append(Entries.Count).AppendLine();

            for (int i = 0; i < Entries.Count; i++)
            {
                ReportEntry entry = Entries[i];
                string result = ResolveDisplayOutcome(entry);
                if (string.Equals(entry.MatchOutcome, MatchedExact, StringComparison.Ordinal))
                    exactMatches++;
                else if (string.Equals(entry.MatchOutcome, MatchedMarker, StringComparison.Ordinal))
                    markerMatches++;
                else if (string.Equals(entry.MatchOutcome, MatchedName, StringComparison.Ordinal))
                {
                    nameMatches++;
                    if (entry.CandidateCount > 1)
                        ambiguousNameMatches++;
                }

                switch (result)
                {
                    case Spawned:
                        spawned++;
                        break;
                    case Suppressed:
                        suppressed++;
                        break;
                    case ValidationFailed:
                        validationFailed++;
                        break;
                    case ShadowedByLocal:
                        shadowed++;
                        break;
                    case TileAbsent:
                        tileAbsent++;
                        break;
                    default:
                        resolvedButUnused++;
                        break;
                }

                builder.Append("  - kind=").Append(NormalizeDetail(entry.Record.objectKind));
                builder.Append(" id='").Append(NormalizeDetail(entry.Record.objectId)).Append('\'');
                builder.Append(" source=").Append(NormalizeDetail(entry.Source));
                builder.Append(" tile='").Append(NormalizeDetail(entry.Record.tileName)).Append('\'');
                if (!string.IsNullOrEmpty(entry.MatchOutcome))
                {
                    builder.Append(" match=").Append(entry.MatchOutcome);
                    if (string.Equals(entry.MatchOutcome, MatchedName, StringComparison.Ordinal) && entry.CandidateCount > 1)
                        builder.Append(" candidates=").Append(entry.CandidateCount);
                    if (!string.IsNullOrEmpty(entry.ResolvedTileName) &&
                        !string.Equals(entry.ResolvedTileName, entry.Record.tileName, StringComparison.Ordinal))
                    {
                        builder.Append(" resolvedTile='").Append(NormalizeDetail(entry.ResolvedTileName)).Append('\'');
                    }
                }
                else
                {
                    builder.Append(" match=none");
                }

                builder.Append(" outcome=").Append(result);
                if (!string.IsNullOrEmpty(entry.Detail))
                    builder.Append(" detail=").Append(entry.Detail);
                builder.AppendLine();
            }

            builder.Append("  summary matches(exact/marker/name/ambiguous-name)=")
                .Append(exactMatches).Append('/')
                .Append(markerMatches).Append('/')
                .Append(nameMatches).Append('/')
                .Append(ambiguousNameMatches)
                .Append(" outcomes(spawned/suppressed/validation-failed/shadowed/tile-absent/resolved-but-unused)=")
                .Append(spawned).Append('/')
                .Append(suppressed).Append('/')
                .Append(validationFailed).Append('/')
                .Append(shadowed).Append('/')
                .Append(tileAbsent).Append('/')
                .Append(resolvedButUnused)
                .AppendLine();
            builder.Append("  Other flows: ")
                .Append(_otherFlowRecordCount)
                .Append(" merged authored record(s) not listed.");

            CoreDiagnostics.Log?.LogInfo(builder.ToString());
        }

        private static string ResolveDisplayOutcome(ReportEntry entry)
        {
            if (!string.IsNullOrEmpty(entry.FinalOutcome))
                return entry.FinalOutcome;
            if (!string.IsNullOrEmpty(entry.MatchOutcome))
                return ResolvedButUnused;
            return TileAbsent;
        }

        private static ReportEntry GetOrCreate(
            AuthoredInteriorPlacementRecord record,
            string source)
        {
            ReportEntry entry = FindEntry(record);
            if (entry != null)
            {
                if (string.IsNullOrWhiteSpace(entry.Source) && !string.IsNullOrWhiteSpace(source))
                    entry.Source = source.Trim();
                return entry;
            }

            entry = new ReportEntry
            {
                Record = record,
                Source = NormalizeLabel(source, "unknown")
            };
            Entries.Add(entry);
            return entry;
        }

        private static ReportEntry FindEntry(AuthoredInteriorPlacementRecord record)
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (ReferenceEquals(Entries[i].Record, record))
                    return Entries[i];
            }

            return null;
        }

        private static void SetFinalOutcome(
            ReportEntry entry,
            string outcome,
            string detail,
            OutcomePriority priority)
        {
            if (entry == null || priority < entry.Priority)
                return;

            entry.FinalOutcome = outcome;
            entry.Detail = detail ?? string.Empty;
            entry.Priority = priority;
        }

        private static int CompareEntries(ReportEntry a, ReportEntry b)
        {
            int kind = string.Compare(
                a?.Record?.objectKind ?? string.Empty,
                b?.Record?.objectKind ?? string.Empty,
                StringComparison.OrdinalIgnoreCase);
            if (kind != 0)
                return kind;

            int id = string.Compare(
                a?.Record?.objectId ?? string.Empty,
                b?.Record?.objectId ?? string.Empty,
                StringComparison.OrdinalIgnoreCase);
            if (id != 0)
                return id;

            int source = string.Compare(a?.Source ?? string.Empty, b?.Source ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            if (source != 0)
                return source;

            return string.Compare(
                a?.Record?.tileName ?? string.Empty,
                b?.Record?.tileName ?? string.Empty,
                StringComparison.Ordinal);
        }

        private static string NormalizeLabel(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string NormalizeDetail(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "none";

            return value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private sealed class ReportEntry
        {
            internal AuthoredInteriorPlacementRecord Record;
            internal string Source;
            internal string MatchOutcome;
            internal int CandidateCount;
            internal string ResolvedTileName;
            internal string FinalOutcome;
            internal string Detail;
            internal OutcomePriority Priority;
        }

        private enum OutcomePriority
        {
            None = 0,
            TileAbsent = 1,
            ResolvedButUnused = 2,
            ValidationFailed = 3,
            Suppressed = 4,
            Shadowed = 5,
            Spawned = 6
        }
    }
}
