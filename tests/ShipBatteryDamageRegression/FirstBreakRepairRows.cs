using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;

// #1760 S2: real damage, recovery authority, round reset, snapshot apply and prompt decisions.
// Break/restore Unity lifecycle effects remain fixture seams; the 55% power floor is not proven here.
internal static class FirstBreakRepairRows
{
    internal static void Run(Action<bool, string> check)
    {
        bool server = ShipSystemsController.Server;
        bool landed = ShipSystemsController.Landed;
        var round = StartOfRound.Instance;
        var worldItems = ShipSystemsController.WorldItems;
        var modifier = ExternalBatteryStation.DamageModifier;
        var localPlayer = GameNetworkManager.Instance.localPlayerController;
        TechnicianUpgradeBridge.BindAccessorForTests(typeof(FieldMechanicRanks));
        try
        {
            FirstBreakRepairsWithoutItem(check);
            SecondBreakRequiresMechanic(check);
            SecondBreakAcceptsBothItems(check);
            FirstBreakDockStillCounts(check);
            TwoRepairsSpendLanding(check);
            LandingEdgesRearmFreeRepair(check);
            RunAndCrewLossResetFreeRepair(check);
            ClientSnapshotControlsPrompt(check);
            DeadPlayerCannotUseFreeRepair(check);
            BreakBeforeLandingTickStillCounts(check);
        }
        finally
        {
            ShipSystemsController.Server = server;
            ShipSystemsController.Landed = landed;
            StartOfRound.Instance = round;
            ShipSystemsController.WorldItems = worldItems;
            ExternalBatteryStation.DamageModifier = modifier;
            GameNetworkManager.Instance.localPlayerController = localPlayer;
            FieldMechanicRanks.Rank2.Clear();
            TechnicianUpgradeBridge.BindAccessorForTests(null);
        }
    }

    private static ExternalBatteryStation NewStation(bool landed = true)
    {
        ShipSystemsController.Server = true;
        StartOfRound.Instance = new();
        SetLanded(landed);
        ShipSystemsController.WorldItems = Array.Empty<GrabbableObject>();
        ExternalBatteryStation.DamageModifier = null;
        var station = new ExternalBatteryStation();
        station._controller.Station = station;
        station._controller.TestTickBatteryTargetLifecycle();
        return station;
    }

    private static void SetLanded(bool landed)
    {
        ShipSystemsController.Landed = landed;
        StartOfRound.Instance.shipHasLanded = landed;
        StartOfRound.Instance.inShipPhase = !landed;
        StartOfRound.Instance.shipIsLeaving = false;
    }

    internal static PlayerControllerB Crew(ulong id, bool mechanic = false, GrabbableObject held = null)
    {
        var player = new PlayerControllerB
        {
            actualClientId = id,
            ServerSide = true,
            currentlyHeldObjectServer = held,
            isHoldingObject = held != null
        };
        player.ItemSlots[0] = held;
        if (mechanic) FieldMechanicRanks.Rank2.Add(player);
        return player;
    }

    internal static bool DamageToBreak(ExternalBatteryStation station)
    {
        bool accepted = station.ApplyDamage(station.Required, "#1760 regression");
        if (accepted && station._controller.BatteryBroken)
            station._controller.TestFailureComplete();
        return accepted;
    }

    internal static bool RepairTwice(ExternalBatteryStation station, bool spentAfterSecondBreak = true)
    {
        var ship = station._controller;
        var mechanic = Crew(176050, mechanic: true);
        bool first = DamageToBreak(station) && ship.BatteryFreeRepairAvailable && !ship.BatteryBreakSpentThisRound;
        ship.TestTechnicianRequest(mechanic.actualClientId, mechanic);
        first &= ship.Restores == 1 && !ship.BatteryBroken && ship.ShipPowerOnline;
        station.TestTickDamageReceiver();
        bool second = DamageToBreak(station) && !ship.BatteryFreeRepairAvailable &&
            ship.BatteryBreakSpentThisRound == spentAfterSecondBreak;
        ship.TestTechnicianRequest(mechanic.actualClientId, mechanic);
        station.TestTickDamageReceiver();
        return first && second && ship.Restores == 2 && !ship.BatteryBroken && ship.ShipPowerOnline &&
            ship.BatteryBreakSpentThisRound == spentAfterSecondBreak && ship.Breaks == 2 && station.DamageAvailable;
    }

    private static void FirstBreakRepairsWithoutItem(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        var player = Crew(176001);
        bool broke = DamageToBreak(station);
        var broken = ship.LastBroadcast;
        bool free = ship.BatteryFreeRepairAvailable && ship.RestoreRecoveryObjectiveText == "Repair the battery";
        int sends = HostWire.Sends.Count;
        ship.TestTechnicianRequest(player.actualClientId, player);
        var repaired = ship.LastBroadcast;
        check(broke && free && broken.Broken && broken.FreeRepair && ship.Restores == 1 &&
            ship.RestoredBy == player && !ship.RestoredWithApparatus && !ship.BatteryBroken && ship.ShipPowerOnline &&
            !ship.RestoreObjectiveActive && !ship.BatteryFreeRepairAvailable && !repaired.Broken && repaired.Online &&
            !repaired.RestoreObjective && !repaired.FreeRepair && player.ItemSlots.All(item => item is null) &&
            player.Calls.Count == 0 && HostWire.Sends.Count == sends,
            "[1760-S2-R1] the first landed break advertises free repair; a living empty-handed non-mechanic reaches restore without consuming an item and clears the replicated outage");
    }

    private static void SecondBreakRequiresMechanic(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        var player = Crew(176002);
        bool first = DamageToBreak(station) && ship.BatteryFreeRepairAvailable;
        ship.TestTechnicianRequest(player.actualClientId, player);
        bool firstRestored = ship.Restores == 1 && !ship.BatteryBroken && !ship.BatteryBreakSpentThisRound;
        station.TestTickDamageReceiver();
        bool second = DamageToBreak(station) && ship.Breaks == 2 && !ship.BatteryFreeRepairAvailable &&
            ship.LastBroadcast.Broken && !ship.LastBroadcast.FreeRepair;
        int sends = HostWire.Sends.Count;
        ship.TestTechnicianRequest(player.actualClientId, player);
        bool refused = ship.Restores == 1 && ship.BatteryBroken && player.Calls.Count == 0;
        var mechanic = Crew(176003, mechanic: true);
        ship.TestTechnicianRequest(mechanic.actualClientId, mechanic);
        check(first && firstRestored && second && refused && ship.Restores == 2 && ship.RestoredBy == mechanic &&
            !ship.RestoredWithApparatus && !ship.BatteryBroken && ship.ShipPowerOnline && mechanic.Calls.Count == 0 &&
            HostWire.Sends.Count == sends,
            "[1760-S2-R2] first repair leaves another break available; the second break is not free, refuses the same non-mechanic and accepts Field Mechanic III without consumption");
    }

    private static void SecondBreakAcceptsBothItems(Action<bool, string> check)
    {
        bool acceptedBoth = true;
        foreach (bool apparatus in new[] { false, true })
        {
            var station = NewStation();
            var ship = station._controller;
            var player = Crew(176030);
            bool first = DamageToBreak(station);
            ship.TestTechnicianRequest(player.actualClientId, player);
            station.TestTickDamageReceiver();
            bool second = DamageToBreak(station) && !ship.BatteryFreeRepairAvailable;
            GrabbableObject item = apparatus ? new LungProp() : new GrabbableObject { name = "LGUShipSystems_SpareBatteryItem" };
            var docker = Crew(176031, held: item);
            ship.TestRestoreRequest(docker.actualClientId, docker);
            acceptedBoth &= first && second && ship.Restores == 2 && ship.RestoredBy == docker &&
                ship.RestoredWithApparatus == apparatus && !ship.BatteryBroken && ship.ShipPowerOnline &&
                docker.ItemSlots[0] is null && docker.currentlyHeldObjectServer is null && !docker.isHoldingObject &&
                item.NetworkObject.DespawnCalls == 1 && !item.NetworkObject.IsSpawned;
        }
        check(acceptedBoth,
            "[1760-S2-R3] the second break accepts either a held spare or apparatus through the host dock handler, restores with the matching item type and consumes that item once");
    }

    private static void FirstBreakDockStillCounts(Action<bool, string> check)
    {
        bool countedBoth = true;
        foreach (bool apparatus in new[] { false, true })
        {
            var station = NewStation();
            var ship = station._controller;
            bool first = DamageToBreak(station) && ship.BatteryFreeRepairAvailable;
            GrabbableObject item = apparatus ? new LungProp() : new GrabbableObject { name = "LGUShipSystems_SpareBatteryItem" };
            var docker = Crew(176040, held: item);
            ship.TestRestoreRequest(docker.actualClientId, docker);
            bool docked = ship.Restores == 1 && !ship.BatteryBroken && ship.RestoredWithApparatus == apparatus &&
                docker.ItemSlots[0] is null && item.NetworkObject.DespawnCalls == 1;
            station.TestTickDamageReceiver();
            bool second = DamageToBreak(station) && !ship.BatteryFreeRepairAvailable && !ship.LastBroadcast.FreeRepair;
            ship.TestTechnicianRequest(docker.actualClientId, docker);
            countedBoth &= first && docked && second && ship.Breaks == 2 && ship.Restores == 1 &&
                ship.BatteryBroken && ship.BatteryBreakSpentThisRound;
        }
        check(countedBoth,
            "[1760-S2-R4] docking either item on the free first break is accepted but still spends break one; the following outage refuses a non-mechanic's free repair");
    }

    private static void TwoRepairsSpendLanding(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        bool restoredTwice = RepairTwice(station);
        int feedback = ship.DamageFeedback;
        ship.TestTickBatteryTargetLifecycle();
        ship.TestTickBatteryTargetLifecycle();
        bool smallHit = station.ApplyDamage(1, "player");
        bool breakingHit = DamageToBreak(station);
        check(restoredTwice && ship.BatteryBreakSpentThisRound && !smallHit && !breakingHit &&
            ship.Breaks == 2 && !ship.BatteryBroken && station.TestAccumulatedHits == 0 && ship.DamageFeedback == feedback,
            "[1760-S2-R5] after the second repair the landing is spent; stable landed ticks do not re-arm damage, and neither small nor breaking hits add wear or feedback");
    }

    private static void LandingEdgesRearmFreeRepair(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        bool spent = RepairTwice(station);
        SetLanded(false);
        ship.TestTickBatteryTargetLifecycle();
        bool fallingReset = !ship.BatteryBreakSpentThisRound;
        SetLanded(true);
        ship.TestTickBatteryTargetLifecycle();
        bool nextLanding = DamageToBreak(station) && ship.BatteryFreeRepairAvailable && ship.LastBroadcast.FreeRepair;
        // The ship leaving with the outage still in place, before StartOfRound.ShipHasLeft ends it.
        SetLanded(false);
        ship.TestTickBatteryTargetLifecycle();
        bool leavingOutageStaysFree = ship.BatteryBroken && ship.BatteryFreeRepairAvailable;

        var orbitStation = NewStation(landed: false);
        var orbit = orbitStation._controller;
        var player = Crew(176060);
        bool orbitBreak = DamageToBreak(orbitStation) && orbit.BatteryFreeRepairAvailable;
        orbit.TestTechnicianRequest(player.actualClientId, player);
        bool orbitRestored = orbit.Restores == 1 && !orbit.BatteryBroken;
        orbitStation.TestTickDamageReceiver();
        SetLanded(true);
        orbit.TestTickBatteryTargetLifecycle();
        bool landingAfterOrbitBreak = DamageToBreak(orbitStation) && orbit.BatteryFreeRepairAvailable && orbit.LastBroadcast.FreeRepair;
        check(spent && fallingReset && nextLanding && leavingOutageStaysFree && orbitBreak && orbitRestored && landingAfterOrbitBreak,
            "[1760-S2-R6] departure and landing re-arm free repair without changing the rule of an outage still in place while the ship leaves; an orbit break and repair do not consume the next landing's free break");
    }

    private static void RunAndCrewLossResetFreeRepair(Action<bool, string> check)
    {
        var station = NewStation();
        bool spentBeforeReset = RepairTwice(station);
        station._controller.TestResetRunState();
        bool resetCleared = !station._controller.BatteryBreakSpentThisRound;
        bool freeAfterReset = DamageToBreak(station) && station._controller.BatteryFreeRepairAvailable;
        var crewLossStation = NewStation();
        bool spentBeforeCrewLoss = RepairTwice(crewLossStation);
        crewLossStation._controller.OnEndOfGame(allPlayersDead: true);
        bool crewLossCleared = !crewLossStation._controller.BatteryBreakSpentThisRound;
        bool freeAfterCrewLoss = DamageToBreak(crewLossStation) && crewLossStation._controller.BatteryFreeRepairAvailable;
        check(spentBeforeReset && resetCleared && freeAfterReset && spentBeforeCrewLoss && crewLossCleared && freeAfterCrewLoss,
            "[1760-S2-R7] run reset and crew loss each clear a spent two-break budget so the next break is free-repairable");
    }

    private static void ClientSnapshotControlsPrompt(Action<bool, string> check)
    {
        NewStation();
        ShipSystemsController.Server = false;
        var client = new ShipSystemsController();
        client.TestReceivePowerState(0f, 100f, false, true, true, false, true);
        var freeEmpty = BatterySocketPrompt.Decide(true, client.BatteryBroken, client.BatteryFreeRepairAvailable,
            true, BatterySocketHeldItem.None, false);
        var freeApparatus = BatterySocketPrompt.Decide(true, client.BatteryBroken, client.BatteryFreeRepairAvailable,
            true, BatterySocketHeldItem.Apparatus, false);
        bool firstReceipt = client.BatteryFreeRepairAvailable && client.RestoreRecoveryObjectiveText == "Repair the battery" &&
            freeEmpty.Action == BatterySocketAction.TechnicianRepair && freeEmpty.UsesTechnicianRepairHold &&
            freeEmpty.HoverTip == "Repair battery : Hold " && freeApparatus.Action == BatterySocketAction.TechnicianRepair &&
            freeApparatus.HoverTip == "Repair battery : Hold ";
        // Same broken/offline state: FreeRepair still has to update outside the online/broken change cache.
        client.TestReceivePowerState(0f, 100f, false, true, true, false, false);
        var secondEmpty = BatterySocketPrompt.Decide(true, client.BatteryBroken, client.BatteryFreeRepairAvailable,
            true, BatterySocketHeldItem.None, false);
        var secondSpare = BatterySocketPrompt.Decide(true, client.BatteryBroken, client.BatteryFreeRepairAvailable,
            true, BatterySocketHeldItem.Spare, false);
        bool secondReceipt = !client.BatteryFreeRepairAvailable && !secondEmpty.Interactable &&
            secondEmpty.DisabledHoverTip == "[ Requires apparatus or spare battery in hand ]" &&
            secondSpare.Action == BatterySocketAction.Dock && secondSpare.HoverTip == "Dock spare battery : Hold ";

        var lateJoiner = new ShipSystemsController();
        lateJoiner.TestReceivePowerState(55f, 100f, true, false, false, false, false);
        var healthy = BatterySocketPrompt.Decide(false, lateJoiner.BatteryBroken, lateJoiner.BatteryFreeRepairAvailable,
            true, BatterySocketHeldItem.None, false);
        bool healthyReceipt = !lateJoiner.BatteryFreeRepairAvailable && !healthy.Interactable;
        lateJoiner.TestReceivePowerState(0f, 100f, false, true, true, false, false);
        var lateSecond = BatterySocketPrompt.Decide(true, lateJoiner.BatteryBroken, lateJoiner.BatteryFreeRepairAvailable,
            true, BatterySocketHeldItem.None, false);
        check(firstReceipt && secondReceipt && healthyReceipt && !lateJoiner.BatteryFreeRepairAvailable &&
            !lateSecond.Interactable && lateSecond.DisabledHoverTip == "[ Requires apparatus or spare battery in hand ]" &&
            client.Broadcasts == 0 && lateJoiner.Broadcasts == 0,
            "[1760-S2-R8] a fresh client mirrors free repair and its objective/prompt, then item-only repair; a late join after the first repair never offers a free second repair");
    }

    private static void DeadPlayerCannotUseFreeRepair(Action<bool, string> check)
    {
        var station = NewStation();
        var ship = station._controller;
        bool first = DamageToBreak(station) && ship.BatteryFreeRepairAvailable;
        var dead = Crew(176090);
        dead.isPlayerDead = true;
        ship.TestTechnicianRequest(dead.actualClientId, dead);
        var deadPrompt = BatterySocketPrompt.Decide(true, true, ship.BatteryFreeRepairAvailable,
            false, BatterySocketHeldItem.Spare, true);
        var mechanic = Crew(176091, mechanic: true);
        var mechanicPrompt = BatterySocketPrompt.Decide(true, true, ship.BatteryFreeRepairAvailable,
            true, BatterySocketHeldItem.Spare, TechnicianUpgradeBridge.CanRepairBatteries(mechanic));
        bool noUpgradeLookupNeeded = !BatterySocketPrompt.NeedsTechnicianEntitlement(true, true,
            ship.BatteryFreeRepairAvailable, true, BatterySocketHeldItem.None);
        check(first && ship.Restores == 0 && ship.BatteryBroken && dead.Calls.Count == 0 && !deadPrompt.Interactable &&
            deadPrompt.Action == BatterySocketAction.None && mechanicPrompt.Action == BatterySocketAction.TechnicianRepair &&
            mechanicPrompt.UsesTechnicianRepairHold && noUpgradeLookupNeeded,
            "[1760-S2-R9] free repair never enables or accepts a dead player, still offers Field Mechanic III the repair hold over a held spare, and needs no entitlement lookup");
    }

    private static void BreakBeforeLandingTickStillCounts(Action<bool, string> check)
    {
        var station = NewStation(landed: false);
        var ship = station._controller;
        var player = Crew(176110);
        SetLanded(true); // Deliberately no lifecycle tick before the damage arrives.
        bool first = DamageToBreak(station) && ship.BatteryFreeRepairAvailable;
        ship.TestTickBatteryTargetLifecycle();
        ship.TestTechnicianRequest(player.actualClientId, player);
        bool repairedFirst = ship.Restores == 1 && !ship.BatteryBroken && !ship.BatteryBreakSpentThisRound;
        station.TestTickDamageReceiver();
        bool second = DamageToBreak(station) && !ship.BatteryFreeRepairAvailable && !ship.LastBroadcast.FreeRepair;
        ship.TestTechnicianRequest(player.actualClientId, player);
        bool refused = ship.Restores == 1 && ship.BatteryBroken;
        var mechanic = Crew(176111, mechanic: true);
        ship.TestTechnicianRequest(mechanic.actualClientId, mechanic);
        station.TestTickDamageReceiver();
        bool third = DamageToBreak(station);
        check(first && repairedFirst && second && refused && ship.Restores == 2 && ship.BatteryBreakSpentThisRound &&
            !third && ship.Breaks == 2 && !ship.BatteryBroken,
            "[1760-S2-R11] a break immediately after touchdown counts before the first lifecycle tick: only break one is free and two restored breaks refuse a third");
    }
}
