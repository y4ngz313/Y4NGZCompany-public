using GameNetcodeStuff;
using Y4NGZCompany.ShipSystems.Layout;
using static Checks;

// Vanilla's lever departure (the StartMatchLever and StartOfRound mirrors in Stubs.cs) with the ShipSystems prefixes
// run where Harmony runs them, on the host and on a client game.
internal static class LeverDepartureRows
{
    internal static void Run()
    {
        OutagePullKeepsShipLanded();
        BreakAfterPullKeepsShipLanded();
        RestoreBeforeLockoutUnlocksRefusedHostPull();
        RestoreBeforeLockoutLandsRemotelyPulledHostLever();
        ReleaseLandsRemotelyPulledLever();
        RefusedClientTakesDepartureBack();
        RefusalAfterDepartureChangesNothing();
        HostRefusesRemoteRequestQuietly();
        OwnRefusalTakesDepartureBack();
        PoweredPullLeaves();
        ShipSystemsController.Instance = null;
        ShipSystemsController.Server = true;
    }

    // A landed ship with the lever pulled, as vanilla lands it, on the host (slot 0) or a client (slot 1).
    private static ShipSystemsController Landed(bool server, bool outage)
    {
        ShipSystemsController.Server = server;
        ShipSystemsController.Landed = true;
        StartOfRound.Instance = new() { shipHasLanded = true, inShipPhase = false };
        GameNetworkManager.Instance.localPlayerController = new PlayerControllerB { playerClientId = server ? 0UL : 1UL };
        HUDManager.Instance.Tips.Clear();
        HostWire.Sends.Clear();
        var controller = new ShipSystemsController();
        ShipSystemsController.Instance = controller;
        StartMatchLever lever = controller.Lever;
        lever.playersManager = StartOfRound.Instance;
        StartOfRound.Instance.SceneLever = lever;
        lever.leverHasBeenPulled = true;
        lever.leverAnimatorObject.SetBool("pullLever", true);
        if (outage)
            controller.TestFailureComplete();
        return controller;
    }

    private static bool LeverLanded(StartMatchLever lever, bool interactable) =>
        lever.leverHasBeenPulled && lever.leverAnimatorObject.GetBool("pullLever") && lever.triggerScript.interactable == interactable;

    private static bool StillLanded(StartOfRound sor) => sor.shipHasLanded && !sor.shipIsLeaving && !sor.shipLeftAutomatically;

    private static bool LeftAtMidnight(StartOfRound sor)
    {
        sor.ShipLeaveAutomatically(leavingOnMidnight: true);
        return sor.shipLeftAutomatically && sor.shipIsLeaving && !sor.shipHasLanded;
    }

    private static int Tips => HUDManager.Instance.Tips.Count(tip => tip == "SHIP LOCKED");

    private static void OutagePullKeepsShipLanded()
    {
        foreach (bool server in new[] { true, false })
        {
            string peer = server ? "host" : "client";
            ShipSystemsController controller = Landed(server, outage: true);
            StartMatchLever lever = controller.Lever;
            StartOfRound sor = StartOfRound.Instance;
            lever.LeverAnimation();
            lever.PullLever();
            Check(StillLanded(sor) && LeverLanded(lever, interactable: false) && lever.StartGameCalls == 1 &&
                lever.EffectsRpcs == 0 && sor.ServerRpcsSent == 0 && Tips == 1,
                $"A {peer} lever pull during an outage on the moon keeps the ship landed and not leaving, the lever pulled and locked, sends no lever RPC and shows one SHIP LOCKED tip");
            Check(LeftAtMidnight(sor), $"After a refused outage pull on the {peer} the day-end auto-leave still takes the ship away");
        }
    }

    private static void BreakAfterPullKeepsShipLanded()
    {
        ShipSystemsController controller = Landed(server: true, outage: false);
        StartMatchLever lever = controller.Lever;
        StartOfRound sor = StartOfRound.Instance;
        sor.allPlayerScripts = new[] { GameNetworkManager.Instance.localPlayerController };
        lever.LeverAnimation();
        controller.TestFailureComplete();
        lever.EndGame();
        Check(StillLanded(sor) && LeverLanded(lever, interactable: false) && Tips == 1,
            "A battery that breaks between an accepted lever pull and EndGame keeps the ship landed and not leaving, the lever pulled and locked, with one SHIP LOCKED tip");

        controller.TestRestore();
        bool released = LeverLanded(lever, interactable: true);
        lever.LeverAnimation();
        lever.PullLever();
        Check(released && sor.shipIsLeaving && !sor.shipHasLanded && Tips == 1,
            "Once power is back the lever is usable again and its pull takes the ship away");

        controller = Landed(server: true, outage: false);
        controller.Lever.LeverAnimation();
        controller.TestFailureComplete();
        controller.Lever.EndGame();
        Check(LeftAtMidnight(StartOfRound.Instance), "After a refused EndGame the day-end auto-leave still takes the ship away");
    }

    // The host between BreakBattery and its delayed lockout (CompleteBatteryBreakAfterSequence): departure is already
    // blocked, the lever not yet locked by the outage.
    private static void RestoreBeforeLockoutUnlocksRefusedHostPull()
    {
        ShipSystemsController controller = Landed(server: true, outage: false);
        StartMatchLever lever = controller.Lever;
        StartOfRound sor = StartOfRound.Instance;
        sor.allPlayerScripts = new[] { GameNetworkManager.Instance.localPlayerController };
        lever.LeverAnimation();
        controller.TestBreakStarted();
        lever.PullLever();
        Check(StillLanded(sor) && LeverLanded(lever, interactable: false) && Tips == 1,
            "A host pull whose EndGame runs after the battery broke but before the host's lockout keeps the ship landed and not leaving, the lever pulled and locked, with one SHIP LOCKED tip");

        controller.TestRestore();
        bool released = LeverLanded(lever, interactable: true);
        lever.LeverAnimation();
        lever.PullLever();
        Check(released && sor.shipIsLeaving && !sor.shipHasLanded && Tips == 1,
            "Power restored before the host's lockout gives the host its lever back landed and usable, and its pull takes the ship away");
    }

    private static void RestoreBeforeLockoutLandsRemotelyPulledHostLever()
    {
        ShipSystemsController controller = Landed(server: true, outage: false);
        StartMatchLever lever = controller.Lever;
        StartOfRound sor = StartOfRound.Instance;
        sor.allPlayerScripts = new[] { GameNetworkManager.Instance.localPlayerController, new PlayerControllerB { playerClientId = 1, actualClientId = 7 } };
        controller.TestBreakStarted();
        // A client that had not applied the outage yet pulled: its lever effects reach the host, then its departure request.
        lever.PlayLeverPullEffectsClientRpc(false);
        sor.EndGameServerRpc(1);
        bool refused = StillLanded(sor) && !lever.leverHasBeenPulled && !lever.triggerScript.interactable &&
            HostWire.Sends.SequenceEqual(new[] { "LeverDepartureRefused:7" }) && Tips == 0;

        controller.TestRestore();
        bool released = LeverLanded(lever, interactable: true);
        lever.LeverAnimation();
        lever.PullLever();
        Check(refused && released && sor.shipIsLeaving && !sor.shipHasLanded && HostWire.Sends.Count == 1,
            "Power restored before the host's lockout puts the host lever another player's refused pull left pulled back landed and usable again, and a host pull then takes the ship away");
    }

    // Another player's pull accepted with power on reaches this game's lever, then the battery breaks before that pull's
    // EndGame; the puller's own game takes its departure back.
    private static void ReleaseLandsRemotelyPulledLever()
    {
        foreach (bool server in new[] { true, false })
        {
            string peer = server ? "host" : "client";
            ShipSystemsController controller = Landed(server, outage: false);
            StartMatchLever lever = controller.Lever;
            StartOfRound sor = StartOfRound.Instance;
            lever.PlayLeverPullEffectsClientRpc(false);
            if (server)
                controller.TestFailureComplete();
            else
                controller.TestReceivePowerState(0f, 100f, online: false, broken: true, objective: true, spare: false, freeRepair: false);
            bool locked = !lever.leverHasBeenPulled && !lever.triggerScript.interactable;
            if (server)
                controller.TestRestore();
            else
                controller.TestReceivePowerState(55f, 100f, online: true, broken: false, objective: false, spare: false, freeRepair: false);
            Check(locked && StillLanded(sor) && LeverLanded(lever, interactable: true) && HostWire.Sends.Count == 0 && sor.ServerRpcsSent == 0 && lever.EffectsRpcs == 0,
                $"On a {peer} that did not pull, power coming back after the outage lockout puts the lever another player's pull left pulled back landed and usable again, with no message or lever RPC sent");
        }
    }

    private static void RefusedClientTakesDepartureBack()
    {
        // This client has not applied the host's outage: vanilla pulls the lever back, marks the ship leaving and sends the request.
        ShipSystemsController controller = Landed(server: false, outage: false);
        StartMatchLever lever = controller.Lever;
        StartOfRound sor = StartOfRound.Instance;
        lever.LeverAnimation();
        lever.PullLever();
        bool sent = sor.shipIsLeaving && sor.ServerRpcsSent == 1 && Tips == 0;
        controller.TestLeverDepartureRefused();
        Check(sent && StillLanded(sor) && LeverLanded(lever, interactable: true) && Tips == 1,
            "A client whose stale departure the host refused stops treating the ship as leaving and gets its lever back, usable until it applies the outage");

        controller = Landed(server: false, outage: false);
        lever = controller.Lever;
        sor = StartOfRound.Instance;
        lever.LeverAnimation();
        lever.PullLever();
        controller.TestReceivePowerState(0f, 100f, online: false, broken: true, objective: true, spare: false, freeRepair: false);
        controller.TestLeverDepartureRefused();
        Check(StillLanded(sor) && LeverLanded(lever, interactable: false) && Tips == 1,
            "A refused client that has applied the outage gets its lever back locked");
        Check(LeftAtMidnight(sor), "After the refusal the client's day-end auto-leave still takes the ship away");
    }

    private static void RefusalAfterDepartureChangesNothing()
    {
        ShipSystemsController controller = Landed(server: false, outage: false);
        StartMatchLever lever = controller.Lever;
        StartOfRound sor = StartOfRound.Instance;
        lever.LeverAnimation();
        lever.PullLever();
        sor.EndGameClientRpc(1);
        controller.TestLeverDepartureRefused();
        Check(sor.shipIsLeaving && !sor.shipHasLanded && !lever.leverHasBeenPulled && !lever.triggerScript.interactable && Tips == 0,
            "A refusal that reaches a client after the ship left changes nothing");

        // The auto-leave flag alone stops it: set while this game still shows the ship landed.
        controller = Landed(server: false, outage: false);
        lever = controller.Lever;
        sor = StartOfRound.Instance;
        lever.LeverAnimation();
        lever.PullLever();
        sor.shipLeftAutomatically = true;
        controller.TestLeverDepartureRefused();
        Check(sor.shipIsLeaving && sor.shipHasLanded && !lever.leverHasBeenPulled && !lever.triggerScript.interactable && Tips == 0,
            "A refusal that reaches a client once the day-end auto-leave has begun changes nothing");
    }

    private static void HostRefusesRemoteRequestQuietly()
    {
        ShipSystemsController controller = Landed(server: true, outage: true);
        StartOfRound sor = StartOfRound.Instance;
        sor.allPlayerScripts = new[] { GameNetworkManager.Instance.localPlayerController, new PlayerControllerB { playerClientId = 1, actualClientId = 7 } };
        sor.EndGameServerRpc(1);
        bool remote = HostWire.Sends.SequenceEqual(new[] { "LeverDepartureRefused:7" }) && Tips == 0;
        sor.EndGameServerRpc(5);
        bool unknown = HostWire.Sends.Count == 1 && Tips == 0;
        sor.EndGameServerRpc(0);
        Check(remote && unknown && HostWire.Sends.Count == 1 && Tips == 1 && StillLanded(sor),
            "The host refuses a remote player's departure during an outage by telling only that player's client, with no tip on the host; its own refused request shows the tip");

        // A slot whose player left keeps its entry; a requester who died after pulling is still connected.
        HostWire.Sends.Clear();
        sor.allPlayerScripts = new[]
        {
            GameNetworkManager.Instance.localPlayerController,
            new PlayerControllerB { playerClientId = 1, actualClientId = 7, isPlayerControlled = false },
            new PlayerControllerB { playerClientId = 2, actualClientId = 9, isPlayerControlled = false, isPlayerDead = true }
        };
        sor.EndGameServerRpc(1);
        sor.EndGameServerRpc(2);
        Check(HostWire.Sends.SequenceEqual(new[] { "LeverDepartureRefused:9" }) && Tips == 1 && StillLanded(sor),
            "The host sends no refusal to a slot whose player has left, and still tells a requester who died after pulling");
    }

    private static void OwnRefusalTakesDepartureBack()
    {
        // A copy of vanilla's EndGame body that skips the EndGame prefix: the ship is marked leaving before the request goes out.
        foreach (bool server in new[] { true, false })
        {
            string peer = server ? "host" : "client";
            ShipSystemsController controller = Landed(server, outage: true);
            StartMatchLever lever = controller.Lever;
            StartOfRound sor = StartOfRound.Instance;
            PlayerControllerB local = GameNetworkManager.Instance.localPlayerController;
            sor.allPlayerScripts = server ? new[] { local } : new[] { new PlayerControllerB { playerClientId = 0 }, local };
            sor.shipIsLeaving = true;
            sor.EndGameServerRpc((int)local.playerClientId);
            Check(StillLanded(sor) && LeverLanded(lever, interactable: false) && Tips == 1 && sor.ServerRpcsSent == 0 && HostWire.Sends.Count == 0,
                $"A {peer} that refuses its own departure request during an outage takes it back: the ship stays landed and not leaving, the lever landed and locked, one SHIP LOCKED tip, nothing sent");
            Check(LeftAtMidnight(sor), $"After the {peer} takes its own refused departure back the day-end auto-leave still takes the ship away");
        }
    }

    private static void PoweredPullLeaves()
    {
        foreach (bool server in new[] { true, false })
        {
            ShipSystemsController controller = Landed(server, outage: false);
            StartMatchLever lever = controller.Lever;
            StartOfRound sor = StartOfRound.Instance;
            lever.LeverAnimation();
            lever.PullLever();
            bool departed = server ? !sor.shipHasLanded : sor.ServerRpcsSent == 1;
            Check(sor.shipIsLeaving && departed && lever.EffectsRpcs == 1 && Tips == 0,
                $"With ship power a {(server ? "host" : "client")} lever pull marks the ship leaving and the departure goes ahead");
        }
    }
}
