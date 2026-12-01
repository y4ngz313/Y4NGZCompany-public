using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.Whistleblower;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static Checks;

internal static class Program
{
    static MoonContractObjective Step(string key, int done=0, int total=1, bool failed=false) => new MoonContractObjective(key,done,total,failed,key:key);

    // Historical reproduction: a transcription of the shipped BuildObjective(), label only. It is a
    // RECORD of the rule that shipped, never an
    // assertion that the rule is correct: the H checks below assert the defect is present in this
    // transcription, and the checks on the replacement assert it does not have it.
    // `reserved` is declared and deliberately unread - the shipped map had no access to the
    // objective snapshot list at all, which is exactly why no contract ever read CLOSING.
    static string HistoricalBlacksiteLabel(
        string missionState, string driveState, string outcome, bool reserved, bool shadowRaid)
    {
        _ = reserved;
        if (outcome == "Recovered") return "RECOVERY TEAM \u00B7 EXTRACTED CARGO";
        if (outcome == "Denied") return "RECOVERY TEAM \u00B7 DENIED";
        if (outcome == "Aborted") return "RECOVERY TEAM \u00B7 ABORTED";
        if (missionState == "Inbound") return "RECOVERY TEAM \u00B7 INBOUND";
        if (missionState == "Deploying") return "RECOVERY TEAM \u00B7 DEPLOYING";
        if (missionState == "Infiltrating") return "RECOVERY TEAM \u00B7 ON SITE";
        if (missionState == "Overriding") return "RECOVERY TEAM \u00B7 BREACHING THE CACHE";
        if (missionState == "Inspecting") return "RECOVERY TEAM \u00B7 AT THE CACHE";
        if (missionState == "Extracting") return "Stop the recovery team extracting the cargo";
        if (missionState == "EscortingCarrier" || driveState == "SoldierHeld") return "Recover the objective from the hostile carrier";
        if (driveState == "PlayerHeld") return "Keep the objective away from the recovery team";
        if (driveState == "InShip") return "Hold the hard drive aboard against the recovery team";
        if (driveState == "Loose") return "Recover the displaced hard drive";
        if (driveState == "Missing") return shadowRaid ? "Locate the blacksite hard drive" : "RECOVERY TEAM \u00B7 SEARCHING THE FACILITY";
        if (missionState == "ApproachingExpectedDrive") return "RECOVERY TEAM \u00B7 CLOSING ON THE DRIVE";
        if (missionState == "TrackingMissingDrive") return "RECOVERY TEAM \u00B7 SEARCHING";
        if (missionState == "RecoveringDrive") return "Keep the objective away from the recovery team";
        return "Protect the contract objective from Blacksite";
    }

    // The shipped map passed no key, so SignatureKey fell back to the display text, and the
    // escalation-source set the card diffs held the belt TITLE alone.
    static HashSet<string> HistoricalEscalationSources() =>
        new HashSet<string>(StringComparer.Ordinal) { "BLACKSITE RETRIEVAL" };

    static BlacksiteActivityStatus Resolve(
        int missionState = BlacksiteActivityWire.MissionInfiltrating,
        int driveState = BlacksiteActivityWire.DriveMissing,
        int outcome = BlacksiteActivityWire.OutcomePending,
        int shipPhase = BlacksiteActivityWire.ShipLanded,
        bool loaded = false,
        bool carriedOutside = false,
        bool carriedInside = false,
        bool reserved = false,
        bool returning = false,
        int order = BlacksiteActivityWire.OrderApproachObjective,
        bool slipped = false) =>
        BlacksiteActivityPolicy.Resolve(
            missionState, driveState, outcome, shipPhase,
            new BlacksiteActivitySnapshotFlags(loaded, carriedOutside, carriedInside, reserved),
            returning, order, slipped);

    // Historical reproduction: a transcription of MoonContractState
    // .GetWhistleblowerObjectives as it shipped, rows only. It is a
    // RECORD of the rule that shipped, never an assertion that the rule is correct: the H6..H9
    // checks assert the defects are present in this transcription, and the replacement checks assert
    // the replacement does not have them.
    static List<MoonContractObjective> HistoricalWhistleblowerRows(bool inSight, bool neutralized) =>
        new List<MoonContractObjective>
        {
            new MoonContractObjective(
                neutralized || inSight ? "Neutralize the witness" : "Locate the witness",
                neutralized ? 1 : 0,
                1),
        };

    static List<MoonContractObjective> Rows(
        bool located = false, bool inCustody = false, bool beingExtracted = false,
        bool neutralized = false, bool extracted = false, bool aboard = false) =>
        WhistleblowerObjectiveLines.Build(located, inCustody, beingExtracted, neutralized, extracted, aboard);

    // ContractHUDManager.FormatObjectiveLine's tint ladder, modelled here for the same
    // reason AnyFailed/AllComplete are: it lives in a file full of Unity and TMP types. The names
    // are the ContractUiTheme ones so a drift in the real file reads as a drift here.
    static string Tint(MoonContractObjective row) =>
        row.IsFailed ? (row.Lost ? "Dim" : "Danger")
        : row.Lethal ? "Danger"
        : row.IsComplete ? "Dim" : "Accent";

    // The pure possession ladder, driven the way the live adapter drives it: a list of
    // (kind, phase, carrier) triples projected off the replicated manifest snapshots.
    static BlacksitePossessionReading Possession(int kind, params (int Kind, int Phase, ulong Carrier)[] records)
    {
        var projected = new List<BlacksitePossessionRecord>();
        foreach (var record in records)
            projected.Add(new BlacksitePossessionRecord(record.Kind, record.Phase, record.Carrier));
        return BlacksitePossessionPolicy.Resolve(projected, kind);
    }

    // ContractsPilotSection's failed flag is exactly this scan over the row list, and
    // MoonContractRoundEndState.IsContractComplete is exactly the other one. Modelled here rather
    // than linked because both live in files full of Unity and Netcode types.
    static bool AnyFailed(List<MoonContractObjective> rows)
    {
        foreach (var row in rows) if (row.IsFailed) return true;
        return false;
    }

    static bool AllComplete(List<MoonContractObjective> rows)
    {
        foreach (var row in rows) if (!row.IsComplete) return false;
        return true;
    }

    static string CardText(List<MoonContractObjective> rows)
    {
        var selected = ContractHudObjectivePresentation.Select(rows);
        return selected.HasValue
            ? ContractHudObjectivePresentation.WithStatusContext(selected.Value, rows).Text
            : string.Empty;
    }

    static string Text(BlacksiteActivityStatus status, BlacksiteContractMode mode) =>
        BlacksiteActivityText.Format(status, mode).Text;

    static void Main()
    {
        var first=Step("collect"); var second=Step("place");
        Check(ContractHudObjectivePresentation.Select(new[]{first,second})?.SignatureKey=="collect", "only first pending action");
        Check(ContractHudObjectivePresentation.Select(new[]{Step("collect",1),second})?.SignatureKey=="place", "skip previously complete on late join");
        Check(!ContractHudObjectivePresentation.Select(new[]{Step("collect",1)}).HasValue,"no completed history at rest");
        Check(!ContractHudObjectivePresentation.Select(null).HasValue,"empty data is safe");
        Check(ContractHudObjectivePresentation.CompletedPrevious(new[]{Step("collect",1),second},first,second).HasValue,"genuine completion starts transition");
        Check(!ContractHudObjectivePresentation.CompletedPrevious(new[]{first,second},first,second).HasValue,"reordered selection is not completion");
        Check(!ContractHudObjectivePresentation.CompletedPrevious(new[]{Step("collect",1),second},null,second).HasValue,"late join never replays past checks");
        Check(!ContractHudObjectivePresentation.CompletedPrevious(new[]{Step("collect",1)},first,first).HasValue,"same identity never animates a new step");
        var tickA=new MoonContractObjective("Collect 1/3",1,3,key:"collect");
        var tickB=new MoonContractObjective("Collect 2/3",2,3,key:"collect");
        Check(!ContractHudObjectivePresentation.CompletedPrevious(new[]{tickB},tickA,tickB).HasValue,"counter update never retypes the entry");
        Check(ContractHudObjectivePresentation.Select(new[]{first,Step("lost",failed:true)})?.IsFailed==true,"failure takes priority over current action");
        var timer=new MoonContractObjective("DETONATION 01:20",0,1,kind:MoonContractObjectiveKind.Status,key:"timer");
        var serial=new MoonContractObjective("SERIAL 1234",0,1,kind:MoonContractObjectiveKind.Status,key:"serial");
        Check(ContractHudObjectivePresentation.Select(new[]{timer,first,second})?.SignatureKey=="collect","status is not an extra objective");
        Check(ContractHudObjectivePresentation.Select(new[]{timer})?.SignatureKey=="timer","status-only contracts still show information");
        var contextual=ContractHudObjectivePresentation.WithStatusContext(first,new[]{timer,serial,first,second});
        Check(contextual.Text.Contains("01:20") && contextual.Text.Contains("1234"),"countdown and serial retained in current entry");
        Check(!contextual.Text.Contains("place"),"future objective stays hidden");
        Check(contextual.SignatureKey==first.SignatureKey,"context never changes step identity");
        var completeStatus=new MoonContractObjective("DONE",1,1,kind:MoonContractObjectiveKind.Status);
        Check(!ContractHudObjectivePresentation.WithStatusContext(first,new[]{completeStatus}).Text.Contains("DONE"),"completed statuses do not linger");
        Check(!ContractHudObjectivePresentation.Escape("<size=99>text").Contains('<'),"objective cannot change TMP layout with markup");
        var locate0 = Step("blackout.locate", 0, 3);
        var locate1 = Step("blackout.locate", 1, 3);
        var locate3 = Step("blackout.locate", 3, 3);
        var reset0 = Step("blackout.breakers", 0, 3);
        Check(ContractHudObjectivePresentation.BlackoutPair(new[]{locate0, reset0}) == null, "Blackout hides reset before discovery");
        Check(ContractHudObjectivePresentation.BlackoutPair(new[]{locate1, reset0})?.Length == 2, "Blackout reveals both counters after first discovery");
        Check(ContractHudObjectivePresentation.BlackoutPair(new[]{locate3, reset0})?[0].IsComplete == true, "Blackout keeps completed locate row while resetting");
        Check(ContractHudObjectivePresentation.BlackoutPair(new[]{locate3, Step("blackout.breakers",3,3)}) == null, "Blackout releases pair for return to orbit");
        Check(ContractHudObjectivePresentation.BlackoutPair(new[]{Step("blackout.locate",1),Step("blackout.breakers")}) == null, "single breaker retains sequential behavior");
        Check(ContractHudObjectivePresentation.BlackoutPair(new[]{first,second}) == null, "other contracts retain one current action");
        string scrambled = ContractHudScramble.GetText(4);
        Check(ReferenceEquals(scrambled, ContractHudScramble.GetText(4)), "scramble cached within tick");
        Check(scrambled.Length == 36 && ContractHudScramble.GetText(5).Length == 36, "scramble has stable width in vanilla monospace font");
        Check(scrambled != ContractHudScramble.GetText(5), "scramble changes between ticks");
        Check(!scrambled.Contains('<') && !scrambled.Contains('>'), "scramble cannot inject TMP tags");
        // The Seraphim scan header is a 12-character window of this stream, polled every
        // frame on the HUD's 4 Hz tick. One simulated second at 60 frames a second must give exactly
        // four headers, each the cached leading window of that tick's HUD text.
        var scanHeaders = new List<string>();
        string lastScanHeader = null;
        for (int frame = 0; frame < 60; frame++)
        {
            int tick = (int)(frame / 60f * 4f);
            string header = ContractHudScramble.GetText(tick, 12);
            Check(header.Length == 12, "seraphim scan header is 12 characters, inside the 16 the scan box fits");
            Check(header == ContractHudScramble.GetText(tick).Substring(0, 12), "seraphim scan header is a window of the HUD scramble");
            foreach (char c in header)
                Check((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || "#$%&*+=?!".IndexOf(c) >= 0, "seraphim scan header uses the HUD scramble characters");
            if (!ReferenceEquals(header, lastScanHeader)) scanHeaders.Add(header);
            lastScanHeader = header;
        }
        Check(scanHeaders.Count == 4, "seraphim scan header refreshes four times a second");
        // Completion pins. A boolean action step that a provider reports incomplete after it
        // was seen complete is rewritten complete; counters, status rows and failures are untouched.
        var pinned = new HashSet<string>(StringComparer.Ordinal);
        var regressed = new List<string>();
        var pinList = new List<MoonContractObjective> { Step("payload.locate", 1), Step("payload.move") };
        ContractHudObjectivePresentation.PinCompletedActions(pinList, pinned, regressed);
        Check(pinned.Contains("payload.locate") && regressed.Count == 0, "completed step is pinned without a regression");
        pinList = new List<MoonContractObjective> { Step("payload.locate"), Step("payload.move") };
        ContractHudObjectivePresentation.PinCompletedActions(pinList, pinned, regressed);
        Check(pinList[0].IsComplete && pinList[0].SignatureKey == "payload.locate", "regressed step stays complete on the card");
        Check(regressed.Count == 1 && regressed[0] == "payload.locate", "regression is reported once per read");
        Check(ContractHudObjectivePresentation.Select(pinList)?.SignatureKey == "payload.move", "pinned step does not reselect");
        pinList = new List<MoonContractObjective> { Step("payload.locate", failed: true) };
        ContractHudObjectivePresentation.PinCompletedActions(pinList, pinned, regressed);
        Check(pinList[0].IsFailed && !pinList[0].IsComplete, "a failed step is never pinned complete");
        var counter = new List<MoonContractObjective> { Step("waste.load", 3, 3) };
        ContractHudObjectivePresentation.PinCompletedActions(counter, pinned, regressed);
        counter = new List<MoonContractObjective> { Step("waste.load", 2, 3) };
        ContractHudObjectivePresentation.PinCompletedActions(counter, pinned, regressed);
        Check(!counter[0].IsComplete && counter[0].Complete == 2, "counted rows are never pinned");
        var statusRow = new List<MoonContractObjective> { new MoonContractObjective("DONE", 1, 1, kind: MoonContractObjectiveKind.Status, key: "status") };
        ContractHudObjectivePresentation.PinCompletedActions(statusRow, pinned, regressed);
        Check(!pinned.Contains("status"), "status rows are never pinned");
        var keyless = new List<MoonContractObjective> { new MoonContractObjective("Locate the witness", 1, 1) };
        ContractHudObjectivePresentation.PinCompletedActions(keyless, pinned, regressed);
        keyless = new List<MoonContractObjective> { new MoonContractObjective("Locate the witness", 0, 1) };
        ContractHudObjectivePresentation.PinCompletedActions(keyless, pinned, regressed);
        Check(keyless[0].IsComplete && keyless[0].Key == null, "keyless rows pin by text and keep their null key");
        ContractHudObjectivePresentation.PinCompletedActions(null, pinned, regressed);
        Check(regressed.Count == 2, "null lists are safe");

        // ---------------------------------------------------------------------------------
        // Historical reproduction of the shipped defects H1, H2, H4 and H5.
        // The checks on the replacement below exercise its behavior.
        // ---------------------------------------------------------------------------------
        Check(HistoricalBlacksiteLabel("Infiltrating", "Missing", "Pending", reserved: true, shadowRaid: false)
              == HistoricalBlacksiteLabel("Infiltrating", "Missing", "Pending", reserved: false, shadowRaid: false),
            "H1: the shipped map read no objective reservation, so a reserved payload changed nothing");
        bool historicalEverCloses = false;
        foreach (string mission in new[] { "Scheduled", "Inbound", "Deploying", "Infiltrating", "Overriding", "Inspecting", "Extracting", "EscortingCarrier", "RecoveringDrive" })
            historicalEverCloses |= HistoricalBlacksiteLabel(mission, "Missing", "Pending", true, false).Contains("CLOSING");
        Check(!historicalEverCloses, "H2: no CLOSING label existed for any non-drive contract, reserved or not");
        var historicalBefore = HistoricalEscalationSources();
        var historicalAfter = HistoricalEscalationSources();
        historicalAfter.ExceptWith(historicalBefore);
        Check(historicalAfter.Count == 0,
            "H4: the escalation-source set held the constant title alone, so no status change ever fired the cue");
        bool historicalNamesPayload = false;
        foreach (string mission in new[] { "Inbound", "Deploying", "Infiltrating", "Overriding", "Inspecting", "ApproachingExpectedDrive", "TrackingMissingDrive" })
            historicalNamesPayload |= HistoricalBlacksiteLabel(mission, "Missing", "Pending", true, false).Contains("PAYLOAD");
        Check(!historicalNamesPayload, "H5: the shipped map named the drive or the cache on every contract");

        // ---------------------------------------------------------------------------------
        // Inspect every status/mode pair for markup and duplicated source labels.
        // ---------------------------------------------------------------------------------
        var statuses = (BlacksiteActivityStatus[])Enum.GetValues(typeof(BlacksiteActivityStatus));
        var modes = (BlacksiteContractMode[])Enum.GetValues(typeof(BlacksiteContractMode));
        bool noMarkup = true, noSourceEcho = true;
        foreach (var status in statuses)
        {
            foreach (var mode in modes)
            {
                string text = Text(status, mode);
                noMarkup &= !text.Contains('<') && !text.Contains('>');
                noSourceEcho &= !text.StartsWith("RECOVERY TEAM", StringComparison.Ordinal);
            }
        }
        Check(noMarkup, "no belt segment carries TMP markup the belt would have to strip");
        Check(noSourceEcho, "no belt segment repeats RECOVERY TEAM; the belt title supplies the source");

        bool keysDistinct = true;
        var statusKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var status in statuses)
        {
            string key = BlacksiteActivityText.StatusKey(status);
            keysDistinct &= key.StartsWith("blacksite.", StringComparison.Ordinal) && statusKeys.Add(key);
        }
        Check(keysDistinct, "every status carries its own blacksite.<status> signature key");
        Check(BlacksiteActivityText.StatusKey(BlacksiteActivityStatus.Taken)
              != BlacksiteActivityText.StatusKey(BlacksiteActivityStatus.Contested),
            "the signature changes across a status change without depending on the display text");

        // Ladder precedence, highest rung first.
        Check(Resolve(outcome: BlacksiteActivityWire.OutcomeRecovered, returning: true,
                shipPhase: BlacksiteActivityWire.ShipBoarding)
              == BlacksiteActivityStatus.Extracted, "a terminal outcome beats withdrawal");
        Check(Resolve(outcome: BlacksiteActivityWire.OutcomeDenied) == BlacksiteActivityStatus.Denied, "Denied is terminal");
        Check(Resolve(outcome: BlacksiteActivityWire.OutcomeAborted) == BlacksiteActivityStatus.Aborted, "Aborted is terminal");
        Check(Resolve(shipPhase: BlacksiteActivityWire.ShipBoarding) == BlacksiteActivityStatus.Withdrawing, "boarding is withdrawal");
        Check(Resolve(shipPhase: BlacksiteActivityWire.ShipDeparting) == BlacksiteActivityStatus.Withdrawing, "departing is withdrawal");
        Check(Resolve(shipPhase: BlacksiteActivityWire.ShipDeparted) == BlacksiteActivityStatus.Withdrawing, "departed is withdrawal");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionExtracting) == BlacksiteActivityStatus.Withdrawing,
            "the extracting mission state is withdrawal");
        // t=+0 DRIVE ABOARD. Before any manifest record says Loaded, nothing reads as
        // Loaded: the ship's cargo stand is not a proof of what is aboard.
        Check(Resolve(missionState: BlacksiteActivityWire.MissionInbound, driveState: BlacksiteActivityWire.DriveAtExpectedTarget,
                shipPhase: BlacksiteActivityWire.ShipInbound, order: BlacksiteActivityWire.OrderDeploy) == BlacksiteActivityStatus.Inbound
              && Resolve(shipPhase: BlacksiteActivityWire.ShipInbound, missionState: BlacksiteActivityWire.MissionInbound) == BlacksiteActivityStatus.Inbound,
            "a fresh raid with no manifest record reads as inbound, never loaded");
        Check(Resolve(loaded: true, carriedOutside: true, driveState: BlacksiteActivityWire.DrivePlayerHeld)
              == BlacksiteActivityStatus.Loaded, "a loaded snapshot beats a carried one and the drive state");
        Check(Resolve(carriedOutside: true, driveState: BlacksiteActivityWire.DrivePlayerHeld) == BlacksiteActivityStatus.Hauling,
            "a carried snapshot outside beats the drive state");
        Check(Resolve(carriedInside: true) == BlacksiteActivityStatus.Taken, "a carried snapshot inside reads as taken");
        Check(Resolve(reserved: true, missionState: BlacksiteActivityWire.MissionInfiltrating) == BlacksiteActivityStatus.Closing,
            "a reserved snapshot beats the mission state, which is what makes CLOSING fire on every contract");
        Check(Resolve(driveState: BlacksiteActivityWire.DriveSoldierHeld) == BlacksiteActivityStatus.Taken,
            "the drive state beats the mission state");
        Check(Resolve(driveState: BlacksiteActivityWire.DrivePlayerHeld) == BlacksiteActivityStatus.Contested, "a player-held drive is contested");
        Check(Resolve(driveState: BlacksiteActivityWire.DriveInShip) == BlacksiteActivityStatus.Contested, "a drive in the crew ship is contested");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionScheduled, order: BlacksiteActivityWire.OrderDeploy) == BlacksiteActivityStatus.Inbound, "Scheduled reads as inbound");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionInbound, order: BlacksiteActivityWire.OrderDeploy) == BlacksiteActivityStatus.Inbound, "Inbound reads as inbound");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionDeploying, order: BlacksiteActivityWire.OrderDeploy) == BlacksiteActivityStatus.Deploying, "Deploying reads as deploying");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionInfiltrating) == BlacksiteActivityStatus.Breaching, "Infiltrating reads as breaching");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionOverriding) == BlacksiteActivityStatus.Overriding, "Overriding reads as overriding");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionInspecting) == BlacksiteActivityStatus.AtObjective, "Inspecting reads as at the objective");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionApproachingExpectedDrive) == BlacksiteActivityStatus.Closing, "ApproachingExpectedDrive reads as closing");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionTrackingMissingDrive) == BlacksiteActivityStatus.Searching, "TrackingMissingDrive reads as searching");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionRecoveringDrive) == BlacksiteActivityStatus.Searching, "RecoveringDrive reads as searching");

        // Squad order tiebreaker: host-only knowledge, and it may only advance a coarse label.
        Check(Resolve(missionState: BlacksiteActivityWire.MissionInbound, order: BlacksiteActivityWire.OrderBoard)
              == BlacksiteActivityStatus.Withdrawing, "a boarding order is a withdrawal wherever the mission state still says inbound");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionDeploying, order: BlacksiteActivityWire.OrderSearchLastKnown)
              == BlacksiteActivityStatus.Searching, "a search order advances a coarse deploying label");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionDeploying, order: BlacksiteActivityWire.OrderContact)
              == BlacksiteActivityStatus.Searching, "a contact order advances a coarse deploying label");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionInbound, order: BlacksiteActivityWire.OrderInfiltrate)
              == BlacksiteActivityStatus.Breaching, "an infiltrate order advances a coarse inbound label");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionApproachingExpectedDrive, order: BlacksiteActivityWire.OrderInfiltrate)
              == BlacksiteActivityStatus.Closing, "the tiebreaker never walks a specific label back to a coarse one");
        Check(Resolve(missionState: BlacksiteActivityWire.MissionTrackingMissingDrive, order: BlacksiteActivityWire.OrderInfiltrate)
              == BlacksiteActivityStatus.Searching, "an infiltrate order never overrides an active search");

        Check(BlacksiteActivityText.Format(BlacksiteActivityStatus.Hauling, BlacksiteContractMode.WitnessEscort).Lethal,
            "S14 U4: a witness being marched out is a lethal-tier section");
        Check(BlacksiteActivityText.Format(BlacksiteActivityStatus.Loaded, BlacksiteContractMode.WitnessEscort).Lethal,
            "S14 U4: a witness aboard their ship is a lethal-tier section");
        bool nonWitnessNeverLethal = true;
        foreach (var status in statuses)
            foreach (var mode in modes)
                if (mode != BlacksiteContractMode.WitnessEscort)
                    nonWitnessNeverLethal &= !BlacksiteActivityText.Format(status, mode).Lethal;
        Check(nonWitnessNeverLethal, "the squad is hazardous, not instantly fatal, on every other mode");

        // Debounce over a scripted timeline. The clock is injected, so no Unity time is involved.
        var juggle = new BlacksiteActivityDebounce();
        int accepted = 0;
        if (juggle.Tick(BlacksiteActivityStatus.Taken, true, 0f, out _)) accepted++;
        Check(accepted == 1 && juggle.Current == BlacksiteActivityStatus.Taken, "the first status is accepted with no dwell to serve");
        for (float t = 0.25f; t <= 1f; t += 0.25f)
            if (juggle.Tick(BlacksiteActivityStatus.Contested, true, t, out _)) accepted++;
        for (float t = 1.25f; t <= 2.75f; t += 0.25f)
            if (juggle.Tick(BlacksiteActivityStatus.Taken, true, t, out _)) accepted++;
        Check(accepted == 1 && juggle.Current == BlacksiteActivityStatus.Taken,
            "a Taken -> Contested -> Taken juggle inside three seconds yields exactly one accepted status");

        var confirm = new BlacksiteActivityDebounce();
        confirm.Tick(BlacksiteActivityStatus.Breaching, true, 0f, out _);
        Check(!confirm.Tick(BlacksiteActivityStatus.Searching, true, 2.25f, out _), "one tick of a new answer is not a change");
        Check(confirm.Tick(BlacksiteActivityStatus.Searching, true, 2.5f, out _), "two consecutive ticks past the dwell are");
        Check(!confirm.Tick(BlacksiteActivityStatus.Breaching, true, 4.75f, out _),
            "the flip-back guard refuses a return to the status just left inside three seconds");
        Check(confirm.Tick(BlacksiteActivityStatus.Breaching, true, 5.75f, out _)
              || confirm.Tick(BlacksiteActivityStatus.Breaching, true, 6f, out _),
            "the flip-back guard releases after three seconds");

        var terminal = new BlacksiteActivityDebounce();
        terminal.Tick(BlacksiteActivityStatus.Taken, true, 0f, out _);
        Check(terminal.Tick(BlacksiteActivityStatus.Extracted, true, 0.25f, out _) && terminal.Current == BlacksiteActivityStatus.Extracted,
            "a terminal outcome is accepted instantly, dwell and confirmation bypassed");
        var withdrawal = new BlacksiteActivityDebounce();
        withdrawal.Tick(BlacksiteActivityStatus.Taken, true, 0f, out _);
        Check(withdrawal.Tick(BlacksiteActivityStatus.Withdrawing, true, 0.25f, out _), "withdrawal is one-way and bypasses the dwell too");

        var sticky = new BlacksiteActivityDebounce();
        sticky.Tick(BlacksiteActivityStatus.Hauling, true, 0f, out _);
        bool stickyHeld = true;
        for (float t = 2.25f; t <= 3.75f; t += 0.25f)
            stickyHeld &= !sticky.Tick(BlacksiteActivityStatus.Searching, false, t, out _);
        Check(stickyHeld && sticky.Current == BlacksiteActivityStatus.Hauling,
            "a carrier lost for under two seconds keeps Hauling even though the dwell has expired");
        bool stickyReleased = false;
        for (float t = 4.25f; t <= 5f; t += 0.25f)
            stickyReleased |= sticky.Tick(BlacksiteActivityStatus.Searching, false, t, out _);
        Check(stickyReleased, "the sticky carrier releases once the two seconds are up");

        // ---------------------------------------------------------------------------------
        // H6..H9: the historical reproduction of the shipped Whistleblower card. These
        // assert the SHIPPED rule's defects are present in the transcription above.
        // ---------------------------------------------------------------------------------
        bool historicalAlwaysOneRow = true, historicalNeverFails = true, historicalNeverStatus = true;
        foreach (bool inSight in new[] { false, true })
            foreach (bool dead in new[] { false, true })
            {
                var historicalRows = HistoricalWhistleblowerRows(inSight, dead);
                historicalAlwaysOneRow &= historicalRows.Count == 1;
                historicalNeverFails &= !AnyFailed(historicalRows);
                foreach (var row in historicalRows)
                    historicalNeverStatus &= row.Kind != MoonContractObjectiveKind.Status;
            }
        Check(historicalAlwaysOneRow, "H6: the shipped card was one row in every state the contract could reach");
        Check(historicalNeverFails,
            "H7: no state produced a failed row, so the contract could never fail and the catalog's \"or the contract voids\" was unreachable");
        Check(historicalNeverStatus,
            "H8: there was no status row at all, so WithStatusContext had nothing to append and the card could never say where the witness was");
        Check(HistoricalWhistleblowerRows(false, false)[0].SignatureKey != HistoricalWhistleblowerRows(true, false)[0].SignatureKey,
            "H9: the single row was keyless, so its identity was its display text and the locate/neutralize wording change re-typed the whole entry");

        // ---------------------------------------------------------------------------------
        // The replacement rows.
        // ---------------------------------------------------------------------------------
        Check(Rows().Count == 1 && Rows()[0].Text == "Locate the witness" && Rows()[0].SignatureKey == "whistleblower.locate",
            "an undiscovered witness is one keyed action row");
        Check(Rows(located: true)[0].Text == "Neutralize the witness"
              && Rows(located: true)[0].SignatureKey == Rows()[0].SignatureKey,
            "the locate/neutralize wording change keeps one stable key, because it is the same action");
        Check(Rows(inCustody: true)[0].Text == "Neutralize the witness",
            "a man in an escort's hands has been found whether or not anybody is looking at him");
        // The custody status rows are absent. The belt
        // already says WITNESS IN CUSTODY / EXTRACTING WITNESS / WITNESS ABOARD, so the card is the
        // action row alone and WithStatusContext has nothing left to append to it.
        Check(CardText(Rows(inCustody: true)) == "Neutralize the witness",
            "custody is the belt's to report; the card line is the action row and nothing else");
        Check(CardText(Rows(inCustody: true, beingExtracted: true)) == "Neutralize the witness",
            "being extracted does not append to the card either - EXTRACTING WITNESS is the belt line");
        Check(Rows(inCustody: true).Count == 1 && Rows(inCustody: true, beingExtracted: true).Count == 1,
            "neither custody reading emits a second row");
        Check(Rows(inCustody: true)[0].Kind == MoonContractObjectiveKind.Action
              && Rows(inCustody: true, beingExtracted: true)[0].Kind == MoonContractObjectiveKind.Action,
            "and the one row that is left is the action row, not a status row");
        Check(!AnyFailed(Rows(inCustody: true)) && !AnyFailed(Rows(located: true)) && !AnyFailed(Rows(neutralized: true)),
            "nothing short of extraction fails the contract");

        var extractedRows = Rows(located: true, extracted: true);
        Check(AnyFailed(extractedRows), "extraction fails the contract through the row list, which is the whole mechanism");
        Check(ContractHudObjectivePresentation.Select(extractedRows)?.SignatureKey == "whistleblower.extracted",
            "the failed row is what the card selects");
        // The failed row says what happened rather than naming a state.
        Check(ContractHudObjectivePresentation.Select(extractedRows)?.Text == "BLACKSITE TEAM LEFT WITH THE WITNESS",
            "the failed row names the departure, in the same words the Payload and Shadow Raid cards use");
        Check(extractedRows[0].Kind == MoonContractObjectiveKind.Status && extractedRows[0].IsFailed,
            "the failed row is a status row and leads the list, exactly as PayloadContract's does");
        Check(extractedRows.Count == 2 && extractedRows[1].IsFailed,
            "an extracted contract carries no custody row and its action row is failed too, so no step reads as still takeable");
        Check(!AllComplete(extractedRows), "a failed contract can never satisfy the round-end completion scan");

        Check(AllComplete(Rows(located: true, neutralized: true)) && Rows(located: true, neutralized: true).Count == 1,
            "a neutralized witness is one complete row, which is how the contract resolves as a win");
        var pinnedWitness = new HashSet<string>(StringComparer.Ordinal);
        var regressedWitness = new List<string>();
        var witnessPinList = Rows(located: true, neutralized: true);
        ContractHudObjectivePresentation.PinCompletedActions(witnessPinList, pinnedWitness, regressedWitness);
        var witnessAfter = Rows();
        ContractHudObjectivePresentation.PinCompletedActions(witnessAfter, pinnedWitness, regressedWitness);
        Check(witnessAfter[0].IsComplete && regressedWitness.Contains("whistleblower.locate"),
            "the explicit key lets PinCompletedActions hold a neutralized witness ticked even as the wording falls back");
        var witnessFailPin = Rows(extracted: true);
        ContractHudObjectivePresentation.PinCompletedActions(witnessFailPin, pinnedWitness, regressedWitness);
        Check(witnessFailPin[1].IsFailed && !witnessFailPin[1].IsComplete,
            "a failed action row is never pinned complete over the failure");

        bool witnessRowsClean = true;
        var witnessKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var state in new[]
                 {
                     Rows(), Rows(located: true), Rows(inCustody: true),
                     Rows(inCustody: true, beingExtracted: true),
                     Rows(located: true, neutralized: true), Rows(located: true, extracted: true),
                     // The fourth custody reading has to satisfy the same hygiene rules.
                     Rows(inCustody: true, beingExtracted: true, aboard: true),
                 })
            foreach (var row in state)
            {
                witnessRowsClean &= !string.IsNullOrWhiteSpace(row.Text)
                    && !row.Text.Contains('<') && !row.Text.Contains('>')
                    && row.SignatureKey.StartsWith("whistleblower.", StringComparison.Ordinal);
                if (row.Kind == MoonContractObjectiveKind.Status)
                    witnessRowsClean &= row.Text == row.Text.ToUpperInvariant();
                witnessKeys.Add(row.SignatureKey);
            }
        Check(witnessRowsClean,
            "every witness row is non-empty, markup-free and keyed, and every status row is in uppercase status form");
        // Two, not three: whistleblower.custody does not exist, leaving the action row and
        // the failed departure row.
        Check(witnessKeys.Count == 2, "the contract's two remaining rows carry two distinct keys");
        Check(!witnessKeys.Contains("whistleblower.custody"),
            "and neither of them is the deleted custody status row");

        // ---------------------------------------------------------------------------------
        // Blacksite possession in the objective body.
        // ---------------------------------------------------------------------------------
        // The pure ladder first. Highest phase reached wins, because the card speaks about the
        // KIND and a kind can hold more than one record.
        Check(Possession(BlacksitePossessionWire.KindPayload).Possession == BlacksitePossession.None,
            "an empty manifest is nobody holding anything");
        Check(Possession(BlacksitePossessionWire.KindPayload,
                  (BlacksitePossessionWire.KindShadowDrive, BlacksitePossessionWire.PhaseCarried, 7UL))
              .Possession == BlacksitePossession.None,
            "a record of another kind never answers for this one");
        Check(Possession(BlacksitePossessionWire.KindPayload,
                  (BlacksitePossessionWire.KindPayload, BlacksitePossessionWire.PhaseReserved, 7UL))
              .Possession == BlacksitePossession.Claimed,
            "a reservation is a claim, not a hold");
        var carried = Possession(BlacksitePossessionWire.KindPayload,
            (BlacksitePossessionWire.KindPayload, BlacksitePossessionWire.PhaseCarried, 7UL));
        Check(carried.Possession == BlacksitePossession.Held && carried.IsHeld && !carried.IsAboard
              && carried.CarrierId == 7UL,
            "a carried record is a hold and names its carrier");
        Check(Possession(BlacksitePossessionWire.KindPayload,
                  (BlacksitePossessionWire.KindPayload, BlacksitePossessionWire.PhaseStaged, 0UL)).IsHeld,
            "staged at their rendezvous is still theirs and still recoverable");
        var aboardRecord = Possession(BlacksitePossessionWire.KindWitness,
            (BlacksitePossessionWire.KindWitness, BlacksitePossessionWire.PhaseLoaded, 7UL));
        Check(aboardRecord.IsAboard && aboardRecord.IsHeld && aboardRecord.CarrierId == 0UL,
            "aboard is a hold too - the crew can still take it back - and no phase but Carried names a live carrier");
        Check(Possession(BlacksitePossessionWire.KindShadowDrive,
                  (BlacksitePossessionWire.KindShadowDrive, BlacksitePossessionWire.PhaseExtracted, 0UL)).IsGone,
            "extracted is gone");
        Check(Possession(BlacksitePossessionWire.KindSurvey,
                  (BlacksitePossessionWire.KindSurvey, BlacksitePossessionWire.PhaseAvailable, 0UL),
                  (BlacksitePossessionWire.KindSurvey, BlacksitePossessionWire.PhaseLoaded, 0UL),
                  (BlacksitePossessionWire.KindSurvey, BlacksitePossessionWire.PhaseCarried, 9UL))
              .Possession == BlacksitePossession.Aboard,
            "the furthest record wins whatever order the list is in");
        Check(!Possession(BlacksitePossessionWire.KindPayload,
                  (BlacksitePossessionWire.KindPayload, BlacksitePossessionWire.PhaseUnavailable, 0UL)).IsHeld
              && !Possession(BlacksitePossessionWire.KindPayload,
                  (BlacksitePossessionWire.KindPayload, BlacksitePossessionWire.PhaseAvailable, 0UL)).IsHeld,
            "an unclaimed or written-off record is not a possession the card has to report");
        Check(BlacksitePossessionPolicy.Resolve(null, BlacksitePossessionWire.KindPayload).Possession
              == BlacksitePossession.None,
            "no mission, no snapshots, no claim - the shipped card");

        // The witness aboard their ship, through the real builder: still one row.
        var aboardRows = Rows(inCustody: true, beingExtracted: true, aboard: true);
        Check(CardText(aboardRows) == "Neutralize the witness",
            "aboard their ship is the belt's WITNESS ABOARD; the card line stays the bare action row");
        Check(aboardRows.Count == 1 && aboardRows[0].SignatureKey == "whistleblower.locate",
            "the only row a held witness puts on the card is the action row, whatever the reading");
        Check(Rows(aboard: true).Count == 1 && Rows(aboard: true)[0].Text == "Neutralize the witness",
            "a witness stowed aboard has been found, whether or not an escort still has hands on him");
        Check(!AnyFailed(aboardRows), "aboard is not yet a failure; departure is");

        // The tint rule. With the status row deleted the action row's own Lethal flag is the ONLY
        // thing left to tint the card line.
        Check(Tint(aboardRows[0]) == "Danger",
            "a witness on their ship is a danger-tier line on the card, not a routine step");
        Check(Tint(Rows(inCustody: true)[0]) == "Accent",
            "plain custody is not: the crew still has the whole facility to work with");
        Check(Tint(extractedRows[0]) == "Dim",
            "the departed row is dim, not red: there is nothing left to act on");
        Check(extractedRows[0].Lost && extractedRows[0].IsFailed,
            "and it is Lost AND Failed, so the scan still voids the contract");
        Check(Tint(Step("payload.status", failed: true)) == "Danger",
            "a failure that is NOT a departure keeps the danger tier");
        Check(!new MoonContractObjective("x", 0, 1).Lost && !new MoonContractObjective("x", 0, 1).Lethal,
            "Lost is last and defaults false, so every pre-#1076 row and pin is unchanged");

        // ---------------------------------------------------------------------------------
        // The departed Shadow Raid drive. The card strikes and dims
        // SHADOW RAID and shows one dim DRIVE LOST line - no checkbox, no voided line. Every
        // other failure keeps its row and 'Contract voided.'. GetShadowRaidObjectives lives in a
        // Unity file, so its departed rows are transcribed as it emits them: the failed, lost
        // status row first, then the drill rows failed by the same latch.
        // ---------------------------------------------------------------------------------
        var driveGone = new List<MoonContractObjective>
        {
            new MoonContractObjective("DRIVE LOST", 0, 1, true, MoonContractObjectiveKind.Status, key: "shadow.blacksite", lost: true),
            new MoonContractObjective("Collect the drill from the drop ship", 1, 1, true, key: "shadow.drill.collect"),
            new MoonContractObjective("Drop the drill in front of the container", 1, 1, true, key: "shadow.drill.mount"),
            new MoonContractObjective("Wait for the drill to finish", 0, 1, true, key: "shadow.drill.hold"),
            new MoonContractObjective("Recover the hard drive", 0, 1, true, key: "shadow.drive"),
        };
        var driveCard = ContractHudObjectivePresentation.Select(driveGone);
        Check(driveCard?.SignatureKey == "shadow.blacksite", "the departed drive's lost row is the row the card selects");
        Check(ContractHudObjectivePresentation.Title("SHADOW RAID", ContractHudObjectivePresentation.IsDriveDeparted(driveCard))
              == "<s>SHADOW RAID</s>",
            "the departed Shadow Raid card strikes its title");
        Check(!ContractHudObjectivePresentation.AppendsVoidedLine(driveCard.Value),
            "and writes no 'Contract voided.' under the row, so the body is one line");
        Check(CardText(driveGone) == "DRIVE LOST" && driveCard.Value.Kind == MoonContractObjectiveKind.Status
              && Tint(driveCard.Value) == "Dim",
            "that line is DRIVE LOST alone, a status row with no checkbox, in the dim tier");
        Check(Text(BlacksiteActivityStatus.Extracted, BlacksiteContractMode.HardDrive) == driveCard.Value.Text,
            "the card line and the belt's terminal status say the same two words");
        Check(!ContractHudObjectivePresentation.CompletedPrevious(driveGone,
                  new MoonContractObjective("Recover the hard drive from the Blacksite team", 0, 1, key: "shadow.blacksite.recover"),
                  driveCard).HasValue,
            "the departure is never animated as a ticked step; the card goes straight to the struck state");
        Check(AnyFailed(driveGone) && !AllComplete(driveGone),
            "MoonContractState's failure fact is unchanged: the scan still fails the contract for payout and report");

        var witnessGone = ContractHudObjectivePresentation.Select(extractedRows);
        var cartGone = new MoonContractObjective("BLACKSITE TEAM LEFT WITH THE CART", 0, 1, true,
            MoonContractObjectiveKind.Status, key: "payload.blacksite", lost: true);
        Check(!ContractHudObjectivePresentation.IsDriveDeparted(witnessGone) && !ContractHudObjectivePresentation.IsDriveDeparted(cartGone)
              && ContractHudObjectivePresentation.AppendsVoidedLine(witnessGone.Value)
              && ContractHudObjectivePresentation.AppendsVoidedLine(cartGone),
            "the witness and Payload departures keep their row and the voided line; D6 is the drive's alone");
        Check(ContractHudObjectivePresentation.Title("WHISTLEBLOWER", ContractHudObjectivePresentation.IsDriveDeparted(witnessGone))
              == "WHISTLEBLOWER",
            "and their titles are not struck");
        Check(ContractHudObjectivePresentation.AppendsVoidedLine(Step("payload.status", failed: true)),
            "a failure that is not a departure keeps the voided line");
        Check(!ContractHudObjectivePresentation.IsDriveDeparted(new MoonContractObjective("DRIVE LOST", 0, 1, true,
                  MoonContractObjectiveKind.Status, key: "shadow.blacksite")),
            "a drive row that is failed but not Lost is not the departure");
        Check(!ContractHudObjectivePresentation.IsDriveDeparted(null)
              && !ContractHudObjectivePresentation.AppendsVoidedLine(Step("shadow.drive")),
            "no selection strikes nothing, and a live row never carries the voided line");
        Check(ContractHudObjectivePresentation.Title("<size=99>RAID", true) == "<s>\u2039size=99\u203aRAID</s>",
            "the title escapes the name it wraps, so only the renderer's strike tag is markup");

        // ---------------------------------------------------------------------------------
        // The custody-break status has its own identity, not Contested.
        Check(BlacksiteActivityText.StatusKey(BlacksiteActivityStatus.Slipped) == "blacksite.slipped",
            "the slipped status carries its own signature key");
        bool slippedNeverLethal = true;
        foreach (var mode in modes)
            slippedNeverLethal &= !BlacksiteActivityText.Format(BlacksiteActivityStatus.Slipped, mode).Lethal;
        Check(slippedNeverLethal, "a slipped objective is the crew ahead, not a danger-tier reading");

        Check(Resolve(slipped: true) == BlacksiteActivityStatus.Slipped, "a slipped objective is its own rung");
        Check(Resolve(slipped: true, reserved: true) == BlacksiteActivityStatus.Slipped,
            "a slipped objective beats CLOSING: during the backoff the escort walking back at him cannot take him");
        Check(Resolve(slipped: true, missionState: BlacksiteActivityWire.MissionApproachingExpectedDrive)
              == BlacksiteActivityStatus.Slipped, "and it beats the mission state's own closing arm");
        Check(Resolve(slipped: true, carriedInside: true) == BlacksiteActivityStatus.Taken,
            "a held objective outranks a slip, which cannot be true at the same time anyway");
        Check(Resolve(slipped: true, carriedOutside: true) == BlacksiteActivityStatus.Hauling,
            "and so does a held objective outside");
        Check(Resolve(slipped: true, loaded: true) == BlacksiteActivityStatus.Loaded, "and so does one aboard");
        Check(Resolve(slipped: true, returning: true) == BlacksiteActivityStatus.Withdrawing,
            "a slipped objective loses to a withdrawal");
        Check(Resolve(slipped: true, outcome: BlacksiteActivityWire.OutcomeDenied) == BlacksiteActivityStatus.Denied,
            "and to a terminal outcome");
        Check(Resolve(slipped: true, driveState: BlacksiteActivityWire.DriveSoldierHeld) == BlacksiteActivityStatus.Slipped,
            "and it beats the drive state, which is the rung below it");

        var slip = new BlacksiteActivityDebounce();
        slip.Tick(BlacksiteActivityStatus.Taken, true, 0f, out _);
        Check(!slip.Tick(BlacksiteActivityStatus.Slipped, false, 0.25f, out _),
            "a slip is a reading that can reverse, so it waits out the dwell like every other non-terminal status");
        bool slipAccepted = false;
        for (float t = 2.25f; t <= 3f; t += 0.25f)
            slipAccepted |= slip.Tick(BlacksiteActivityStatus.Slipped, false, t, out _);
        Check(slipAccepted && slip.Current == BlacksiteActivityStatus.Slipped,
            "and it is accepted once the dwell, the sticky carrier and the confirmation have all run");

        ArrivalChecks.Run(Check);
        AlertBeltChecks.Run(Check);
        BlacksiteBeltLineChecks.Run(Check);
        RowFeedbackChecks.Run(Check);
        HudAudioChecks.Run(Check);
        TypewriterLoopChecks.Run(Check);
        SideObjectiveChecks.Run(Check);
        TrialChecks.Run(Check);
        SideCardChecks.Run(Check);
        SideSectionChecks.Run(Check);
        SideCueChecks.Run(Check);
        ScanPinChecks.Run(Check);
        LguObjectiveLineChecks.Run(Check);
        CopyStyleChecks.Run(Check);
        PityTimerChecks.Run(Check);
        FirstSightGlintChecks.Run(Check);
        FirstSightOutlineChecks.Run(Check);
        SkinChecks.Run(Check);
        PaletteInkChecks.Run(Check);
        ControlTipOffsetChecks.Run(Check);
        ThemeBindingChecks.Run(Check);
        RoundEndThemeBindingChecks.Run(Check);
        RoundEndRankChecks.Run(Check);
        NoteLabelChecks.Run(Check);
        ThemeCueChecks.Run(Check);
        CardSourceChecks.Run(Check);
        CardModeChecks.Run(Check);
        CardStyleChecks.Run(Check);
        CardStackChecks.Run(Check);
        CardWidthChecks.Run(Check);
        TextSizeChecks.Run(Check);
        TextFaceChecks.Run(Check);
        StyleMotionChecks.Run(Check);
        HairlineSideRuleChecks.Run(Check);
        VisorContractTextRows.Run(Check);
        VisorContractCardRows.Run(Check);
        VisorTypingTickRows.Run(Check);
        Console.WriteLine($"Contract HUD presentation: {Checks.Passed} checks passed.");
    }
}
