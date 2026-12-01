using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using static Checks;

namespace Y4NGZCompany.Tests.BatterySabotageRegression
{
    internal static partial class Program
    {
        private static readonly Func<MaskedPlayerEnemy, bool> DriveMasked = Prefix<MaskedPlayerEnemy>(
            typeof(BatterySabotagePatches), "DriveMaskedBatteryTarget");
        private static readonly Func<MouthDogAI, bool> DriveDog = Prefix<MouthDogAI>(
            typeof(BatterySabotageRoutePatches), "DriveDogBatteryTarget");
        private static readonly Func<BaboonBirdAI, bool> DriveHawk = Prefix<BaboonBirdAI>(
            typeof(BatterySabotageRoutePatches), "DriveHawkBatteryTarget");
        private static readonly Func<ExternalBatteryStation, EnemyAI, bool> CanHit =
            (Func<ExternalBatteryStation, EnemyAI, bool>)AccessTools.Method(
                typeof(ExternalBatteryStation), "IsEnemyAbleToHitBattery").CreateDelegate(
                    typeof(Func<ExternalBatteryStation, EnemyAI, bool>));
        private static readonly Action<ExternalBatteryStation, EnemyAI> Nudge =
            (Action<ExternalBatteryStation, EnemyAI>)AccessTools.Method(
                typeof(ExternalBatteryStation), "TryNudgeEnemyToBattery").CreateDelegate(
                    typeof(Action<ExternalBatteryStation, EnemyAI>));
        private static int _passed, _failed;

        private static int Main()
        {
            Run("S01 Server-only roll", ServerOnlyRoll);
            Run("S02 A same-round restore re-arms nothing", SameRoundRestoreDoesNotRearm);
            Run("S03 Re-arm after round reset", RearmAfterRoundReset);
            Run("[1760-S2-R12a] Host retarget retires the stale Masked hand-back", HostRetargetRetiresMaskedHandBack);
            Run("[1760-S2-R12b] Ownership-transfer retarget retires the stale Masked hand-back", OwnershipTransferRetiresMaskedHandBack);
            Run("[1760-S2-R12c] Client mirror retarget retires the stale Masked hand-back", ClientMirrorRetiresMaskedHandBack);
            Run("S04 Unavailable battery clears", UnavailableBatteryClears);
            Run("S05 Allocation-free cleanup", AllocationFreeCleanup);
            Run("S06 Replication round trip", ReplicationRoundTrip);
            Run("S07 Owner-validated requests", OwnerValidatedRequests);
            Run("S08 Raycast for targeted contacts", RaycastForTargetedContacts);
            Run("S09 Dog route", DogRoute);
            Run("S10 Hawk route", HawkRoute);
            Run("S11 Masked position sync", MaskedPositionSync);
            Run("S12 Nudge skip", NudgeSkip);
            Run("S13 Eligibility via director", EligibilityViaDirector);
            Run("S14 Contact suspension", ContactSuspension);
            Run("[1760-W13S1-R1] Inside player distracts with the doors open", InsidePlayerDistractsWithDoorsOpen);
            Run("[1760-W13S1-R2] Closed doors shield an inside player from an outside saboteur", ClosedDoorsShieldInsidePlayer);
            Run("[1760-W13S1-R3] Outside player rule unchanged", OutsidePlayerRuleUnchanged);
            Run("[1760-W13S1-R4] Closing the doors releases an inside distraction", ClosingDoorsReleasesInsideDistraction);
            Run("[1760-W13S1-R5] Enemy inside the ship keeps an inside target behind closed doors", EnemyInsideShipKeepsInsideTarget);
            Run("[1760-W13S1-R6] Route layer hands an inside distraction to vanilla", RouteHandsInsideDistractionToVanilla);
            Run("S15 Hawk resubmit", HawkResubmit);
            Run("S16 Target cap", TargetCap);
            Run("S17 Ship hull hit allowed", ShipHullHitAllowed);
            Run("S18 Ship furniture hit allowed", ShipFurnitureHitAllowed);
            Run("S19 Selection collider hit allowed", SelectionColliderHitAllowed);
            Run("S20 Non-ship hit blocks", NonShipHitBlocks);
            Run("S21 Wall behind ship hit blocks", WallBehindShipHitBlocks);
            Run("S22 Wall before ship hit blocks", WallBeforeShipHitBlocks);
            Run("S23 Own, station and ship hits allowed", OwnStationAndShipHitsAllowed);
            Run("S24 Full hit buffer blocks without allocating", FullHitBufferBlocksWithoutAllocating);

            RunNoiseRows();

            Console.WriteLine($"BatterySabotageRegression: {_passed} PASS, {_failed} FAIL.");
            return _failed == 0 ? 0 : 1;
        }

        private static void ServerOnlyRoll()
        {
            var masked = Spawn<MaskedPlayerEnemy>();
            NetworkManager.Singleton.IsServer = false;
            Require(!BatterySabotageDirector.TryRollBatteryTarget(masked), "client rolled a target at 100 percent");
            Require(!BatterySabotageDirector.HasSabotageState(masked), "client roll created director state");
            NextTick();
            Require(!BatterySabotageDirector.HasSabotageState(masked), "client ambient tick created director state");
            Require(DriveMasked(masked), "untargeted client Masked prefix suppressed vanilla");
            Require(!BatterySabotageDirector.HasSabotageState(masked), "client Masked prefix rolled a target");
            NetworkManager.Singleton.IsServer = true;
            Require(DriveMasked(masked) && !BatterySabotageDirector.HasSabotageState(masked),
                "server Masked prefix rolled instead of leaving the roll to the ambient tick");
            NextTick();
            Require(BatterySabotageDirector.IsBatteryTargetActive(masked), "server ambient tick did not target the same enemy");
        }

        private static void SameRoundRestoreDoesNotRearm()
        {
            var enemyA = Spawn<MaskedPlayerEnemy>();
            ShipSystemsBootstrap.BatterySabotageTargetChancePercent.Value = 0f;
            NextTick();
            Require(BatterySabotageDirector.HasSabotageState(enemyA) && !BatterySabotageDirector.IsBatteryTargetActive(enemyA),
                "zero-percent roll must keep a rolled, untargeted enemy");
            ShipSystemsBootstrap.BatterySabotageTargetChancePercent.Value = 100f;
            ShipSystemsController.Instance.BatteryAvailable = false;
            ShipSystemsController.Instance.BatteryBroken = true;
            ShipSystemsController.Instance.BatteryBreakSpentThisRound = true;
            NextTick();
            ShipSystemsController.Instance.BatteryBroken = false;
            ShipSystemsController.Instance.BatteryAvailable = true;
            NextTick();
            Require(!BatterySabotageDirector.IsBatteryTargetActive(enemyA),
                "same-round restore re-armed the failed roll");
            var enemyB = Spawn<MaskedPlayerEnemy>();
            NextTick();
            Require(!BatterySabotageDirector.IsBatteryTargetActive(enemyA) && !BatterySabotageDirector.IsBatteryTargetActive(enemyB),
                "same-round restore allowed a surviving or newly spawned enemy to target the spent battery");
            BatterySabotageDirector.OnRoundReset();
            ShipSystemsController.Instance.BatteryBreakSpentThisRound = false;
            NextTick();
            Require(BatterySabotageDirector.IsBatteryTargetActive(enemyA) && BatterySabotageDirector.IsBatteryTargetActive(enemyB),
                "round reset did not re-arm both surviving and newly spawned enemies");
        }

        private static void RearmAfterRoundReset()
        {
            var enemy = Spawn<MaskedPlayerEnemy>();
            NextTick();
            Require(BatterySabotageDirector.IsBatteryTargetActive(enemy), "server did not initially target the enemy");
            BatterySabotageDirector.OnRoundReset();
            Require(!BatterySabotageDirector.IsBatteryTargetActive(enemy), "round reset retained the target");
            NextTick();
            Require(BatterySabotageDirector.IsBatteryTargetActive(enemy), "round reset did not re-arm the surviving enemy");
        }

        private static void HostRetargetRetiresMaskedHandBack()
        {
            var masked = Spawn<MaskedPlayerEnemy>();
            Target(masked);
            int searchStarts = masked.SearchStarts;
            BatterySabotageDirector.ClearAllBatteryTargets(handBackToVanilla: true);
            masked.currentBehaviourStateIndex = 1;
            Require(!BatterySabotageDirector.IsBatteryTargetActive(masked) &&
                DriveMasked(masked) && masked.SearchStarts == searchStarts,
                "the pending host hand-back redirected the vanilla chase or retained its battery target");
            Require(BatterySabotageDirector.TryForceBatteryTarget(masked),
                "the host refused to reacquire a Masked with a pending hand-back");
            RequireRetargetedMaskedChase(masked, searchStarts);
        }

        private static void OwnershipTransferRetiresMaskedHandBack()
        {
            var masked = Spawn<MaskedPlayerEnemy>();
            Target(masked);
            int searchStarts = masked.SearchStarts;
            masked.IsOwner = false;
            BatterySabotageDirector.ClearAllBatteryTargets(handBackToVanilla: true);
            masked.currentBehaviourStateIndex = 1;
            Require(!BatterySabotageDirector.IsBatteryTargetActive(masked) &&
                DriveMasked(masked) && masked.SearchStarts == searchStarts,
                "the non-owner hand-back redirected the vanilla chase or retained its battery target");
            Require(BatterySabotageDirector.TryForceBatteryTarget(masked),
                "the host refused to reacquire the non-owned Masked with a pending hand-back");
            masked.IsOwner = true;
            RequireRetargetedMaskedChase(masked, searchStarts);
        }

        private static void ClientMirrorRetiresMaskedHandBack()
        {
            var masked = Spawn<MaskedPlayerEnemy>();
            NetworkManager.Singleton.IsServer = false;
            var targets = new List<ulong> { masked.NetworkObjectId };
            BatterySabotageDirector.ApplyReplicatedTargets(targets);
            // Materialize the routed client state so removing the id actually marks a pending hand-back.
            Require(BatterySabotageDirector.IsBatteryTargetActive(masked),
                "the initial client snapshot did not acquire the Masked target");
            int searchStarts = masked.SearchStarts;
            targets.Clear();
            BatterySabotageDirector.ApplyReplicatedTargets(targets);
            masked.currentBehaviourStateIndex = 1;
            Require(!BatterySabotageDirector.IsBatteryTargetActive(masked) &&
                DriveMasked(masked) && masked.SearchStarts == searchStarts,
                "the dropped client target redirected the vanilla chase or retained its battery target");
            targets.Add(masked.NetworkObjectId);
            BatterySabotageDirector.ApplyReplicatedTargets(targets);
            RequireRetargetedMaskedChase(masked, searchStarts);
        }

        private static void RequireRetargetedMaskedChase(MaskedPlayerEnemy masked, int searchStarts)
        {
            masked.transform.position = ShipSystemsController.Instance.Stand;
            var player = new PlayerControllerB { isPlayerControlled = true };
            player.transform.position = masked.transform.position + new Vector3(0f, 0f, 3f);
            StartOfRound.Instance.allPlayerScripts = new[] { player };
            Require(DriveMasked(masked), "the reacquired battery target suppressed the vanilla chase");
            Require(BatterySabotageDirector.IsBatteryInterruptActive(masked),
                "a stale hand-back bypassed the reacquired target's player-interrupt check");
            Require(BatterySabotageDirector.IsContactSuspended(masked),
                "the reacquired Masked could damage the battery while chasing the nearby player");
            Require(masked.SearchStarts == searchStarts,
                "the reacquired target ran a stale hand-back search instead of preserving the chase");
        }

        private static void UnavailableBatteryClears()
        {
            var enemy = Spawn<MaskedPlayerEnemy>();
            Target(enemy);
            int version = BatterySabotageDirector.TargetVersion;
            ShipSystemsController.Instance.BatteryAvailable = false;
            NextTick();
            // Check the version BEFORE querying active state, whose lazy clear could conceal a broken tick.
            Require(BatterySabotageDirector.TargetVersion > version, "unavailable tick did not publish a target-version change");
            ShipSystemsController.Instance.BatteryAvailable = true;
            Require(!BatterySabotageDirector.IsBatteryTargetActive(enemy), "unavailable tick retained the target behind availability gating");
        }

        private static void AllocationFreeCleanup()
        {
            var warm = new MaskedPlayerEnemy[32];
            for (int i = 0; i < warm.Length; i++)
            {
                warm[i] = Spawn<MaskedPlayerEnemy>();
                Target(warm[i]);
                warm[i].isEnemyDead = i < 16;
            }
            BatterySabotageDirector.CleanupDeadEnemies(); // Warm the real scratch buffer with a 16-entry cull.
            var measured = new MaskedPlayerEnemy[32];
            for (int i = 0; i < 16; i++)
            {
                measured[i] = warm[i + 16];
                measured[i + 16] = Spawn<MaskedPlayerEnemy>();
                Target(measured[i + 16]);
            }
            for (int i = 0; i < measured.Length; i++)
                measured[i].isEnemyDead = i % 2 == 0;

            long before = GC.GetAllocatedBytesForCurrentThread();
            BatterySabotageDirector.CleanupDeadEnemies();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(bytes == 0, $"cleanup allocated {bytes} bytes after warm-up");
            int survivors = 0;
            for (int i = 0; i < measured.Length; i++)
            {
                bool kept = BatterySabotageDirector.HasSabotageState(measured[i]);
                Require(kept == !measured[i].isEnemyDead, $"cleanup removed a living enemy or retained dead enemy {i}");
                if (kept) survivors++;
            }
            Require(survivors == 16, $"cleanup kept {survivors} states instead of exactly the 16 living enemies");
        }

        private static void ReplicationRoundTrip()
        {
            var dropped = Spawn<MaskedPlayerEnemy>();
            var retained = Spawn<MouthDogAI>();
            var untargeted = Spawn<BaboonBirdAI>();
            Target(dropped);
            Target(retained);
            var ids = new List<ulong> { ulong.MaxValue };
            BatterySabotageDirector.CollectReplicatedTargets(ids);
            Require(ids.Count == 2 && ids.Contains(dropped.NetworkObjectId) && ids.Contains(retained.NetworkObjectId),
                "snapshot must contain exactly the two targeted NetworkObjectIds");

            // Empty the server's local target flags before simulating a client; the snapshot must supply the state.
            BatterySabotageDirector.OnRoundReset(false);
            NetworkManager.Singleton.IsServer = false;
            Require(!BatterySabotageDirector.IsBatteryTargetActive(dropped), "client started with an unreplicated target");
            BatterySabotageDirector.ApplyReplicatedTargets(ids);
            Require(BatterySabotageDirector.IsBatteryTargetActive(dropped) &&
                BatterySabotageDirector.IsBatteryTargetActive(retained) &&
                !BatterySabotageDirector.IsBatteryTargetActive(untargeted), "client mirror did not match the two-target snapshot");
            dropped.transform.position = ShipSystemsController.Instance.Stand;
            Require(!DriveMasked(dropped) && dropped.agent.isStopped, "replicated Masked did not route and hold at the stand");
            ids.Remove(dropped.NetworkObjectId);
            BatterySabotageDirector.ApplyReplicatedTargets(ids);
            Require(!BatterySabotageDirector.IsBatteryTargetActive(dropped) &&
                BatterySabotageDirector.IsBatteryTargetActive(retained) &&
                !BatterySabotageDirector.IsBatteryTargetActive(untargeted), "subset snapshot did not remove exactly the dropped target");
            Require(DriveMasked(dropped) && !dropped.agent.isStopped && dropped.searchForPlayers.inProgress &&
                dropped.SearchStarts == 1 && dropped.SearchStart == RoundManager.Instance.outsideAINodes[0].transform.position,
                "dropped Masked was not handed back to a moving vanilla search");
        }

        private static void OwnerValidatedRequests()
        {
            var enemy = Spawn<MaskedPlayerEnemy>();
            enemy.OwnerClientId = 7;
            NetworkManager.Singleton.IsServer = false;
            Require(!BatterySabotageDirector.TryForceBatteryTarget(enemy), "client force must await host replication");
            Require(!BatterySabotageDirector.IsBatteryTargetActive(enemy), "client request locally forced a target");
            List<ShipSystemsController.TargetRequest> requests = ShipSystemsController.Instance.Messages;
            Require(requests.Count == 1, "client force did not send one request");
            Time.realtimeSinceStartup += .5f;
            Require(!BatterySabotageDirector.TryForceBatteryTarget(enemy) && requests.Count == 1,
                "client force request was not throttled within one second");
            Time.realtimeSinceStartup += .51f;
            BatterySabotageDirector.TryForceBatteryTarget(enemy);
            Require(requests.Count == 2, "client request throttle never reopened after one second");
            enemy.IsOwner = false;
            Time.realtimeSinceStartup += 2f;
            BatterySabotageDirector.TryForceBatteryTarget(enemy);
            Require(requests.Count == 2, "non-owner client sent a target request");

            NetworkManager.Singleton.IsServer = true;
            Require(!BatterySabotageDirector.HandleTargetRequest(8, enemy.NetworkObjectId, true) &&
                !BatterySabotageDirector.IsBatteryTargetActive(enemy), "server accepted a non-owner target request");
            Require(BatterySabotageDirector.HandleTargetRequest(7, enemy.NetworkObjectId, true) &&
                BatterySabotageDirector.IsBatteryTargetActive(enemy), "server rejected the current owner's target request");
        }

        private static void RaycastForTargetedContacts()
        {
            var enemy = Spawn<MaskedPlayerEnemy>();
            Target(enemy);
            Vector3 stand = ShipSystemsController.Instance.Stand;
            enemy.transform.position = stand;
            var station = new ExternalBatteryStation(stand + Vector3.up * 1.35f + Vector3.forward, stand);
            Physics.Hits.Add(Hit(new Collider(), .5f));
            Require(!CanHit(station, enemy), "targeted enemy hit through an unrelated collider");
            Physics.Hits.Clear();
            Require(CanHit(station, enemy), "unobstructed targeted enemy within reach could not hit");
        }

        private static void DogRoute()
        {
            var dog = Spawn<MouthDogAI>();
            Target(dog);
            Vector3 stand = ShipSystemsController.Instance.Stand;
            Require(DriveDog(dog), "dog prefix must retain vanilla's base interval");
            Require(dog.currentBehaviourStateIndex == 1 && !dog.roamPlanet.inProgress &&
                dog.destination == stand && dog.suspicionLevel >= 3, "targeted roaming dog did not enter an alerted stand route");
            dog.transform.position = stand;
            DriveDog(dog);
            Require(dog.agent.isStopped, "dog did not hold on the battery stand");
            dog.currentBehaviourStateIndex = 2;
            Vector3 chase = new Vector3(35f, 0f, 25f);
            dog.destination = chase;
            Require(DriveDog(dog) && !dog.agent.isStopped && dog.destination == chase,
                "dog chase was held or its destination was overwritten by the battery route");
            dog.currentBehaviourStateIndex = 1;
            DriveDog(dog);
            Require(dog.agent.isStopped, "dog did not resume its stand hold after the chase");
            BatterySabotageDirector.ClearBatteryTarget(dog);
            Require(DriveDog(dog) && !dog.agent.isStopped, "cleared dog target was not handed back to vanilla");
        }

        private static void HawkRoute()
        {
            var hawk = Spawn<BaboonBirdAI>();
            Target(hawk);
            Vector3 stand = ShipSystemsController.Instance.Stand;
            Require(!DriveHawk(hawk), "targeted hawk prefix did not suppress vanilla");
            Require(hawk.destination == stand && hawk.agent.destination == stand &&
                hawk.PositionSyncs == 1 && hawk.agent.speed > 0f,
                "hawk route did not apply the stand, travel speed and position sync");
            hawk.transform.position = stand;
            DriveHawk(hawk);
            Require(hawk.agent.isStopped, "hawk did not hold on the battery stand");
            hawk.currentBehaviourStateIndex = 2;
            Vector3 threat = new Vector3(-20f, 0f, 15f);
            hawk.destination = threat;
            Require(DriveHawk(hawk) && !hawk.agent.isStopped && hawk.destination == threat,
                "hawk threat state did not return to vanilla without redirecting it");
            hawk.currentBehaviourStateIndex = 0;
            DriveHawk(hawk);
            Require(hawk.agent.isStopped, "hawk did not resume its stand hold after the threat");
            BatterySabotageDirector.ClearBatteryTarget(hawk);
            Require(DriveHawk(hawk) && !hawk.agent.isStopped, "cleared hawk target was not handed back to vanilla");
        }

        private static void MaskedPositionSync()
        {
            var masked = Spawn<MaskedPlayerEnemy>();
            Target(masked);
            Require(!DriveMasked(masked) && masked.PositionSyncs == 1,
                "suppressed Masked interval did not sync its travelling position");
            masked.transform.position = ShipSystemsController.Instance.Stand;
            Require(!DriveMasked(masked) && masked.agent.isStopped && masked.PositionSyncs == 2,
                "suppressed Masked interval did not sync its stopped position");
        }

        private static void NudgeSkip()
        {
            var dog = Spawn<MouthDogAI>();
            var hawk = Spawn<BaboonBirdAI>();
            var masked = Spawn<MaskedPlayerEnemy>();
            var station = new ExternalBatteryStation(Vector3.zero, ShipSystemsController.Instance.Stand);
            Vector3 chase = new Vector3(50f, 0f, 40f);
            dog.destination = hawk.destination = masked.destination = chase;
            Nudge(station, dog);
            Nudge(station, hawk);
            Nudge(station, masked);
            Require(dog.destination == chase && hawk.destination == chase, "host nudge overwrote a Dog or Hawk destination");
            Require(masked.destination == ShipSystemsController.Instance.Stand, "host nudge stopped routing Masked to the stand");
        }

        private static void EligibilityViaDirector()
        {
            var dog = Spawn<DerivedDog>();
            var thumper = Spawn<CrawlerAI>();
            thumper.enemyType = new EnemyType { enemyName = "Crawler" };
            Require(BatterySabotageDirector.GetSaboteurKind(dog) == BatterySaboteurKind.Dog,
                "MouthDogAI subclass did not inherit Dog eligibility");
            NextTick();
            Require(BatterySabotageDirector.IsBatteryTargetActive(dog), "ambient tick did not roll the eligible Dog subclass");
            Require(!BatterySabotageDirector.HasSabotageState(thumper) && !BatterySabotageDirector.IsBatteryTargetActive(thumper),
                "ambient tick rolled the ineligible Thumper at 100 percent");
        }

        private static void ContactSuspension()
        {
            Vector3 stand = ShipSystemsController.Instance.Stand;
            var dog = Spawn<MouthDogAI>();
            Target(dog);
            dog.transform.position = stand;
            Require(Sabotaging(dog), "server-targeted Dog at the stand inside the radius did not sabotage");
            dog.stunNormalizedTimer = 1f;
            Require(!Sabotaging(dog), "stunned Dog kept sabotaging the battery");
            Require(BatterySabotageDirector.IsBatteryTargetActive(dog), "stun cleared the Dog's battery target instead of pausing it");
            dog.stunNormalizedTimer = 0f;
            dog.currentBehaviourStateIndex = 2;
            Require(!Sabotaging(dog), "chasing Dog (state 2) kept sabotaging the battery");
            dog.currentBehaviourStateIndex = 1;
            dog.inSpecialAnimation = true;
            Require(!Sabotaging(dog), "Dog in a special animation kept sabotaging the battery");
            dog.inSpecialAnimation = false;
            Require(Sabotaging(dog), "Dog did not resume sabotage once its suspension ended");

            var hawk = Spawn<BaboonBirdAI>();
            Target(hawk);
            hawk.transform.position = stand;
            hawk.currentBehaviourStateIndex = 2;
            Require(!Sabotaging(hawk), "Hawk focusing a threat (state 2) kept sabotaging the battery");

            // A client owns this Masked: only the server's own reading of the distraction rule can pause it.
            var masked = Spawn<MaskedPlayerEnemy>();
            Target(masked);
            masked.IsOwner = false;
            masked.transform.position = stand;
            var player = new PlayerControllerB { isPlayerControlled = true };
            player.transform.position = stand + new Vector3(0f, 0f, 3f);
            StartOfRound.Instance.allPlayerScripts = new[] { player };
            Require(!Sabotaging(masked), "server let a client-owned Masked sabotage beside a visible player inside the distraction range");
            player.transform.position = stand + new Vector3(0f, 0f, 16f);
            Require(Sabotaging(masked) && BatterySabotageDirector.IsBatteryTargetActive(masked),
                "client-owned Masked stayed paused after the player passed the resume distance");
        }

        private static void InsidePlayerDistractsWithDoorsOpen()
        {
            Vector3 stand = ShipSystemsController.Instance.Stand;
            MaskedPlayerEnemy masked = TargetedMaskedAtStand(stand);
            PlayerControllerB player = PlacePlayer(stand, 3f, inShipRoom: true);
            Require(BatterySabotageDirector.TryGetInterruptTarget(masked, out PlayerControllerB distraction) && distraction == player,
                "an inside player with the doors open did not distract the Masked");

            // A client owns this Masked: only the server's own reading of the distraction rule can pause it.
            MaskedPlayerEnemy clientMasked = TargetedMaskedAtStand(stand);
            clientMasked.IsOwner = false;
            Require(!Sabotaging(clientMasked),
                "server let a client-owned Masked sabotage beside an inside player with the doors open");
        }

        private static void ClosedDoorsShieldInsidePlayer()
        {
            Vector3 stand = ShipSystemsController.Instance.Stand;
            StartOfRound.Instance.hangarDoorsClosed = true;
            MaskedPlayerEnemy masked = TargetedMaskedAtStand(stand);
            PlacePlayer(stand, 3f, inShipRoom: true);
            Require(!BatterySabotageDirector.TryGetInterruptTarget(masked, out _),
                "closed hangar doors did not shield an inside player from a Masked outside the ship");

            MaskedPlayerEnemy clientMasked = TargetedMaskedAtStand(stand);
            clientMasked.IsOwner = false;
            Require(Sabotaging(clientMasked),
                "server paused a client-owned Masked outside the closed ship for a player shielded behind the doors");
        }

        private static void OutsidePlayerRuleUnchanged()
        {
            Vector3 stand = ShipSystemsController.Instance.Stand;
            MaskedPlayerEnemy masked = TargetedMaskedAtStand(stand);
            PlayerControllerB player = PlacePlayer(stand, 3f, inShipRoom: false);
            Require(BatterySabotageDirector.TryGetInterruptTarget(masked, out PlayerControllerB distraction) && distraction == player,
                "an outside player with the doors open did not distract the Masked");

            StartOfRound.Instance.hangarDoorsClosed = true;
            Require(!BatterySabotageDirector.ShouldReleaseInterrupt(masked, player),
                "closing the hangar doors released an outside player's distraction for a Masked outside the ship");
            MaskedPlayerEnemy clientMasked = TargetedMaskedAtStand(stand);
            clientMasked.IsOwner = false;
            Require(BatterySabotageDirector.TryGetInterruptTarget(clientMasked, out distraction) && distraction == player,
                "an outside player with the doors closed did not distract a Masked outside the ship");
            Require(!Sabotaging(clientMasked),
                "server let a client-owned Masked sabotage beside an outside player with the doors closed");

            player.transform.position = stand + new Vector3(0f, 0f, 16f);
            Require(BatterySabotageDirector.ShouldReleaseInterrupt(masked, player),
                "an outside player past the resume distance kept the Masked distracted");
            Require(Sabotaging(clientMasked) && BatterySabotageDirector.IsBatteryTargetActive(clientMasked),
                "client-owned Masked stayed paused after the outside player passed the resume distance");
        }

        private static void ClosingDoorsReleasesInsideDistraction()
        {
            Vector3 stand = ShipSystemsController.Instance.Stand;
            MaskedPlayerEnemy masked = TargetedMaskedAtStand(stand);
            PlayerControllerB player = PlacePlayer(stand, 3f, inShipRoom: true);
            Require(BatterySabotageDirector.TryGetInterruptTarget(masked, out PlayerControllerB distraction) && distraction == player,
                "an inside player with the doors open did not distract the Masked before the doors closed");

            StartOfRound.Instance.hangarDoorsClosed = true;
            Require(BatterySabotageDirector.ShouldReleaseInterrupt(masked, player),
                "closing the hangar doors between a Masked outside and an inside player did not release the distraction");
            Require(!BatterySabotageDirector.TryGetInterruptTarget(masked, out _) &&
                !BatterySabotageDirector.IsBatteryInterruptActive(masked),
                "a Masked outside the closed ship kept its distraction on the inside player");

            masked.IsOwner = false;
            Require(Sabotaging(masked) && BatterySabotageDirector.IsBatteryTargetActive(masked),
                "the Masked did not resume sabotage with its battery target after the doors closed on its distraction");
        }

        private static void EnemyInsideShipKeepsInsideTarget()
        {
            Vector3 stand = ShipSystemsController.Instance.Stand;
            MaskedPlayerEnemy masked = TargetedMaskedAtStand(stand);
            masked.isInsidePlayerShip = true;
            PlayerControllerB player = PlacePlayer(stand, 3f, inShipRoom: true);
            Require(BatterySabotageDirector.TryGetInterruptTarget(masked, out PlayerControllerB distraction) && distraction == player,
                "an inside player with the doors open did not distract a Masked inside the ship");

            StartOfRound.Instance.hangarDoorsClosed = true;
            Require(!BatterySabotageDirector.ShouldReleaseInterrupt(masked, player),
                "closed doors released an inside player's distraction for a Masked inside the ship with them");
            Require(BatterySabotageDirector.TryGetInterruptTarget(masked, out distraction) && distraction == player,
                "a Masked inside the ship lost its inside distraction when the doors closed");

            MaskedPlayerEnemy insideMasked = TargetedMaskedAtStand(stand);
            insideMasked.isInsidePlayerShip = true;
            Require(BatterySabotageDirector.TryGetInterruptTarget(insideMasked, out distraction) && distraction == player,
                "an inside player behind closed doors did not distract a Masked inside the ship with them");
        }

        private static void RouteHandsInsideDistractionToVanilla()
        {
            Vector3 stand = ShipSystemsController.Instance.Stand;
            var dog = Spawn<MouthDogAI>();
            Target(dog);
            dog.transform.position = stand;
            Require(DriveDog(dog) && dog.agent.isStopped, "precondition: the targeted Dog did not hold on the battery stand");

            PlayerControllerB player = PlacePlayer(stand, 3f, inShipRoom: true);
            MaskedPlayerEnemy masked = TargetedMaskedAtStand(stand);
            Require(DriveMasked(masked), "an inside distraction with the doors open did not let the Masked's vanilla interval run");
            Require(masked.targetPlayer == player && masked.movingTowardsTargetPlayer && masked.currentBehaviourStateIndex == 1,
                "an inside distraction with the doors open did not start the Masked's chase of that player");
            Require(BatterySabotageDirector.IsBatteryTargetActive(masked), "the inside distraction cleared the Masked's battery target");

            Require(DriveDog(dog) && !dog.agent.isStopped && BatterySabotageDirector.IsBatteryInterruptActive(dog),
                "an inside distraction with the doors open did not release the Dog's battery route to vanilla");
        }

        private static MaskedPlayerEnemy TargetedMaskedAtStand(Vector3 stand)
        {
            var masked = Spawn<MaskedPlayerEnemy>();
            Target(masked);
            masked.transform.position = stand;
            return masked;
        }

        private static PlayerControllerB PlacePlayer(Vector3 stand, float distance, bool inShipRoom)
        {
            var player = new PlayerControllerB { isPlayerControlled = true, isInHangarShipRoom = inShipRoom };
            player.transform.position = stand + new Vector3(0f, 0f, distance);
            StartOfRound.Instance.allPlayerScripts = new[] { player };
            return player;
        }

        private static void HawkResubmit()
        {
            var hawk = Spawn<BaboonBirdAI>();
            Target(hawk);
            Vector3 stand = ShipSystemsController.Instance.Stand;
            DriveHawk(hawk);
            Require(hawk.agent.DestinationSubmits == 1 && hawk.agent.destination == stand, "routed hawk did not submit the stand once");
            Time.realtimeSinceStartup += 1f;
            DriveHawk(hawk);
            Require(hawk.agent.DestinationSubmits == 1, "hawk resubmitted a destination its agent still holds");

            // Ownership lost and regained inside the 15 s refresh: the owner-only prefix never ran, and
            // vanilla's SetClientCalculatingAI cycled the agent, dropping its path (EnemyAI.cs:1735-1753,2298-2301).
            hawk.agent.ResetPath();
            Time.realtimeSinceStartup += 1f;
            DriveHawk(hawk);
            Require(hawk.agent.DestinationSubmits == 2 && hawk.agent.destination == stand,
                "hawk that lost its agent path away from the stand was not resubmitted within the 15 s refresh");

            // An agent still holding a path, but to somewhere else, is redirected too.
            hawk.agent.destination = new Vector3(-30f, 0f, 0f);
            Time.realtimeSinceStartup += 1f;
            DriveHawk(hawk);
            Require(hawk.agent.DestinationSubmits == 3 && hawk.agent.destination == stand,
                "hawk whose agent headed more than 0.5 m from the stand was not resubmitted");
        }

        private static void TargetCap()
        {
            var held = new MaskedPlayerEnemy[BatterySabotageDirector.MaxBatteryTargets];
            for (int i = 0; i < held.Length; i++)
            {
                held[i] = Spawn<MaskedPlayerEnemy>();
                Target(held[i]);
            }

            var extra = Spawn<MaskedPlayerEnemy>();
            Require(!BatterySabotageDirector.TryForceBatteryTarget(extra) && !BatterySabotageDirector.IsBatteryTargetActive(extra),
                "server forced a battery target beyond the replicated cap");
            var ids = new List<ulong>();
            BatterySabotageDirector.CollectReplicatedTargets(ids);
            Require(ids.Count <= BatterySabotageDirector.MaxBatteryTargets && !ids.Contains(extra.NetworkObjectId),
                $"replicated snapshot carries {ids.Count} targets beyond the cap of {BatterySabotageDirector.MaxBatteryTargets}");
            NextTick();
            Require(!BatterySabotageDirector.IsBatteryTargetActive(extra), "a 100 percent roll targeted an enemy beyond the replicated cap");

            held[0].isEnemyDead = true;
            BatterySabotageDirector.CleanupDeadEnemies();
            Require(BatterySabotageDirector.TryForceBatteryTarget(extra), "a freed cap slot did not take a new target");
        }

        private static void ShipHullHitAllowed()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            Physics.Hits.Add(Hit(HullCollider(), .6f));
            Require(CanHit(station, enemy), "a hull collider under the ship root blocked contact");
        }

        private static void ShipFurnitureHitAllowed()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            var collider = new Collider();
            collider.transform.parent = new Transform { Components = new object[] { new AutoParentToShip() } };
            Physics.Hits.Add(Hit(collider, .6f));
            Require(CanHit(station, enemy), "an AutoParentToShip furniture collider blocked contact");
        }

        private static void SelectionColliderHitAllowed()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            var collider = new Collider();
            collider.gameObject.layer = 26; // Vanilla PlaceableShipObjects, independent of the production constant.
            Physics.Hits.Add(Hit(collider, .6f));
            Require(CanHit(station, enemy), "a layer-26 selection collider blocked contact");
        }

        private static void NonShipHitBlocks()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            Physics.Hits.Add(Hit(new Collider(), .6f));
            Require(!CanHit(station, enemy), "a scene collider outside the ship allowed contact");
        }

        private static void WallBehindShipHitBlocks()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            Physics.Hits.Add(Hit(HullCollider(), .4f));
            Physics.Hits.Add(Hit(new Collider(), 1.2f));
            Require(!CanHit(station, enemy), "a wall behind a ship hit allowed contact");
        }

        private static void WallBeforeShipHitBlocks()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            Physics.Hits.Add(Hit(HullCollider(), 1.2f));
            Physics.Hits.Add(Hit(new Collider(), .4f));
            Require(!CanHit(station, enemy), "a wall in front of a ship hit allowed contact");
        }

        private static void OwnStationAndShipHitsAllowed()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            Physics.Hits.AddRange(OwnStationAndShipHits(station, enemy));
            Require(CanHit(station, enemy), "own body, station or hull hits blocked contact");
        }

        private static void FullHitBufferBlocksWithoutAllocating()
        {
            ExternalBatteryStation station = ContactStation(out MaskedPlayerEnemy enemy);
            RaycastHit[] scanHits = OwnStationAndShipHits(station, enemy);
            for (int i = 0; i < 64; i++)
                Physics.Hits.Add(Hit(HullCollider(), .1f * (i + 1)));
            Physics.Hits.Add(Hit(new Collider(), 6.5f));

            Require(!CanHit(station, enemy), "a full hit buffer allowed contact");
            RaycastHit[] firstBuffer = Physics.LastBuffer;
            CanHit(station, enemy);
            Require(firstBuffer != null && ReferenceEquals(firstBuffer, Physics.LastBuffer),
                "contact query did not reuse its hit buffer");

            // Only the real contact calls are measured; row setup and assertions stay outside.
            long before = GC.GetAllocatedBytesForCurrentThread();
            CanHit(station, enemy);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Physics.Hits.Clear();
            Physics.Hits.AddRange(scanHits);
            before = GC.GetAllocatedBytesForCurrentThread();
            CanHit(station, enemy);
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            Require(bytes == 0, $"contact check allocated {bytes} bytes");
        }

        private static ExternalBatteryStation ContactStation(out MaskedPlayerEnemy enemy)
        {
            enemy = Spawn<MaskedPlayerEnemy>();
            Target(enemy);
            Vector3 stand = ShipSystemsController.Instance.Stand;
            enemy.transform.position = stand;
            return new ExternalBatteryStation(stand + Vector3.up * 1.35f + Vector3.forward, stand);
        }

        private static RaycastHit Hit(Collider collider, float distance) =>
            new RaycastHit { collider = collider, distance = distance };

        private static Collider HullCollider()
        {
            var collider = new Collider();
            collider.transform.parent = new Transform { parent = StartOfRound.Instance.elevatorTransform };
            return collider;
        }

        private static RaycastHit[] OwnStationAndShipHits(ExternalBatteryStation station, EnemyAI enemy)
        {
            var own = new Collider();
            own.transform.parent = enemy.transform;
            var stationCollider = new Collider();
            stationCollider.transform.parent = ((GameObject)AccessTools.Field(
                typeof(ExternalBatteryStation), "_root").GetValue(station)).transform;
            return new[] { Hit(own, .2f), Hit(stationCollider, 1f), Hit(HullCollider(), .6f) };
        }

        private static bool Sabotaging(EnemyAI enemy) =>
            BatterySabotageDirector.IsEnemySabotagingAtBattery(enemy, ShipSystemsController.Instance.Stand, out _);

        private sealed class DerivedDog : MouthDogAI { }

        private static T Spawn<T>() where T : EnemyAI, new()
        {
            var enemy = new T();
            RoundManager.Instance.SpawnedEnemies.Add(enemy);
            return enemy;
        }

        private static void Target(EnemyAI enemy) => Require(
            BatterySabotageDirector.TryForceBatteryTarget(enemy), "precondition: server could not acquire battery target");

        private static void NextTick()
        {
            Time.realtimeSinceStartup += 2f;
            BatterySabotageDirector.TickServer();
        }

        private static Func<T, bool> Prefix<T>(Type type, string method) =>
            (Func<T, bool>)AccessTools.Method(type, method).CreateDelegate(typeof(Func<T, bool>));

        private static void ResetWorld()
        {
            NetworkManager.Singleton = new NetworkManager { IsListening = true, IsServer = true };
            if (RoundManager.Instance != null)
                foreach (EnemyAI enemy in RoundManager.Instance.SpawnedEnemies)
                    enemy.isEnemyDead = true;
            BatterySabotageDirector.CleanupDeadEnemies();
            BatterySabotageDirector.OnRoundReset(false);
            Time.realtimeSinceStartup += 100f;
            Physics.Hits.Clear();
            Physics.LastBuffer = null;
            Physics.RaycastCalls = 0;
            ShipSystemsBootstrap.BatterySabotageTargetChancePercent.Value = 100f;
            ShipSystemsController.Instance = new ShipSystemsController();
            StartOfRound.Instance = new StartOfRound();
            var roamingNode = new GameObject();
            roamingNode.transform.position = new Vector3(50f, 0f, 0f);
            RoundManager.Instance = new RoundManager { outsideAINodes = new[] { roamingNode } };
        }

        private static void Run(string row, Action check)
        {
            try
            {
                ResetWorld();
                check();
                _passed++;
                Console.WriteLine("PASS: " + row);
            }
            catch (Exception exception)
            {
                _failed++;
                Console.WriteLine($"FAIL: {row}: {exception.Message}");
            }
        }
    }
}
