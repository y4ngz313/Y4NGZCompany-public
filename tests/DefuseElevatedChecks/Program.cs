using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Y4NGZCompany.Contracts.Defuse;

namespace DefuseElevatedChecks
{
    /// <summary>
    /// Headless checks for the Defuse elevated-placement geometry. The production placer
    /// probes prop tops out of TileClearanceGrid cells and feeds the measurements to
    /// DefuseElevatedFitMath; here the samples are hand-built numbers, which is exactly why
    /// the stability rules are pure arithmetic.
    /// </summary>
    internal static class Program
    {
        private const float CellSize = 0.5f;
        private const float BandMin = 0.65f;
        private const float BandMax = 1.30f;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("height band accepts its boundaries", HeightBandAcceptsItsBoundaries);
            Run("height band rejects outside the boundaries", HeightBandRejectsOutsideTheBoundaries);
            Run("edge-perch corner disagreement rejects", EdgePerchCornerDisagreementRejects);
            Run("thin-post center disagreement rejects", ThinPostCenterDisagreementRejects);
            Run("corner agreement at the tolerance accepts", CornerAgreementAtTheToleranceAccepts);
            Run("missing corner hit rejects", MissingCornerHitRejects);
            Run("sloped surface rejects via the normal threshold", SlopedSurfaceRejectsViaTheNormalThreshold);
            Run("selection prefers a valid surface over none", SelectionPrefersAValidSurfaceOverNone);
            Run("selection prefers the room-centered surface", SelectionPrefersTheRoomCenteredSurface);
            Run("facing picks the single open side", FacingPicksTheSingleOpenSide);
            Run("ambiguous facing defers to the tile center", AmbiguousFacingDefersToTheTileCenter);
            Run("sealed tiles are gated at every tile scan", SealedTilesAreGatedAtEveryTileScan);
            Run("the elevated scan is resumable across spawn ticks", ElevatedScanIsResumableAcrossSpawnTicks);
            Run("an in-flight scan does not fall through to the floor ladder", InFlightScanDoesNotFallThroughToTheFloorLadder);

            if (_failed == 0)
            {
                Console.WriteLine($"Defuse elevated checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Defuse elevated checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static DefuseElevatedSurfaceSample FlatSample(float height)
        {
            return new DefuseElevatedSurfaceSample
            {
                CellI = 0,
                CellJ = 0,
                HeightAboveFloor = height,
                NormalDotUp = 1f,
                CornerHeights = new[] { height, height, height, height },
            };
        }

        private static void HeightBandAcceptsItsBoundaries()
        {
            Assert(DefuseElevatedFitMath.IsWithinHeightBand(BandMin, BandMin, BandMax),
                "The lower band boundary was rejected.");
            Assert(DefuseElevatedFitMath.IsWithinHeightBand(BandMax, BandMin, BandMax),
                "The upper band boundary was rejected.");
            Assert(DefuseElevatedFitMath.IsWithinHeightBand(0.95f, BandMin, BandMax),
                "A mid-band height was rejected.");

            DefuseElevatedSurfaceSample low = FlatSample(BandMin);
            DefuseElevatedSurfaceSample high = FlatSample(BandMax);
            Assert(DefuseElevatedFitMath.IsSurfaceAcceptable(in low, BandMin, BandMax),
                "A flat surface exactly at the band minimum was rejected.");
            Assert(DefuseElevatedFitMath.IsSurfaceAcceptable(in high, BandMin, BandMax),
                "A flat surface exactly at the band maximum was rejected.");
        }

        private static void HeightBandRejectsOutsideTheBoundaries()
        {
            Assert(!DefuseElevatedFitMath.IsWithinHeightBand(0.64f, BandMin, BandMax),
                "A surface just below the band was accepted.");
            Assert(!DefuseElevatedFitMath.IsWithinHeightBand(1.31f, BandMin, BandMax),
                "A surface just above the band was accepted.");
            Assert(!DefuseElevatedFitMath.IsWithinHeightBand(0f, BandMin, BandMax),
                "The floor itself was accepted as an elevated surface.");

            DefuseElevatedSurfaceSample knee = FlatSample(0.40f);
            DefuseElevatedSurfaceSample tall = FlatSample(1.80f);
            Assert(!DefuseElevatedFitMath.IsSurfaceAcceptable(in knee, BandMin, BandMax),
                "A knee-height surface below the band was accepted.");
            Assert(!DefuseElevatedFitMath.IsSurfaceAcceptable(in tall, BandMin, BandMax),
                "A head-height surface above the band was accepted.");
        }

        /// <summary>
        /// A footprint hanging off the prop edge sees one corner ray land far below the
        /// others; the corner agreement gate must reject it.
        /// </summary>
        private static void EdgePerchCornerDisagreementRejects()
        {
            DefuseElevatedSurfaceSample perch = FlatSample(1.0f);
            perch.CornerHeights = new[] { 1.0f, 1.0f, 1.0f, 0.30f };
            Assert(!DefuseElevatedFitMath.CornersAgree(perch.HeightAboveFloor, perch.CornerHeights, DefuseElevatedFitMath.CornerAgreementToleranceMeters),
                "Corners spanning a prop edge were treated as agreeing.");
            Assert(!DefuseElevatedFitMath.IsSurfaceAcceptable(in perch, BandMin, BandMax),
                "An edge-perched surface was accepted.");

            DefuseElevatedSurfaceSample step = FlatSample(1.0f);
            step.CornerHeights = new[] { 1.0f, 1.0f, 1.09f, 1.09f };
            Assert(!DefuseElevatedFitMath.IsSurfaceAcceptable(in step, BandMin, BandMax),
                "Corners disagreeing just past the tolerance were accepted.");
        }

        /// <summary>
        /// A bomb balanced on a thin post sees its center ray hit the post top while all four
        /// corner rays fall to the surrounding floor. The corners agree perfectly with each
        /// other, so only the center-vs-corner span can catch it.
        /// </summary>
        private static void ThinPostCenterDisagreementRejects()
        {
            DefuseElevatedSurfaceSample post = FlatSample(0.9f);
            post.CornerHeights = new[] { 0f, 0f, 0f, 0f };
            Assert(!DefuseElevatedFitMath.CornersAgree(post.HeightAboveFloor, post.CornerHeights, DefuseElevatedFitMath.CornerAgreementToleranceMeters),
                "Corners agreeing with each other but not the center sample were treated as agreeing.");
            Assert(!DefuseElevatedFitMath.IsSurfaceAcceptable(in post, BandMin, BandMax),
                "A thin-post surface whose corners all fell to the floor was accepted.");
        }

        private static void CornerAgreementAtTheToleranceAccepts()
        {
            DefuseElevatedSurfaceSample rough = FlatSample(1.0f);
            rough.CornerHeights = new[] { 0.96f, 1.0f, 1.04f, 1.0f };
            Assert(DefuseElevatedFitMath.CornersAgree(rough.HeightAboveFloor, rough.CornerHeights, DefuseElevatedFitMath.CornerAgreementToleranceMeters),
                "Corners within the tolerance were treated as disagreeing.");
            Assert(DefuseElevatedFitMath.IsSurfaceAcceptable(in rough, BandMin, BandMax),
                "A slightly rough but agreeing surface was rejected.");
        }

        private static void MissingCornerHitRejects()
        {
            Assert(!DefuseElevatedFitMath.CornersAgree(1.0f, null, DefuseElevatedFitMath.CornerAgreementToleranceMeters),
                "A sample with no corner data was accepted.");
            Assert(!DefuseElevatedFitMath.CornersAgree(1.0f, new[] { 1.0f, 1.0f, 1.0f }, DefuseElevatedFitMath.CornerAgreementToleranceMeters),
                "A sample with only three corner hits was accepted.");
        }

        private static void SlopedSurfaceRejectsViaTheNormalThreshold()
        {
            Assert(!DefuseElevatedFitMath.IsLevelEnough(DefuseElevatedFitMath.SurfaceNormalMinDotUp),
                "A surface exactly at the normal threshold was accepted; the gate must be strict.");
            Assert(!DefuseElevatedFitMath.IsLevelEnough(0.5f),
                "A steeply sloped surface was accepted.");
            Assert(DefuseElevatedFitMath.IsLevelEnough(0.75f),
                "A near-level surface above the threshold was rejected.");

            DefuseElevatedSurfaceSample ramp = FlatSample(1.0f);
            ramp.NormalDotUp = 0.6f;
            Assert(!DefuseElevatedFitMath.IsSurfaceAcceptable(in ramp, BandMin, BandMax),
                "A ramp top inside the band was accepted despite its slope.");
        }

        private static void SelectionPrefersAValidSurfaceOverNone()
        {
            DefuseElevatedSurfaceSample tooLow = FlatSample(0.30f);
            DefuseElevatedSurfaceSample sloped = FlatSample(1.0f);
            sloped.NormalDotUp = 0.4f;

            int none = DefuseElevatedFitMath.SelectBest(
                new List<DefuseElevatedSurfaceSample> { tooLow, sloped },
                BandMin, BandMax, 5f, 5f, CellSize);
            Assert(none == -1, "A list with no acceptable surface still selected one.");

            DefuseElevatedSurfaceSample valid = FlatSample(0.95f);
            valid.CellI = 8;
            valid.CellJ = 8;
            int picked = DefuseElevatedFitMath.SelectBest(
                new List<DefuseElevatedSurfaceSample> { tooLow, valid, sloped },
                BandMin, BandMax, 5f, 5f, CellSize);
            Assert(picked == 1, "The single valid surface was not selected over the invalid ones.");
        }

        private static void SelectionPrefersTheRoomCenteredSurface()
        {
            DefuseElevatedSurfaceSample cornered = FlatSample(0.95f);
            cornered.CellI = 0;
            cornered.CellJ = 0;
            DefuseElevatedSurfaceSample centered = FlatSample(0.95f);
            centered.CellI = 5;
            centered.CellJ = 5;

            int picked = DefuseElevatedFitMath.SelectBest(
                new List<DefuseElevatedSurfaceSample> { cornered, centered },
                BandMin, BandMax, 5.5f, 5.5f, CellSize);
            Assert(picked == 1, "The room-centered surface did not out-rank the cornered one.");
        }

        private static void FacingPicksTheSingleOpenSide()
        {
            int direction = DefuseElevatedFitMath.SelectFacingDirection(
                openPosI: false, openNegI: true, openPosJ: false, openNegJ: false,
                toCenterI: 4f, toCenterJ: 2f);
            Assert(direction == 1, "The only open side was not chosen even though it points away from the center.");

            direction = DefuseElevatedFitMath.SelectFacingDirection(
                openPosI: true, openNegI: true, openPosJ: false, openNegJ: false,
                toCenterI: 4f, toCenterJ: 0f);
            Assert(direction == 0, "Among two open sides the one aligned with the tile center was not chosen.");
        }

        private static void AmbiguousFacingDefersToTheTileCenter()
        {
            int direction = DefuseElevatedFitMath.SelectFacingDirection(
                openPosI: false, openNegI: false, openPosJ: false, openNegJ: false,
                toCenterI: 4f, toCenterJ: 2f);
            Assert(direction == -1, "With no open side the facing did not defer to the tile center.");

            direction = DefuseElevatedFitMath.SelectFacingDirection(
                openPosI: false, openNegI: false, openPosJ: true, openNegJ: true,
                toCenterI: 4f, toCenterJ: 0f);
            Assert(direction == -1, "Two equally aligned open sides did not defer to the tile center.");
        }

        /// <summary>
        /// #550: a sealed DunGen tile carries its own NavMesh island, so every SamplePosition
        /// probe inside it passes and the entrance path estimate silently falls back to the
        /// euclidean distance - which scoring reads as "pleasingly deep in the facility". The
        /// only defence is the tile-level reachability verdict, and it is source-asserted here
        /// because the checks themselves are NavMesh calls that cannot run headless.
        /// </summary>
        private static void SealedTilesAreGatedAtEveryTileScan()
        {
            string anchor = ReadSource("src", "Y4NGZCore", "Facility", "Interior", "InteriorAnchorService.cs");
            Assert(anchor.Contains("internal static bool IsTileReachableFromEntrance("),
                "The per-tile entrance-reachability verdict is gone.");
            Assert(anchor.Contains("internal static bool TryGetEntrancePathDistance("),
                "The point-level entrance-reachability helper is gone.");
            Assert(anchor.Contains("CachedTileEntranceReachable.Clear();"),
                "The reachability cache is no longer invalidated with the rest of the run state.");
            // #686 moved the candidate gates into the pure InteriorCandidateGates so the ranked
            // ladder can be replayed headless; reachability stays a hard reject there.
            string gates = ReadSource("src", "Y4NGZCore", "Facility", "Interior", "InteriorCandidateGates.cs");
            Assert(gates.Contains("InteriorCandidateTier.Rejected, score, 0f, \"unreachable from entrance\""),
                "The interior-tile candidate scorer accepts unreachable tiles again.");

            foreach (string[] scan in new[]
                     {
                         new[] { "src", "Y4NGZCompany", "Contracts", "Defuse", "DefuseElevatedBombPlacer.cs" },
                         new[] { "src", "Y4NGZCompany", "Contracts", "ShadowRaid", "BreachContainerPlacer.cs" },
                         new[] { "src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapPlacer.cs" },
                         new[] { "src", "Y4NGZCore", "Facility", "Interior", "Placement", "InteriorPlacementService.cs" },
                     })
            {
                string source = ReadSource(scan);
                Assert(source.Contains("InteriorAnchorService.IsTileReachableFromEntrance(tile, entrances)"),
                    $"{scan[scan.Length - 1]} no longer rejects tiles sealed off from the entrance.");
            }

            string defuse = ReadSource("src", "Y4NGZCompany", "Contracts", "Defuse", "DefuseContract.cs");
            Assert(defuse.Contains("InteriorAnchorService.TryGetEntrancePathDistance(pose.WorldPosition"),
                "Authored bomb poses no longer prove entrance reachability.");
            string floor = ReadSource("src", "Y4NGZCompany", "Contracts", "Defuse", "DefuseFloorBombPlacer.cs");
            Assert(floor.Contains("InteriorPlacementService.TryBuildPlanBudgeted(request,")
                && floor.Contains("RequireReachableInteractionPoint = true"),
                "The floor tier bypasses the shared reachable placement planner.");
            Assert(!defuse.Contains("source = \"mainframe-proximity\"") && !defuse.Contains("TryFindApparatus("),
                "An unreserved fixture-proximity fallback returned.");
        }

        /// <summary>
        /// #548 follow-up: the 8 ms per-call budget used to abandon the whole search, so a large
        /// interior scanned two or three of its twelve candidate rooms and then floor-spawned the
        /// bomb because the scan ran out of time. The scan must instead pause and resume, keeping
        /// its candidate list, cursor and half-built grid across calls, and only the true
        /// completion or the wall-clock safety valve may hand over to the floor ladder.
        /// </summary>
        private static void ElevatedScanIsResumableAcrossSpawnTicks()
        {
            string placer = ReadSource("src", "Y4NGZCompany", "Contracts", "Defuse", "DefuseElevatedBombPlacer.cs");

            Assert(placer.Contains("out bool scanComplete)"),
                "TryResolveElevated no longer reports whether the scan finished.");
            Assert(placer.Contains("internal static void ResetScanState()"),
                "The resumable scan state can no longer be dropped on a round reset.");
            Assert(placer.Contains("private static IEnumerator _activeBuild;")
                   && placer.Contains("private static TileClearanceGrid _activeGrid;"),
                "The in-flight clearance grid no longer survives across calls, so paused work is wasted.");
            Assert(placer.Contains("private static List<TileCandidate> _scanCandidates;")
                   && placer.Contains("private static int _nextCandidateIndex;"),
                "The candidate list and its cursor are no longer retained between calls.");
            Assert(placer.Contains("MaxScanMillisecondsPerCall = 8.0"),
                "The per-call physics budget is no longer 8ms.");
            Assert(placer.Contains("MaxScanWallClockSeconds"),
                "The safety valve that stops the bomb being delayed indefinitely is gone.");
            Assert(placer.Contains("TileClearanceGrid.Build(_scanCandidates[_nextCandidateIndex].Tile, gridSettings, true, _scanFrame, _activeGrid)"),
                "The grid is no longer built budgeted against the retained scan stopwatch.");

            Assert(placer.Contains("resuming next tick."),
                "Budget exhaustion no longer says the scan will resume.");
            Assert(Count(placer, "using the floor ladder.") == 2,
                "Only the completed scan and the safety-valve timeout may hand over to the floor ladder.");
        }

        /// <summary>
        /// The tri-state contract is only worth anything if the caller honours it: an in-progress
        /// scan must stop the ladder, must not log a placement failure, and must not arm the 30 s
        /// spawn backoff that a genuine failure arms.
        /// </summary>
        private static void InFlightScanDoesNotFallThroughToTheFloorLadder()
        {
            string defuse = ReadSource("src", "Y4NGZCompany", "Contracts", "Defuse", "DefuseContract.cs");

            Assert(defuse.Contains("out elevatedScanComplete)"),
                "The Defuse spawn ladder no longer reads the elevated scan's completion verdict.");
            Assert(defuse.Contains("if (!elevatedScanComplete)"),
                "TryResolveSpawnPose falls through to the floor tiers while the elevated scan is still running.");
            Assert(defuse.Contains("elevatedScanInProgress = true;"),
                "The in-progress verdict is no longer propagated out of TryResolveSpawnPose.");
            Assert(defuse.Contains("if (!elevatedScanInProgress)\n                    _nextSpawnAttemptAt = Time.time + 30f;")
                   || defuse.Contains("if (!elevatedScanInProgress)\r\n                    _nextSpawnAttemptAt = Time.time + 30f;"),
                "An in-flight elevated scan arms the 30s spawn backoff instead of retrying next tick.");
            Assert(defuse.Contains("DefuseElevatedBombPlacer.ResetScanState();"),
                "The elevated scan state is no longer dropped with the rest of the run state.");
        }

        private static string ReadSource(params string[] parts)
        {
            string root = FindRepositoryRoot();
            return File.ReadAllText(Path.Combine(new[] { root }.Concat(parts).ToArray()));
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (Directory.Exists(Path.Combine(current.FullName, "src"))
                    && Directory.Exists(Path.Combine(current.FullName, "tests")))
                    return current.FullName;
                current = current.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate the repository root.");
        }

        private static int Count(string source, string value)
        {
            int count = 0;
            for (int index = 0; (index = source.IndexOf(value, index, StringComparison.Ordinal)) >= 0; index += value.Length)
                count++;
            return count;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception exception)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {exception.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
