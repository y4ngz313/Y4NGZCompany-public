using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Interior;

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

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
