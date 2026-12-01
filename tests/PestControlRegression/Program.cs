using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.PestControl;
using Y4NGZCompany.Facility.Interior.Placement.Authored;
using static Checks;

namespace PestControlRegression
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("readiness reports outstanding prerequisites", ReadinessReportsOutstandingPrerequisites);
            Run("ready barrier proceeds immediately", ReadyBarrierProceedsImmediately);
            Run("wait policy logs then throttles", WaitPolicyLogsThenThrottles);
            Run("wait policy degrades at timeout", WaitPolicyDegradesAtTimeout);
            Run("far large room beats near small room", FarLargeRoomBeatsNearSmallRoom);
            Run("near perfect fit beats far mediocre fit", NearPerfectFitBeatsFarMediocreFit);
            Run("tile with no fit never wins", TileWithNoFitNeverWins);
            Run("entrance term never outweighs one cell of square side", EntranceTermNeverOutweighsOneCellOfSquareSide);
            Run("scan order reaches far large rooms", ScanOrderReachesFarLargeRooms);
            Run("equal fit prefers the room farther from the entrance", EqualFitPrefersFartherRoom);
            Run("site candidates stop at the cap", SiteCandidatesStopAtTheCap);
            Run("no site candidates asks nothing", NoSiteCandidatesAsksNothing);
            Run("the resolver validates one candidate per frame and keeps the winner", ResolverValidatesOneCandidatePerFrame);
            Run("every candidate fails the volume check: no site, Salvage runs, no cage spawns", EveryCandidateFailsVolumeFallsBackToSalvage);
            Run("candidate #2 is spawned when candidate #1 fails the volume check", SecondCandidateSpawnsWhenFirstFailsVolume);
            Run("an authored pose that fails the volume check falls through to the ranked sites", AuthoredVolumeFailureFallsThroughToRanked);
            Run("an authored pose that loses its reservation falls to the next authored pose before any scan", AuthoredReservationFailureFallsToNextAuthored);
            Run("a failed spawn still falls back to Salvage", FailedSpawnFallsBackToSalvage);
            Run("captures required 1: the first drop completes", CapturesRequiredOneFirstDropCompletes);
            Run("captures required 2: one capture is not enough", CapturesRequiredTwoOneCaptureIsNotEnough);
            Run("captures required 4: a multi-catch drop counts each", CapturesRequiredFourMultiCatchCountsEach);
            Run("captures required resolves to the host value", CapturesRequiredResolvesToHostValue);
            Run("pest objective total is the required count and completes only at it", ObjectiveTotalIsRequiredCountAndCompletesOnlyAtIt);
            Run("parsed config tier values clamp captures required to 1-8", ParsedConfigTierValuesClampCapturesRequired);
            Run("a credited capture zaps every contained creature and removes each after its window", CaptureZapsAndRemovesEveryContainedCreature);
            Run("a creature that cannot die is despawned at the window end and never killed", UndyingCreatureIsDespawnedNeverKilled);
            Run("zap beams live only for the window and are reused", ZapBeamsLiveOnlyForTheWindow);
            Run("the electrocution strobe alternates white and black at its named rate for the whole zap", ElectrocutionStrobeAlternatesAtItsRate);
            Run("the ash pile is sized from the creature within its bounds and grows only as the body collapses", AshPileSizedWithinBoundsAndGrowsWithCollapse);
            Run("a dead or in-flight creature is never zapped again", DeadOrInFlightCreatureIsNeverZappedAgain);
            Run("a creature credited during the capture beat is still zapped after an early lever pull", CreditedCreatureIsZappedAfterEarlyLeverPull);
            Run("poses prepared for the current dungeon are taken and never resolved again", PreparedPosesAreTakenWithoutResolving);
            Run("poses prepared for another dungeon are resolved now", PreparedPosesOfAnotherDungeonAreResolved);
            Run("prepared poses are handed over once", PreparedPosesAreHandedOverOnce);
            Run("cleared prepared poses are resolved now", ClearedPreparedPosesAreResolved);
            Run("prepared null poses count as prepared", PreparedNullPosesStayPrepared);

            if (_failed == 0)
            {
                Console.WriteLine($"Pest Control regression checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Pest Control regression checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void ReadinessReportsOutstandingPrerequisites()
        {
            var none = new HostFacilityPlacementReadiness(false, false, false);
            Assert(!none.IsReady, "An empty readiness state was reported ready.");
            Assert(none.OutstandingPrerequisites.Contains("host-peer"), "Missing host-peer prerequisite.");
            Assert(none.OutstandingPrerequisites.Contains("CCTV"), "Missing CCTV prerequisite.");
            Assert(none.OutstandingPrerequisites.Contains("Mainframe/Stash"), "Missing fixture prerequisite.");

            var cameraOnly = new HostFacilityPlacementReadiness(true, true, false);
            Assert(cameraOnly.OutstandingPrerequisites == "Mainframe/Stash", "Fixture-only wait was not exact.");
        }

        private static void ReadyBarrierProceedsImmediately()
        {
            var ready = new HostFacilityPlacementReadiness(true, true, true);
            Assert(ready.IsReady, "Complete readiness state was not ready.");
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(ready, 0f, 0f) == AuthoredPlacementReadinessDisposition.Ready,
                "Ready state did not proceed immediately.");
        }

        private static void WaitPolicyLogsThenThrottles()
        {
            var waiting = new HostFacilityPlacementReadiness(true, false, true);
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(waiting, 0f, 0f) == AuthoredPlacementReadinessDisposition.LogAndWait,
                "Initial wait did not request a progress log.");
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(waiting, 1f, 5f) == AuthoredPlacementReadinessDisposition.Wait,
                "Progress logging was not throttled.");
        }

        private static void WaitPolicyDegradesAtTimeout()
        {
            var waiting = new HostFacilityPlacementReadiness(true, false, false);
            Assert(
                AuthoredPlacementReadinessPolicy.Evaluate(
                    waiting,
                    AuthoredPlacementReadinessPolicy.TimeoutSeconds,
                    AuthoredPlacementReadinessPolicy.TimeoutSeconds + 1f)
                == AuthoredPlacementReadinessDisposition.ProceedDegraded,
                "Readiness wait did not enter bounded degraded recovery.");
        }

        private static PestControlTileFit Fit(
            string name,
            float side,
            float border,
            float open,
            float ceiling,
            float entranceMeters)
        {
            return new PestControlTileFit(
                name,
                side,
                borderClearFraction: border,
                medianCeilingMeters: ceiling,
                clearFraction: open,
                entranceDistanceMeters: entranceMeters);
        }

        private static void FarLargeRoomBeatsNearSmallRoom()
        {
            var fits = new[]
            {
                Fit("Far", 6.0f, 0.5f, 0.5f, 5f, 100f),
                Fit("Near", 4.0f, 0.5f, 0.5f, 5f, 10f),
            };
            Assert(PestControlPlacementMath.SelectWinner(fits) == 0, "A near small room beat a far large room.");
            Assert(PestControlPlacementMath.SelectWinner(new[] { fits[1], fits[0] }) == 1, "The winner depends on list order.");
        }

        private static void NearPerfectFitBeatsFarMediocreFit()
        {
            var fits = new[]
            {
                Fit("NearPerfect", 6.0f, 1.0f, 1.0f, 6f, 8f),
                Fit("FarMediocre", 3.5f, 0.4f, 0.5f, 5f, 150f),
            };
            Assert(PestControlPlacementMath.SelectWinner(fits) == 0, "Distance outweighed a near room that fits far better.");
        }

        private static void TileWithNoFitNeverWins()
        {
            var noSquare = Fit("NoSquare", 0f, 1.0f, 1.0f, 6f, 120f);
            var belowMinimum = Fit("BelowMinimum", 2.5f, 1.0f, 1.0f, 6f, 120f);
            var barelyFits = Fit("BarelyFits", 3.0f, 0.2f, 0.2f, 4f, 5f);

            Assert(
                PestControlPlacementMath.SelectWinner(new[] { noSquare, belowMinimum, barelyFits }) == 2,
                "A tile without a minimum-size square won over one that fits.");
            Assert(
                PestControlPlacementMath.SelectWinner(new[] { noSquare, belowMinimum }) == -1,
                "A list of non-qualifying tiles produced a winner.");
            Assert(PestControlPlacementMath.SelectWinner(new PestControlTileFit[0]) == -1, "An empty list produced a winner.");
        }

        private static void EntranceTermNeverOutweighsOneCellOfSquareSide()
        {
            var larger = Fit("Larger", 4.5f, 0.5f, 0.5f, 5f, 0f);
            var smallerFar = Fit("SmallerFar", 4.0f, 0.5f, 0.5f, 5f, 10000f);
            Assert(
                PestControlPlacementMath.SelectWinner(new[] { smallerFar, larger }) == 1,
                "A half-metre larger square lost to a far, smaller one.");

            float span = Math.Abs(PestControlPlacementMath.EntranceScore(10000f) - PestControlPlacementMath.EntranceScore(0f));
            float oneCell = PestControlPlacementMath.ScoreSquareSideWeight * 0.5f;
            Assert(span < oneCell, $"The entrance term ({span:0.0}) reaches one cell of square side ({oneCell:0.0}).");
            Assert(
                PestControlPlacementMath.EntranceScore(float.PositiveInfinity) == 0f
                && PestControlPlacementMath.EntranceScore(float.NaN) == 0f
                && PestControlPlacementMath.EntranceScore(-5f) == 0f,
                "A non-finite or negative distance earned a bonus.");
        }

        private static void ScanOrderReachesFarLargeRooms()
        {
            var candidates = new System.Collections.Generic.List<PestControlScanCandidate>();
            for (int i = 0; i < 29; i++)
                candidates.Add(new PestControlScanCandidate("Small" + i.ToString("00"), 31f + i % 10, 10f + i * 5f, i));
            candidates.Add(new PestControlScanCandidate("FarLarge", 200f, 180f, 29));

            PestControlPlacementMath.OrderForScan(candidates);

            int index = candidates.FindIndex(candidate => candidate.TileName == "FarLarge");
            Assert(
                index >= 0 && index < PestControlPlacementMath.MaxTilesScanned,
                "The far large room fell outside the scan cap behind nearer small rooms.");
            Assert(index == 0, "The largest room is not scanned first.");
        }

        private static void EqualFitPrefersFartherRoom()
        {
            var near = Fit("Near", 4.0f, 0.5f, 0.5f, 5f, 15f);
            var far = Fit("Far", 4.0f, 0.5f, 0.5f, 5f, 70f);
            Assert(
                PestControlPlacementMath.SelectWinner(new[] { near, far }) == 1,
                "Two equal fits did not pick the room farther from the entrance.");
            Assert(
                PestControlPlacementMath.SelectWinner(new[] { far, near }) == 0,
                "The far-preference depends on list order.");
        }

        /// <summary>
        /// The cap bounds the site work: a ranked site past it is never checked, even when it is the
        /// only one that would pass.
        /// </summary>
        private static void SiteCandidatesStopAtTheCap()
        {
            var ranked = new FakeSite[12];
            for (int i = 0; i < ranked.Length; i++)
                ranked[i] = new FakeSite("ranked-" + (i + 1), volumeClear: i == 9);
            var source = new FakeSiteSource(new FakeSite[0], ranked);
            FakeResolution resolution = ResolveFake(source);

            Assert(resolution.Site == null, $"A site past the candidate cap was accepted ('{resolution.Site?.Name}').");
            Assert(source.Loaded.Count == 8, $"Expected exactly 8 site checks under the cap, got {source.Loaded.Count}.");
        }

        private static void NoSiteCandidatesAsksNothing()
        {
            var source = new FakeSiteSource(new FakeSite[0], new FakeSite[0]);
            FakeResolution resolution = ResolveFake(source);

            Assert(resolution.Site == null, $"An empty candidate list produced a site ('{resolution.Site?.Name}').");
            Assert(source.Loaded.Count == 0, $"An empty candidate list still ran {source.Loaded.Count} site check(s).");
        }

        /// <summary>
        /// No step of the resolver validates two candidates: a rejected candidate ends the frame, so the
        /// winner is still the first accepted one in authored-then-ranked order while each frame
        /// pays for one candidate.
        /// </summary>
        private static void ResolverValidatesOneCandidatePerFrame()
        {
            var source = new FakeSiteSource(
                new[] { new FakeSite("authored-1", false), new FakeSite("authored-2", false) },
                new[] { new FakeSite("ranked-1", false), new FakeSite("ranked-2", true), new FakeSite("ranked-3", true) });
            FakeSite winner = null;
            IEnumerator routine = PestControlSiteResolver.Resolve(
                source,
                PestControlPlacementMath.MaxSiteCandidates,
                true,
                (site, authored, index) => winner = site);

            int previous = 0;
            int worst = 0;
            bool more;
            do
            {
                more = routine.MoveNext();
                worst = Math.Max(worst, source.Loaded.Count - previous);
                previous = source.Loaded.Count;
            }
            while (more);

            Assert(worst == 1, $"A frame validated {worst} candidates, expected at most one.");
            Assert(
                source.Loaded.SequenceEqual(new[] { "authored-1", "authored-2", "ranked-1", "ranked-2" }),
                $"Candidates were not tried in order up to the first accepted one: [{string.Join(",", source.Loaded)}].");
            Assert(winner != null && winner.Name == "ranked-2", $"Expected ranked-2 to win, got '{winner?.Name}'.");
        }

        /// <summary>
        /// #1702 S16, at the production seam: a site whose cage volume is blocked never reaches the
        /// contract. With every authored pose and ranked site blocked the resolver answers no site,
        /// the contract withdraws to Salvage, and nothing is finalized, claimed or spawned.
        /// </summary>
        private static void EveryCandidateFailsVolumeFallsBackToSalvage()
        {
            var source = new FakeSiteSource(
                new[] { new FakeSite("authored-1", false), new FakeSite("authored-2", false) },
                new[] { new FakeSite("ranked-1", false), new FakeSite("ranked-2", false), new FakeSite("ranked-3", false) });
            FakeResolution resolution = ResolveFake(source);

            Assert(resolution.Site == null, $"A site with a blocked cage volume was resolved ('{resolution.Site?.Name}').");
            Assert(source.Scans == 1, $"The ranked scan ran {source.Scans} time(s), expected once.");
            Assert(
                source.Loaded.SequenceEqual(new[] { "authored-1", "authored-2", "ranked-1", "ranked-2", "ranked-3" }),
                $"Candidates were not each tried once, authored first: [{string.Join(",", source.Loaded)}].");
            Assert(
                source.RejectedStages.Count == 5 && source.RejectedStages.All(stage => stage == PestControlSiteStage.Volume),
                $"Expected five rejections at the volume check, got [{string.Join(",", source.RejectedStages)}].");
            Assert(
                source.LeverChecks == 0 && source.Finalizations == 0 && source.Reserved.Count == 0,
                $"A blocked site went on to later checks (lever={source.LeverChecks} accessories={source.Finalizations} " +
                $"claims={source.Reserved.Count}).");

            int spawns = 0;
            var fallbacks = new List<string>();
            bool spawned = PestControlSiteResolver.CompleteRound(
                resolution.Site,
                site =>
                {
                    spawns++;
                    return true;
                },
                fallbacks.Add);
            Assert(!spawned && spawns == 0, $"A cage was spawned with no resolved site ({spawns} spawn call(s)).");
            Assert(
                fallbacks.Count == 1 && fallbacks[0] == PestControlSiteResolver.NoSiteReason,
                $"The no-site round did not fall back to Salvage exactly once: [{string.Join(" | ", fallbacks)}].");
        }

        /// <summary>
        /// A blocked best site costs that site only: the runner-up is checked, claimed and spawned,
        /// and nothing ranked after it is loaded.
        /// </summary>
        private static void SecondCandidateSpawnsWhenFirstFailsVolume()
        {
            var source = new FakeSiteSource(
                new FakeSite[0],
                new[] { new FakeSite("ranked-1", false), new FakeSite("ranked-2", true), new FakeSite("ranked-3", true) });
            FakeResolution resolution = ResolveFake(source);

            Assert(
                resolution.Site != null && resolution.Site.Name == "ranked-2" && !resolution.Authored && resolution.Index == 1,
                $"Expected ranked site #2, got '{resolution.Site?.Name}' authored={resolution.Authored} index={resolution.Index}.");
            Assert(!source.Loaded.Contains("ranked-3"), "A site ranked after the accepted one was loaded.");
            Assert(
                source.RejectedStages.SequenceEqual(new[] { PestControlSiteStage.Volume }),
                $"Expected one rejection at the volume check, got [{string.Join(",", source.RejectedStages)}].");
            Assert(
                source.Reserved.SequenceEqual(new[] { "ranked-2" }),
                $"Only the accepted site may be claimed: [{string.Join(",", source.Reserved)}].");

            var spawnedSites = new List<FakeSite>();
            int fallbacks = 0;
            bool spawned = PestControlSiteResolver.CompleteRound(
                resolution.Site,
                site =>
                {
                    spawnedSites.Add(site);
                    return true;
                },
                reason => fallbacks++);
            Assert(
                spawned && spawnedSites.Count == 1 && ReferenceEquals(spawnedSites[0], resolution.Site),
                $"The accepted site was not spawned exactly once ({spawnedSites.Count} spawn call(s)).");
            Assert(fallbacks == 0, $"A spawned round still fell back to Salvage {fallbacks} time(s).");
        }

        private static void AuthoredVolumeFailureFallsThroughToRanked()
        {
            var source = new FakeSiteSource(
                new[] { new FakeSite("authored-1", false) },
                new[] { new FakeSite("ranked-1", true) });
            FakeResolution resolution = ResolveFake(source);

            Assert(
                resolution.Site != null && resolution.Site.Name == "ranked-1" && !resolution.Authored && resolution.Index == 0,
                $"Expected ranked site #1, got '{resolution.Site?.Name}' authored={resolution.Authored} index={resolution.Index}.");
            Assert(source.Scans == 1, $"The ranked scan ran {source.Scans} time(s), expected once.");
            Assert(!source.Reserved.Contains("authored-1"), "The blocked authored pose was claimed.");
        }

        /// <summary>An authored pose that loses its reservation moves to the next authored pose before any scan runs.</summary>
        private static void AuthoredReservationFailureFallsToNextAuthored()
        {
            var source = new FakeSiteSource(
                new[] { new FakeSite("authored-1", true, reserveFails: true), new FakeSite("authored-2", true) },
                new[] { new FakeSite("ranked-1", true), new FakeSite("ranked-2", true) });
            FakeResolution resolution = ResolveFake(source);

            Assert(
                resolution.Site != null && resolution.Site.Name == "authored-2" && resolution.Authored && resolution.Index == 1,
                $"Expected authored pose #2, got '{resolution.Site?.Name}' authored={resolution.Authored} index={resolution.Index}.");
            Assert(source.Scans == 0, $"The ranked scan ran {source.Scans} time(s) before the authored poses were exhausted.");
            Assert(
                !source.Loaded.Any(name => name.StartsWith("ranked", StringComparison.Ordinal)),
                $"A ranked site was loaded: [{string.Join(",", source.Loaded)}].");
            Assert(
                source.RejectedStages.SequenceEqual(new[] { PestControlSiteStage.Reservation }),
                $"Expected one rejection at the reservation, got [{string.Join(",", source.RejectedStages)}].");
        }

        /// <summary>A resolved site whose network spawn fails still withdraws the contract to Salvage.</summary>
        private static void FailedSpawnFallsBackToSalvage()
        {
            var resolved = new FakeSite("ranked-1", true);
            int spawns = 0;
            var fallbacks = new List<string>();
            bool spawned = PestControlSiteResolver.CompleteRound(
                resolved,
                site =>
                {
                    spawns++;
                    return false;
                },
                fallbacks.Add);

            Assert(!spawned, "A failed spawn was reported as spawned.");
            Assert(spawns == 1, $"Expected one spawn attempt, got {spawns}.");
            Assert(
                fallbacks.Count == 1 && fallbacks[0] == PestControlSiteResolver.SpawnFailedReason,
                $"The failed spawn did not fall back to Salvage exactly once: [{string.Join(" | ", fallbacks)}].");
        }

        /// <summary>Drains the resolver the way the host's coroutine does and returns its one decision.</summary>
        private static FakeResolution ResolveFake(FakeSiteSource source)
        {
            var resolution = new FakeResolution();
            int decisions = 0;
            IEnumerator routine = PestControlSiteResolver.Resolve(
                source,
                PestControlPlacementMath.MaxSiteCandidates,
                true,
                (site, authored, index) =>
                {
                    decisions++;
                    resolution.Site = site;
                    resolution.Authored = authored;
                    resolution.Index = index;
                });
            while (routine.MoveNext())
            {
            }

            Assert(decisions == 1, $"The resolver reported {decisions} decision(s), expected exactly one.");
            return resolution;
        }

        private sealed class FakeResolution
        {
            internal FakeSite Site;
            internal bool Authored;
            internal int Index = -2;
        }

        private sealed class FakeSite
        {
            internal readonly string Name;
            internal readonly bool VolumeClear;

            internal readonly bool ReserveFails;

            internal FakeSite(string name, bool volumeClear, bool reserveFails = false)
            {
                Name = name;
                VolumeClear = volumeClear;
                ReserveFails = reserveFails;
            }
        }

        /// <summary>
        /// Stands in for the placer: every candidate loads, the volume check reads the site, and
        /// the later checks pass. Records what the resolver asked so the rows can check the order.
        /// </summary>
        private sealed class FakeSiteSource : IPestControlSiteSource<FakeSite>
        {
            private readonly FakeSite[] _authored;
            private readonly FakeSite[] _ranked;
            private bool _scanned;

            internal int Scans;
            internal int LeverChecks;
            internal int Finalizations;
            internal readonly List<string> Loaded = new List<string>();
            internal readonly List<string> Reserved = new List<string>();
            internal readonly List<PestControlSiteStage> RejectedStages = new List<PestControlSiteStage>();

            internal FakeSiteSource(FakeSite[] authored, FakeSite[] ranked)
            {
                _authored = authored;
                _ranked = ranked;
            }

            public int AuthoredCount => _authored.Length;

            // Like the probe, the ranking only exists once the scan has run.
            public int RankedCount => _scanned ? _ranked.Length : 0;

            public IEnumerator ScanRanked()
            {
                Scans++;
                yield return null;
                _scanned = true;
            }

            public bool TryLoad(bool authored, int index, out FakeSite site, out string failure)
            {
                site = authored ? _authored[index] : _ranked[index];
                Loaded.Add(site.Name);
                failure = string.Empty;
                return true;
            }

            public bool CheckVolume(FakeSite site, out string failure)
            {
                failure = site.VolumeClear ? string.Empty : "cage-volume-blocked";
                return site.VolumeClear;
            }

            public bool CheckLever(FakeSite site, out string failure)
            {
                LeverChecks++;
                failure = string.Empty;
                return true;
            }

            public bool FinalizeAccessories(FakeSite site, out string failure)
            {
                Finalizations++;
                failure = string.Empty;
                return true;
            }

            public bool Reserve(FakeSite site, out string failure)
            {
                Reserved.Add(site.Name);
                failure = site.ReserveFails ? "compound-claim-refused" : string.Empty;
                return !site.ReserveFails;
            }

            public void Rejected(FakeSite site, bool authored, int index, int count, PestControlSiteStage stage, string failure)
            {
                RejectedStages.Add(stage);
            }
        }

        /// <summary>
        /// #1878. One required capture is today's contract: the first credited drop is the
        /// completion and every later drop is plain capture credit.
        /// </summary>
        private static void CapturesRequiredOneFirstDropCompletes()
        {
            Assert(PestControlCaptureProgress.Classify(0, 1, 1) == PestControlCaptureProgress.CaptureEvent.Completed,
                "The first capture no longer completes a one-capture contract.");
            Assert(PestControlCaptureProgress.IsSatisfied(1, 1), "One capture does not satisfy a one-capture contract.");
            Assert(PestControlCaptureProgress.Classify(1, 2, 1) == PestControlCaptureProgress.CaptureEvent.Capture,
                "A capture after the completion publishes a second completion.");
            Assert(PestControlCaptureProgress.ObjectiveComplete(1, 1) == 1, "The one-capture row does not tick on the first capture.");
        }

        /// <summary>#1878. With two required, the first capture moves the row but completes nothing.</summary>
        private static void CapturesRequiredTwoOneCaptureIsNotEnough()
        {
            Assert(PestControlCaptureProgress.Classify(0, 1, 2) == PestControlCaptureProgress.CaptureEvent.Capture,
                "The first of two required captures completed the contract.");
            Assert(!PestControlCaptureProgress.IsSatisfied(1, 2), "One capture satisfies a two-capture contract.");
            Assert(PestControlCaptureProgress.ObjectiveComplete(1, 2) == 1, "The row does not show one of two captures.");
            Assert(PestControlCaptureProgress.Classify(1, 2, 2) == PestControlCaptureProgress.CaptureEvent.Completed,
                "The second of two required captures does not complete the contract.");
            Assert(PestControlCaptureProgress.Classify(2, 3, 2) == PestControlCaptureProgress.CaptureEvent.Capture,
                "A capture past the requirement publishes a second completion.");
        }

        /// <summary>
        /// #1878. One drop that catches several monsters counts each; the drop that crosses the
        /// requirement is the completion, and the row never reads past the requirement.
        /// </summary>
        private static void CapturesRequiredFourMultiCatchCountsEach()
        {
            Assert(PestControlCaptureProgress.Classify(0, 3, 4) == PestControlCaptureProgress.CaptureEvent.Capture,
                "Three of four required captures completed the contract.");
            Assert(!PestControlCaptureProgress.IsSatisfied(3, 4), "Three captures satisfy a four-capture contract.");
            Assert(PestControlCaptureProgress.Classify(3, 5, 4) == PestControlCaptureProgress.CaptureEvent.Completed,
                "A two-monster drop that crosses the requirement does not complete the contract.");
            Assert(PestControlCaptureProgress.ObjectiveComplete(5, 4) == 4, "The row reads past the required count.");
            Assert(PestControlCaptureProgress.IsSatisfied(5, 4), "Five captures do not satisfy a four-capture contract.");
        }

        /// <summary>
        /// #1878. Peers read the host's replicated count; the local config only stands in before
        /// it lands, and every count is held to the 1..8 range.
        /// </summary>
        private static void CapturesRequiredResolvesToHostValue()
        {
            Assert(PestControlCaptureProgress.ResolveRequired(3, 1) == 3, "A peer's local config overrode the host's replicated count.");
            Assert(PestControlCaptureProgress.ResolveRequired(0, 2) == 2, "An unreplicated count does not fall back to the local config.");
            Assert(PestControlCaptureProgress.ClampRequired(0) == 1, "A zero requirement is not raised to one.");
            Assert(PestControlCaptureProgress.ClampRequired(9) == 8, "A requirement above eight is not capped.");
        }

        private static MoonContractObjective RowByKey(List<MoonContractObjective> rows, string key)
        {
            List<MoonContractObjective> matches = rows.Where(row => row.Key == key).ToList();
            Assert(matches.Count == 1, $"Expected exactly one '{key}' row, found {matches.Count}.");
            return matches[0];
        }

        /// <summary>
        /// #1878. The capture row's total is the required count held to 1..8 and it completes only
        /// once the captured total reaches it. The locate row ticks on discovery alone, whatever
        /// has been captured.
        /// </summary>
        private static void ObjectiveTotalIsRequiredCountAndCompletesOnlyAtIt()
        {
            foreach (int captured in new[] { 0, 1, 2 })
            {
                MoonContractObjective trap = RowByKey(PestControlObjectiveLines.Build(true, captured, 3), PestControlObjectiveLines.TrapKey);
                Assert(trap.Total == 3, $"Capture row total is {trap.Total} with 3 required and {captured} captured.");
                Assert(!trap.IsComplete, $"Capture row completed at {captured} of 3.");
            }

            MoonContractObjective atRequired = RowByKey(PestControlObjectiveLines.Build(true, 3, 3), PestControlObjectiveLines.TrapKey);
            Assert(atRequired.IsComplete, "Capture row did not complete at 3 of 3.");
            Assert(atRequired.Total == 3, "Capture row total moved when the count was met.");

            MoonContractObjective pastRequired = RowByKey(PestControlObjectiveLines.Build(true, 5, 3), PestControlObjectiveLines.TrapKey);
            Assert(pastRequired.IsComplete, "Capture row did not complete at 5 of 3.");
            Assert(pastRequired.Total == 3, "Capture row total grew with the captures.");

            Assert(RowByKey(PestControlObjectiveLines.Build(true, 0, 0), PestControlObjectiveLines.TrapKey).Total == PestControlCaptureProgress.MinRequired,
                "A zero requirement did not give a one-capture row.");
            Assert(RowByKey(PestControlObjectiveLines.Build(true, 0, 99), PestControlObjectiveLines.TrapKey).Total == PestControlCaptureProgress.MaxRequired,
                "A 99 requirement did not cap the row at eight.");

            foreach (int captured in new[] { 0, 1, 3, 8 })
            {
                Assert(!RowByKey(PestControlObjectiveLines.Build(false, captured, 3), PestControlObjectiveLines.LocateKey).IsComplete,
                    $"Locate row completed without discovery at {captured} captured.");
                Assert(RowByKey(PestControlObjectiveLines.Build(true, captured, 3), PestControlObjectiveLines.LocateKey).IsComplete,
                    $"Locate row did not complete once discovered at {captured} captured.");
            }
        }

        /// <summary>
        /// #1878. Covers <c>ContractConfigRules.ParseTierIntMap</c> plus the Pest clamp, not
        /// <c>RiskTierTable</c>'s own clamp: whatever a player types into the per-tier capture
        /// count, an unparsable entry is skipped rather than guessed, and every value the parse
        /// returns clamps into 1..8 through <c>ClampRequired</c> and <c>ResolveRequired</c>.
        /// </summary>
        private static void ParsedConfigTierValuesClampCapturesRequired()
        {
            var cases = new (string Config, char[] Absent)[]
            {
                ("D=0, C=-3, B=99, A=abc, S=", new[] { 'A', 'S' }),
                ("C=2147483647, S=-2147483648", new char[0]),
                ("garbage", new[] { 'D', 'C', 'B', 'A', 'S' }),
                ("", new[] { 'D', 'C', 'B', 'A', 'S' }),
                (null, new[] { 'D', 'C', 'B', 'A', 'S' }),
                ("D=1;C=2", new[] { 'D', 'C' }),
                ("D=1.5, C=99999999999, B=0x3", new[] { 'D', 'C', 'B' }),
            };

            foreach (var entry in cases)
            {
                Dictionary<char, int> parsed = ContractConfigRules.ParseTierIntMap(entry.Config);
                foreach (char tier in entry.Absent)
                    Assert(!parsed.ContainsKey(tier), $"Config '{entry.Config}' produced a value for unparsable tier {tier}.");

                foreach (KeyValuePair<char, int> pair in parsed)
                {
                    int clamped = PestControlCaptureProgress.ClampRequired(pair.Value);
                    int resolved = PestControlCaptureProgress.ResolveRequired(pair.Value, pair.Value);
                    Assert(clamped >= 1 && clamped <= 8, $"Config '{entry.Config}' tier {pair.Key}={pair.Value} clamps to {clamped}.");
                    Assert(resolved >= 1 && resolved <= 8, $"Config '{entry.Config}' tier {pair.Key}={pair.Value} resolves to {resolved}.");
                }
            }
        }

        /// <summary>
        /// #1702 S7. A capture of two creatures zaps both. The one that can die is killed when the
        /// window ends and despawned after the grace; the one that cannot is despawned at the end.
        /// Custody ends at the zap, and nothing is owed once both are gone.
        /// </summary>
        private static void CaptureZapsAndRemovesEveryContainedCreature()
        {
            var spider = new FakeEnemy(canDie: true);
            var blob = new FakeEnemy(canDie: false);
            var contained = new List<FakeSpecimen> { new FakeSpecimen(spider), new FakeSpecimen(blob) };
            var credited = new List<FakeEnemy> { spider, blob };
            var ledger = new PestControlZapLedger<FakeEnemy>();
            var targets = new List<FakeEnemy>();

            int collected = PestControlZapLedger<FakeEnemy>.CollectZapTargets(contained, specimen => specimen.Enemy, credited, targets);
            Assert(contained.Count == 0, "The zap did not take every specimen out of custody.");
            Assert(collected == 2 && targets.Count == 2,
                $"The zap listed {targets.Count} targets for two creatures both in custody and credited, not one each.");

            const float start = 10f;
            float duration = PestControlZapTimeline.ZapDurationSeconds;
            float grace = PestControlZapTimeline.KillDespawnGraceSeconds;
            // Vanilla's delayed death work runs on the corpse and dies with it: the Butler's knife and
            // hornets come 1.1 s after the kill (ButlerBlowUpAndPop), the Nutcracker's shells 1.2 s
            // after it (spawnShotgunShellsOnDelay).
            Assert(grace > 1.2f,
                $"The {grace:0.0#}s kill-to-despawn grace despawns the corpse before vanilla's delayed death drops (1.2 s).");
            Assert(BeginZap(ledger, targets[0], start) == PestControlZapRemoval.Kill,
                "A creature that can die is not removed by a kill.");
            Assert(BeginZap(ledger, targets[1], start) == PestControlZapRemoval.Despawn,
                "A creature that cannot die is not removed by a despawn.");
            Assert(ledger.Count == 2, "Two captured creatures did not start two zaps.");

            StepZaps(ledger, start + duration - 0.01f);
            Assert(spider.Kills == 0 && blob.Despawns == 0, "A creature was removed before its zap window ended.");

            StepZaps(ledger, start + duration);
            Assert(spider.Kills == 1 && spider.Despawns == 0,
                "The creature that can die was not killed, and only killed, when the window ended.");
            Assert(blob.Despawns == 1 && blob.Kills == 0,
                "The creature that cannot die was not despawned when the window ended.");

            StepZaps(ledger, start + duration + grace - 0.01f);
            Assert(spider.Despawns == 0, "The killed creature was despawned before the grace ran out.");

            StepZaps(ledger, start + duration + grace);
            Assert(spider.Despawns == 1, "The killed creature was never despawned.");
            Assert(ledger.Count == 0, "The zap ledger still owes steps after both creatures were removed.");
        }

        /// <summary>#1702 S7. canDie=false: one despawn at the window end, never a kill.</summary>
        private static void UndyingCreatureIsDespawnedNeverKilled()
        {
            var blob = new FakeEnemy(canDie: false);
            var ledger = new PestControlZapLedger<FakeEnemy>();
            const float start = 3f;
            const float tick = 1f / 60f;
            float duration = PestControlZapTimeline.ZapDurationSeconds;
            Assert(BeginZap(ledger, blob, start) == PestControlZapRemoval.Despawn,
                "A creature that cannot die is not removed by a despawn.");

            float despawnedAt = -1f;
            // Ten seconds of frames: well past the grace a kill would have waited.
            for (int frame = 0; frame <= 600; frame++)
            {
                float now = start + frame * tick;
                StepZaps(ledger, now);
                if (despawnedAt < 0f && blob.Despawns > 0)
                    despawnedAt = now;
            }

            Assert(blob.Kills == 0, "A creature that cannot die was sent a kill.");
            Assert(blob.Despawns == 1, $"The creature that cannot die was despawned {blob.Despawns} times, not once.");
            Assert(despawnedAt >= start + duration && despawnedAt < start + duration + tick * 1.5f,
                $"The creature that cannot die was despawned at {despawnedAt - start:0.000}s, not when its {duration:0.0}s window ended.");
            Assert(ledger.Count == 0, "The zap ledger still owes steps after the despawn.");
        }

        /// <summary>
        /// #1702 S7. The beams are taken from the pool for exactly the zap window and all go back
        /// when it ends or the body is destroyed; a second zap reuses them. The body keeps full
        /// size until the last third, then shrinks to the floor scale and stays there.
        /// </summary>
        private static void ZapBeamsLiveOnlyForTheWindow()
        {
            var made = new List<FakeBeam>();
            var pool = new PestControlZapPool<FakeBeam>(
                () =>
                {
                    var beam = new FakeBeam();
                    made.Add(beam);
                    return beam;
                },
                beam => beam.Visible = true,
                beam => beam.Visible = false);
            var run = new PestControlZapRun<FakeBeam>();
            float duration = PestControlZapTimeline.ZapDurationSeconds;
            int beams = PestControlZapTimeline.BeamsPerZap;

            run.Begin(pool, 0f, duration);
            Assert(pool.ActiveCount == beams && pool.CreatedCount == beams,
                $"A zap drew {pool.ActiveCount} beams, not {beams}.");
            for (int frame = 0; ; frame++)
            {
                float t = frame * 0.05f;
                if (t >= duration)
                    break;

                Assert(run.Tick(pool, t, bodyGone: false), $"The zap stopped drawing early, at {t:0.00}s.");
                Assert(pool.ActiveCount == beams && made.TrueForAll(beam => beam.Visible),
                    $"A beam went missing mid-zap at {t:0.00}s.");
            }

            Assert(!run.Tick(pool, duration, bodyGone: false), "The zap was still drawing when its window ended.");
            Assert(pool.ActiveCount == 0 && made.TrueForAll(beam => !beam.Visible), "A beam outlived its zap.");

            run.Begin(pool, 5f, duration);
            Assert(pool.CreatedCount == beams && pool.ActiveCount == beams,
                "A second zap built new beams instead of reusing the first zap's.");
            Assert(!run.Tick(pool, 5f + duration * 0.5f, bodyGone: true), "The zap kept drawing after its body was destroyed.");
            Assert(pool.ActiveCount == 0 && made.TrueForAll(beam => !beam.Visible), "A beam outlived its destroyed body.");

            float scaleOut = duration * PestControlZapTimeline.ScaleOutStartFraction;
            Assert(PestControlZapTimeline.ScaleFactor(0f, duration) == 1f
                   && PestControlZapTimeline.ScaleFactor(scaleOut - 0.01f, duration) == 1f,
                "The body shrank before the last third of the zap.");
            float previous = 1f;
            for (int step = 0; step <= 20; step++)
            {
                float scale = PestControlZapTimeline.ScaleFactor(scaleOut + (duration - scaleOut) * step / 20f, duration);
                Assert(scale <= previous, "The body grew again during the scale-out.");
                previous = scale;
            }

            float midway = PestControlZapTimeline.ScaleFactor((scaleOut + duration) * 0.5f, duration);
            Assert(midway < 1f && midway > PestControlZapTimeline.MinScale, "The body does not shrink progressively.");
            Assert(PestControlZapTimeline.ScaleFactor(duration, duration) == PestControlZapTimeline.MinScale
                   && PestControlZapTimeline.ScaleFactor(duration + 5f, duration) == PestControlZapTimeline.MinScale,
                "The body is not held at the floor scale once the zap ends.");
            Assert(PestControlZapTimeline.ScaleFactor(duration, duration) > 0f,
                "The zapped body reaches zero scale, which degenerates its colliders.");
        }

        /// <summary>
        /// #1878 D19, D29. The strobe opens on white and alternates white and black every half cycle of
        /// <see cref="PestControlZapTimeline.ElectrocuteFlashHz"/> for the whole window, never faster
        /// than three full cycles a second. Every run lasts half a cycle except the last, which takes
        /// the window's remainder: at least half a cycle and less than a whole one, so the colour shown
        /// before the restore is never cut to a sliver.
        /// </summary>
        private static void ElectrocutionStrobeAlternatesAtItsRate()
        {
            float hz = PestControlZapTimeline.ElectrocuteFlashHz;
            float duration = PestControlZapTimeline.ZapDurationSeconds;
            Assert(hz > 0f && hz <= 3f, $"The strobe runs at {hz} Hz, over three flashes a second.");
            Assert(PestControlZapTimeline.IsFlashWhite(0f, duration), "The strobe does not open on white.");

            const float step = 0.0005f;
            float half = 0.5f / hz;
            bool shown = PestControlZapTimeline.IsFlashWhite(0f, duration);
            float runStart = 0f;
            int changes = 0;
            bool sawBlack = false;
            for (float t = step; t < duration; t += step)
            {
                bool white = PestControlZapTimeline.IsFlashWhite(t, duration);
                sawBlack |= !white;
                if (white == shown)
                    continue;

                Assert(Math.Abs(t - runStart - half) <= step * 2f,
                    $"A {(shown ? "white" : "black")} run lasted {t - runStart:0.0000}s, not {half:0.0000}s.");
                shown = white;
                runStart = t;
                changes++;
            }

            float last = duration - runStart;
            Assert(last >= half - step * 2f && last < 2f * half,
                $"The last {(shown ? "white" : "black")} run before the restore lasted {last:0.0000}s, not between {half:0.0000}s and {2f * half:0.0000}s.");
            Assert(sawBlack, "The strobe never showed black.");
            int expected = (int)Math.Floor(duration * hz * 2f) - 1;
            Assert(changes == expected, $"The strobe changed colour {changes} times in a zap, not {expected}.");
        }

        /// <summary>
        /// #1878 D20. The pile's diameter follows the creature's footprint between the named minimum
        /// and maximum (an unknown footprint gets the minimum), and the pile grows only while the
        /// body collapses: nothing before, full size when the body reaches the floor scale, held after.
        /// </summary>
        private static void AshPileSizedWithinBoundsAndGrowsWithCollapse()
        {
            float min = PestControlZapTimeline.AshPileMinDiameter;
            float max = PestControlZapTimeline.AshPileMaxDiameter;
            Assert(min > 0f && min < max, "The pile's size bounds are empty.");
            Assert(PestControlZapTimeline.AshPileDiameter(0f) == min && PestControlZapTimeline.AshPileDiameter(-1f) == min
                   && PestControlZapTimeline.AshPileDiameter(float.NaN) == min,
                "A creature with no footprint got a pile other than the smallest.");
            Assert(PestControlZapTimeline.AshPileDiameter(50f) == max, "A huge creature's pile was not capped.");

            float inside = (min + max) * 0.5f / PestControlZapTimeline.AshPileFootprintFraction;
            Assert(Math.Abs(PestControlZapTimeline.AshPileDiameter(inside) - inside * PestControlZapTimeline.AshPileFootprintFraction) < 1e-5f,
                "A mid-sized creature's pile does not follow its footprint.");
            float previous = 0f;
            for (int i = 0; i <= 100; i++)
            {
                float diameter = PestControlZapTimeline.AshPileDiameter(i * 0.05f);
                Assert(diameter >= min && diameter <= max, $"A {i * 0.05f:0.00} m creature got a {diameter:0.00} m pile.");
                Assert(diameter >= previous, "A larger creature got a smaller pile.");
                previous = diameter;
            }

            float duration = PestControlZapTimeline.ZapDurationSeconds;
            float collapse = PestControlZapTimeline.ScaleOutStart(duration);
            Assert(PestControlZapTimeline.AshPileGrowth(0f, duration) == 0f
                   && PestControlZapTimeline.AshPileGrowth(collapse - 0.01f, duration) == 0f,
                "The pile grew before the body began to collapse.");
            float grown = 0f;
            for (int step = 0; step <= 20; step++)
            {
                float t = collapse + (duration - collapse) * step / 20f;
                float growth = PestControlZapTimeline.AshPileGrowth(t, duration);
                Assert(growth >= grown, "The pile shrank during the collapse.");
                grown = growth;
            }

            float midway = PestControlZapTimeline.AshPileGrowth((collapse + duration) * 0.5f, duration);
            Assert(midway > 0f && midway < 1f, "The pile does not grow progressively.");
            Assert(PestControlZapTimeline.AshPileGrowth(duration, duration) == 1f
                   && PestControlZapTimeline.AshPileGrowth(duration + 60f, duration) == 1f
                   && PestControlZapTimeline.ScaleFactor(duration, duration) == PestControlZapTimeline.MinScale,
                "The pile is not full size once the body is gone.");
        }

        /// <summary>
        /// #1702 S7. Nothing is zapped twice: a dead creature and one already in flight are
        /// refused, and a later capture never restarts a zap on the first zap's corpse.
        /// </summary>
        private static void DeadOrInFlightCreatureIsNeverZappedAgain()
        {
            var ledger = new PestControlZapLedger<FakeEnemy>();
            float duration = PestControlZapTimeline.ZapDurationSeconds;
            float grace = PestControlZapTimeline.KillDespawnGraceSeconds;

            var corpse = new FakeEnemy(canDie: true) { Dead = true };
            Assert(!ledger.TryBegin(corpse, corpse.IsGone, corpse.CanDie, 0f, duration, out _),
                "A dead creature started a zap.");

            var spider = new FakeEnemy(canDie: true);
            const float start = 20f;
            BeginZap(ledger, spider, start);
            Assert(!ledger.TryBegin(spider, spider.IsGone, spider.CanDie, start + 0.5f, duration, out _),
                "A creature already being zapped started a second zap.");
            Assert(ledger.Count == 1, "A refused zap was still booked.");

            StepZaps(ledger, start + duration);
            Assert(spider.Dead && spider.Despawns == 0, "The first zap did not kill its creature at the window end.");

            // A second capture inside the grace still finds the corpse in the cage.
            var rat = new FakeEnemy(canDie: true);
            var contained = new List<FakeSpecimen> { new FakeSpecimen(spider), new FakeSpecimen(rat) };
            int started = CaptureAndZap(ledger, contained, new List<FakeEnemy> { spider, rat }, start + duration + 0.2f);
            Assert(started == 1 && ledger.IsZapping(rat), "The second capture did not zap only the live newcomer.");

            StepZaps(ledger, start + duration + grace);
            Assert(spider.Despawns == 1, "The first zap's corpse was never despawned.");

            // And one after the first zap has completed.
            contained.Add(new FakeSpecimen(spider));
            started = CaptureAndZap(ledger, contained, new List<FakeEnemy> { spider }, start + duration + grace + 0.1f);
            Assert(started == 0, "A capture after the zap completed started a zap on its corpse.");
            Assert(spider.Kills == 1 && spider.Despawns == 1, "The first zap's creature was removed more than once.");
        }

        /// <summary>
        /// #1702 S7. A lever pull during the capture beat lets every creature out of custody before
        /// the credit lands, but the beat still credits each caught creature that is alive, and
        /// credited means zapped: the credited set alone starts exactly one zap per creature, the
        /// ones that can die are killed at the window end and despawned after the grace, the one
        /// that cannot is only despawned, and the one that died during the beat is neither credited
        /// nor zapped.
        /// </summary>
        private static void CreditedCreatureIsZappedAfterEarlyLeverPull()
        {
            var spider = new FakeEnemy(canDie: true);
            var hoarder = new FakeEnemy(canDie: true);
            var blob = new FakeEnemy(canDie: false);
            var casualty = new FakeEnemy(canDie: true);
            var captured = new List<FakeEnemy> { spider, hoarder, blob, casualty };
            var contained = new List<FakeSpecimen>();
            foreach (FakeEnemy enemy in captured)
                contained.Add(new FakeSpecimen(enemy));

            // During the beat one creature dies, then the lever is pulled and the release empties
            // custody before the credit.
            casualty.Dead = true;
            contained.Clear();

            var ledger = new PestControlZapLedger<FakeEnemy>();
            const float start = 7f;
            float duration = PestControlZapTimeline.ZapDurationSeconds;
            float grace = PestControlZapTimeline.KillDespawnGraceSeconds;
            int started = CaptureAndZap(ledger, contained, captured, start);
            Assert(captured.Count == 3 && !captured.Contains(casualty),
                "The capture did not credit exactly the creatures alive after the beat.");
            Assert(started == 3 && ledger.Count == 3
                   && ledger.IsZapping(spider) && ledger.IsZapping(hoarder) && ledger.IsZapping(blob),
                $"An early lever pull left credited creatures unzapped: {started} of 3 zaps started.");
            Assert(!ledger.IsZapping(casualty), "A creature that died during the beat was zapped.");

            Assert(CaptureAndZap(ledger, contained, captured, start + 0.1f) == 0 && ledger.Count == 3,
                "A credited creature started a second zap.");

            StepZaps(ledger, start + duration - 0.01f);
            Assert(spider.Kills + hoarder.Kills + blob.Despawns == 0,
                "A released creature was removed before its zap window ended.");

            StepZaps(ledger, start + duration);
            Assert(spider.Kills == 1 && hoarder.Kills == 1 && spider.Despawns == 0 && hoarder.Despawns == 0,
                "A released creature that can die was not killed, and only killed, when its window ended.");
            Assert(blob.Despawns == 1 && blob.Kills == 0,
                "The released creature that cannot die was not despawned when its window ended.");

            StepZaps(ledger, start + duration + grace - 0.01f);
            Assert(spider.Despawns == 0 && hoarder.Despawns == 0,
                "A killed released creature was despawned before the grace ran out.");

            StepZaps(ledger, start + duration + grace);
            Assert(spider.Despawns == 1 && hoarder.Despawns == 1,
                "A killed released creature was not despawned when the grace ran out.");
            Assert(spider.Kills == 1 && hoarder.Kills == 1 && blob.Kills == 0 && blob.Despawns == 1,
                "A released creature was removed more than once.");
            Assert(casualty.Kills == 0 && casualty.Despawns == 0,
                "The creature that died during the beat was removed by the zap.");
            Assert(ledger.Count == 0, "The zap ledger still owes steps after every credited creature was removed.");
        }

        private static PestControlZapRemoval BeginZap(PestControlZapLedger<FakeEnemy> ledger, FakeEnemy enemy, float now)
        {
            bool started = ledger.TryBegin(
                enemy, enemy.IsGone, enemy.CanDie, now, PestControlZapTimeline.ZapDurationSeconds, out PestControlZapRemoval removal);
            Assert(started, "A live creature was refused a zap.");
            return removal;
        }

        /// <summary>One host frame: run every removal step due at <paramref name="now"/>.</summary>
        private static void StepZaps(PestControlZapLedger<FakeEnemy> ledger, float now)
        {
            var steps = new List<PestControlZapDue<FakeEnemy>>();
            ledger.CollectDue(now, enemy => enemy.Despawned, steps);
            foreach (PestControlZapDue<FakeEnemy> step in steps)
                step.Enemy.Apply(step.Action);
        }

        /// <summary>
        /// A capture as the controller resolves it after the beat: narrow <paramref name="captured"/>
        /// to the credited set (alive), then zap everything still in custody plus that set, each once.
        /// Returns how many zaps started.
        /// </summary>
        private static int CaptureAndZap(
            PestControlZapLedger<FakeEnemy> ledger, List<FakeSpecimen> contained, List<FakeEnemy> captured, float now)
        {
            PestControlZapLedger<FakeEnemy>.KeepCredited(captured, enemy => !enemy.IsGone);
            var targets = new List<FakeEnemy>();
            PestControlZapLedger<FakeEnemy>.CollectZapTargets(contained, specimen => specimen.Enemy, captured, targets);
            int started = 0;
            foreach (FakeEnemy enemy in targets)
            {
                if (ledger.TryBegin(enemy, enemy.IsGone, enemy.CanDie, now, PestControlZapTimeline.ZapDurationSeconds, out _))
                    started++;
            }

            return started;
        }

        private sealed class FakeEnemy
        {
            internal FakeEnemy(bool canDie)
            {
                CanDie = canDie;
            }

            internal bool CanDie { get; }

            internal bool Dead { get; set; }

            internal bool Despawned { get; private set; }

            internal int Kills { get; private set; }

            internal int Despawns { get; private set; }

            /// <summary>What the controller passes as gone: dead, destroyed or despawned.</summary>
            internal bool IsGone => Dead || Despawned;

            internal void Apply(PestControlZapAction action)
            {
                if (action == PestControlZapAction.Kill)
                {
                    Kills++;
                    Dead = true;
                }
                else if (action == PestControlZapAction.Despawn)
                {
                    Despawns++;
                    Despawned = true;
                }
            }
        }

        private sealed class FakeSpecimen
        {
            internal FakeSpecimen(FakeEnemy enemy)
            {
                Enemy = enemy;
            }

            internal FakeEnemy Enemy { get; }
        }

        private sealed class FakeBeam
        {
            internal bool Visible { get; set; }
        }

        private static void PreparedPosesAreTakenWithoutResolving()
        {
            var holder = new PestControlPreparedPoses<object, List<string>>();
            object dungeon = new object();
            var poses = new List<string> { "pose" };
            holder.Prepare(dungeon, poses);
            int resolves = 0;
            List<string> taken = holder.TakeOrResolve(dungeon, () => { resolves++; return new List<string>(); }, out bool prepared);
            Assert(prepared, "Poses prepared for the current dungeon were not reported prepared.");
            Assert(resolves == 0, "The landed build resolved poses that were already prepared.");
            Assert(ReferenceEquals(taken, poses), "The landed build did not receive the prepared poses.");
        }

        private static void PreparedPosesOfAnotherDungeonAreResolved()
        {
            var holder = new PestControlPreparedPoses<object, List<string>>();
            holder.Prepare(new object(), new List<string> { "stale" });
            var fresh = new List<string> { "fresh" };
            List<string> taken = holder.TakeOrResolve(new object(), () => fresh, out bool prepared);
            Assert(!prepared, "Poses prepared for another dungeon were reported prepared.");
            Assert(ReferenceEquals(taken, fresh), "A stale prepared set was used for a different dungeon.");
        }

        private static void PreparedPosesAreHandedOverOnce()
        {
            var holder = new PestControlPreparedPoses<object, List<string>>();
            object dungeon = new object();
            holder.Prepare(dungeon, new List<string> { "pose" });
            holder.TakeOrResolve(dungeon, () => null, out _);
            int resolves = 0;
            holder.TakeOrResolve(dungeon, () => { resolves++; return null; }, out bool prepared);
            Assert(!prepared && resolves == 1, "A second landing took the first landing's prepared poses.");
        }

        private static void ClearedPreparedPosesAreResolved()
        {
            var holder = new PestControlPreparedPoses<object, List<string>>();
            object dungeon = new object();
            holder.Prepare(dungeon, new List<string> { "pose" });
            holder.Clear();
            int resolves = 0;
            holder.TakeOrResolve(dungeon, () => { resolves++; return null; }, out bool prepared);
            Assert(!prepared && resolves == 1, "A cleared prepared set was still handed over.");
        }

        private static void PreparedNullPosesStayPrepared()
        {
            var holder = new PestControlPreparedPoses<object, List<string>>();
            object dungeon = new object();
            holder.Prepare(dungeon, null);
            int resolves = 0;
            List<string> taken = holder.TakeOrResolve(dungeon, () => { resolves++; return new List<string>(); }, out bool prepared);
            Assert(prepared && resolves == 0 && taken == null, "A flow with no pest records was resolved again at landing.");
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
    }
}
