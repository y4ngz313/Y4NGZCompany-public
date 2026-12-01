using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1614 P5: what the alert belt really prints for the Blacksite escalation. Every activity status
// runs through the production wording and the belt's own Append, and the objective row selector is
// driven over the replicated integers BlacksiteRetrievalMissionController.BuildObjective hands it.
internal static class BlacksiteBeltLineChecks
{
    private const string Title = "BLACKSITE RETRIEVAL";

    private const int Scheduled = BlacksiteActivityWire.MissionScheduled;
    private const int Inbound = BlacksiteActivityWire.MissionInbound;
    private const int Deploying = BlacksiteActivityWire.MissionDeploying;
    private const int Infiltrating = BlacksiteActivityWire.MissionInfiltrating;
    private const int Approaching = BlacksiteActivityWire.MissionApproachingExpectedDrive;
    private const int Overriding = BlacksiteActivityWire.MissionOverriding;
    private const int Inspecting = BlacksiteActivityWire.MissionInspecting;
    private const int Tracking = BlacksiteActivityWire.MissionTrackingMissingDrive;
    private const int Recovering = BlacksiteActivityWire.MissionRecoveringDrive;
    private const int Escorting = BlacksiteActivityWire.MissionEscortingCarrier;
    private const int Extracting = BlacksiteActivityWire.MissionExtracting;

    private const int AtTarget = BlacksiteActivityWire.DriveAtExpectedTarget;
    private const int Loose = BlacksiteActivityWire.DriveLoose;
    private const int PlayerHeld = BlacksiteActivityWire.DrivePlayerHeld;
    private const int SoldierHeld = BlacksiteActivityWire.DriveSoldierHeld;
    private const int InShip = BlacksiteActivityWire.DriveInShip;
    private const int DriveGone = BlacksiteActivityWire.DriveExtracted;
    private const int Missing = BlacksiteActivityWire.DriveMissing;

    // Every member of the two mirrored enums, so the sweeps below cover the whole input space.
    private static readonly int[] MissionStates =
    {
        Scheduled, Inbound, Deploying, Infiltrating, Approaching, Overriding, Inspecting, Tracking,
        Recovering, Escorting, Extracting, BlacksiteActivityWire.MissionRecovered,
        BlacksiteActivityWire.MissionDenied, BlacksiteActivityWire.MissionAborted,
    };
    private static readonly int[] DriveStates = { AtTarget, Loose, PlayerHeld, SoldierHeld, InShip, DriveGone, Missing };

    // The belt's own path: Append under the escalation title, then the feed's unconditional uppercase.
    private static string Belt(MoonContractObjective objective)
    {
        var text = new StringBuilder();
        ContractHudAlertText.Append(text, Title, objective);
        return text.ToString().ToUpperInvariant();
    }

    // The two objective shapes BuildObjective builds from a row: a keyed status row for activity,
    // a text-keyed action row otherwise.
    private static MoonContractObjective Status(BlacksiteActivityStatus status, BlacksiteContractMode mode)
    {
        var line = BlacksiteActivityText.Format(status, mode);
        return new MoonContractObjective(line.Text, 0, 1, kind: MoonContractObjectiveKind.Status,
            key: BlacksiteActivityText.StatusKey(status), lethal: line.Lethal);
    }

    private static MoonContractObjective ActionRow(BlacksiteObjectiveRow row) => new MoonContractObjective(row.Label, row.Progress, 1);

    private static BlacksiteObjectiveRow Select(int mission, int drive, bool shadowRaid = true, bool terminal = false)
        => BlacksiteObjectiveRows.Select(terminal, mission, drive, shadowRaid);

    private static bool IsActivity(BlacksiteObjectiveRow row, int progress = 0)
        => row.Activity && row.Label == null && row.Progress == progress;

    private static bool IsAction(BlacksiteObjectiveRow row, string label, int progress = 0)
        => !row.Activity && row.Label == label && row.Progress == progress;

    internal static void Run(Action<bool, string> check)
    {
        // (a) Every status as the Payload belt prints it. A status appended without a pinned line
        //     fails the coverage row at the end of this block.
        var pinned = new HashSet<BlacksiteActivityStatus>();
        void Payload(BlacksiteActivityStatus status, string expected, string why)
        {
            pinned.Add(status);
            var objective = Status(status, BlacksiteContractMode.PayloadCart);
            check(Belt(objective) == expected && !objective.Lethal, why);
        }

        Payload(BlacksiteActivityStatus.None, "BLACKSITE SHIP INBOUND",
            "a client before the host's first status reads the arrival headline, not a blank strip");
        Payload(BlacksiteActivityStatus.Inbound, "BLACKSITE SHIP INBOUND",
            "arrival is one headline naming the ship, without the source title twice");
        Payload(BlacksiteActivityStatus.Deploying, "BLACKSITE TEAM DEPLOYING",
            "deployment is its own headline");
        Payload(BlacksiteActivityStatus.Breaching, "BLACKSITE · TEAM BREACHING",
            "later statuses take the short BLACKSITE prefix");
        Payload(BlacksiteActivityStatus.Searching, "BLACKSITE · LOCATING THE PAYLOAD",
            "a search names the Payload object");
        Payload(BlacksiteActivityStatus.Closing, "BLACKSITE · CLOSING ON THE PAYLOAD",
            "closing names the Payload object");
        Payload(BlacksiteActivityStatus.AtObjective, "BLACKSITE · TEAM AT THE PAYLOAD",
            "the at-objective line takes the mode's noun (in play it comes from Shadow Raid's Inspecting)");
        Payload(BlacksiteActivityStatus.Overriding, "BLACKSITE · BREACHING THE CACHE",
            "the override line names the cache on every mode (in play it comes from Shadow Raid's Overriding)");
        Payload(BlacksiteActivityStatus.Taken, "BLACKSITE · PAYLOAD TAKEN",
            "a held payload says so");
        Payload(BlacksiteActivityStatus.Hauling, "BLACKSITE · PUSHING PAYLOAD",
            "a cart outside is pushed, not hauled");
        Payload(BlacksiteActivityStatus.Loading, "BLACKSITE · TEAM WITHDREW",
            "the retired Loading member still renders a line rather than a blank should an older host publish it");
        Payload(BlacksiteActivityStatus.Loaded, "BLACKSITE · PAYLOAD ABOARD",
            "a payload on their ship says aboard");
        Payload(BlacksiteActivityStatus.Contested, "BLACKSITE · PAYLOAD CONTESTED",
            "a contested payload says so");
        Payload(BlacksiteActivityStatus.Withdrawing, "BLACKSITE · TEAM WITHDRAWING",
            "the withdrawal makes no claim about what the team carries");
        Payload(BlacksiteActivityStatus.Extracted, "BLACKSITE · PAYLOAD LOST",
            "the extracted terminal is the crew's loss");
        Payload(BlacksiteActivityStatus.Denied, "BLACKSITE · TEAM DENIED",
            "the denied terminal says the team was stopped");
        Payload(BlacksiteActivityStatus.Aborted, "BLACKSITE · TEAM WITHDREW",
            "the aborted terminal says the team left");
        Payload(BlacksiteActivityStatus.Slipped, "BLACKSITE · PAYLOAD DROPPED",
            "a slip formats on every mode, naming the mode's object");
        check(pinned.SetEquals((BlacksiteActivityStatus[])Enum.GetValues(typeof(BlacksiteActivityStatus))),
            "every activity status has a pinned Payload belt line");

        // The mode variants whose words differ from the Payload ones.
        void Variant(BlacksiteActivityStatus status, BlacksiteContractMode mode, string expected, bool lethal, string why)
        {
            var objective = Status(status, mode);
            check(Belt(objective) == expected && objective.Lethal == lethal, why);
        }

        Variant(BlacksiteActivityStatus.Taken, BlacksiteContractMode.WitnessEscort, "BLACKSITE · WITNESS IN CUSTODY", false,
            "a person is taken into custody, not picked up");
        Variant(BlacksiteActivityStatus.Hauling, BlacksiteContractMode.WitnessEscort, "BLACKSITE · EXTRACTING WITNESS", true,
            "a witness marched off the moon is the failure clock running, in the danger tier");
        Variant(BlacksiteActivityStatus.Loaded, BlacksiteContractMode.WitnessEscort, "BLACKSITE · WITNESS ABOARD", true,
            "a witness aboard their ship stays in the danger tier");
        Variant(BlacksiteActivityStatus.Slipped, BlacksiteContractMode.WitnessEscort, "BLACKSITE · WITNESS DROPPED", false,
            "a custody break reads as the crew ahead, not a danger");
        Variant(BlacksiteActivityStatus.Extracted, BlacksiteContractMode.WitnessEscort, "BLACKSITE · WITNESS EXTRACTED", false,
            "the witness leaving names the witness, not a generic loss");
        Variant(BlacksiteActivityStatus.Hauling, BlacksiteContractMode.HardDrive, "BLACKSITE · HAULING THE DRIVE", false,
            "a drive outside is hauled, named as the drive");

        // (b) The objective row selector, one row per arm, highest first.
        bool terminalWins = true;
        foreach (int mission in MissionStates)
            foreach (int drive in DriveStates)
            {
                terminalWins &= IsActivity(Select(mission, drive, shadowRaid: true, terminal: true), 1);
                terminalWins &= IsActivity(Select(mission, drive, shadowRaid: false, terminal: true), 1);
            }
        check(terminalWins, "a resolved raid always shows its terminal activity line as complete, whatever the states still say");

        bool deploymentDefers = true;
        foreach (int mission in new[] { Inbound, Deploying, Infiltrating, Overriding, Inspecting })
            deploymentDefers &= IsActivity(Select(mission, SoldierHeld));
        check(deploymentDefers,
            "#725: the squad's approach states defer to the activity line even where a drive arm would apply");

        check(IsAction(Select(Escorting, AtTarget), BlacksiteObjectiveRows.RecoverDrive)
              && IsAction(Select(Approaching, SoldierHeld), BlacksiteObjectiveRows.RecoverDrive),
            "an escorted carrier or a soldier holding the drive asks the crew to recover the hard drive");
        check(Belt(ActionRow(Select(Approaching, SoldierHeld)))
              == "BLACKSITE · RECOVER THE HARD DRIVE FROM THE BLACKSITE TEAM",
            "the belt names the hard drive, not a generic objective, when a soldier has it");
        check(IsAction(Select(Approaching, PlayerHeld), BlacksiteObjectiveRows.KeepDrive),
            "a crew-held drive asks the crew to keep it away, above the approach arm's activity line");
        check(Belt(ActionRow(Select(Approaching, PlayerHeld))) == "BLACKSITE · KEEP THE HARD DRIVE AWAY FROM THE BLACKSITE TEAM",
            "the keep-away sentence names the hard drive on the belt");
        BlacksiteObjectiveRow aboard = Select(Approaching, InShip);
        check(IsAction(aboard, BlacksiteObjectiveRows.HoldDrive, 1) && ActionRow(aboard).IsComplete,
            "a drive in the crew ship is complete, because ship-leave payout reads IsComplete");
        check(IsAction(Select(Tracking, Loose), BlacksiteObjectiveRows.RecoverLooseDrive),
            "a loose drive asks the crew to recover it, above the tracking arm's activity line");

        // The withdrawal, which used to claim cargo on every return rule including empty-handed ones.
        check(IsActivity(Select(Extracting, Missing, shadowRaid: false)),
            "Payload and Whistleblower read the activity line while the team withdraws, not an extraction claim");
        bool withdrawalSaysNothingCarried = true;
        foreach (bool loaded in new[] { false, true })
        {
            BlacksiteActivityStatus status = BlacksiteActivityPolicy.Resolve(
                Extracting, Missing, BlacksiteActivityWire.OutcomePending, BlacksiteActivityWire.ShipLanded,
                new BlacksiteActivitySnapshotFlags(loaded, false, false, false), false, BlacksiteActivityWire.OrderBoard);
            foreach (BlacksiteContractMode mode in Enum.GetValues(typeof(BlacksiteContractMode)))
                withdrawalSaysNothingCarried &= Belt(Status(status, mode)) == "BLACKSITE · TEAM WITHDRAWING";
        }
        check(withdrawalSaysNothingCarried,
            "the line Extracting defers to reads TEAM WITHDRAWING on every mode, loaded or empty-handed");
        check(IsAction(Select(Extracting, SoldierHeld), BlacksiteObjectiveRows.RecoverDrive),
            "a soldier carrying the drive off during the withdrawal still asks the crew to recover it");
        check(IsAction(Select(Extracting, PlayerHeld), BlacksiteObjectiveRows.KeepDrive),
            "a crew-held drive during the withdrawal still asks the crew to keep it away");
        check(IsAction(Select(Extracting, InShip), BlacksiteObjectiveRows.HoldDrive, 1),
            "a drive already in the crew ship stays complete while the team withdraws");
        check(IsAction(Select(Extracting, Loose), BlacksiteObjectiveRows.RecoverLooseDrive),
            "a drive dropped during the withdrawal still asks the crew to recover it");
        check(IsActivity(Select(Extracting, AtTarget)),
            "a Shadow Raid withdrawal with the drive still at its target reads the activity line");
        check(IsActivity(Select(Extracting, Missing)),
            "a Shadow Raid withdrawal with the drive unaccounted for reads the activity line, not a search order");

        check(IsAction(Select(Scheduled, Missing), BlacksiteObjectiveRows.LocateDrive)
              && IsAction(Select(Tracking, Missing), BlacksiteObjectiveRows.LocateDrive),
            "Shadow Raid with no drive found asks the crew to locate it, above the tracking arm");
        check(IsActivity(Select(Scheduled, Missing, shadowRaid: false)),
            "contracts without a drive have nothing to locate and read the activity line");
        check(IsActivity(Select(Approaching, AtTarget)) && IsActivity(Select(Tracking, AtTarget)),
            "the squad approaching or tracking the drive reads the activity line");
        check(IsAction(Select(Recovering, AtTarget), BlacksiteObjectiveRows.KeepDrive),
            "the squad going back for the drive asks the crew to keep it away");
        check(IsAction(Select(Scheduled, AtTarget), BlacksiteObjectiveRows.ProtectObjective)
              && IsAction(Select(Scheduled, DriveGone), BlacksiteObjectiveRows.ProtectObjective),
            "a state no arm names falls back to the protect sentence");

        // (c) Every sentence the selector can produce follows the action-row style.
        var labels = new HashSet<string>(StringComparer.Ordinal);
        foreach (int mission in MissionStates)
            foreach (int drive in DriveStates)
                foreach (bool shadowRaid in new[] { false, true })
                {
                    BlacksiteObjectiveRow row = Select(mission, drive, shadowRaid);
                    if (!row.Activity) labels.Add(row.Label);
                }
        foreach (string label in labels)
            check(IsActionStyle(label),
                "an action sentence is sentence case, ASCII, unpunctuated and names its object, not cargo or 'the objective': " + label);
    }

    private static bool IsActionStyle(string label)
    {
        if (string.IsNullOrEmpty(label) || !char.IsUpper(label[0]) || label == label.ToUpperInvariant())
            return false;
        foreach (char c in label)
            if (c < 0x20 || c > 0x7E) return false;
        return !label.EndsWith(".", StringComparison.Ordinal)
            && label.IndexOf("cargo", StringComparison.OrdinalIgnoreCase) < 0
            && label.IndexOf("the objective from", StringComparison.OrdinalIgnoreCase) < 0
            && label.IndexOf("the objective away", StringComparison.OrdinalIgnoreCase) < 0;
    }
}
