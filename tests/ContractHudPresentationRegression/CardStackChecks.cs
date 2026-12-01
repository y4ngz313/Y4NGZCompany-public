using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.Lgu;

// #1684 A2/A4: the Vanilla card styles' stack (ContractHudCardStack) over real and transcribed contract rows: which
// row is the main row, which status rows become separate lines (timers first), the voided line and the struck title,
// and the rich text each part writes. Side-section headers are built with ContractHudSideSection.Header (which owns
// the wording), never spelled out here.
internal static class CardStackChecks
{
    private const MoonContractObjectiveKind Status = MoonContractObjectiveKind.Status;

    private static readonly ContractHudStackInks Inks =
        new ContractHudStackInks("#F2A63B", "#FFFFFF", "#8C8C8C", "#FFFFFF8C", "#FF3B30");

    internal static void Run(Action<bool, string> check)
    {
        LguDefusalSplitsStatusLines(check);
        FailedCountdown(check);
        DepartedDrive(check);
        FixedBodies(check);
        StatusLineRules(check);
        MainRowMarkup(check);
        StatusBlock(check);
        SubBlocks(check);
    }

    // The real LGU Defusal rows: Locate done, SERIAL, the DETONATION countdown, Cut the wires 1/3.
    private static void LguDefusalSplitsStatusLines(Action<bool, string> check)
    {
        List<MoonContractObjective> rows =
            LguContractObjectiveLines.Defusal(true, "7f3a-22", "DETONATION \u00B7 04:12", false, 1, 3, false);
        ContractHudCardStack stack = ContractHudCardStackComposer.Compose(MoonContractType.LguDefusal, rows);
        check(stack.MainRows.Count == 1 && ContractHudCardStackComposer.MainText(stack.MainRows[0]) == "Cut the wires 1/3",
            "#1684 stack: the LGU Defusal main row must be the open action with its counter, without the status context");
        check(StatusTexts(stack) == "DETONATION \u00B7 04:12|SERIAL \u00B7 7F3A-22",
            "#1684 stack: the LGU Defusal countdown must lead the status lines and the serial follow; got " + StatusTexts(stack));
        check(!stack.Voided && !stack.TitleStruck,
            "#1684 stack: a live LGU Defusal is neither voided nor struck");
    }

    // A countdown card: the keyed countdown first, then its actions.
    private static List<MoonContractObjective> Countdown(string timer, bool failed) => new List<MoonContractObjective>
    {
        new MoonContractObjective(timer, 0, 1, failed, Status, key: "x.timer"),
        new MoonContractObjective("Locate the device", 0, 1, failed, key: "x.locate"),
        new MoonContractObjective("Cut the wires", 0, 1, failed, key: "x.wires"),
    };

    private static void FailedCountdown(Action<bool, string> check)
    {
        ContractHudCardStack rest = ContractHudCardStackComposer.Compose(MoonContractType.Survey,
            Countdown("DETONATION \u00B7 03:05", false));
        check(rest.MainRows.Count == 1 && ContractHudCardStackComposer.MainText(rest.MainRows[0]) == "Locate the device"
                && StatusTexts(rest) == "DETONATION \u00B7 03:05" && !rest.Voided,
            "#1684 stack: a countdown card at rest shows its first action over the one countdown line; got "
                + StatusTexts(rest));

        ContractHudCardStack lost = ContractHudCardStackComposer.Compose(MoonContractType.Survey,
            Countdown("DETONATION \u00B7 CASE LOST", true));
        check(lost.MainRows.Count == 1 && lost.MainRows[0].IsFailed
                && ContractHudCardStackComposer.MainText(lost.MainRows[0]) == "DETONATION \u00B7 CASE LOST",
            "#1684 stack: a failed countdown card selects its failed countdown row as the main row");
        check(lost.StatusRows.Count == 0 && lost.Voided && !lost.TitleStruck,
            "#1684 stack: a failed countdown card has no status lines, is voided and keeps its title");
        check(ContractHudCardStackComposer.FormatStatusBlock(lost, Inks) == "<indent=32><color=#8C8C8C>Contract voided.</color>",
            "#1684 stack: a failed countdown card's status block is the one Dim Contract voided. line under its failed row");
        check(ContractHudCardStackComposer.FormatMainRow(lost.MainRows[0], Inks)
                == "<indent=32><pos=0><alpha=#00>[!]<alpha=#FF><pos=32><color=#FF3B30>DETONATION \u00B7 CASE LOST</color></indent>",
            "#1684 stack: a failed status main row carries the [!] marker in Danger");
    }

    private static void DepartedDrive(Action<bool, string> check)
    {
        var rows = new List<MoonContractObjective>
        {
            new MoonContractObjective("DRIVE LOST", 0, 1, true, Status, key: "shadow.blacksite", lost: true),
            new MoonContractObjective("DRILL \u00B7 01:20", 0, 1, kind: Status, key: "shadow.drill.timer"),
            new MoonContractObjective("Return to the ship", 0, 1, key: "shadow.return"),
        };
        ContractHudCardStack stack = ContractHudCardStackComposer.Compose(MoonContractType.ShadowRaid, rows);
        check(stack.TitleStruck && stack.MainRows.Count == 1
                && ContractHudCardStackComposer.MainText(stack.MainRows[0]) == "DRIVE LOST",
            "#1684 stack: the departed drive strikes the title and its row is the main row");
        check(stack.StatusRows.Count == 0 && !stack.Voided
                && ContractHudCardStackComposer.FormatStatusBlock(stack, Inks) == string.Empty,
            "#1684 stack: the departed drive's card has no status lines and no voided line");
        check(ContractHudCardStackComposer.MainTint(stack.MainRows[0], Inks) == Inks.Dim,
            "#1684 stack: the departed drive (failed and lost) reads Dim, not Danger");
    }

    // Salvage, every step done and the Blackout pair: bodies that never read a selected row.
    private static void FixedBodies(Action<bool, string> check)
    {
        // MoonContractState's salvage tally is a Status row; the salvage card never shows it.
        var salvageRows = new List<MoonContractObjective>
        {
            new MoonContractObjective("Collect the scrap", 120, 900, kind: Status, key: "salvage.remaining"),
        };
        ContractHudCardStack salvage = ContractHudCardStackComposer.Compose(MoonContractType.None, salvageRows);
        check(salvage.MainRows.Count == 1 && ContractHudCardStackComposer.MainText(salvage.MainRows[0]) == "Collect the scrap"
                && salvage.StatusRows.Count == 0 && !salvage.Voided,
            "#1684 stack: salvage shows Collect the scrap alone, never its scrap tally as a status line");

        var done = new List<MoonContractObjective>
        {
            new MoonContractObjective("Locate the witness", 1, 1, key: "w.locate"),
            new MoonContractObjective("SERIAL \u00B7 7F3A", 1, 1, kind: Status, key: "w.serial"),
        };
        ContractHudCardStack complete = ContractHudCardStackComposer.Compose(MoonContractType.Whistleblower, done);
        check(complete.MainRows.Count == 1 && ContractHudCardStackComposer.MainText(complete.MainRows[0]) == ContractHudCardRows.AllComplete
                && complete.StatusRows.Count == 0
                && ContractHudCardStackComposer.FormatMainRows(complete, Inks)
                    == "<indent=32><pos=0><alpha=#00>[X]<alpha=#FF><pos=32><color=#8C8C8C>Objectives complete</color></indent>",
            "#1684 stack: a contract with every step done shows the ticked, dim Objectives complete row");

        var blackout = new List<MoonContractObjective>
        {
            new MoonContractObjective("Locate the breaker boxes", 2, 3, key: "blackout.locate"),
            new MoonContractObjective("Reset the breaker boxes", 1, 3, key: "blackout.breakers"),
        };
        ContractHudCardStack pair = ContractHudCardStackComposer.Compose(MoonContractType.BlackoutAudit, blackout);
        string pairText = ContractHudCardStackComposer.FormatMainRows(pair, Inks);
        string[] lines = pairText.Split('\n');
        check(pair.MainRows.Count == 2 && lines.Length == 2
                && lines[0].Contains(">Locate the breaker boxes 2/3<") && lines[1].Contains(">Reset the breaker boxes 1/3<"),
            "#1684 stack: the Blackout pair is two main rows, one per line, each with its counter");
    }

    private static void StatusLineRules(Action<bool, string> check)
    {
        // A finished status row is never a line.
        var settled = new List<MoonContractObjective>
        {
            new MoonContractObjective("SERIAL \u00B7 7F3A", 1, 1, kind: Status, key: "x.serial"),
            new MoonContractObjective("Cut the wires", 0, 1, key: "x.wires"),
        };
        check(ContractHudCardStackComposer.Compose(MoonContractType.Survey, settled).StatusRows.Count == 0,
            "#1684 stack: a completed status row never becomes a status line");

        // Two failures: the first is the main row, the second failed status row is not a line; the live one is.
        var failures = new List<MoonContractObjective>
        {
            new MoonContractObjective("PAYLOAD \u00B7 WRITTEN OFF", 0, 1, true, Status, key: "payload.status"),
            new MoonContractObjective("SIGNAL \u00B7 DEAD", 0, 1, true, Status, key: "payload.signal"),
            new MoonContractObjective("BEACON \u00B7 ONLINE", 0, 1, kind: Status, key: "payload.beacon"),
        };
        ContractHudCardStack failed = ContractHudCardStackComposer.Compose(MoonContractType.Payload, failures);
        check(StatusTexts(failed) == "BEACON \u00B7 ONLINE" && failed.Voided,
            "#1684 stack: a failed status row never becomes a status line, and live ones stay under a failed main row; got "
                + StatusTexts(failed));

        // A clock-valued status row sorts first without a .timer key; order is otherwise the list's.
        var clocks = new List<MoonContractObjective>
        {
            new MoonContractObjective("SERIAL \u00B7 12:3A", 0, 1, kind: Status, key: "x.serial"),
            new MoonContractObjective("Hold the line", 0, 1, key: "x.hold"),
            new MoonContractObjective("DEMON \u00B7 AZAZEL", 0, 1, kind: Status, key: "x.demon"),
            new MoonContractObjective("DEADLINE \u00B7 4:05", 0, 1, kind: Status, key: "x.deadline"),
            new MoonContractObjective("UPLINK \u00B7 --:--", 0, 1, kind: Status, key: "x.uplink"),
        };
        check(StatusTexts(ContractHudCardStackComposer.Compose(MoonContractType.Survey, clocks))
                == "DEADLINE \u00B7 4:05|UPLINK \u00B7 --:--|SERIAL \u00B7 12:3A|DEMON \u00B7 AZAZEL",
            "#1684 stack: clock-valued status rows (m:ss, --:--) lead in list order and the rest keep list order; got "
                + StatusTexts(ContractHudCardStackComposer.Compose(MoonContractType.Survey, clocks)));

        // No action left: the first live status row is the main row and is not repeated as a line, even when a
        // countdown after it sorts first.
        var statusOnly = new List<MoonContractObjective>
        {
            new MoonContractObjective("Board the ship", 1, 1, key: "x.board"),
            new MoonContractObjective("SIGNAL \u00B7 WEAK", 0, 1, kind: Status, key: "x.signal"),
            new MoonContractObjective("EXTRACTION \u00B7 0:45", 0, 1, kind: Status, key: "x.extraction.timer"),
        };
        ContractHudCardStack statusMain = ContractHudCardStackComposer.Compose(MoonContractType.Survey, statusOnly);
        check(ContractHudCardStackComposer.MainText(statusMain.MainRows[0]) == "SIGNAL \u00B7 WEAK"
                && StatusTexts(statusMain) == "EXTRACTION \u00B7 0:45",
            "#1684 stack: a status main row is not repeated among the status lines; got " + StatusTexts(statusMain));
    }

    private static void MainRowMarkup(Action<bool, string> check)
    {
        var live = new MoonContractObjective("Cut the wires", 1, 3, key: "w");
        check(ContractHudCardStackComposer.FormatMainRow(live, Inks)
                == "<indent=32><pos=0><alpha=#00>[ ]<alpha=#FF><pos=32><color=#FFFFFF>Cut the wires 1/3</color></indent>",
            "#1684 stack: an open action row is the [ ] marker at 0 and White text at 32 with its counter");
        check(Tint(new MoonContractObjective("Cut the wires", 0, 1, true, key: "w")) == Inks.Danger
                && Tint(new MoonContractObjective("Take the drive", 0, 1, true, key: "d", lost: true)) == Inks.Dim
                && Tint(new MoonContractObjective("Cut the wires", 0, 1, key: "w", lethal: true)) == Inks.Danger
                && Tint(new MoonContractObjective("Locate the device", 1, 1, key: "l")) == Inks.Dim
                && Tint(new MoonContractObjective("Locate the device", 0, 1, key: "l")) == Inks.White,
            "#1684 stack: main tints are failed Danger, failed-and-lost Dim, lethal Danger, complete Dim, open White");
        check(ContractHudCardStackComposer.FormatMainRow(new MoonContractObjective("Locate the device", 1, 1, key: "l"), Inks)
                .Contains("<alpha=#00>[X]<alpha=#FF>"),
            "#1684 stack: a complete main row carries the [X] marker");
        check(ContractHudCardStackComposer.FormatMainRow(new MoonContractObjective("HOLD \u00B7 0:30", 0, 1, kind: Status, key: "h"), Inks)
                == "<indent=32><color=#FFFFFF>HOLD \u00B7 0:30</color></indent>",
            "#1684 stack: an open status main row has no marker but keeps the 32 indent");
        check(ContractHudCardStackComposer.MainText(new MoonContractObjective("<b>Cut</b>", 0, 1, key: "w"))
                == ContractHudObjectivePresentation.Escape("<b>Cut</b>"),
            "#1684 stack: row text is escaped so it cannot inject TMP tags");
    }

    private static void StatusBlock(Action<bool, string> check)
    {
        ContractHudCardStack lgu = ContractHudCardStackComposer.Compose(MoonContractType.LguDefusal,
            LguContractObjectiveLines.Defusal(true, "7f3a-22", "DETONATION \u00B7 04:12", false, 1, 3, false));
        check(ContractHudCardStackComposer.FormatStatusBlock(lgu, Inks)
                == "<indent=32><color=#8C8C8C>DETONATION \u00B7 04:12</color>\n<indent=32><color=#8C8C8C>SERIAL \u00B7 7F3A-22</color>",
            "#1684 stack: status lines are Dim at the 32 indent, one per line, timers first");

        var failures = new List<MoonContractObjective>
        {
            new MoonContractObjective("Cut the wires", 0, 1, true, key: "w", lethal: true),
            new MoonContractObjective("BEACON \u00B7 ONLINE", 0, 1, kind: Status, key: "b"),
        };
        ContractHudCardStack voided = ContractHudCardStackComposer.Compose(MoonContractType.Survey, failures);
        string block = ContractHudCardStackComposer.FormatStatusBlock(voided, Inks);
        check(block.EndsWith("\n<indent=32><color=#8C8C8C>Contract voided.</color>", StringComparison.Ordinal)
                && block.StartsWith("<indent=32><color=#8C8C8C>BEACON \u00B7 ONLINE</color>", StringComparison.Ordinal),
            "#1684 stack: the voided line closes the status block, after the status lines");

        ContractHudCardStack quiet = ContractHudCardStackComposer.Compose(MoonContractType.Survey, new List<MoonContractObjective>
        {
            new MoonContractObjective("Cut the wires", 0, 1, key: "w"),
        });
        check(ContractHudCardStackComposer.FormatStatusBlock(quiet, Inks) == string.Empty,
            "#1684 stack: a card with no status lines and no voided line has an empty status block");
    }

    private static void SubBlocks(Action<bool, string> check)
    {
        check(ContractHudCardStackComposer.SubMarker(ContractHudSideKind.Optional) == ContractHudStackMarker.Diamond
                && ContractHudCardStackComposer.SubMarker(ContractHudSideKind.Fault) == ContractHudStackMarker.Warning,
            "#1684 stack: optional sections mark their row with a diamond, faults with the warning glyph");

        const string title = "wesley <moons>";
        string header = ContractHudObjectivePresentation.Escape(ContractHudSideSection.Header(ContractHudSideKind.Optional, title));
        check(ContractHudCardStackComposer.SubHeaderText(ContractHudSideKind.Optional, title) == header,
            "#1684 stack: a section header is the shared header, escaped");

        var open = new MoonContractObjective("Collect the samples", 1, 3, key: "side.progress");
        check(ContractHudCardStackComposer.FormatSubBlock(ContractHudSideKind.Optional, title, open, false, false, Inks)
                == "<indent=32><color=#8C8C8C>" + header + "</color>\n"
                    + "<indent=64><pos=32><alpha=#00>[ ]<alpha=#FF><pos=64><color=#FFFFFF8C>Collect the samples 1/3</color></indent>",
            "#1684 stack: an expanded section is the Dim header at 32 over the DimWhite row at 64, its marker at 32");

        string compact = ContractHudCardStackComposer.FormatSubBlock(ContractHudSideKind.Optional, title, open, true, false, Inks);
        check(compact == "<indent=64><pos=32><alpha=#00>[ ]<alpha=#FF><pos=64><color=#8C8C8C>" + header
                    + "</color><color=#FFFFFF8C> \u00B7 Collect the samples 1/3</color></indent>",
            "#1684 stack: a compact section is one line, header then the row after a middle dot");

        var done = new MoonContractObjective("Reward recovered", 1, 1, key: "side.recovered");
        string recovered = ContractHudCardStackComposer.FormatSubBlock(ContractHudSideKind.Optional, title, done, false, true, Inks);
        check(recovered.Contains("<alpha=#00>[X]<alpha=#FF>") && !recovered.Contains("#FFFFFF8C"),
            "#1684 stack: a recovered section ticks its row and draws the whole block Dim");

        string fault = ContractHudCardStackComposer.FormatSubBlock(ContractHudSideKind.Fault, "ship power",
            new MoonContractObjective("Restore the breaker", 0, 1, key: "power"), false, false, Inks);
        check(fault.StartsWith("<indent=32><color=#8C8C8C>"
                    + ContractHudObjectivePresentation.Escape(ContractHudSideSection.Header(ContractHudSideKind.Fault, "ship power"))
                    + "</color>\n", StringComparison.Ordinal),
            "#1684 stack: a fault section heads with the shared fault header");
    }

    private static string Tint(MoonContractObjective row) => ContractHudCardStackComposer.MainTint(row, Inks);

    private static string StatusTexts(ContractHudCardStack stack)
    {
        var texts = new List<string>();
        foreach (MoonContractObjective row in stack.StatusRows)
            texts.Add(ContractHudCardStackComposer.StatusText(row));
        return string.Join("|", texts);
    }
}
