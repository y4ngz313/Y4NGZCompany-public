using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts.ShadowRaid;
using static Checks;

namespace ShadowRaidLifecycleChecks
{
    /// <summary>
    /// #949 S11H U1. Headless checks for the Shadow Raid round token: which spawned objects
    /// belong to the round that is running now, and which containers the reward stage is
    /// allowed to configure a cache into.
    ///
    /// The production wrappers (ShadowRaidContract, BreachContainerController,
    /// ShadowRaidCargoCrate) are Unity and netcode bound, so this fixture compiles the pure
    /// registry file only and drives the token directly, exactly the way
    /// BreachContainerFitChecks compiles BreachContainerFitMath.cs on its own.
    ///
    /// The 2026-09-10 Test 3 chain this pins: an Assurance container and its crate survived
    /// the round reset into March, the March reward stage found the orphan as the only live
    /// container, put drive 403 into the Assurance crate and latched itself done, so March's
    /// own containers never received a cache.
    /// </summary>
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            // Order matters: L1 asserts the absolute round number, so it must run first in a
            // fresh process, where the token is still the starting 1.
            Run("L1 a reset ends the round every object was stamped with", StaleObjectsDieWithTheRound);
            Run("L2 only this round's objects are live", OnlyThisRoundsObjectsAreLive);
            Run("L3 the reward stage never reaches a container this round did not place", RewardStageIgnoresTheOrphan);
            Run("L4 an empty reset is empty and the token never goes backwards", EmptyResetsNeverDecrement);
            Run("L5 raid bugs retire without inventing ambient enemies", RaidBugRetirement);
            Run("L6 door opening before stocking waits for eligibility", EarlyDoorOpening);
            Run("L7 objective and stale doors never roll", IneligibleDoors);
            Run("L8 zero and hundred percent are exact and opening is idempotent", ChanceAndRepeatedOpening);
            Run("L9 two doors drain on distinct frames and reset cancels pending work", ThrottleAndReset);
            Run("L10 configured copy counts survive retries and release exactly once", CopyCounts);

            if (_failed == 0)
            {
                Console.WriteLine($"Shadow Raid lifecycle checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Shadow Raid lifecycle checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        /// <summary>
        /// L1: a container and its crate registered in round 1 are dead the moment the run
        /// resets, the stale set names both by kind, and the token has advanced exactly once.
        /// </summary>
        private static void StaleObjectsDieWithTheRound()
        {
            const ulong containerA1 = 310UL;
            const ulong crateC1 = 311UL;

            Assert(ShadowRaidRoundRegistry.CurrentRound == 1,
                $"The registry did not start at round 1 (round={ShadowRaidRoundRegistry.CurrentRound}).");

            ShadowRaidRoundRegistry.Register(containerA1, ShadowRaidObjectKind.Container);
            ShadowRaidRoundRegistry.Register(crateC1, ShadowRaidObjectKind.Crate);
            Assert(ShadowRaidRoundRegistry.IsLive(containerA1), "A container registered this round is not live.");
            Assert(ShadowRaidRoundRegistry.IsLive(crateC1), "A crate registered this round is not live.");

            ShadowRaidStaleRoundObjects stale = ShadowRaidRoundRegistry.BeginNewRound();

            Assert(!ShadowRaidRoundRegistry.IsLive(containerA1),
                "The previous round's container is still live after the run reset.");
            Assert(!ShadowRaidRoundRegistry.IsLive(crateC1),
                "The previous round's crate is still live after the run reset.");
            Assert(stale.Count == 2, $"The stale set does not hold both objects (count={stale.Count}).");
            Assert(stale.Containers.Count == 1 && stale.Containers[0] == containerA1,
                "The stale set does not name the previous round's container under Containers.");
            Assert(stale.Crates.Count == 1 && stale.Crates[0] == crateC1,
                "The stale set does not name the previous round's crate under Crates.");
            Assert(stale.Drives.Count == 0 && stale.Drills.Count == 0,
                "The stale set invented a drive or a drill that was never registered.");
            Assert(ShadowRaidRoundRegistry.CurrentRound == 2,
                $"The round token did not advance exactly once (round={ShadowRaidRoundRegistry.CurrentRound}).");
        }

        /// <summary>
        /// L2: the round after L1 places one container of its own. The live set is exactly that
        /// container. On a registry with no token the Assurance orphan is still in it, which is
        /// the state the March run was in.
        /// </summary>
        private static void OnlyThisRoundsObjectsAreLive()
        {
            const ulong containerB1 = 405UL;

            ShadowRaidRoundRegistry.Register(containerB1, ShadowRaidObjectKind.Container);

            List<ulong> live = ShadowRaidRoundRegistry.GetLiveIds();
            Assert(live.Count == 1, $"The live set is not this round's single container (count={live.Count}).");
            Assert(live.Contains(containerB1), "This round's own container is not in the live set.");
            Assert(!live.Contains(310UL), "The previous round's container is still in the live set.");
        }

        /// <summary>
        /// L3: the rule the reward stage runs on. The candidate set is this round's own
        /// placement result intersected with what is still live, so a round that placed
        /// nothing has no candidate even when a live orphan is standing in the scene. This is
        /// the exact substitution the fix makes: a global snapshot for a placement result.
        /// </summary>
        private static void RewardStageIgnoresTheOrphan()
        {
            const ulong orphanFromAnotherRound = 310UL;
            const ulong containerB1 = 405UL;
            const ulong containerB2 = 406UL;

            var emptyPlacement = new List<ulong>();
            var liveWithOrphan = new List<ulong> { orphanFromAnotherRound, containerB1 };
            List<ulong> noCandidates = ShadowRaidRoundRegistry.RewardCandidates(emptyPlacement, liveWithOrphan);
            Assert(noCandidates.Count == 0,
                $"A round that placed no container still offered the reward stage {noCandidates.Count} candidate(s).");

            ShadowRaidRoundRegistry.Register(containerB2, ShadowRaidObjectKind.Container);
            var placement = new List<ulong> { containerB1, containerB2 };
            List<ulong> candidates = ShadowRaidRoundRegistry.RewardCandidates(placement, liveWithOrphan);
            Assert(!candidates.Contains(orphanFromAnotherRound),
                "The reward stage still offered a container this round did not place.");
            Assert(candidates.Count == 1 && candidates[0] == containerB1,
                "The reward stage candidates are not this round's placed containers that are still live.");

            var liveWithBoth = new List<ulong> { containerB1, containerB2 };
            List<ulong> both = ShadowRaidRoundRegistry.RewardCandidates(placement, liveWithBoth);
            Assert(both.Count == 2 && both[0] == containerB1 && both[1] == containerB2,
                "The reward stage candidates do not keep the placement order.");
        }

        /// <summary>
        /// L4: the two resets a disconnect and the following ship landing produce back to back
        /// have nothing to say and never wind the token back.
        /// </summary>
        private static void EmptyResetsNeverDecrement()
        {
            ShadowRaidRoundRegistry.BeginNewRound();
            int afterDrain = ShadowRaidRoundRegistry.CurrentRound;

            ShadowRaidStaleRoundObjects first = ShadowRaidRoundRegistry.BeginNewRound();
            Assert(first.Count == 0, $"An empty reset reported {first.Count} stale object(s).");
            Assert(ShadowRaidRoundRegistry.CurrentRound == afterDrain + 1,
                "The first empty reset did not advance the round token by one.");

            ShadowRaidStaleRoundObjects second = ShadowRaidRoundRegistry.BeginNewRound();
            Assert(second.Count == 0, $"A second empty reset reported {second.Count} stale object(s).");
            Assert(second.Containers.Count == 0 && second.Crates.Count == 0
                   && second.Drives.Count == 0 && second.Drills.Count == 0,
                "A second empty reset produced a non-empty kind bucket.");
            Assert(ShadowRaidRoundRegistry.CurrentRound == afterDrain + 2,
                $"The round token decremented or stalled (round={ShadowRaidRoundRegistry.CurrentRound}, expected={afterDrain + 2}).");
        }
        private static void RaidBugRetirement()
        {
            ShadowRaidRoundRegistry.BeginNewRound();
            ShadowRaidRoundRegistry.Register(800, ShadowRaidObjectKind.HoardingBug);
            ShadowRaidRoundRegistry.Register(801, ShadowRaidObjectKind.Drive);
            ShadowRaidRoundRegistry.Register(802, ShadowRaidObjectKind.Drill);
            Assert(ShadowRaidRoundRegistry.TryGetKind(800, out var kind) && kind == ShadowRaidObjectKind.HoardingBug,
                "Owned bug lost its classification.");
            var stale = ShadowRaidRoundRegistry.BeginNewRound();
            Assert(stale.Count == 3 && stale.HoardingBugs.Count == 1 && stale.HoardingBugs[0] == 800,
                "Purge inventory must include only the registered bug.");
            Assert(stale.Drives.Count == 1 && stale.Drills.Count == 1, "Existing kinds changed.");
            Assert(!ShadowRaidRoundRegistry.IsLive(800) && !ShadowRaidRoundRegistry.IsLive(900),
                "Old or ambient bug became live.");
            Assert(ShadowRaidRoundRegistry.BeginNewRound().Count == 0, "Double reset retained an enemy.");
        }

        private static void EarlyDoorOpening()
        {
            var policy = new ShadowRaidContainerEncounters();
            policy.Open(1);
            Assert(!policy.Roll(1, true, 100, 0), "Unstocked door rolled.");
            policy.Stock(1, false);
            Assert(policy.Roll(1, true, 100, 1), "Stocking did not resolve the pending open.");
            Assert(policy.TryTake(1, true, out var id) && id == 1, "Eligible door lost its request.");
        }

        private static void IneligibleDoors()
        {
            var policy = new ShadowRaidContainerEncounters();
            policy.Open(1);
            policy.Stock(1, true);
            policy.Open(2);
            policy.Stock(2, false);
            Assert(!policy.Roll(1, true, 100, 0), "Objective requested a bug.");
            Assert(!policy.Roll(2, false, 100, 0), "Stale container requested a bug.");
            Assert(!policy.TryTake(1, true, out _), "Ineligible door left queued work.");
        }

        private static void ChanceAndRepeatedOpening()
        {
            var policy = new ShadowRaidContainerEncounters();
            policy.Stock(1, false);
            policy.Open(1);
            Assert(!policy.Roll(1, true, 0, 0), "Zero percent spawned.");
            Assert(!policy.Roll(1, true, 100, 0), "Failed roll was repeated.");
            policy.Stock(2, false);
            policy.Open(2);
            Assert(policy.Roll(2, true, 100, 1), "Hundred percent failed at upper roll boundary.");
            policy.Open(2);
            policy.Stock(2, false);
            Assert(!policy.Roll(2, true, 100, 0), "Repeated door or override spawned twice.");
            Assert(policy.TryTake(1, true, out var id) && id == 2, "Wrong door queued.");
            Assert(!policy.TryTake(2, true, out _), "Duplicate request remained.");
            policy.Stock(3, false); policy.Open(3);
            policy.Stock(4, false); policy.Open(4);
            Assert(policy.Roll(3, true, 25, 0.2499), "Roll below percentage boundary failed.");
            Assert(!policy.Roll(4, true, 25, 0.25), "Roll at exclusive percentage boundary succeeded.");
        }

        private static void ThrottleAndReset()
        {
            var policy = new ShadowRaidContainerEncounters();
            for (ulong id = 1; id <= 2; id++)
            {
                policy.Stock(id, false); policy.Open(id); policy.Roll(id, true, 100, 0);
            }
            Assert(!policy.TryTake(1, false, out _), "Inactive/client/departing runtime consumed work.");
            Assert(policy.TryTake(1, true, out var first) && first == 1, "First request missing.");
            Assert(!policy.TryTake(1, true, out _), "Two enemies drained in one frame.");
            Assert(policy.TryTake(2, true, out var second) && second == 2, "Second request missing next frame.");
            policy.Stock(3, false); policy.Open(3); policy.Roll(3, true, 100, 0);
            policy.Reset(); policy.Reset();
            Assert(!policy.TryTake(3, true, out _), "Reset retained queued work.");
            Assert(!policy.NeedsRoll(3, true), "Reset retained stocking/open state.");
        }

        private static void CopyCounts()
        {
            var copies = new ShadowRaidLootCopies();
            copies.Configure(3);
            copies.Configure(20);
            Assert(copies.Remaining == 2, "Retry changed the selected count or counted the slot twice.");
            copies.CommitSpawn();
            Assert(copies.Remaining == 1 && copies.Released == 1, "One spawn did not consume exactly one copy.");
            copies.CommitSpawn(); copies.CommitSpawn();
            Assert(copies.Remaining == 0 && copies.Released == 2, "Copy release duplicated or underflowed.");
            var large = new ShadowRaidLootCopies();
            large.Configure(int.MaxValue);
            Assert(large.Remaining == int.MaxValue - 1, "Large configured count was truncated.");
            large.CommitSpawn(); large.Cancel();
            Assert(large.Remaining == 0 && large.Released == 1, "Despawn cancellation created or retained copies.");
            var single = new ShadowRaidLootCopies();
            single.Configure(1);
            Assert(single.Configured && single.Remaining == 0, "Single-copy loot scheduled an extra.");
        }


        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
            }
        }
    }
}
