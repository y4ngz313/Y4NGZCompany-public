using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

using Y4NGZCore;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Per-round resolution diagnostics for the camera placement review store (Phase 3e).
    ///
    /// Additive instrumentation only — it never changes matching, scoring, veto, or spawn
    /// decisions. It exists because the review channel had no observability at all: a review
    /// that silently stopped matching (the pre-3e ordinal name gate) was indistinguishable from
    /// a review that simply had no tile this generation, while two of its paths are hard vetoes
    /// on mainframe/vault candidates.
    ///
    /// Lives in the Placement namespace rather than next to the review store so both engines can
    /// report into it directly: Engine B (<c>CameraPlacementReviewStore</c>) and Engine A
    /// (<c>InteriorPlacementService</c>, which otherwise reaches reviews only through the
    /// <see cref="InteriorPlacementReviewHints"/> reflection bridge).
    ///
    /// Review records are tracked by reference, so every hook here is allocation-free — it sits
    /// on the per-candidate path.
    /// </summary>
    public static class PlacementReviewRoundReport
    {
        public const string VetoImportantRoomMismatch = "review-important-room-mismatch";
        public const string VetoHardReject = "review-hard-reject";

        private static readonly HashSet<object> FlowEligible = new HashSet<object>(ReferenceComparer.Instance);
        private static readonly HashSet<object> OtherFlow = new HashSet<object>(ReferenceComparer.Instance);
        private static readonly HashSet<object> Resolved = new HashSet<object>(ReferenceComparer.Instance);
        private static readonly HashSet<object> NameRescued = new HashSet<object>(ReferenceComparer.Instance);
        private static readonly HashSet<object> BoundsPenalized = new HashSet<object>(ReferenceComparer.Instance);
        private static readonly HashSet<int> TilesQueried = new HashSet<int>();
        private static readonly Dictionary<string, int> EngineAVetoes = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> EngineADemotions = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> EngineBVetoes = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> ReviewedPoseRejects = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, bool> ImportantRoomGate = new Dictionary<string, bool>(StringComparer.Ordinal);

        private static int _localProfileCount;
        private static int _packProfileCount;
        private static bool _flushed;

        public static void ResetRound()
        {
            FlowEligible.Clear();
            OtherFlow.Clear();
            Resolved.Clear();
            NameRescued.Clear();
            BoundsPenalized.Clear();
            TilesQueried.Clear();
            EngineAVetoes.Clear();
            EngineADemotions.Clear();
            EngineBVetoes.Clear();
            ReviewedPoseRejects.Clear();
            ImportantRoomGate.Clear();
            _flushed = false;
        }

        /// <summary>Records the loaded profile sizes so the report can close the books on every review.</summary>
        public static void NoteProfileSizes(int localCount, int packCount)
        {
            _localProfileCount = Math.Max(0, localCount);
            _packProfileCount = Math.Max(0, packCount);
        }

        /// <summary>A review was skipped because it is authored for a different dungeon flow.</summary>
        public static void NoteOtherFlow(object review)
        {
            if (review == null) return;
            OtherFlow.Add(review);
        }

        /// <summary>
        /// A tile was tested against the review store this round, whether or not any review
        /// turned out to be eligible for it. Recorded before the flow gate: while this
        /// counter lived inside <see cref="NoteFlowEligible"/>, a dungeon whose reviews all
        /// belong to another flow reported <c>tiles-queried=0</c> alongside
        /// <c>other-flow=107</c> — and the report is read "zero tiles first", which turned
        /// a fully working query into a phantom no-op.
        /// </summary>
        public static void NoteTileQueried(int tileInstanceId)
        {
            TilesQueried.Add(tileInstanceId);
        }

        /// <summary>A review passed the flow gate and was tested against a tile this round.</summary>
        public static void NoteFlowEligible(object review)
        {
            if (review == null) return;
            FlowEligible.Add(review);
        }

        /// <summary>
        /// A review matched a tile.
        /// <paramref name="nameRescued"/> means the canonical normalizer saved it — the pre-3e
        /// ordinal-exact comparison would have dropped this match, i.e. the review was going
        /// dormant. <paramref name="boundsPenalized"/> means the pre-3e hard bounds gate would
        /// have dropped it; it now survives with a score penalty instead.
        /// </summary>
        public static void NoteResolved(object review, bool nameRescued, bool boundsPenalized)
        {
            if (review == null) return;
            Resolved.Add(review);
            if (nameRescued) NameRescued.Add(review);
            if (boundsPenalized) BoundsPenalized.Add(review);
        }

        /// <summary>Engine A (<c>InteriorPlacementService</c>) rejected a tile outright on review policy.</summary>
        public static void NoteEngineAVeto(string reason)
        {
            Increment(EngineAVetoes, reason);
        }

        /// <summary>
        /// Engine A kept a tile in the pool but penalised its score on review policy. Distinct
        /// from a veto: these tiles can still be selected when nothing better exists, which is
        /// what stops a handful of authored judgments from zeroing out an objective.
        /// </summary>
        public static void NoteEngineADemotion(string reason)
        {
            Increment(EngineADemotions, reason);
        }

        /// <summary>Engine B (<c>CameraPlacementReviewStore.ShouldRejectCandidate</c>) rejected a candidate.</summary>
        public static void NoteEngineBVeto(string reason)
        {
            Increment(EngineBVetoes, reason);
        }

        /// <summary>A reviewed camera pose was turned down; <paramref name="category"/> is a stable bucket.</summary>
        public static void NoteReviewedPoseReject(string category)
        {
            Increment(ReviewedPoseRejects, category);
        }

        /// <summary>
        /// Records whether the important-room requirement was actually armed for a role this
        /// round — that is, the role requires a reviewed important room AND at least one is
        /// present in this dungeon. When it reads <c>inert</c>, the relaxed-tier demotion path
        /// was never reachable, so the run says nothing about it either way.
        /// </summary>
        public static void NoteImportantRoomGate(string role, bool armed)
        {
            if (string.IsNullOrEmpty(role)) return;
            // Sticky: the same role is requested by several call sites with different
            // RequireImportantRoomWhenReviewed values (the authored stash pass sets it false,
            // the automatic fallback sets it true). Plain assignment would let whichever ran
            // last decide. The question being answered is "was the demotion path reachable at
            // all this round", so any armed request arms the role.
            ImportantRoomGate.TryGetValue(role, out bool existing);
            ImportantRoomGate[role] = existing || armed;
        }

        public static void Flush(string scope)
        {
            if (_flushed) return;
            _flushed = true;

            int flowEligible = FlowEligible.Count;
            int otherFlow = OtherFlow.Count;
            int resolved = Resolved.Count;
            int dormant = Math.Max(0, flowEligible - resolved);
            int distinct = flowEligible + otherFlow;
            int profileTotal = _localProfileCount + _packProfileCount;

            var builder = new StringBuilder(512);
            builder.Append("[Y4NGZ.PlacementReview] REVIEW_ROUND_REPORT scope=").Append(scope ?? "unknown");
            builder.AppendLine();
            builder.Append("  profile local=").Append(_localProfileCount)
                   .Append(" pack=").Append(_packProfileCount)
                   .Append(" total=").Append(profileTotal)
                   .Append(" distinct-enumerated=").Append(distinct);
            if (distinct != profileTotal)
                builder.Append(" (delta=").Append(distinct - profileTotal).Append(" duplicate-or-unvisited)");
            builder.AppendLine();
            builder.Append("  tiles-queried=").Append(TilesQueried.Count)
                   .Append(" flow-eligible=").Append(flowEligible)
                   .Append(" other-flow=").Append(otherFlow)
                   .AppendLine();
            builder.Append("  resolved=").Append(resolved)
                   .Append(" dormant=").Append(dormant)
                   .Append(" name-normalizer-rescued=").Append(NameRescued.Count)
                   .Append(" bounds-penalized=").Append(BoundsPenalized.Count)
                   .AppendLine();
            AppendVetoes(builder, "  vetoes-engineA", EngineAVetoes);
            AppendVetoes(builder, "  demotions-engineA", EngineADemotions);
            AppendVetoes(builder, "  vetoes-engineB", EngineBVetoes);
            AppendVetoes(builder, "  reviewed-pose-rejects", ReviewedPoseRejects);
            AppendImportantRoomGate(builder);

            CoreDiagnostics.Log?.LogInfo(builder.ToString());

            if (NameRescued.Count > 0)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZ.PlacementReview] REVIEW_NAME_RESCUE count={NameRescued.Count} — these reviews only matched because of canonical tile-name normalization; before Phase 3e they were silently dormant.");
            }
        }

        private static void AppendImportantRoomGate(StringBuilder builder)
        {
            builder.Append("  important-room-gate");
            if (ImportantRoomGate.Count == 0)
            {
                builder.Append(" not-consulted").AppendLine();
                return;
            }

            bool anyArmed = false;
            foreach (KeyValuePair<string, bool> entry in ImportantRoomGate)
            {
                builder.Append(' ').Append(entry.Key).Append('=').Append(entry.Value ? "armed" : "inert");
                anyArmed |= entry.Value;
            }

            if (!anyArmed)
                builder.Append(" (no reviewed important room in this dungeon - relaxed-tier demotion path untested this round)");
            builder.AppendLine();
        }

        private static void AppendVetoes(StringBuilder builder, string label, Dictionary<string, int> vetoes)
        {
            builder.Append(label).Append(" total=");
            int total = 0;
            foreach (KeyValuePair<string, int> entry in vetoes)
                total += entry.Value;
            builder.Append(total);

            foreach (KeyValuePair<string, int> entry in vetoes)
                builder.Append(' ').Append(entry.Key).Append('=').Append(entry.Value);

            builder.AppendLine();
        }

        private static void Increment(Dictionary<string, int> counters, string reason)
        {
            if (string.IsNullOrEmpty(reason)) return;
            counters.TryGetValue(reason, out int count);
            counters[reason] = count + 1;
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();

            private ReferenceComparer()
            {
            }

            public new bool Equals(object x, object y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
