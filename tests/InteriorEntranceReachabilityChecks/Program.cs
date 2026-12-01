using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Interior;
using static Checks;

namespace InteriorEntranceReachabilityChecks
{
    internal static class Program
    {
        // The 288 Berunah / AquaticDungeonFlow round from #565: the interior sits at y ~ -219
        // while the anchors that were pathed from sat at surface level.
        private const float CaveBandMinY = -226f;
        private const float CaveBandMaxY = -206f;
        private const float Tolerance = InteriorEntranceAnchorPolicy.ElevationBandToleranceMeters;

        // Round 4 of the 2026-09-20 Blacksite playtest, vanilla mineshaft (Level3Flow): the
        // interior entrance and the elevator top landing sit at y = -182.18 (UAT 74825), the
        // mainframe was planned at y = -232.99 (PLAN_OK 70813), and the two Company Stashes of
        // the same round landed at y = -239.9 (71116, 71128) on the deep storey the cave exit
        // tiles sit on.
        private const float MineshaftEntranceAnchorY = -182.18f;
        private const float MineshaftMainframeFloorY = -232.99f;
        private const float MineshaftDeepExitAnchorY = -239.90f;

        private const InteriorEntranceAnchorPolicy.ReachabilityOrigins EntrancesAndLift =
            InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesAndLift;
        private const InteriorEntranceAnchorPolicy.ReachabilityOrigins EntrancesOnly =
            InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesOnly;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("surface anchor over a deep interior is rejected", SurfaceAnchorOverDeepInteriorRejected);
            Run("world-origin fallback anchor is rejected", WorldOriginFallbackRejected);
            Run("interior-side anchor inside the band is accepted", InteriorAnchorAccepted);
            Run("anchor just outside the band within tolerance is accepted", AnchorWithinToleranceAccepted);
            Run("anchor off the NavMesh is rejected", AnchorOffNavMeshRejected);
            Run("unresolved band accepts every elevation", UnresolvedBandAcceptsEverything);
            Run("elevation band spans every tile", ElevationBandSpansEveryTile);
            Run("a candidate below the entrance band must prove its route", CandidateBelowEntranceBandNeedsProof);
            Run("a candidate inside the entrance band is admitted", CandidateInsideEntranceBandAdmitted);
            Run("empty tile list yields no band", EmptyTileListYieldsNoBand);
            Run("every tile unreachable fails open", EveryTileUnreachableFailsOpen);
            Run("a handful of sealed tiles does not fail open", SealedTilesDoNotFailOpen);
            Run("one reachable tile does not fail open", OneReachableTileDoesNotFailOpen);
            Run("tiny sample does not fail open", TinySampleDoesNotFailOpen);
            Run("no evaluated tiles does not fail open", NoEvaluatedTilesDoesNotFailOpen);
            Run("anchor refresh precedes veto suppression", AnchorRefreshPrecedesSuppression);
            Run("suppression is unreachable without a spent refresh", SuppressionUnreachableWithoutRefresh);
            Run("sealed tiles do not latch the failure that found them", SealedTilesDoNotLatchOnTheFailureThatFoundThem);
            Run("stable anchors suppress only on a second failure", StableAnchorsSuppressOnlyOnASecondFailure);
            Run("an unvalidated refresh is itself the failed refresh", UnvalidatedRefreshIsItselfTheFailedRefresh);
            Run("a healthy tally never pays for a refresh", HealthyTallyNeverRefreshes);
            Run("a suppressed round asks for nothing further", SuppressedRoundAsksForNothing);
            Run("a healthy scan triggers no recovery", HealthyScanTriggersNoRecovery);
            Run("only a validated, changed anchor set earns a re-scan", OnlyValidatedChangedAnchorsEarnRescan);
            Run("a reachable tile restores the veto", ReachableTileRestoresVeto);
            Run("nothing observed does not restore the veto", NothingObservedDoesNotRestoreVeto);
            Run("navmesh snap adoption stays sub-metre", SnapAdoptionStaysSubMetre);
            Run("an entrance anchor 0.5 m inside the XZ faces is held, 0.4 m is not", EntranceAnchorXZInsetBoundary);
            Run("an entrance anchor 0.5 m past the vertical faces is held, 0.6 m is not", EntranceAnchorVerticalBoundary);
            Run("the live StartRoom entrance anchor is held by its tile", LiveStartRoomHoldsEntranceAnchor);
            Run("calist validated recompute empty keeps provisional fail-open", CalistValidatedRecomputeEmptyKeepsProvisionalFailOpen);
            Run("validated anchors that reach a tile restore the veto", ValidatedReachRestoresVeto);
            Run("a validated sample below the fail-open minimum restores the veto", ValidatedTinySampleRestoresVeto);
            Run("an unsuppressed round with nothing reachable takes the validated verdicts", UnsuppressedNothingToKeepTakesValidated);
            Run("provisional reachable verdicts outlive validated anchors that reach nothing", ProvisionalReachOutlivesEmptyValidated);
            Run("suppressed round with a provisional positive keeps the latch after an empty validated recompute", SuppressedProvisionalPositiveKeepsLatchAfterEmptyValidated);
            Run("a tile only the lift landing reaches is reachable", LiftOnlyTileIsReachable);
            Run("a lift-only tile keeps its entrance distance", LiftOnlyTileKeepsEntranceDistance);
            Run("a caller's own entrance list stays entrance-only", OwnEntranceListStaysEntranceOnly);
            Run("no elevator gives today's verdicts", NoElevatorGivesTodaysVerdicts);
            Run("a lift no entrance reaches the top of gives no origin", LiftTopUnreachedGivesNoOrigin);
            Run("a bottom landing that fails anchor validation gives no origin", LiftBottomRejectedGivesNoOrigin);
            Run("a landing that reaches no other tile gives no origin", LiftIslandGivesNoOrigin);
            Run("lift-only tiles give the base recovery, latch and promotion decisions", LiftOnlyTilesGiveBaseDecisions);
            Run("one entrance positive gives the base decisions beside lift-only tiles", EntrancePositiveGivesBaseDecisionsBesideLiftOnlyTiles);
            Run("a lift point gone after acceptance on the same controller re-decides the origin", LiftPointGoneRedecidesOrigin);
            Run("a lift point that appears after refusal on the same controller re-decides the origin", LiftPointAppearsRedecidesOrigin);
            Run("a landing near its tile's edge never counts that tile as another", LandingNearTileEdgeIsOwnTile);
            Run("an entrance-only request refuses a lift-only tile and a normal request admits it", EntranceOnlyRequestRefusesLiftOnlyTile);
            Run("a player-route request proves its walk in band and off band", PlayerRouteIgnoresEntranceBand);
            Run("suppressed or unvalidated anchors give a player route no origin", PlayerRouteNeedsValidatedUnsuppressedAnchors);
            Run("only an accepted lift whose top a player walks to starts a player route", PlayerRouteLiftNeedsWalkedTop);

            if (_failed == 0)
            {
                Console.WriteLine($"Interior entrance reachability checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Interior entrance reachability checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void SurfaceAnchorOverDeepInteriorRejected()
        {
            EntranceAnchorVerdict verdict = Evaluate(0f, hasNavMeshNearby: true);
            Assert(!verdict.Accepted, "A surface-level anchor over a -219 m interior must be rejected.");
            Assert(verdict.OffElevationBand, "The rejection must be attributed to the elevation band.");
            Assert(!verdict.OffNavMesh, "A sampled anchor must not also be reported as off-NavMesh.");
        }

        private static void WorldOriginFallbackRejected()
        {
            // FindMainEntrancePosition returning an unpositioned transform reads as world origin.
            Assert(!Evaluate(0f, hasNavMeshNearby: false).Accepted, "The origin fallback must be rejected.");
        }

        private static void InteriorAnchorAccepted()
        {
            Assert(Evaluate(-219.4f, hasNavMeshNearby: true).Accepted, "An interior-side anchor must be accepted.");
        }

        private static void AnchorWithinToleranceAccepted()
        {
            Assert(Evaluate(CaveBandMaxY + Tolerance - 1f, hasNavMeshNearby: true).Accepted,
                "An anchor inside the band tolerance must be accepted.");
            Assert(!Evaluate(CaveBandMaxY + Tolerance + 1f, hasNavMeshNearby: true).Accepted,
                "An anchor beyond the band tolerance must be rejected.");
            Assert(Evaluate(CaveBandMinY - Tolerance + 1f, hasNavMeshNearby: true).Accepted,
                "An anchor below the band but inside the tolerance must be accepted.");
        }

        private static void AnchorOffNavMeshRejected()
        {
            EntranceAnchorVerdict verdict = Evaluate(-219.4f, hasNavMeshNearby: false);
            Assert(!verdict.Accepted, "An anchor that cannot snap to the NavMesh must be rejected.");
            Assert(verdict.OffNavMesh, "The rejection must be attributed to the NavMesh miss.");
            Assert(!verdict.OffElevationBand, "An in-band anchor must not be blamed on the band.");
        }

        private static void UnresolvedBandAcceptsEverything()
        {
            Assert(InteriorEntranceAnchorPolicy.IsWithinElevationBand(0f, 1f, 0f, Tolerance),
                "An unresolved band must not veto anchors on evidence that does not exist.");
            Assert(InteriorEntranceAnchorPolicy.Evaluate(0f, true, 1f, 0f, Tolerance).Accepted,
                "With no band measured the NavMesh sample alone decides.");
        }

        private static void ElevationBandSpansEveryTile()
        {
            var minima = new List<float> { -220f, -226f, -211f };
            var maxima = new List<float> { -214f, -218f, -206f };
            Assert(InteriorEntranceAnchorPolicy.TryBuildElevationBand(minima, maxima, out float min, out float max),
                "A populated tile list must yield a band.");
            Assert(Math.Abs(min - CaveBandMinY) < 0.001f, $"Band minimum should be {CaveBandMinY}, got {min}.");
            Assert(Math.Abs(max - CaveBandMaxY) < 0.001f, $"Band maximum should be {CaveBandMaxY}, got {max}.");
        }

        private static void CandidateBelowEntranceBandNeedsProof()
        {
            AnchorBand(out float min, out float max, MineshaftEntranceAnchorY);
            Assert(!InteriorEntranceAnchorPolicy.IsWithinElevationBand(MineshaftMainframeFloorY, min, max, Tolerance),
                "A candidate floor 50 m under the only entrance anchor must fall outside the band.");
            Assert(!InteriorEntranceAnchorPolicy.IsWithinElevationBand(
                       MineshaftEntranceAnchorY - Tolerance - 0.5f, min, max, Tolerance),
                "The band must stop one tolerance below the lowest anchor.");
        }

        private static void CandidateInsideEntranceBandAdmitted()
        {
            AnchorBand(out float min, out float max, MineshaftEntranceAnchorY);
            Assert(InteriorEntranceAnchorPolicy.IsWithinElevationBand(
                       MineshaftEntranceAnchorY - Tolerance + 0.5f, min, max, Tolerance),
                "A candidate a storey down but inside the tolerance must be admitted with no route proof.");

            // The same dungeon once the deep storey's own exit anchor is in the set: the mainframe
            // floor is then within a tolerance of a door players use, so elevation stops being
            // evidence against it and the candidate costs no extra pathfinding.
            AnchorBand(out min, out max, MineshaftEntranceAnchorY, MineshaftDeepExitAnchorY);
            Assert(InteriorEntranceAnchorPolicy.IsWithinElevationBand(MineshaftMainframeFloorY, min, max, Tolerance),
                "A storey that carries its own facility exit must stay in band.");
        }

        /// <summary>
        /// The band InteriorAnchorService measures a candidate floor against: the elevations of
        /// the validated facility entrance anchors, widened by the shared tolerance at use.
        /// </summary>
        private static void AnchorBand(out float minY, out float maxY, params float[] anchorYs)
        {
            var elevations = new List<float>(anchorYs);
            Assert(InteriorEntranceAnchorPolicy.TryBuildElevationBand(elevations, elevations, out minY, out maxY),
                "Anchor elevations must yield a band.");
        }

        private static void EmptyTileListYieldsNoBand()
        {
            Assert(!InteriorEntranceAnchorPolicy.TryBuildElevationBand(
                       new List<float>(), new List<float>(), out float min, out float max),
                "An empty tile list must not yield a band.");
            Assert(min > max, "The failed band must be the unresolved band.");
            Assert(!InteriorEntranceAnchorPolicy.TryBuildElevationBand(null, null, out _, out _),
                "A null tile list must not yield a band.");
        }

        private static void EveryTileUnreachableFailsOpen()
        {
            // The failing round: 45 tiles, 86 rejects, not one reachable verdict.
            Assert(ShouldFailOpen(45, 0), "A dungeon with no reachable tile at all must fail open.");
        }

        private static void SealedTilesDoNotFailOpen()
        {
            // The healthy round in the same session: two legitimately sealed tiles, everything
            // else placed. The gate must keep vetoing exactly those two.
            Assert(!ShouldFailOpen(40, 38), "A handful of sealed tiles must not disable the gate.");
        }

        private static void OneReachableTileDoesNotFailOpen()
        {
            Assert(!ShouldFailOpen(45, 1), "One reachable tile is proof the gate is answering real questions.");
        }

        private static void TinySampleDoesNotFailOpen()
        {
            Assert(!ShouldFailOpen(InteriorEntranceAnchorPolicy.MinTilesForFailOpen - 1, 0),
                "A sample below the minimum must not be read as evidence against the gate.");
            Assert(ShouldFailOpen(InteriorEntranceAnchorPolicy.MinTilesForFailOpen, 0),
                "The minimum sample size must itself qualify.");
        }

        private static void NoEvaluatedTilesDoesNotFailOpen()
        {
            Assert(!ShouldFailOpen(0, 0), "No evaluated tiles is no evidence at all.");
        }

        private static void AnchorRefreshPrecedesSuppression()
        {
            // The failing round, first plan failure: nothing has been tried yet.
            Assert(Decide(alreadySuppressed: false, anchorRefreshAttempted: false, 45, 0)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors,
                "The first recovery step must re-resolve the anchors, not disable the gate.");
            // Same round, after the refresh was spent and the re-scan still found nothing.
            Assert(Decide(alreadySuppressed: false, anchorRefreshAttempted: true, 45, 0)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "Once the refresh has been spent, suppression is the remaining step.");
        }

        private static void SuppressionUnreachableWithoutRefresh()
        {
            // A refresh that produces genuinely new anchors buys a re-scan with the gate on, and
            // only the failure after that can disable it.
            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Rescan);
            Assert(ladder.Fail(45, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors,
                "Rung one must be the anchor refresh.");
            Assert(!ladder.Suppressed, "The refresh rung must not disable the gate.");
            Assert(ladder.Fail(45, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "Rung two must be the suppression.");
            Assert(ladder.Suppressed && ladder.RefreshCount == 1,
                "Suppression must follow exactly one distinct refresh.");
            Assert(ladder.Fail(45, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "A suppressed ladder must have no further rungs.");
        }

        private static void SealedTilesDoNotLatchOnTheFailureThatFoundThem()
        {
            // The regression this pins: a large-footprint role whose filters leave three
            // genuinely sealed tiles. The anchors are validated and re-resolve to themselves, so
            // the refresh is a no-op and must NOT hand suppression to the same failure.
            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unchanged);
            Assert(ladder.Fail(3, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "A no-op refresh must not disable the gate on the failure that observed it.");
            Assert(!ladder.Suppressed, "That scan must run vetoed like any other.");
            Assert(ladder.RefreshCount == 1, "The refresh still has to have been attempted.");
        }

        private static void StableAnchorsSuppressOnlyOnASecondFailure()
        {
            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unchanged);
            ladder.Fail(45, 0);
            Assert(!ladder.Suppressed, "One failure on stable validated anchors is not enough.");
            Assert(ladder.Fail(45, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "A second, independent qualifying failure may disable the gate.");
            Assert(ladder.Suppressed, "The second failure must latch.");
        }

        private static void UnvalidatedRefreshIsItselfTheFailedRefresh()
        {
            // The #565 round: no anchor can be validated at all. That refresh ran and failed, so
            // it satisfies the ordering contract on its own.
            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unvalidated);
            Assert(ladder.Fail(45, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "A refresh that cannot validate any anchor must disable the gate.");
            Assert(ladder.Suppressed && ladder.RefreshCount == 1,
                "Suppression must still have been preceded by a real refresh.");
        }

        private static void HealthyTallyNeverRefreshes()
        {
            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unchanged);
            Assert(ladder.Fail(40, 38) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "A working gate must not enter the ladder.");
            Assert(ladder.RefreshCount == 0 && !ladder.Suppressed,
                "A healthy tally must not even pay for a re-resolution.");
        }

        /// <summary>
        /// Mirrors InteriorAnchorService.TryRecoverEntranceReachability's bookkeeping so the
        /// ordering contract — including which outcomes consume the refresh rung — is pinned
        /// here rather than only in the Unity-bound caller.
        /// </summary>
        private sealed class RecoveryLadder
        {
            private readonly InteriorEntranceAnchorPolicy.EntranceRefreshOutcome _outcome;
            private bool _refreshAttempted;

            internal RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome outcome)
            {
                _outcome = outcome;
            }

            internal bool Suppressed { get; private set; }
            internal int RefreshCount { get; private set; }

            /// <summary>The verdict tally the transition leaves behind (what GetEntranceReachabilityTally reads).</summary>
            internal int TilesEvaluated { get; private set; }
            internal int TilesReachable { get; private set; }

            internal InteriorEntranceAnchorPolicy.EntranceRecoveryStep Fail(int tilesEvaluated, int tilesReachable)
            {
                InteriorEntranceAnchorPolicy.EntranceRecoveryStep step =
                    Decide(Suppressed, _refreshAttempted, tilesEvaluated, tilesReachable);
                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None)
                    return step;

                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors)
                {
                    _refreshAttempted = true;
                    RefreshCount++;
                    step = InteriorEntranceAnchorPolicy.DecideStepAfterRefresh(_outcome);
                    if (step != InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto)
                        return step;
                }

                Suppressed = true;
                return InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto;
            }

            internal bool RefreshAttempted => _refreshAttempted;

            /// <summary>
            /// Mirrors the provisional -> validated transition in
            /// InteriorAnchorService.GetInteriorEntrancePositions: only a validated set the policy
            /// accepts ends the latch and frees the refresh rung; a kept provisional state leaves both.
            /// The provisional positives are laid back over the validated verdicts only when the round
            /// was not suppressed (assumed disjoint from the validated reachable tiles, all among the
            /// tiles re-probed); a suppressed round already allows every tile and Reevaluate reads the
            /// tally as current-anchor evidence.
            /// </summary>
            internal InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome ResolveValidatedAnchors(
                int provisionalReachable,
                int validatedEvaluated,
                int validatedReachable)
            {
                bool wasSuppressed = Suppressed;
                InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome outcome =
                    DecideRecompute(wasSuppressed, provisionalReachable, validatedEvaluated, validatedReachable);
                TilesEvaluated = validatedEvaluated;
                TilesReachable = validatedReachable;
                if (outcome == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated)
                {
                    if (wasSuppressed)
                    {
                        Suppressed = false;
                        _refreshAttempted = false;
                    }

                    return outcome;
                }

                if (!wasSuppressed)
                    TilesReachable += provisionalReachable;

                return outcome;
            }

            /// <summary>Mirrors InteriorAnchorService.ReevaluateReachabilitySuppression.</summary>
            internal void Reevaluate(int tilesEvaluated, int tilesReachable)
            {
                if (!Suppressed || !InteriorEntranceAnchorPolicy.ShouldRestoreVeto(tilesEvaluated, tilesReachable))
                    return;

                Suppressed = false;
                _refreshAttempted = false;
            }

            /// <summary>
            /// Mirrors InteriorAnchorService.IsTileReachableFromEntrance for a tile whose cached
            /// verdict is <paramref name="tileVerdict"/>.
            /// </summary>
            internal bool IsTileReachable(bool tileVerdict)
            {
                return Suppressed || tileVerdict;
            }
        }

        private static void SuppressedRoundAsksForNothing()
        {
            Assert(Decide(alreadySuppressed: true, anchorRefreshAttempted: true, 45, 0)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "An already-suppressed round must not keep re-entering recovery.");
            Assert(Decide(alreadySuppressed: true, anchorRefreshAttempted: false, 45, 0)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "Suppression outranks an unspent refresh; the gate is already off.");
        }

        private static void HealthyScanTriggersNoRecovery()
        {
            // The healthy round: two sealed tiles, everything else reachable. A plan that fails
            // here failed on its own merits and must not touch the gate.
            Assert(Decide(alreadySuppressed: false, anchorRefreshAttempted: false, 40, 38)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "A working gate must never trigger the recovery ladder.");
            Assert(Decide(alreadySuppressed: false, anchorRefreshAttempted: false, 45, 1)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "One reachable tile is enough to leave the gate alone.");
        }

        private static void OnlyValidatedChangedAnchorsEarnRescan()
        {
            Assert(Classify(validated: true, differs: true) == InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Rescan,
                "A validated, changed anchor set must earn its re-scan.");
            Assert(Classify(validated: true, differs: false) == InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unchanged,
                "An identical set would reproduce every verdict it already produced.");
            Assert(Classify(validated: false, differs: true) == InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unvalidated,
                "An unvalidated set is the set that caused the problem.");
            Assert(Classify(validated: false, differs: false) == InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unvalidated,
                "Validation outranks the comparison: an unvalidated set is unusable either way.");

            Assert(InteriorEntranceAnchorPolicy.DecideStepAfterRefresh(
                       InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Rescan)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors,
                "New anchors must buy a re-scan with the gate on.");
            Assert(InteriorEntranceAnchorPolicy.DecideStepAfterRefresh(
                       InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unvalidated)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "A refresh that validated nothing is the failed refresh suppression requires.");
            Assert(InteriorEntranceAnchorPolicy.DecideStepAfterRefresh(
                       InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unchanged)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "Stable validated anchors must leave the gate on for the scan that failed.");
        }

        private static InteriorEntranceAnchorPolicy.EntranceRefreshOutcome Classify(bool validated, bool differs)
        {
            return InteriorEntranceAnchorPolicy.ClassifyRefresh(validated, differs);
        }

        private static void ReachableTileRestoresVeto()
        {
            Assert(InteriorEntranceAnchorPolicy.ShouldRestoreVeto(45, 1),
                "A single reachable tile must retire the round-wide latch.");
            Assert(InteriorEntranceAnchorPolicy.ShouldRestoreVeto(40, 38),
                "A healthy tally must retire the latch.");
        }

        private static void NothingObservedDoesNotRestoreVeto()
        {
            Assert(!InteriorEntranceAnchorPolicy.ShouldRestoreVeto(45, 0),
                "Still-unreachable verdicts must not restore the veto.");
            Assert(!InteriorEntranceAnchorPolicy.ShouldRestoreVeto(0, 0),
                "A cleared verdict cache is no evidence either way.");
        }

        private static void CalistValidatedRecomputeEmptyKeepsProvisionalFailOpen()
        {
            // #1741 X2, Calist (FracturedComplexFlow, y ~ -501): the first scan ran before the
            // inside entrance teleports existed, pathed 26 tiles from the surface main entrance and
            // reached none, and the refresh validated nothing, so the round failed open. Half a
            // second later four inside anchors validated and reached none of 29 tiles either; the
            // veto they restored excluded every tile and no drone bay could be placed.
            Assert(DecideRecompute(provisionalSuppressed: true, provisionalReachable: 0, validatedEvaluated: 29, validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "Validated anchors that reach nothing must not end the fail-open.");

            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unvalidated);
            Assert(ladder.Fail(26, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "The provisional round must fail open, as it did.");
            Assert(ladder.ResolveValidatedAnchors(provisionalReachable: 0, validatedEvaluated: 29, validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "The transition must keep the provisional state.");
            Assert(ladder.Suppressed && ladder.RefreshAttempted,
                "The latch and the spent refresh rung must survive the transition.");
            Assert(ladder.IsTileReachable(tileVerdict: false),
                "An ordinary tile the validated anchors could not path to must stay placeable, not vetoed.");
            Assert(ladder.Fail(29, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "The kept fail-open must not re-enter the recovery ladder.");

            ladder.Reevaluate(30, 1);
            Assert(!ladder.Suppressed, "A later reachable tile must still end the kept fail-open.");
            Assert(!ladder.IsTileReachable(tileVerdict: false),
                "Once the veto is back, a tile the anchors cannot reach is vetoed again.");
        }

        private static void ValidatedReachRestoresVeto()
        {
            Assert(DecideRecompute(provisionalSuppressed: true, provisionalReachable: 0, validatedEvaluated: 1, validatedReachable: 1)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated,
                "One tile reached from the validated anchors is the evidence that ends the fail-open.");

            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unvalidated);
            ladder.Fail(26, 0);
            Assert(ladder.ResolveValidatedAnchors(provisionalReachable: 0, validatedEvaluated: 1, validatedReachable: 1)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated,
                "The transition must accept validated anchors that reach a tile.");
            Assert(!ladder.Suppressed && !ladder.RefreshAttempted,
                "An accepted validated set must end the latch and free the refresh rung.");
            Assert(!ladder.IsTileReachable(tileVerdict: false),
                "With the veto back, a tile the validated anchors cannot reach is vetoed.");
        }

        private static void ValidatedTinySampleRestoresVeto()
        {
            Assert(DecideRecompute(
                       provisionalSuppressed: true,
                       provisionalReachable: 0,
                       validatedEvaluated: InteriorEntranceAnchorPolicy.MinTilesForFailOpen - 1,
                       validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated,
                "A sample below the fail-open minimum must not count against the validated anchors.");
            Assert(DecideRecompute(
                       provisionalSuppressed: true,
                       provisionalReachable: 0,
                       validatedEvaluated: InteriorEntranceAnchorPolicy.MinTilesForFailOpen,
                       validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "The minimum sample itself must count against them.");
        }

        private static void UnsuppressedNothingToKeepTakesValidated()
        {
            Assert(DecideRecompute(provisionalSuppressed: false, provisionalReachable: 0, validatedEvaluated: 0, validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated,
                "With no latch and no reachable verdict the transition is the plain swap.");
            Assert(DecideRecompute(provisionalSuppressed: false, provisionalReachable: 0, validatedEvaluated: 29, validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated,
                "Nothing provisional to keep means the validated verdicts stand, even all-unreachable.");
        }

        private static void ProvisionalReachOutlivesEmptyValidated()
        {
            Assert(DecideRecompute(provisionalSuppressed: false, provisionalReachable: 2, validatedEvaluated: 5, validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "Reachable provisional verdicts must not be thrown away for validated anchors that reach nothing.");

            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Rescan);
            Assert(ladder.ResolveValidatedAnchors(provisionalReachable: 2, validatedEvaluated: 5, validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "The transition must keep the provisional verdicts.");
            Assert(!ladder.Suppressed, "Keeping provisional verdicts must never latch a round that was not suppressed.");
            Assert(ladder.TilesReachable == 2 && ladder.IsTileReachable(tileVerdict: true),
                "An unsuppressed round keeps the provisional positives, so those tiles stay allowed.");
            Assert(ladder.Fail(ladder.TilesEvaluated, ladder.TilesReachable) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                "The inherited positives must keep the recovery ladder from latching the round.");
            Assert(!ladder.Suppressed, "The inherited positives are not restore evidence; the round was never latched.");
        }

        private static void SuppressedProvisionalPositiveKeepsLatchAfterEmptyValidated()
        {
            // A suppressed round keeps collecting verdicts, so it can hold one provisional positive.
            // Laying that positive back over the validated verdicts would hand
            // ReevaluateReachabilitySuppression a reachable tile the validated probe never found.
            var ladder = new RecoveryLadder(InteriorEntranceAnchorPolicy.EntranceRefreshOutcome.Unvalidated);
            Assert(ladder.Fail(26, 0) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "The provisional round must fail open.");
            Assert(ladder.ResolveValidatedAnchors(provisionalReachable: 1, validatedEvaluated: 29, validatedReachable: 0)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "Validated anchors that reach nothing keep the provisional state.");
            Assert(ladder.Suppressed && ladder.RefreshAttempted,
                "The latch and the spent refresh rung must survive the transition.");
            Assert(ladder.TilesEvaluated == 29 && ladder.TilesReachable == 0,
                "A suppressed round keeps the validated verdicts; the provisional positive must not be restored.");

            ladder.Reevaluate(ladder.TilesEvaluated, ladder.TilesReachable);
            Assert(ladder.Suppressed, "A stale provisional positive must not end the latch the validated probe failed to earn back.");
            Assert(ladder.IsTileReachable(tileVerdict: false),
                "An ordinary tile must stay placeable while the latch stands.");
        }

        private static void SnapAdoptionStaysSubMetre()
        {
            // Entrance-room attribution discriminates at 0.5 m XZ containment and a 4 m centre
            // radius, so a snap anywhere near the 12 m sample radius would re-attribute the
            // entrance to a neighbouring tile in a perfectly healthy round.
            Assert(InteriorEntranceAnchorPolicy.ShouldAdoptNavMeshSnap(0f),
                "A probe that did not move the point must be adopted.");
            Assert(InteriorEntranceAnchorPolicy.ShouldAdoptNavMeshSnap(0.99f),
                "A trivial correction must be adopted.");
            Assert(!InteriorEntranceAnchorPolicy.ShouldAdoptNavMeshSnap(1.01f),
                "A correction past the clamp must be discarded for the raw point.");
            Assert(!InteriorEntranceAnchorPolicy.ShouldAdoptNavMeshSnap(
                       InteriorEntranceAnchorPolicy.NavMeshSampleRadiusMeters),
                "A snap at the full sample radius must never be adopted.");
        }

        // #1271: a 10 x 4 x 10 m tile at the origin; HoldsEntranceAnchor wants the anchor 0.5 m
        // inside every XZ face and allows it 0.5 m past the bottom and top faces.
        private static void EntranceAnchorXZInsetBoundary()
        {
            Assert(HeldByBoxTile(0.5f, 1f, 5f), "An anchor 0.5 m inside the -X face must be held.");
            Assert(!HeldByBoxTile(0.4f, 1f, 5f), "An anchor 0.4 m inside the -X face is on the seam and must not be held.");
            Assert(HeldByBoxTile(9.5f, 1f, 5f), "An anchor 0.5 m inside the +X face must be held.");
            Assert(!HeldByBoxTile(9.6f, 1f, 5f), "An anchor 0.4 m inside the +X face must not be held.");
            Assert(HeldByBoxTile(5f, 1f, 0.5f), "An anchor 0.5 m inside the -Z face must be held.");
            Assert(!HeldByBoxTile(5f, 1f, 0.4f), "An anchor 0.4 m inside the -Z face must not be held.");
            Assert(HeldByBoxTile(5f, 1f, 9.5f), "An anchor 0.5 m inside the +Z face must be held.");
            Assert(!HeldByBoxTile(5f, 1f, 9.6f), "An anchor 0.4 m inside the +Z face must not be held.");
        }

        private static void EntranceAnchorVerticalBoundary()
        {
            Assert(HeldByBoxTile(5f, -0.5f, 5f), "A floor-resolved anchor 0.5 m below min.y must be held.");
            Assert(!HeldByBoxTile(5f, -0.6f, 5f), "An anchor 0.6 m below min.y belongs to the storey below.");
            Assert(HeldByBoxTile(5f, 4.5f, 5f), "An anchor 0.5 m above max.y must be held.");
            Assert(!HeldByBoxTile(5f, 4.6f, 5f), "An anchor 0.6 m above max.y belongs to the storey above.");
        }

        private static void LiveStartRoomHoldsEntranceAnchor()
        {
            // Level1Flow StartRoom(Clone) from the #1271 log: insideMain anchor (5.77, -197.32, -4.15).
            // The tile's last reachability retry sat at x = 7.3 (centre minus half the x extent) and
            // its CCTV lens at x = 13.97, so the x extent is at least 4.45 and min.x at most 5.075:
            // the tightest the log allows puts the anchor 0.695 m inside the -X face. Z and Y spans
            // are chosen to contain the anchor and the retry at z = -6.5.
            Assert(InteriorEntranceAnchorPolicy.HoldsEntranceAnchor(
                       5.77f, -197.32f, -4.15f,
                       5.075f, -197.6f, -9.0f,
                       13.975f, -186.0f, 1.0f),
                "StartRoom holds the entrance anchor, so it is reachable by definition.");
            Assert(!InteriorEntranceAnchorPolicy.HoldsEntranceAnchor(
                       5.77f, 0f, -4.15f,
                       5.075f, -197.6f, -9.0f,
                       13.975f, -186.0f, 1.0f),
                "A surface anchor above the interior is never held by a deep tile.");
        }

        private static void LiftOnlyTileIsReachable()
        {
            ReachabilityVerdict verdict = InteriorEntranceAnchorPolicy.DecideReachability(EntrancesAndLift, false, 61f, true);
            Assert(verdict.Reachable, "A tile no entrance reaches but the lift landing does must be reachable.");
        }

        private static void LiftOnlyTileKeepsEntranceDistance()
        {
            Assert(Math.Abs(InteriorEntranceAnchorPolicy.DecideReachability(EntrancesAndLift, false, 61f, true).Distance - 61f) < 0.001f,
                "A lift-only tile must keep the entrance estimate, never a distance from the landing.");
            Assert(Math.Abs(InteriorEntranceAnchorPolicy.DecideReachability(EntrancesAndLift, false, 61f, false).Distance - 61f) < 0.001f,
                "The distance must be the same with and without a lift path.");
            foreach (bool liftComplete in new[] { true, false })
            {
                ReachabilityVerdict reached = InteriorEntranceAnchorPolicy.DecideReachability(EntrancesAndLift, true, 42f, liftComplete);
                Assert(reached.Reachable, $"A tile an entrance reached must be reachable whatever the lift found (liftComplete={liftComplete}).");
                Assert(Math.Abs(reached.Distance - 42f) < 0.001f,
                    $"A tile an entrance reached must keep its entrance path length (liftComplete={liftComplete}).");
            }
        }

        private static void OwnEntranceListStaysEntranceOnly()
        {
            Assert(!InteriorEntranceAnchorPolicy.ShouldTryLiftOrigin(EntrancesOnly, true, false),
                "An entrance-only answer must never path from the lift landing, usable or not.");
            Assert(!InteriorEntranceAnchorPolicy.DecideReachability(EntrancesOnly, false, 61f, true).Reachable,
                "An entrance-only answer must not count a lift path as reachable.");
        }

        private static void NoElevatorGivesTodaysVerdicts()
        {
            Assert(LiftOrigin(false, true, true, true) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.NoLift,
                "An interior with no lift must give no origin.");
            Assert(!InteriorEntranceAnchorPolicy.ShouldTryLiftOrigin(EntrancesAndLift, false, false),
                "With no usable origin no tile may pay for a lift path.");
            foreach (bool entranceComplete in new[] { true, false })
            {
                ReachabilityVerdict verdict = InteriorEntranceAnchorPolicy.DecideReachability(EntrancesAndLift, entranceComplete, 61f, false);
                Assert(verdict.Reachable == entranceComplete && Math.Abs(verdict.Distance - 61f) < 0.001f,
                    $"With no lift path the verdict must be the entrance verdict alone (entranceComplete={entranceComplete}).");
            }
        }

        private static void LiftTopUnreachedGivesNoOrigin()
        {
            Assert(LiftOrigin(true, true, false, true) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.TopUnreached,
                "A lift whose top point no validated entrance anchor reaches must give no origin.");
        }

        private static void LiftBottomRejectedGivesNoOrigin()
        {
            Assert(LiftOrigin(true, false, true, true) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.BottomRejected,
                "A bottom landing that fails entrance-anchor validation must give no origin.");
        }

        private static void LiftIslandGivesNoOrigin()
        {
            Assert(LiftOrigin(true, true, true, false) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.Island,
                "A landing that reaches no tile other than its own must give no origin.");
            Assert(LiftOrigin(true, true, true, true) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.Accepted,
                "A landing that meets all three conditions must be an origin.");
        }

        private static void LiftOnlyTilesGiveBaseDecisions()
        {
            const int min = InteriorEntranceAnchorPolicy.MinTilesForFailOpen;
            int evaluated = 0;
            int reachable = 0;
            for (int i = 0; i < min; i++)
            {
                Assert(InteriorEntranceAnchorPolicy.DecideReachability(EntrancesAndLift, false, 61f, true).Reachable,
                    "A lift-aware answer must admit a tile only the lift landing reaches.");
                InteriorEntranceAnchorPolicy.AddToReachabilityTally(false, false, ref evaluated, ref reachable);
            }

            Assert(evaluated == min && reachable == 0,
                $"Lift-only tiles must tally as evaluated and unreached, got ({evaluated}, {reachable}).");
            Assert(Decide(alreadySuppressed: false, anchorRefreshAttempted: false, evaluated, reachable)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors,
                "Lift-only tiles must not stop the recovery ladder's anchor refresh.");
            Assert(Decide(alreadySuppressed: false, anchorRefreshAttempted: true, evaluated, reachable)
                   == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto,
                "Lift-only tiles must not stop the fail-open after a spent refresh.");
            Assert(!InteriorEntranceAnchorPolicy.ShouldRestoreVeto(evaluated, reachable),
                "Lift-only tiles must not end the fail-open latch.");
            Assert(DecideRecompute(true, 0, evaluated, reachable)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "Lift-only tiles must not let validated anchors end a latched fail-open.");
            Assert(DecideRecompute(false, 1, evaluated, reachable)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.KeepProvisional,
                "Lift-only tiles must not let validated anchors replace the provisional positives.");
        }

        private static void EntrancePositiveGivesBaseDecisionsBesideLiftOnlyTiles()
        {
            const int min = InteriorEntranceAnchorPolicy.MinTilesForFailOpen;
            int evaluated = 0;
            int reachable = 0;
            InteriorEntranceAnchorPolicy.AddToReachabilityTally(true, true, ref evaluated, ref reachable);
            Assert(evaluated == 0 && reachable == 0, "A tile an entrance anchor stands in must add nothing to the tally.");
            InteriorEntranceAnchorPolicy.AddToReachabilityTally(false, true, ref evaluated, ref reachable);
            for (int i = 1; i < min; i++)
                InteriorEntranceAnchorPolicy.AddToReachabilityTally(false, false, ref evaluated, ref reachable);

            Assert(evaluated == min && reachable == 1,
                $"One entrance positive beside lift-only tiles must tally ({min}, 1), got ({evaluated}, {reachable}).");
            foreach (bool anchorRefreshAttempted in new[] { false, true })
            {
                Assert(Decide(false, anchorRefreshAttempted, evaluated, reachable) == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None,
                    $"One entrance positive must leave the gate alone (anchorRefreshAttempted={anchorRefreshAttempted}).");
            }

            Assert(InteriorEntranceAnchorPolicy.ShouldRestoreVeto(evaluated, reachable),
                "One entrance positive must end the fail-open latch.");
            Assert(DecideRecompute(true, 0, evaluated, reachable)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated,
                "Validated anchors with one entrance positive must end a latched fail-open.");
            Assert(DecideRecompute(false, 1, evaluated, reachable)
                   == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated,
                "Validated anchors with one entrance positive must replace the provisional positives.");
        }

        private static void LiftPointGoneRedecidesOrigin()
        {
            var decided = new LiftOriginInputs(1, 2, 3);
            Assert(LiftOrigin(decided.HasBothPoints, true, true, true) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.Accepted,
                "The lift decided with both points must have been accepted.");
            var current = new LiftOriginInputs(1, 2, 0);
            Assert(InteriorEntranceAnchorPolicy.ShouldRedecideLiftOrigin(decided, current),
                "A bottom point gone from the same controller must re-decide the origin.");
            Assert(LiftOrigin(current.HasBothPoints, true, true, true) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.NoLift,
                "The new decision for a lift without its bottom point must give no origin.");
            Assert(!InteriorEntranceAnchorPolicy.ShouldRedecideLiftOrigin(decided, new LiftOriginInputs(1, 2, 3)),
                "An unchanged lift must not be decided again.");
        }

        private static void LiftPointAppearsRedecidesOrigin()
        {
            var decided = new LiftOriginInputs(1, 2, 0);
            Assert(LiftOrigin(decided.HasBothPoints, true, true, true) == InteriorEntranceAnchorPolicy.LiftOriginOutcome.NoLift,
                "A lift decided without its bottom point must have been refused.");
            var current = new LiftOriginInputs(1, 2, 3);
            Assert(InteriorEntranceAnchorPolicy.ShouldRedecideLiftOrigin(decided, current),
                "A bottom point that appears on the same controller must re-decide the origin.");
            Assert(current.HasBothPoints, "The lift must then have both its points.");
            Assert(InteriorEntranceAnchorPolicy.ShouldRedecideLiftOrigin(current, new LiftOriginInputs(1, 2, 4)),
                "A replaced bottom point must re-decide the origin.");
        }

        // The same 10 x 4 x 10 m tile at the origin as HeldByBoxTile.
        private static void LandingNearTileEdgeIsOwnTile()
        {
            Assert(LiftLandingHeldByBoxTile(0.25f, 1f, 5f),
                "A landing 0.25 m inside the -X face is in its own tile and must never count it as another.");
            Assert(!HeldByBoxTile(0.25f, 1f, 5f),
                "The entrance-anchor inset would let that tile pass as another, which is why the landing has its own rule.");
            Assert(LiftLandingHeldByBoxTile(-0.25f, 1f, 5f),
                "A landing 0.25 m outside the -X face stands on the seam and must count that tile as its own.");
            Assert(!LiftLandingHeldByBoxTile(-2f, 1f, 5f),
                "A landing 2 m outside the -X face is in another tile, which the landing may count as reached.");
        }

        private static void EntranceOnlyRequestRefusesLiftOnlyTile()
        {
            Assert(!InteriorEntranceAnchorPolicy.ShouldTryLiftOrigin(InteriorEntranceAnchorPolicy.OriginsFor(true), true, false),
                "An entrance-only request must never path from the lift landing.");
            Assert(!InteriorEntranceAnchorPolicy.DecideReachability(InteriorEntranceAnchorPolicy.OriginsFor(true), false, 61f, true).Reachable,
                "An entrance-only request must refuse a tile only the lift landing reaches.");
            Assert(InteriorEntranceAnchorPolicy.DecideReachability(InteriorEntranceAnchorPolicy.OriginsFor(false), false, 61f, true).Reachable,
                "A normal request must admit a tile only the lift landing reaches.");
            Assert(InteriorEntranceAnchorPolicy.DecideReachability(InteriorEntranceAnchorPolicy.OriginsFor(true), true, 42f, false).Reachable,
                "An entrance-only request must admit a tile an entrance reaches.");
            foreach (bool entranceReachabilityOnly in new[] { true, false })
            {
                Assert(!InteriorEntranceAnchorPolicy.DecideReachability(
                           InteriorEntranceAnchorPolicy.OriginsFor(entranceReachabilityOnly), false, 61f, false).Reachable,
                    $"No request may admit an unreachable tile (entranceReachabilityOnly={entranceReachabilityOnly}).");
            }
        }

        private static void PlayerRouteIgnoresEntranceBand()
        {
            foreach (bool withinEntranceBand in new[] { true, false })
            {
                Assert(InteriorEntranceAnchorPolicy.DecideRouteProof(true, withinEntranceBand)
                       == InteriorEntranceAnchorPolicy.RouteProof.PlayerRoute,
                    $"A player-route request must prove its walk (withinEntranceBand={withinEntranceBand}).");
            }

            Assert(InteriorEntranceAnchorPolicy.DecideRouteProof(false, true) == InteriorEntranceAnchorPolicy.RouteProof.None,
                "Any other request inside the band must prove no route.");
            Assert(InteriorEntranceAnchorPolicy.DecideRouteProof(false, false) == InteriorEntranceAnchorPolicy.RouteProof.EntranceRoute,
                "Any other request off the band must prove an entrance route.");
        }

        private static void PlayerRouteNeedsValidatedUnsuppressedAnchors()
        {
            foreach (bool liftAccepted in new[] { true, false })
            {
                Assert(!InteriorEntranceAnchorPolicy.TryDecidePlayerRouteOrigins(false, false, liftAccepted, true, out _),
                    $"An unvalidated anchor set must give no origin (liftAccepted={liftAccepted}).");
                Assert(!InteriorEntranceAnchorPolicy.TryDecidePlayerRouteOrigins(true, true, liftAccepted, true, out _),
                    $"A suppressed reachability veto must give no origin (liftAccepted={liftAccepted}).");
                Assert(InteriorEntranceAnchorPolicy.TryDecidePlayerRouteOrigins(true, false, liftAccepted, true, out _),
                    $"Validated anchors under a live veto must give origins (liftAccepted={liftAccepted}).");
            }
        }

        private static void PlayerRouteLiftNeedsWalkedTop()
        {
            foreach (InteriorEntranceAnchorPolicy.LiftOriginOutcome outcome in
                     (InteriorEntranceAnchorPolicy.LiftOriginOutcome[])Enum.GetValues(typeof(InteriorEntranceAnchorPolicy.LiftOriginOutcome)))
            {
                bool liftAccepted = outcome == InteriorEntranceAnchorPolicy.LiftOriginOutcome.Accepted;
                foreach (bool liftTopWalked in new[] { true, false })
                {
                    Assert(InteriorEntranceAnchorPolicy.TryDecidePlayerRouteOrigins(true, false, liftAccepted, liftTopWalked,
                               out InteriorEntranceAnchorPolicy.ReachabilityOrigins origins),
                        $"Validated anchors must give origins (outcome={outcome}, liftTopWalked={liftTopWalked}).");
                    InteriorEntranceAnchorPolicy.ReachabilityOrigins expected = liftAccepted && liftTopWalked
                        ? EntrancesAndLift
                        : EntrancesOnly;
                    Assert(origins == expected,
                        $"A lift decided {outcome} with liftTopWalked={liftTopWalked} must give {expected}, got {origins}.");
                }
            }
        }

        private static bool LiftLandingHeldByBoxTile(float x, float y, float z)
        {
            return InteriorEntranceAnchorPolicy.HoldsLiftLanding(x, y, z, 0f, 0f, 0f, 10f, 4f, 10f);
        }

        private static bool HeldByBoxTile(float x, float y, float z)
        {
            return InteriorEntranceAnchorPolicy.HoldsEntranceAnchor(x, y, z, 0f, 0f, 0f, 10f, 4f, 10f);
        }

        private static InteriorEntranceAnchorPolicy.EntranceRecoveryStep Decide(
            bool alreadySuppressed,
            bool anchorRefreshAttempted,
            int tilesEvaluated,
            int tilesReachable)
        {
            return InteriorEntranceAnchorPolicy.DecideRecoveryStep(
                alreadySuppressed,
                anchorRefreshAttempted,
                tilesEvaluated,
                tilesReachable,
                InteriorEntranceAnchorPolicy.MinTilesForFailOpen);
        }

        private static InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome DecideRecompute(
            bool provisionalSuppressed,
            int provisionalReachable,
            int validatedEvaluated,
            int validatedReachable)
        {
            return InteriorEntranceAnchorPolicy.DecideValidatedRecompute(
                provisionalSuppressed,
                provisionalReachable,
                validatedEvaluated,
                validatedReachable,
                InteriorEntranceAnchorPolicy.MinTilesForFailOpen);
        }

        private static bool ShouldFailOpen(int tilesEvaluated, int tilesReachable)
        {
            return InteriorEntranceAnchorPolicy.ShouldFailOpen(
                tilesEvaluated,
                tilesReachable,
                InteriorEntranceAnchorPolicy.MinTilesForFailOpen);
        }

        private static EntranceAnchorVerdict Evaluate(float anchorY, bool hasNavMeshNearby)
        {
            return InteriorEntranceAnchorPolicy.Evaluate(anchorY, hasNavMeshNearby, CaveBandMinY, CaveBandMaxY, Tolerance);
        }

        private static InteriorEntranceAnchorPolicy.LiftOriginOutcome LiftOrigin(
            bool hasLift,
            bool bottomValidated,
            bool topReachedFromEntrance,
            bool reachesOtherTile)
        {
            return InteriorEntranceAnchorPolicy.DecideLiftOrigin(hasLift, bottomValidated, topReachedFromEntrance, reachesOtherTile);
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAILED {name}: {ex.Message}");
            }
        }
    }
}
