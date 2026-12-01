using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using DunGen;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior.Placement
{
    public static partial class InteriorPlacementService
    {
        private const float WallInset = 0.12f;
        private const float MaxWallCast = 22f;

        /// <summary>
        /// Relaxed-tier cost for a tile that is not a reviewed important room while reviewed
        /// important rooms exist in this dungeon. Large enough that any appropriate important
        /// room (which also takes +220 from <see cref="ReviewHintScore"/>) wins comfortably, but
        /// finite, so the relaxed tier can still place an objective when no important room can
        /// geometrically host it. The strict tier keeps the hard gate.
        /// </summary>
        private const float ImportantRoomMismatchRelaxedPenalty = 600f;

        /// <summary>
        /// Depth weight in the shared candidate score. At the old 260 the depth term dominated
        /// every other signal, so every role ranked the same deepest tile first and first-fit
        /// put the mainframe, stashes, and incinerator side by side. 130 keeps "deeper is
        /// better" while letting the side-room bonus, the doorway penalty, and the per-role
        /// terms reorder tiles of comparable depth.
        /// </summary>
        private const float DepthScoreWeight = 130f;

        /// <summary>
        /// Per-used-doorway penalty. The old 14 was noise next to the depth term; 30 makes a
        /// 3-4 door junction lose 60-90 against a comparable 1-2 door room — the signal that
        /// actually separates a corridor junction from a room once both pass the AABB test.
        /// </summary>
        private const float DoorwayScorePenalty = 30f;

        /// <summary>
        /// Demotion for candidates whose tile the doorway-aware relaxed classifier still reads
        /// as hallway-like. Carried in the score rather than the gate so roles that allow
        /// hallways — and the relaxed tier of roles that do not — prefer a genuine room
        /// whenever one validates, without losing the corridor as a last resort.
        /// </summary>
        private const float HallwayLikeScorePenalty = 110f;

        /// <summary>
        /// Relaxed-tier demotion for a tile <see cref="TileRoomClassifierRuntime"/> does not read
        /// as a room when the request disallows hallways (#686). The strict tier rejects such
        /// tiles outright; here they stay selectable so a room-less interior still places its
        /// fixture, but at a cost larger than the whole span of the depth term
        /// (<see cref="DepthScoreWeight"/>) plus any realistic path-distance spread, so a
        /// validating room always outranks a corridor, junction, stair, or catwalk.
        /// </summary>
        private const float NonRoomRelaxedScorePenalty = 450f;

        /// <summary>
        /// Relaxed-tier cost per meter a candidate sits inside another fixture's separation
        /// radius. At the default 25 m radius a fully co-located candidate loses 1125 — more
        /// than any depth advantage under <see cref="DepthScoreWeight"/> — while a candidate
        /// just inside the radius loses almost nothing, so a cramped dungeon degrades to
        /// "as far apart as geometry allows" instead of failing the plan. The strict tier
        /// keeps the hard reject.
        /// </summary>
        private const float SeparationShortfallPenaltyPerMeter = 45f;

        /// <summary>
        /// Recovery passes a failed plan may spend on the entrance-reachability gate: one to
        /// re-scan on refreshed anchors with the gate still on, one to re-scan with the gate
        /// suppressed. The ladder cannot advance further because
        /// <c>TryRecoverEntranceReachability</c> reports <c>None</c> once the veto is suppressed.
        /// </summary>
        private const int MaxReachabilityRecoveryPasses = 2;

        public static void ResetRunState()
        {
            FixtureReservationRegistry.ResetRunState();
            InteriorProbeExporter.ResetRunState();
            TileRoomClassifierRuntime.ResetRunState();
            ResetFreeStandingRunState();
        }

        /// <summary>
        /// Whether the current interior forbids every Y4NGZ placement in this tile (the Rubber
        /// Rooms padded cells, #874). Every plan this service builds already skips such tiles;
        /// a placer that walks <c>Dungeon.AllTiles</c> itself must skip them too.
        /// </summary>
        public static bool IsTileExcludedFromPlacement(Tile tile)
        {
            return InteriorAnchorService.IsTileExcludedFromPlacement(tile);
        }

        public static bool TryBuildPlan(InteriorPlacementRequest request, out InteriorPlacementPlan plan)
        {
            plan = null;
            request = PrepareFreeStandingRequest(request);
            if (!TryPreparePlan(request, out Dungeon dungeon, out InteriorPlacementProfile profile, out List<Vector3> entrances, out bool hasReviewedImportantRooms))
                return false;

            var rejectSummary = new RejectSummary();
            Candidate best;
            bool selected = UsesMainframeLadder(request)
                ? RunMainframeTiers(request, dungeon, entrances, hasReviewedImportantRooms, rejectSummary, string.Empty, out best)
                : TryBuildPlanForTier(request, dungeon, entrances, hasReviewedImportantRooms, strict: true, "strict", rejectSummary, out best) ||
                  TryBuildPlanForTier(request, dungeon, entrances, hasReviewedImportantRooms, strict: false, "relaxed", rejectSummary, out best);

            // Losing every tile to the reachability gate is evidence about the gate, not the
            // dungeon. Each recovery pass reports its own rejects, because the previous pass's
            // rejects describe a scan that is no longer the one that failed.
            string recoveryContext = $"role={request.Role}";
            for (int pass = 0; !selected && pass < MaxReachabilityRecoveryPasses; pass++)
            {
                InteriorEntranceAnchorPolicy.EntranceRecoveryStep step =
                    InteriorAnchorService.TryRecoverEntranceReachability(recoveryContext, out List<Vector3> refreshed);
                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None)
                    break;

                if (refreshed != null && refreshed.Count > 0)
                    entrances = refreshed;
                string suffix = RecoveryTierSuffix(step);
                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto)
                    LogUnvalidatedAnchorScanNotice(request);

                rejectSummary = new RejectSummary();
                selected = UsesMainframeLadder(request)
                    ? RunMainframeTiers(request, dungeon, entrances, hasReviewedImportantRooms, rejectSummary, suffix, out best)
                    : TryBuildPlanForTier(request, dungeon, entrances, hasReviewedImportantRooms, strict: true, "strict" + suffix, rejectSummary, out best) ||
                      TryBuildPlanForTier(request, dungeon, entrances, hasReviewedImportantRooms, strict: false, "relaxed" + suffix, rejectSummary, out best);
            }

            if (!selected && UsesMainframeLadder(request))
            {
                InteriorPlacementRequest unsafeRequest = MainframeScoredRequest(request, unsafeFallback: true);
                selected = TryBuildPlanForTier(unsafeRequest, dungeon, entrances, hasReviewedImportantRooms,
                    strict: false, MainframePlacementPolicy.LastResort, rejectSummary, out best);
            }

            if (!selected)
            {
                LogPlanFail(request, profile, rejectSummary);
                return false;
            }

            IReadOnlyList<string> planReasons = MergeReasons(best.Validation.Reasons, best.ExpensiveValidation.Reasons);
            plan = new InteriorPlacementPlan(request.Role, profile, best.Pose, best.FallbackTier, planReasons);
            LogPlanOk(request, profile, best, planReasons);
            LogMainframeSafety(request, best, rejectSummary);
            return true;
        }

        public static IEnumerator TryBuildPlanBudgeted(
            InteriorPlacementRequest request,
            Action<bool, InteriorPlacementPlan> onComplete,
            Func<bool> shouldYield)
        {
            request = PrepareFreeStandingRequest(request);
            int resetCount = FreeStandingResetCount;
            if (!TryPreparePlan(request, out Dungeon dungeon, out InteriorPlacementProfile profile, out List<Vector3> entrances, out bool hasReviewedImportantRooms))
            {
                onComplete?.Invoke(false, null);
                yield break;
            }

            var rejectSummary = new RejectSummary();
            Candidate best = default;
            bool selected = false;
            Action<Candidate> accept = candidate =>
            {
                best = candidate;
                selected = true;
            };

            // A free-standing build waits across frames while it builds grids, so after every
            // resume it checks that its level is still loaded and the run was not reset.
            IEnumerator tiers = RunTiersBudgeted(
                request,
                dungeon,
                entrances,
                hasReviewedImportantRooms,
                rejectSummary,
                string.Empty,
                accept,
                shouldYield);
            try
            {
                while (tiers.MoveNext())
                {
                    yield return tiers.Current;
                    if (StopsFreeStandingBuild(request, dungeon, resetCount, onComplete))
                        yield break;
                }
            }
            finally
            {
                ((IDisposable)tiers).Dispose();
            }

            // Same recovery ladder as the synchronous path: refresh the anchors and re-scan with
            // the gate on first, suppress the gate only if that also comes back empty.
            string recoveryContext = $"role={request.Role}";
            for (int pass = 0; !selected && pass < MaxReachabilityRecoveryPasses; pass++)
            {
                InteriorEntranceAnchorPolicy.EntranceRecoveryStep step =
                    InteriorAnchorService.TryRecoverEntranceReachability(recoveryContext, out List<Vector3> refreshed);
                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None)
                    break;

                if (refreshed != null && refreshed.Count > 0)
                    entrances = refreshed;
                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto)
                    LogUnvalidatedAnchorScanNotice(request);

                rejectSummary = new RejectSummary();
                IEnumerator recoveryTiers = RunTiersBudgeted(
                    request,
                    dungeon,
                    entrances,
                    hasReviewedImportantRooms,
                    rejectSummary,
                    RecoveryTierSuffix(step),
                    accept,
                    shouldYield);
                try
                {
                    while (recoveryTiers.MoveNext())
                    {
                        yield return recoveryTiers.Current;
                        if (StopsFreeStandingBuild(request, dungeon, resetCount, onComplete))
                            yield break;
                    }
                }
                finally
                {
                    ((IDisposable)recoveryTiers).Dispose();
                }
            }

            if (!selected && UsesMainframeLadder(request))
            {
                InteriorPlacementRequest unsafeRequest = MainframeScoredRequest(request, unsafeFallback: true);
                IEnumerator fallback = RunSingleTierBudgeted(unsafeRequest, dungeon, entrances, hasReviewedImportantRooms,
                    false, MainframePlacementPolicy.LastResort, rejectSummary, accept, shouldYield);
                while (fallback.MoveNext())
                    yield return fallback.Current;
            }

            if (!selected)
            {
                LogPlanFail(request, profile, rejectSummary);
                onComplete?.Invoke(false, null);
                yield break;
            }

            IReadOnlyList<string> planReasons = MergeReasons(best.Validation.Reasons, best.ExpensiveValidation.Reasons);
            var plan = new InteriorPlacementPlan(request.Role, profile, best.Pose, best.FallbackTier, planReasons);
            LogPlanOk(request, profile, best, planReasons);
            LogMainframeSafety(request, best, rejectSummary);
            onComplete?.Invoke(true, plan);
        }

        /// <summary>
        /// Tier-name suffix that tags which rung of the recovery ladder a scan is on, so a
        /// re-scan is distinguishable in the logs from the pass that provoked it. It also marks
        /// the pass as a repeat for the review accumulators, which must count each tile's veto
        /// once per round however many times the tile is re-scanned.
        /// </summary>
        private static string RecoveryTierSuffix(InteriorEntranceAnchorPolicy.EntranceRecoveryStep step)
        {
            return step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors
                ? "-recheck"
                : "-failopen";
        }

        private static bool IsRecoveryTier(string tier)
        {
            return tier != null
                && (tier.EndsWith("-recheck", StringComparison.Ordinal)
                    || tier.EndsWith("-failopen", StringComparison.Ordinal));
        }

        /// <summary>
        /// Warns that a scan is running on anchors that failed validation. The entrance-derived
        /// rules — <c>MinEntranceDistance</c> and the <c>AllowEntranceRoom</c> exclusion — are
        /// advisory in that state rather than enforced: an unvalidated anchor set yields
        /// euclidean fallback distances hundreds of metres long, which clears every minimum and
        /// makes no tile look like the entrance room. The scan still has to run, because the
        /// alternative is placing nothing at all, but the log has to say so.
        /// </summary>
        private static void LogUnvalidatedAnchorScanNotice(InteriorPlacementRequest request)
        {
            if (InteriorAnchorService.AreEntranceAnchorsValidated)
                return;

            CoreDiagnostics.Log?.LogWarning(
                $"[Y4NGZ.InteriorPlacement] REACHABILITY_FAIL_OPEN_SCAN role={request.Role} anchorsValidated=false minEntranceDistance={request.MinEntranceDistance:0.0} allowEntranceRoom={request.AllowEntranceRoom}. Entrance-distance and entrance-room rules are advisory for this scan; the fixture may land closer to a facility entrance than the request asked for.");
        }

        private static bool UsesMainframeLadder(InteriorPlacementRequest request)
        {
            return request.Role == InteriorPlacementRole.MainframeStandingBackToWall && request.PreferDeadEndRoom;
        }

        private static InteriorPlacementRequest MainframeScoredRequest(InteriorPlacementRequest request, bool unsafeFallback)
        {
            InteriorPlacementRequest copy = request.Copy();
            copy.ForcePreferredTile = false;
            copy.RequireStructuralWallPatch = !unsafeFallback;
            copy.RequireDoorwayApproachPath = !unsafeFallback;
            return copy;
        }

        // Both runners consume the same tier schedule. The garage is an existing
        // eligibility override, not an exception to wall or approach safety.
        private static string MainframeTierName(int index)
        {
            switch (index)
            {
                case 0: return MainframePlacementPolicy.Garage;
                case 1: return MainframePlacementPolicy.GarageRelaxed;
                case 2: return MainframePlacementPolicy.Strict;
                case 3: return MainframePlacementPolicy.RelaxedRoom;
                default: return MainframePlacementPolicy.RelaxedSmallRoom;
            }
        }

        private static bool RunMainframeTiers(
            InteriorPlacementRequest request, Dungeon dungeon, IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms, RejectSummary rejectSummary, string suffix, out Candidate best)
        {
            InteriorPlacementRequest scored = MainframeScoredRequest(request, unsafeFallback: false);
            best = default;
            for (int i = 0; i < 5; i++)
            {
                if (i < 2 && (!request.ForcePreferredTile || request.PreferredTile == null))
                    continue;
                InteriorPlacementRequest tierRequest = i < 2 ? request : scored;
                bool strict = i == 0 || i == 2;
                if (TryBuildPlanForTier(tierRequest, dungeon, entrances, hasReviewedImportantRooms, strict,
                    MainframeTierName(i) + suffix, rejectSummary, out best))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// The strict-then-relaxed pair as one budgeted unit. <paramref name="tierSuffix"/> only
        /// tags the tier names in the reject/diagnostic logs, so a fail-open retry is
        /// distinguishable from the pass that provoked it; it changes no rule.
        /// </summary>
        private static IEnumerator RunTiersBudgeted(
            InteriorPlacementRequest request,
            Dungeon dungeon,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms,
            RejectSummary rejectSummary,
            string tierSuffix,
            Action<Candidate> onSelected,
            Func<bool> shouldYield)
        {
            if (UsesMainframeLadder(request))
            {
                IEnumerator mainframeTiers = RunMainframeTiersBudgeted(request, dungeon, entrances,
                    hasReviewedImportantRooms, rejectSummary, tierSuffix, onSelected, shouldYield);
                while (mainframeTiers.MoveNext())
                    yield return mainframeTiers.Current;
                yield break;
            }

            bool selected = false;
            Action<Candidate> accept = candidate =>
            {
                selected = true;
                onSelected?.Invoke(candidate);
            };

            var strictCandidates = new List<Candidate>(32);
            IEnumerator buildStrict = BuildCandidatesBudgeted(
                request,
                dungeon,
                entrances,
                hasReviewedImportantRooms,
                strict: true,
                "strict" + tierSuffix,
                rejectSummary,
                strictCandidates,
                shouldYield);
            try
            {
                while (buildStrict.MoveNext())
                    yield return buildStrict.Current;
            }
            finally
            {
                ((IDisposable)buildStrict).Dispose();
            }

            if (strictCandidates.Count > 0)
            {
                strictCandidates.Sort(CompareCandidates);
                IEnumerator selectStrict = TrySelectFinalCandidateBudgeted(
                    request,
                    strictCandidates,
                    entrances,
                    rejectSummary,
                    accept,
                    shouldYield);
                while (selectStrict.MoveNext())
                    yield return selectStrict.Current;
            }

            if (selected)
                yield break;

            var relaxedCandidates = new List<Candidate>(32);
            IEnumerator buildRelaxed = BuildCandidatesBudgeted(
                request,
                dungeon,
                entrances,
                hasReviewedImportantRooms,
                strict: false,
                "relaxed" + tierSuffix,
                rejectSummary,
                relaxedCandidates,
                shouldYield);
            try
            {
                while (buildRelaxed.MoveNext())
                    yield return buildRelaxed.Current;
            }
            finally
            {
                ((IDisposable)buildRelaxed).Dispose();
            }

            if (relaxedCandidates.Count == 0)
                yield break;

            relaxedCandidates.Sort(CompareCandidates);
            IEnumerator selectRelaxed = TrySelectFinalCandidateBudgeted(
                request,
                relaxedCandidates,
                entrances,
                rejectSummary,
                accept,
                shouldYield);
            while (selectRelaxed.MoveNext())
                yield return selectRelaxed.Current;
        }

        private static IEnumerator RunMainframeTiersBudgeted(
            InteriorPlacementRequest request, Dungeon dungeon, IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms, RejectSummary rejectSummary, string tierSuffix,
            Action<Candidate> onSelected, Func<bool> shouldYield)
        {
            InteriorPlacementRequest scored = MainframeScoredRequest(request, unsafeFallback: false);
            bool selected = false;
            Action<Candidate> accept = candidate =>
            {
                selected = true;
                onSelected?.Invoke(candidate);
            };
            for (int i = 0; i < 5; i++)
            {
                if (i < 2 && (!request.ForcePreferredTile || request.PreferredTile == null))
                    continue;
                InteriorPlacementRequest tierRequest = i < 2 ? request : scored;
                bool strict = i == 0 || i == 2;
                IEnumerator run = RunSingleTierBudgeted(tierRequest, dungeon, entrances, hasReviewedImportantRooms,
                    strict, MainframeTierName(i) + tierSuffix, rejectSummary, accept, shouldYield);
                while (run.MoveNext())
                    yield return run.Current;
                if (selected) yield break;
            }
        }

        private static IEnumerator RunSingleTierBudgeted(
            InteriorPlacementRequest request, Dungeon dungeon, IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms, bool strict, string tier, RejectSummary rejectSummary,
            Action<Candidate> accept, Func<bool> shouldYield)
        {
            var candidates = new List<Candidate>(32);
            IEnumerator build = BuildCandidatesBudgeted(request, dungeon, entrances, hasReviewedImportantRooms,
                strict, tier, rejectSummary, candidates, shouldYield);
            while (build.MoveNext())
                yield return build.Current;
            if (candidates.Count == 0) yield break;
            candidates.Sort(CompareCandidates);
            IEnumerator select = TrySelectFinalCandidateBudgeted(request, candidates, entrances, rejectSummary, accept, shouldYield);
            while (select.MoveNext())
                yield return select.Current;
        }

        private static bool TryPreparePlan(
            InteriorPlacementRequest request,
            out Dungeon dungeon,
            out InteriorPlacementProfile profile,
            out List<Vector3> entrances,
            out bool hasReviewedImportantRooms)
        {
            dungeon = null;
            profile = null;
            entrances = null;
            hasReviewedImportantRooms = false;
            if (request == null) return false;

            dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
            {
                CoreDiagnostics.Log?.LogWarning($"[Y4NGZ.InteriorPlacement] PLAN_FAIL role={request.Role} reason=no-current-dungeon");
                return false;
            }

            // A floor-judged free-standing build measures the entrance room and the entrance
            // distance from the main interior entrance alone, so without it no tile is scanned.
            if (JudgesByFloor(request))
            {
                bool resolved = InteriorAnchorService.TryGetMainInteriorEntrance(out Vector3 mainEntrance);
                string failure = FreeStandingTileRules.PreScanFailure(resolved);
                if (failure != null)
                {
                    CoreDiagnostics.Log?.LogWarning($"[Y4NGZ.InteriorPlacement] PLAN_FAIL role={request.Role} reason={failure}");
                    return false;
                }

                request.MainEntranceAnchor = mainEntrance;
                ResolveMainEntranceTiles(request, dungeon);
            }

            InteriorProbeExporter.LogLoadedFlowInventory();
            profile = InteriorPlacementProfile.Detect(dungeon);
            InteriorProbeExporter.ExportCurrentDungeonProbe(profile);

            // A player route never starts at an unvalidated anchor, so a plan that needs one
            // re-derives a held provisional set before it scans.
            if (request.RequirePlayerRoute)
                InteriorAnchorService.ReresolveProvisionalEntranceAnchors();
            entrances = InteriorAnchorService.GetInteriorEntrancePositions();

            // A fail-open latched by an earlier role must not outlive the evidence for it. Every
            // plan build re-weighs the round's accumulated verdicts, so anchors that have since
            // started answering correctly put the gate back on before this scan reads it.
            InteriorAnchorService.ReevaluateReachabilitySuppression();
            hasReviewedImportantRooms = HasReviewedImportantRooms(dungeon, request);
            PlacementReviewRoundReport.NoteImportantRoomGate(
                request.Role.ToString(),
                request.RequireImportantRoomWhenReviewed && hasReviewedImportantRooms);
            return true;
        }

        private static bool TryBuildPlanForTier(
            InteriorPlacementRequest request,
            Dungeon dungeon,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms,
            bool strict,
            string tier,
            RejectSummary rejectSummary,
            out Candidate best)
        {
            best = default;
            List<Candidate> candidates = BuildCandidates(request, dungeon, entrances, hasReviewedImportantRooms, strict, tier, rejectSummary);
            if (candidates.Count == 0)
                return false;

            candidates.Sort(CompareCandidates);
            return TrySelectFinalCandidate(request, candidates, entrances, rejectSummary, out best);
        }

        private static List<Candidate> BuildCandidates(
            InteriorPlacementRequest request,
            Dungeon dungeon,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms,
            bool strict,
            string tier,
            RejectSummary rejectSummary)
        {
            var result = new List<Candidate>(32);
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null) continue;
                ProcessTileCandidates(request, tile, entrances, hasReviewedImportantRooms, strict, tier, rejectSummary, result, FreeStandingFitPass.Immediate);
            }
            return result;
        }

        /// <summary>
        /// Gates one tile and adds its candidates. True only for a free-standing tile whose fit
        /// <paramref name="pass"/> left pending; see <see cref="AddFreeStandingCandidate"/>.
        /// </summary>
        private static bool ProcessTileCandidates(
            InteriorPlacementRequest request,
            Tile tile,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms,
            bool strict,
            string tier,
            RejectSummary rejectSummary,
            List<Candidate> result,
            FreeStandingFitPass pass)
        {
            if (request.ForcePreferredTile && request.PreferredTile != null && !ReferenceEquals(tile, request.PreferredTile)) return false;
            if (IsExcludedTile(request, tile)) return false;

            float area = InteriorAnchorService.GetTileArea(tile);
            bool forcedPreferred = request.ForcePreferredTile
                && request.PreferredTile != null
                && ReferenceEquals(tile, request.PreferredTile);
            bool freeStanding = request.Role == InteriorPlacementRole.FreeStandingFloorProp;
            bool floorJudged = JudgesByFloor(request);
            if (freeStanding && RejectFreeStandingTile(request, tile, area, entrances, strict, tier, rejectSummary))
                return false;
            if (UsesMainframeLadder(request))
            {
                string roomRejection = MainframePlacementPolicy.RoomRejection(area,
                    !MainframePlacementPolicy.IsMainframeTier(tier) || TileRoomClassifierRuntime.IsRoom(tile, strictShape: strict),
                    tile.UsedDoorways != null ? tile.UsedDoorways.Count : 0, tier);
                if (roomRejection != null)
                {
                    RecordMainframeReject(request, tile, "tile", tier, roomRejection, rejectSummary);
                    return false;
                }
            }
            if (!forcedPreferred)
            {
                if (area < MinAreaForRequest(request, strict))
                {
                    RecordMainframeReject(request, tile, "tile", tier, "tile-area", rejectSummary);
                    return false;
                }

                // Room identity is a hard gate in the strict tier only. The relaxed tier keeps
                // transit tiles as a last resort under NonRoomRelaxedScorePenalty, so an interior
                // with no usable room (the mineshaft) still places its fixtures instead of failing
                // the plan, while any validating room outranks every corridor. A floor-judged
                // free-standing request skips it: its room verdict only picks its fit.
                if (FreeStandingTileRules.AppliesSharedRoomGate(floorJudged, request.DisallowHallway, strict)
                    && !TileRoomClassifierRuntime.IsRoom(tile, strictShape: true))
                {
                    rejectSummary.Record("tile", tier, "tile-not-room");
                    if (DetailedRejectLogging)
                        LogDetailedReject(
                            $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source=tile tier={tier} reasons=tile-not-room:{TileRoomClassifierRuntime.Classify(tile)}");
                    return false;
                }

                // A floor-judged free-standing request applied the main-entrance rule in its own
                // tile gate.
                if (FreeStandingTileRules.AppliesEveryEntranceRule(floorJudged, request.AllowEntranceRoom)
                    && PlacementValidator.IsEntranceTile(tile, entrances))
                {
                    RecordMainframeReject(request, tile, "tile", tier, "entrance-room", rejectSummary);
                    return false;
                }

                // A sealed tile carries its own NavMesh island, so every per-cell probe inside it
                // passes and the entrance distance only ever grows. The verdict is cached per tile
                // for the round, so it never enters the per-cell budget. An entrance-only request
                // refuses a tile only the mineshaft lift landing reaches.
                bool tileReachable = InteriorEntranceAnchorPolicy.OriginsFor(request.EntranceReachabilityOnly)
                    == InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesOnly
                        ? InteriorAnchorService.IsTileReachableWithoutLift(tile, entrances)
                        : InteriorAnchorService.IsTileReachableFromEntrance(tile, entrances);
                if (!tileReachable)
                {
                    rejectSummary.Record("tile", tier, "tile-unreachable-from-entrance");
                    if (DetailedRejectLogging)
                        LogDetailedReject(
                            $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source=tile tier={tier} reasons=tile-unreachable-from-entrance");
                    return false;
                }
            }

            bool hasReviewHint = InteriorPlacementReviewHints.TryGet(tile, out InteriorPlacementReviewHint hint);

            // The important-room requirement is a hard gate in the strict tier and a heavy score
            // penalty in the relaxed tier. It used to veto in BOTH tiers - only the logging was
            // tier-gated, the return was not - which left the fallback tier exactly as constrained
            // as strict, so there was no tier at which the system could recover. A Level2Flow run
            // vetoed 49 of 84 vault candidates this way and shipped 1 of 2 Company Stashes.
            // Important rooms still win comfortably: they take +220 from ReviewHintScore and
            // mismatches now carry ImportantRoomMismatchRelaxedPenalty on top.
            bool importantRoomMismatch = request.RequireImportantRoomWhenReviewed &&
                                         hasReviewedImportantRooms &&
                                         (!hasReviewHint || !IsAppropriateImportantRoomHint(request, hint));
            // A recovery pass re-walks tiles an earlier pass already accounted for, so it records
            // rejects (they describe the scan that failed) but never re-counts the round report's
            // veto/demotion accumulators, which measure tiles rather than scans. The second pass
            // of a tile after its deferred fit follows a first pass that already counted and
            // logged its demotion.
            bool recoveryTier = IsRecoveryTier(tier);
            bool countsTowardReviewReport = !recoveryTier;
            bool countsDemotion = FreeStandingTileRules.CountsReviewDemotion(recoveryTier, pass == FreeStandingFitPass.Reentry);
            if (importantRoomMismatch)
            {
                if (strict)
                {
                    if (countsTowardReviewReport)
                        PlacementReviewRoundReport.NoteEngineAVeto(PlacementReviewRoundReport.VetoImportantRoomMismatch);
                    RecordMainframeReject(request, tile, "review", tier, "review-important-room-mismatch", rejectSummary);
                    return false;
                }

                // Not a reject - the tile stays in the pool carrying a penalty, so it must not
                // land in rejectSummary or it would inflate PLAN_FAIL's rejects= count.
                if (countsDemotion)
                    PlacementReviewRoundReport.NoteEngineADemotion(PlacementReviewRoundReport.VetoImportantRoomMismatch);
                if (DetailedRejectLogging && pass != FreeStandingFitPass.Reentry)
                    LogDetailedReject(
                        $"[Y4NGZ.InteriorPlacement] PLAN_DEMOTE role={request.Role} tile='{tile.name}' source=review tier={tier} reasons=review-important-room-mismatch penalty={ImportantRoomMismatchRelaxedPenalty:0}");
            }

            if (hasReviewHint && UsesImportantRoomHints(request) && HasObjectiveSafetyReject(request, hint))
            {
                if (!strict || (UsesMainframeLadder(request) && MainframePlacementPolicy.IsMainframeTier(tier)))
                {
                    if (countsTowardReviewReport)
                        PlacementReviewRoundReport.NoteEngineAVeto(PlacementReviewRoundReport.VetoHardReject);
                    string reason = $"review-hard-reject skybox={hint.SkyboxRejectCount} furniture={hint.FurnitureRejectCount} hard={hint.HardRejectCount} mainframe={hint.MainframeRejectCount} stash={hint.CompanyStashRejectCount}";
                    rejectSummary.Record("review", tier, reason);
                    if (DetailedRejectLogging)
                        LogDetailedReject(
                            $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source=review tier={tier} reasons={reason}");
                }
                return false;
            }

            if (freeStanding)
                return AddFreeStandingCandidate(request, tile, area, entrances, hasReviewHint, hint, importantRoomMismatch, strict, tier, rejectSummary, result, pass);
            AddWallCandidates(request, tile, entrances, hasReviewHint, hint, importantRoomMismatch, strict, tier, rejectSummary, result);
            if (request.Role == InteriorPlacementRole.BreachRoomProp)
                AddFloorCandidate(request, tile, entrances, hasReviewHint, hint, importantRoomMismatch, strict, tier, rejectSummary, result);
            return false;
        }

        private static IEnumerator BuildCandidatesBudgeted(
            InteriorPlacementRequest request,
            Dungeon dungeon,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewedImportantRooms,
            bool strict,
            string tier,
            RejectSummary rejectSummary,
            List<Candidate> result,
            Func<bool> shouldYield)
        {
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null) continue;
                if (ProcessTileCandidates(request, tile, entrances, hasReviewedImportantRooms, strict, tier, rejectSummary, result, FreeStandingFitPass.Deferrable))
                {
                    // The tile's grid is built across frames, then the tile is passed again with
                    // its fit in the memo; nothing yields between the grid's last row and that pass.
                    IEnumerator fit = FitFreeStandingDeferred(request, tile, shouldYield);
                    try
                    {
                        while (fit.MoveNext())
                            yield return fit.Current;
                    }
                    finally
                    {
                        ((IDisposable)fit).Dispose();
                    }

                    ProcessTileCandidates(request, tile, entrances, hasReviewedImportantRooms, strict, tier, rejectSummary, result, FreeStandingFitPass.Reentry);
                }

                if (shouldYield != null && shouldYield())
                    yield return null;
            }
        }

        private static void AddWallCandidates(
            InteriorPlacementRequest request,
            Tile tile,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewHint,
            InteriorPlacementReviewHint reviewHint,
            bool importantRoomMismatch,
            bool strict,
            string tier,
            RejectSummary rejectSummary,
            List<Candidate> result)
        {
            Bounds bounds = tile.Bounds;
            // #766: the tile's voted floor plane, not the lid of whatever prop sits at the
            // bounds centre. Every wall candidate below inherits this height.
            Vector3 floor = TileFloorPlane.ResolveFloorPoint(tile, bounds.center);
            float mountHeight = MountHeightForRole(request.Role);
            Vector3 origin = new Vector3(bounds.center.x, floor.y + mountHeight, bounds.center.z);
            Vector3[] dirs = WallDirections(tile, request.VariantIndex);
            int mask = ResolveCollisionMask();
            bool anyRaycast = false;

            for (int d = 0; d < dirs.Length; d++)
            {
                Vector3 dir = dirs[d];
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.001f) continue;
                dir.Normalize();
                Vector3 lateral = Vector3.Cross(Vector3.up, dir).normalized;

                for (int offset = -1; offset <= 1; offset++)
                {
                    Vector3 castOrigin = origin + lateral * (offset * 0.75f);
                    InteriorAnchorService.RecordPhysicsQuery();
                    if (!Physics.Raycast(castOrigin, dir, out RaycastHit hit, MaxWallCast, mask, QueryTriggerInteraction.Ignore))
                        continue;
                    anyRaycast = true;
                    if (hit.distance < 0.35f) continue;
                    Vector3 normal = hit.normal;
                    normal.y = 0f;
                    if (normal.sqrMagnitude < 0.05f) continue;
                    normal.Normalize();
                    if (Vector3.Dot(normal, dir) > -0.15f) continue;

                    Vector3 position = hit.point + normal * Mathf.Max(WallInset, request.Footprint.BackPlaneOffset);
                    if (IsWallMountedRole(request.Role))
                        position.y = floor.y + Mathf.Max(0f, request.Footprint.BottomOffset);
                    else
                        position.y = floor.y;
                    position = ClampToBounds(bounds, position, 0.35f);

                    Quaternion rotation = BuildFixtureRotation(request, normal);
                    Vector3 fixtureFront = GetFixtureWorldFront(request, rotation, normal);
                    Vector3 interactionPoint = position + fixtureFront * Mathf.Max(0.65f, request.Footprint.FrontClearance * 0.55f) + Vector3.up * request.Footprint.InteractionHeight;
                    TryAddCandidate(request, tile, entrances, hasReviewHint, reviewHint, importantRoomMismatch, position, rotation, normal, interactionPoint, "raycast-wall", tier, strict, rejectSummary, result);
                }
            }

            if (request.RequireStructuralWallPatch)
            {
                if (!anyRaycast)
                    RecordMainframeReject(request, tile, "raycast-wall", tier, "no-wall-surface", rejectSummary);
                return;
            }
            if (anyRaycast && strict) return;

            Vector3[] fallbackDirs = WallDirections(tile, request.VariantIndex + 2);
            int limit = strict ? 2 : fallbackDirs.Length;
            for (int i = 0; i < limit; i++)
            {
                Vector3 normal;
                Vector3 position = ResolveBoundsWallPose(tile, fallbackDirs[i], floor.y, request, out normal);
                Quaternion rotation = BuildFixtureRotation(request, normal);
                Vector3 fixtureFront = GetFixtureWorldFront(request, rotation, normal);
                Vector3 interactionPoint = position + fixtureFront * Mathf.Max(0.65f, request.Footprint.FrontClearance * 0.55f) + Vector3.up * request.Footprint.InteractionHeight;
                string fallbackTier = UsesMainframeLadder(request) && MainframePlacementPolicy.IsMainframeTier(tier) ? tier : strict ? "strict-bounds" : "relaxed-bounds";
                TryAddCandidate(request, tile, entrances, hasReviewHint, reviewHint, importantRoomMismatch, position, rotation, normal, interactionPoint, "bounds-wall", fallbackTier, strict, rejectSummary, result);
            }
        }

        private static void AddFloorCandidate(
            InteriorPlacementRequest request,
            Tile tile,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewHint,
            InteriorPlacementReviewHint reviewHint,
            bool importantRoomMismatch,
            bool strict,
            string tier,
            RejectSummary rejectSummary,
            List<Candidate> result)
        {
            Bounds bounds = tile.Bounds;
            Vector3 center = TileFloorPlane.ResolveFloorPoint(tile, bounds.center);
            Vector3 nearestEntrance = InteriorAnchorService.GetNearestEntrancePoint(entrances, center);
            Vector3 forward = center - nearestEntrance;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = tile.transform != null ? tile.transform.forward : Vector3.forward;
            forward.y = 0f;
            forward.Normalize();
            float side = request.VariantIndex % 2 == 0 ? -1f : 1f;
            Vector3 tangent = Vector3.Cross(Vector3.up, forward).normalized * side;
            Vector3 position = ClampToBounds(bounds, center + tangent * Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.35f, 0.8f, 2.2f), 0.65f);
            position = TileFloorPlane.ResolveFloorPoint(tile, position + Vector3.up * 1.0f);
            Quaternion rotation = BuildFixtureRotation(request, forward);
            Vector3 fixtureFront = GetFixtureWorldFront(request, rotation, forward);
            Vector3 interactionPoint = position + fixtureFront * Mathf.Max(0.75f, request.Footprint.FrontClearance) + Vector3.up * request.Footprint.InteractionHeight;
            TryAddCandidate(request, tile, entrances, hasReviewHint, reviewHint, importantRoomMismatch, position, rotation, Vector3.zero, interactionPoint, "floor", tier, strict, rejectSummary, result);
        }

        private static Quaternion BuildFixtureRotation(InteriorPlacementRequest request, Vector3 worldFront)
        {
            Vector3 safeWorldFront = SafeHorizontalAxis(worldFront, Vector3.forward);
            Vector3 localFront = SafeHorizontalAxis(request.Footprint.LocalFront, Vector3.forward);
            Vector3 localUp = SafeAxis(request.Footprint.LocalUp, Vector3.up);
            if (Mathf.Abs(Vector3.Dot(localFront, localUp)) > 0.98f)
                localUp = Vector3.up;

            return Quaternion.LookRotation(safeWorldFront, Vector3.up) *
                   Quaternion.Inverse(Quaternion.LookRotation(localFront, localUp));
        }

        private static Vector3 GetFixtureWorldFront(InteriorPlacementRequest request, Quaternion rotation, Vector3 fallback)
        {
            return SafeHorizontalAxis(rotation * request.Footprint.LocalFront, fallback);
        }

        private static Vector3 SafeHorizontalAxis(Vector3 value, Vector3 fallback)
        {
            value.y = 0f;
            if (value.sqrMagnitude >= 1e-6f) return value.normalized;

            fallback.y = 0f;
            if (fallback.sqrMagnitude >= 1e-6f) return fallback.normalized;

            return Vector3.forward;
        }

        private static Vector3 SafeAxis(Vector3 value, Vector3 fallback)
        {
            if (value.sqrMagnitude >= 1e-6f) return value.normalized;
            if (fallback.sqrMagnitude >= 1e-6f) return fallback.normalized;
            return Vector3.up;
        }

        private static void TryAddCandidate(
            InteriorPlacementRequest request,
            Tile tile,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewHint,
            InteriorPlacementReviewHint reviewHint,
            bool importantRoomMismatch,
            Vector3 position,
            Quaternion rotation,
            Vector3 wallNormal,
            Vector3 interactionPoint,
            string source,
            string tier,
            bool strict,
            RejectSummary rejectSummary,
            List<Candidate> result)
        {
            // The mainframe, stashes, and incinerator all claim through
            // FixtureReservationRegistry, so a per-candidate distance to the nearest live claim
            // is what breaks first-fit convergence — no cross-module tile lists needed. Strict
            // tier: hard reject inside the requested radius. Relaxed tier: a
            // shortfall-proportional penalty instead, so a dungeon too small to honor the
            // radius still places every fixture as spread out as its geometry allows.
            float separationShortfall = 0f;
            if (request.MinSeparationFromOtherFixturesMeters > 0f)
            {
                float nearestFixture = FixtureReservationRegistry.GetNearestReservationCenterDistance(position);
                if (nearestFixture >= 0f && nearestFixture < request.MinSeparationFromOtherFixturesMeters)
                {
                    if (strict || request.RequireFixtureSeparation)
                    {
                        rejectSummary.Record(source, tier, "fixture-separation");
                        if (DetailedRejectLogging)
                            LogDetailedReject(
                                $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source={source} tier={tier} reasons=fixture-separation nearest={nearestFixture:0.0} min={request.MinSeparationFromOtherFixturesMeters:0.0}");
                        return;
                    }

                    separationShortfall = request.MinSeparationFromOtherFixturesMeters - nearestFixture;
                    if (DetailedRejectLogging)
                        LogDetailedReject(
                            $"[Y4NGZ.InteriorPlacement] PLAN_DEMOTE role={request.Role} tile='{tile.name}' source={source} tier={tier} reasons=fixture-separation nearest={nearestFixture:0.0} penalty={separationShortfall * SeparationShortfallPenaltyPerMeter:0}");
                }
            }

            bool sharedEntranceDistance = FreeStandingTileRules.UsesSharedEntranceDistance(JudgesByFloor(request));
            bool mainEntrancePathComplete = false;
            float path = sharedEntranceDistance
                ? InteriorAnchorService.EstimateTileEntrancePathDistance(tile, entrances)
                : InteriorAnchorService.MainEntranceDistance(request.MainEntranceAnchor, position, out mainEntrancePathComplete);
            string entranceMeasure = sharedEntranceDistance ? null : FreeStandingTileRules.EntranceMeasure(mainEntrancePathComplete);
            if (!PlacementValidator.ValidateCheap(request, tile, position, rotation, wallNormal, interactionPoint, entrances, path, entranceMeasure, out PlacementValidationResult validation, out Collider wallCollider))
            {
                if (!strict || (UsesMainframeLadder(request) && MainframePlacementPolicy.IsMainframeTier(tier)))
                {
                    rejectSummary.Record(source, tier, validation.PrimaryFailureName());
                    if (DetailedRejectLogging)
                        LogDetailedReject(
                            $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source={source} tier={tier} reasons={InteriorProbeExporter.FormatReasons(validation.Reasons)}");
                }
                return;
            }

            float score = ScoreCandidate(request, tile, hasReviewHint, reviewHint, importantRoomMismatch, position, rotation, path, source, strict)
                          - separationShortfall * SeparationShortfallPenaltyPerMeter;
            Vector3 logicalForward = GetFixtureWorldFront(request, rotation, wallNormal);
            var pose = new PlacementPose(position, rotation, wallNormal, interactionPoint, tile, source, score, path, logicalForward);
            result.Add(new Candidate(pose, score, tier, validation, UsesMainframeLadder(request) ? wallCollider : null));
        }

        private static bool TrySelectFinalCandidate(
            InteriorPlacementRequest request,
            List<Candidate> candidates,
            IReadOnlyList<Vector3> entrances,
            RejectSummary rejectSummary,
            out Candidate best)
        {
            best = default;
            var scratch = request.RequireDoorwayApproachPath ? new PlacementValidator.ApproachScratch() : null;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (TryPromoteCandidate(request, candidates[i], entrances, rejectSummary, scratch, out best))
                    return true;
            }
            return false;
        }

        private static IEnumerator TrySelectFinalCandidateBudgeted(
            InteriorPlacementRequest request,
            List<Candidate> candidates,
            IReadOnlyList<Vector3> entrances,
            RejectSummary rejectSummary,
            Action<Candidate> onSelected,
            Func<bool> shouldYield)
        {
            var scratch = request.RequireDoorwayApproachPath ? new PlacementValidator.ApproachScratch() : null;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (TryPromoteCandidate(request, candidates[i], entrances, rejectSummary, scratch, out Candidate promoted))
                {
                    onSelected?.Invoke(promoted);
                    yield break;
                }

                if (shouldYield != null && shouldYield())
                    yield return null;
            }
        }

        private static bool TryPromoteCandidate(
            InteriorPlacementRequest request,
            Candidate candidate,
            IReadOnlyList<Vector3> entrances,
            RejectSummary rejectSummary,
            PlacementValidator.ApproachScratch scratch,
            out Candidate promoted)
        {
            promoted = default;
            PlacementPose pose = candidate.Pose;
            if (!PlacementValidator.ValidateExpensive(
                    request,
                    pose.Tile,
                    pose.Position,
                    pose.Rotation,
                    pose.InteractionPoint,
                    entrances,
                    out float exactPath,
                    out PlacementValidationResult expensiveValidation,
                    scratch,
                    out PlacementValidator.DoorwayApproachResult approach,
                    out PlayerRouteResult route))
            {
                rejectSummary.Record(pose.Source, candidate.FallbackTier, expensiveValidation.PrimaryFailureName());
                if (DetailedRejectLogging)
                    LogDetailedReject(
                        $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{pose.TileName}' source={pose.Source} tier={candidate.FallbackTier} stage=expensive reasons={InteriorProbeExporter.FormatReasons(expensiveValidation.Reasons)}");
                return false;
            }

            float finalScore = candidate.Score - pose.EntrancePathDistance + exactPath;
            var finalPose = new PlacementPose(
                pose.Position,
                pose.Rotation,
                pose.WallNormal,
                pose.InteractionPoint,
                pose.Tile,
                pose.Source,
                finalScore,
                exactPath,
                pose.Forward);
            promoted = new Candidate(finalPose, finalScore, candidate.FallbackTier, candidate.Validation,
                candidate.WallCollider, expensiveValidation, UsesMainframeLadder(request) ? approach : default, route);
            return true;
        }

        private static IReadOnlyList<string> MergeReasons(IReadOnlyList<string> cheapReasons, IReadOnlyList<string> expensiveReasons)
        {
            var merged = new List<string>(
                (cheapReasons != null ? cheapReasons.Count : 0) +
                (expensiveReasons != null ? expensiveReasons.Count : 0));
            if (cheapReasons != null)
                merged.AddRange(cheapReasons);
            if (expensiveReasons != null)
                merged.AddRange(expensiveReasons);
            return merged;
        }

        private static float ScoreCandidate(
            InteriorPlacementRequest request,
            Tile tile,
            bool hasReviewHint,
            InteriorPlacementReviewHint reviewHint,
            bool importantRoomMismatch,
            Vector3 position,
            Quaternion rotation,
            float path,
            string source,
            bool strict)
        {
            float area = InteriorAnchorService.GetTileArea(tile);
            float depth = InteriorAnchorService.GetTileDepth(tile);
            int doorways = tile.UsedDoorways != null ? tile.UsedDoorways.Count : 0;
            bool sideRoom = tile.Placement != null && !tile.Placement.IsOnMainPath;
            float score = path + depth * DepthScoreWeight + (sideRoom ? 95f : 0f) - doorways * DoorwayScorePenalty;

            // The strict tier already removed non-room tiles for roles that disallow hallways;
            // this demotes what remains. A hallway-disallowing role in the relaxed tier pays
            // NonRoomRelaxedScorePenalty, more than any depth or path advantage can recover, so a
            // corridor only wins when no room validates at all. Hallway-allowing roles (alarms,
            // cameras) keep the mild HallwayLikeScorePenalty nudge toward rooms. A floor-judged
            // free-standing request takes no room term: a tile its open floor admitted competes on
            // the same score as a named room.
            if (FreeStandingTileRules.AppliesNonRoomScoreTerm(JudgesByFloor(request))
                && !TileRoomClassifierRuntime.IsRoom(tile, strictShape: false))
                score -= request.DisallowHallway ? NonRoomRelaxedScorePenalty : HallwayLikeScorePenalty;

            switch (request.Role)
            {
                case InteriorPlacementRole.MainframeStandingBackToWall:
                    score += SmallerSideRoomScore(area) + (sideRoom ? 125f : -40f);
                    break;
                case InteriorPlacementRole.LargeFloorFixtureBackToWall:
                    score += SmallerSideRoomScore(area) * 0.7f + (sideRoom ? 210f : -90f) + depth * 85f;
                    break;
                case InteriorPlacementRole.AlarmWallMounted:
                    score += 60f + Mathf.Min(area, 160f) * 0.18f;
                    break;
                case InteriorPlacementRole.VaultWallOrFloorSafe:
                    score += SmallerSideRoomScore(area) * 0.55f - request.VariantIndex * 1.5f;
                    break;
                case InteriorPlacementRole.SupportCoverageCamera:
                    if (request.PreferredTarget.HasValue)
                        score -= Vector3.Distance(position, request.PreferredTarget.Value) * 0.8f;
                    break;
            }

            if (source == "raycast-wall") score += 90f;
            if (!strict) score -= 140f;
            if (request.PreferredTile != null && ReferenceEquals(tile, request.PreferredTile)) score += 180f;
            if (UsesImportantRoomHints(request) && hasReviewHint)
                score += ReviewHintScore(request, reviewHint);
            if (importantRoomMismatch)
                score -= ImportantRoomMismatchRelaxedPenalty;
            return score;
        }

        private static bool HasReviewedImportantRooms(Dungeon dungeon, InteriorPlacementRequest request)
        {
            if (dungeon?.AllTiles == null || !UsesImportantRoomHints(request)) return false;

            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null || InteriorAnchorService.IsTileExcludedFromPlacement(tile)) continue;
                if (!InteriorPlacementReviewHints.TryGet(tile, out InteriorPlacementReviewHint hint)) continue;
                if (IsAppropriateImportantRoomHint(request, hint)) return true;
            }
            return false;
        }

        private static void RecordMainframeReject(InteriorPlacementRequest request, Tile tile, string source,
            string tier, string reason, RejectSummary rejectSummary)
        {
            if (!UsesMainframeLadder(request) || !MainframePlacementPolicy.IsMainframeTier(tier)) return;
            rejectSummary.Record(source, tier, reason);
            if (DetailedRejectLogging)
                LogDetailedReject($"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source={source} tier={tier} reasons={reason}");
        }

        private static void LogMainframeSafety(InteriorPlacementRequest request, Candidate best, RejectSummary rejects)
        {
            if (!UsesMainframeLadder(request)) return;
            Tile tile = best.Pose.Tile;
            Collider wall = best.WallCollider;
            Doorway doorway = best.Approach.Doorway;
            Vector3 doorwayStart = default;
            float inwardDot = 0f;
            if (doorway != null)
            {
                Vector3 inward = -doorway.transform.forward;
                inward.y = 0f;
                inward.Normalize();
                doorwayStart = doorway.transform.position + inward * PlacementValidator.DoorwayApproachInwardMeters;
                if (tile != null)
                {
                    Vector3 towardCenter = tile.Bounds.center - doorway.transform.position;
                    towardCenter.y = 0f;
                    inwardDot = Vector3.Dot(inward, towardCenter.normalized);
                }
            }
            string evidence = $"tile='{best.Pose.TileName}' usedDoorways={(tile != null && tile.UsedDoorways != null ? tile.UsedDoorways.Count : 0)} wall='{(wall != null ? wall.name : "none")}' wallBounds={(wall != null ? wall.bounds : default)} doorway='{(doorway != null ? doorway.name : "none")}' pathStatus={best.Approach.Status} pathLength={best.Approach.Length:0.00} straightLineDistance={best.Approach.StraightLineDistance:0.00} pathCorners={best.Approach.CornerCount} tier={best.FallbackTier} " +
                $"inwardDot={inwardDot:0.000} doorwayInward={PlacementValidator.DoorwayApproachInwardMeters:0.00} doorwaySampleRadius={PlacementValidator.DoorwayApproachSampleRadiusMeters:0.00} doorwayStart=({doorwayStart.x:0.000},{doorwayStart.y:0.000},{doorwayStart.z:0.000}) " +
                $"pathStart=({best.Approach.StartOnNavMesh.x:0.000},{best.Approach.StartOnNavMesh.y:0.000},{best.Approach.StartOnNavMesh.z:0.000}) pathTarget=({best.Approach.TargetOnNavMesh.x:0.000},{best.Approach.TargetOnNavMesh.y:0.000},{best.Approach.TargetOnNavMesh.z:0.000}) " +
                best.Route.Describe();
            if (MainframePlacementPolicy.IsUnsafeTier(best.FallbackTier))
                CoreDiagnostics.Log?.LogWarning($"[Y4NGZ.InteriorPlacement] PLAN_UNSAFE {evidence} safety=unverified {rejects.Format()}");
            else
                CoreDiagnostics.Log?.LogInfo($"[Y4NGZ.InteriorPlacement] PLAN_SAFE {evidence}");
        }

        private static void LogPlanOk(
            InteriorPlacementRequest request,
            InteriorPlacementProfile profile,
            Candidate best,
            IReadOnlyList<string> reasons)
        {
            CoreDiagnostics.Log?.LogInfo(
                $"[Y4NGZ.InteriorPlacement] PLAN_OK profile='{profile.ProfileKey}' role={request.Role} tile='{best.Pose.TileName}' source={best.Pose.Source} tier={best.FallbackTier} score={best.Pose.Score:0.0} pos=({best.Pose.Position.x:0.00},{best.Pose.Position.y:0.00},{best.Pose.Position.z:0.00}) yaw={best.Pose.Rotation.eulerAngles.y:0.0} reasons={InteriorProbeExporter.FormatReasons(reasons)}");
        }

        private static void LogPlanFail(InteriorPlacementRequest request, InteriorPlacementProfile profile, RejectSummary rejectSummary)
        {
            // A player-route request that lost candidates to the route names that rule.
            string reason = request.RequirePlayerRoute && rejectSummary.Has("no-player-route")
                ? "no-player-route"
                : "no-valid-candidates";
            CoreDiagnostics.Log?.LogWarning(
                $"[Y4NGZ.InteriorPlacement] PLAN_FAIL role={request.Role} profile='{profile.ProfileKey}' reason={reason} {rejectSummary.Format()}");
        }

        private static bool UsesImportantRoomHints(InteriorPlacementRequest request)
        {
            return request != null &&
                   (request.PreferImportantRoom ||
                    request.RequireImportantRoomWhenReviewed ||
                    request.Role == InteriorPlacementRole.MainframeStandingBackToWall ||
                    request.Role == InteriorPlacementRole.VaultWallOrFloorSafe);
        }

        private static bool IsAppropriateImportantRoomHint(InteriorPlacementRequest request, InteriorPlacementReviewHint hint)
        {
            if (HasRoleSpecificReject(request, hint)) return false;
            switch (request.Role)
            {
                case InteriorPlacementRole.MainframeStandingBackToWall:
                    return hint.MainframeCandidate || hint.ImportantRoom;
                case InteriorPlacementRole.VaultWallOrFloorSafe:
                    return hint.CompanyStashCandidate || hint.ImportantRoom;
                default:
                    return (request.PreferImportantRoom || request.RequireImportantRoomWhenReviewed) && hint.ImportantRoom;
            }
        }

        private static bool HasObjectiveSafetyReject(InteriorPlacementRequest request, InteriorPlacementReviewHint hint)
        {
            return hint.SkyboxRejectCount > 0 ||
                   hint.FurnitureRejectCount > 0 ||
                   HasRoleSpecificReject(request, hint) ||
                   hint.HardRejectCount >= 2;
        }

        private static bool HasRoleSpecificReject(InteriorPlacementRequest request, InteriorPlacementReviewHint hint)
        {
            if (request == null) return false;
            switch (request.Role)
            {
                case InteriorPlacementRole.MainframeStandingBackToWall:
                    return hint.MainframeRejectCount > 0;
                case InteriorPlacementRole.VaultWallOrFloorSafe:
                    return hint.CompanyStashRejectCount > 0;
                default:
                    return false;
            }
        }

        private static float ReviewHintScore(InteriorPlacementRequest request, InteriorPlacementReviewHint hint)
        {
            float score = 0f;
            if (IsAppropriateImportantRoomHint(request, hint)) score += 220f;
            else if (hint.ImportantRoom) score += 120f;

            score += Mathf.Clamp(hint.ObjectiveScore, -100f, 160f);
            score += Mathf.Clamp(hint.PositiveCount, 0, 8) * 18f;
            score -= Mathf.Clamp(hint.HardRejectCount, 0, 4) * 55f;
            score -= Mathf.Clamp(hint.SkyboxRejectCount + hint.FurnitureRejectCount, 0, 4) * 75f;
            if (request != null)
            {
                switch (request.Role)
                {
                    case InteriorPlacementRole.MainframeStandingBackToWall:
                        score -= Mathf.Clamp(hint.MainframeRejectCount, 0, 4) * 140f;
                        break;
                    case InteriorPlacementRole.VaultWallOrFloorSafe:
                        score -= Mathf.Clamp(hint.CompanyStashRejectCount, 0, 4) * 140f;
                        break;
                }
            }
            return Mathf.Clamp(score, -260f, 480f);
        }

        private static bool IsExcludedTile(InteriorPlacementRequest request, Tile tile)
        {
            if (request == null || tile == null) return false;
            if (InteriorAnchorService.IsTileExcludedFromPlacement(tile)) return true;
            if (request.ExcludedTile != null && ReferenceEquals(tile, request.ExcludedTile))
                return true;

            IReadOnlyCollection<Tile> excludedTiles = request.ExcludedTiles;
            if (excludedTiles == null || excludedTiles.Count == 0) return false;
            foreach (Tile excluded in excludedTiles)
            {
                if (excluded != null && ReferenceEquals(tile, excluded))
                    return true;
            }
            return false;
        }

        private static float SmallerSideRoomScore(float area)
        {
            const float ideal = 85f;
            return 70f - Mathf.Abs(area - ideal) * 0.45f;
        }

        private static Vector3 ResolveBoundsWallPose(Tile tile, Vector3 direction, float floorY, InteriorPlacementRequest request, out Vector3 normal)
        {
            Bounds bounds = tile.Bounds;
            Vector3 dir = direction;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            dir.Normalize();

            Vector3 center = bounds.center;
            float inset = 0.65f;
            if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.z))
            {
                float side = Mathf.Sign(dir.x);
                float z = Mathf.Clamp(center.z + dir.z * bounds.extents.z * 0.42f, bounds.min.z + inset, bounds.max.z - inset);
                Vector3 position = new Vector3(center.x + side * Mathf.Max(0.25f, bounds.extents.x - inset), floorY, z);
                normal = new Vector3(-side, 0f, 0f);
                if (IsWallMountedRole(request.Role)) position.y += Mathf.Max(0f, request.Footprint.BottomOffset);
                return position;
            }
            else
            {
                float side = Mathf.Sign(dir.z);
                float x = Mathf.Clamp(center.x + dir.x * bounds.extents.x * 0.42f, bounds.min.x + inset, bounds.max.x - inset);
                Vector3 position = new Vector3(x, floorY, center.z + side * Mathf.Max(0.25f, bounds.extents.z - inset));
                normal = new Vector3(0f, 0f, -side);
                if (IsWallMountedRole(request.Role)) position.y += Mathf.Max(0f, request.Footprint.BottomOffset);
                return position;
            }
        }

        private static Vector3[] WallDirections(Tile tile, int variant)
        {
            Vector3 forward = tile != null && tile.transform != null ? tile.transform.forward : Vector3.forward;
            Vector3 right = tile != null && tile.transform != null ? tile.transform.right : Vector3.right;
            Vector3[] dirs =
            {
                forward,
                right,
                -forward,
                -right,
                (forward + right),
                (forward - right),
                (-forward + right),
                (-forward - right),
            };
            int shift = ((variant % dirs.Length) + dirs.Length) % dirs.Length;
            if (shift == 0) return dirs;
            var shifted = new Vector3[dirs.Length];
            for (int i = 0; i < dirs.Length; i++)
                shifted[i] = dirs[(i + shift) % dirs.Length];
            return shifted;
        }

        /// <summary>
        /// Minimum tile area a role needs before its tiles are worth scanning. Internal because
        /// direct-search placers (e.g. the Blacksite container) share the same per-role floor
        /// without going through the Engine A request path.
        /// </summary>
        internal static float MinAreaForRole(InteriorPlacementRole role, bool strict)
        {
            switch (role)
            {
                case InteriorPlacementRole.MainframeStandingBackToWall: return strict ? 50f : 30f;
                case InteriorPlacementRole.LargeFloorFixtureBackToWall: return strict ? 58f : 36f;
                case InteriorPlacementRole.AlarmWallMounted: return strict ? 30f : 18f;
                case InteriorPlacementRole.VaultWallOrFloorSafe: return strict ? 34f : 18f;
                case InteriorPlacementRole.BreachRoomProp: return strict ? 44f : 24f;
                // A prop with a clear ring round it needs a room, not a closet, in either tier.
                case InteriorPlacementRole.FreeStandingFloorProp: return 30f;
                default: return strict ? 20f : 12f;
            }
        }

        /// <summary>
        /// The request's own tile-area floor when it sets one
        /// (<see cref="InteriorPlacementRequest.MinTileAreaSquareMeters"/> above zero, both tiers),
        /// otherwise the role's per-tier default.
        /// </summary>
        private static float MinAreaForRequest(InteriorPlacementRequest request, bool strict)
        {
            return request.MinTileAreaSquareMeters > 0f
                ? request.MinTileAreaSquareMeters
                : MinAreaForRole(request.Role, strict);
        }

        private static float MountHeightForRole(InteriorPlacementRole role)
        {
            switch (role)
            {
                case InteriorPlacementRole.AlarmWallMounted: return 1.25f;
                case InteriorPlacementRole.GenericWallFixture: return 1.35f;
                case InteriorPlacementRole.SupportCoverageCamera: return 2.2f;
                default: return 1.0f;
            }
        }

        private static bool IsWallMountedRole(InteriorPlacementRole role)
        {
            return role == InteriorPlacementRole.AlarmWallMounted ||
                   role == InteriorPlacementRole.GenericWallFixture;
        }


        private static int ResolveCollisionMask()
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor != null) return sor.collidersAndRoomMaskAndDefault;
            int room = LayerMask.NameToLayer("Room");
            return room >= 0 ? (1 << room) : ~0;
        }

        // Call sites guard on this before building the message: the
        // interpolated reject string used to be allocated even with detailed
        // logging off, once per rejected candidate.
        private static bool DetailedRejectLogging => CoreDiagnostics.DetailedPlacementRejectLogging;

        private static void LogDetailedReject(string message)
        {
            CoreDiagnostics.Log?.LogDebug(message);
        }

        private static Vector3 ClampToBounds(Bounds bounds, Vector3 position, float inset)
        {
            position.x = Mathf.Clamp(position.x, bounds.min.x + inset, bounds.max.x - inset);
            position.z = Mathf.Clamp(position.z, bounds.min.z + inset, bounds.max.z - inset);
            return position;
        }

        private static int CompareCandidates(Candidate a, Candidate b)
        {
            int c = b.Score.CompareTo(a.Score);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Pose.TileName, b.Pose.TileName);
            if (c != 0) return c;
            return string.CompareOrdinal(a.Pose.Source, b.Pose.Source);
        }

        private readonly struct Candidate
        {
            public readonly PlacementPose Pose;
            public readonly float Score;
            public readonly string FallbackTier;
            // Flags only until something actually logs this candidate — the
            // reason strings are materialized in LogPlanOk, not per candidate.
            public readonly PlacementValidationResult Validation;
            public readonly PlacementValidationResult ExpensiveValidation;
            public readonly Collider WallCollider;
            public readonly PlacementValidator.DoorwayApproachResult Approach;
            public readonly PlayerRouteResult Route;

            public Candidate(
                PlacementPose pose,
                float score,
                string fallbackTier,
                PlacementValidationResult validation,
                Collider wallCollider,
                PlacementValidationResult expensiveValidation = default,
                PlacementValidator.DoorwayApproachResult approach = default,
                PlayerRouteResult route = default)
            {
                Pose = pose;
                Score = score;
                FallbackTier = fallbackTier;
                Validation = validation;
                ExpensiveValidation = expensiveValidation;
                WallCollider = wallCollider;
                Approach = approach;
                Route = route;
            }
        }

        private sealed class RejectSummary
        {
            private readonly Dictionary<string, int> _byReason = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly Dictionary<string, int> _bySource = new Dictionary<string, int>(StringComparer.Ordinal);

            public int TotalRejects { get; private set; }

            public void Record(string source, string tier, string reason)
            {
                TotalRejects++;
                Increment(_bySource, $"{source}/{tier}");
                Increment(_byReason, NormalizeReason(reason));
            }

            public string Format()
            {
                if (TotalRejects <= 0)
                    return "rejects=0";

                return $"rejects={TotalRejects} topReasons={FormatTop(_byReason)} topSources={FormatTop(_bySource)}";
            }

            public bool Has(string reason) => _byReason.ContainsKey(reason);

            private static string NormalizeReason(string reason)
            {
                if (string.IsNullOrWhiteSpace(reason))
                    return "unknown";

                reason = reason.Trim();
                int space = reason.IndexOf(' ');
                return space > 0 ? reason.Substring(0, space) : reason;
            }

            private static void Increment(Dictionary<string, int> values, string key)
            {
                key = string.IsNullOrWhiteSpace(key) ? "unknown" : key.Trim();
                values.TryGetValue(key, out int count);
                values[key] = count + 1;
            }

            private static string FormatTop(Dictionary<string, int> values)
            {
                if (values.Count == 0)
                    return "none";

                var entries = new List<KeyValuePair<string, int>>(values);
                entries.Sort((a, b) =>
                {
                    int count = b.Value.CompareTo(a.Value);
                    return count != 0 ? count : string.CompareOrdinal(a.Key, b.Key);
                });

                var builder = new StringBuilder();
                int limit = Mathf.Min(5, entries.Count);
                for (int i = 0; i < limit; i++)
                {
                    if (i > 0)
                        builder.Append(",");
                    builder.Append(entries[i].Key);
                    builder.Append("=");
                    builder.Append(entries[i].Value);
                }
                return builder.ToString();
            }
        }
    }
}
