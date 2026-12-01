using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.Lgu;

// #1614 gate W1, #1684: the style sheet's charset, budget and form rules, run over the shipped copy
// rather than over a list kept here. Every string a side section or an LGU card row can draw is read
// from the real tables and policies (the Wesley interior and trial tables, SideObjectiveLocalPolicy,
// the LGU row builders) and from the sections the four sources build, and judged by one funnel.
internal static class CopyStyleChecks
{
    /// <summary>Action and Status are the main card's rows (the contract and LGU); SideAction and
    /// Completion are the rows an in-card section draws under an OptionalHeader or a FaultHeader.</summary>
    internal enum Role { Action, Status, SideAction, Completion, OptionalHeader, FaultHeader }

    /// <summary>A main action row that can carry the formatter's ` k/n` (Total > 1): the row column is 36 characters and the counter takes up to 6.</summary>
    private const int CountedActionBudget = 30;
    private const int ActionBudget = 36;
    private const int StatusBudget = 36;
    /// <summary>A side row's text, and the same row as the card renders it with its ` k/n` counter.</summary>
    private const int SideRowBudget = 26;
    private const int RenderedSideRowBudget = 30;
    /// <summary>A section header's name: the whole optional header, the part after <c>FAILURE · </c> for a fault.</summary>
    private const int HeaderNameBudget = 18;
    /// <summary>An interior's step total comes from Wesley's live controller, not the copy table, so its
    /// progress row is judged at the widest two-digit counter (<c>10/10</c>).</summary>
    private const int InteriorWidestTotal = 10;

    private const string FaultLabel = "FAILURE \u00B7 ";

    private static readonly Regex ActionShape = new Regex("^[A-Z][a-z]", RegexOptions.CultureInvariant);
    private static readonly Regex EmbeddedCounter = new Regex("[0-9]/[0-9]", RegexOptions.CultureInvariant);
    private static readonly Regex OptionalHeaderShape = new Regex("^[A-Z0-9]+( [A-Z0-9]+)*$", RegexOptions.CultureInvariant);
    private static readonly Regex FaultHeaderShape = new Regex("^FAILURE( \u00B7 [A-Z0-9]+( [A-Z0-9]+)*)?$", RegexOptions.CultureInvariant);
    private static readonly Regex StatusShape = new Regex("^[A-Z ]+ \u00B7 .+$", RegexOptions.CultureInvariant);
    private static readonly Regex CompletionShape = new Regex("^[A-Z][a-z]+ [a-z]+$", RegexOptions.CultureInvariant);

    /// <summary>The trial moons a header is built from: 328 Crowd (Crowed's), the only trial moon the
    /// repository names by its PlanetName (the other trials are known by key and scene only), and no level.</summary>
    private static readonly string[] TrialPlanets = { "328 Crowd", null };

    /// <summary>A header's name: the part after the fault label, or the whole header.</summary>
    private static string HeaderName(Role role, string text)
        => role == Role.FaultHeader && text.StartsWith(FaultLabel, StringComparison.Ordinal) ? text.Substring(FaultLabel.Length) : text;

    /// <summary>A side row as the card draws it at its widest count (<paramref name="total"/>/<paramref name="total"/>).</summary>
    private static string Rendered(string text, int total)
        => ContractHudObjectivePresentation.WithCounter(new MoonContractObjective(text, total, total));

    /// <summary>The first style-sheet rule a string breaks, as a (rule, message) pair; null rule when it breaks none.</summary>
    internal static (string Rule, string Message) Violation(Role role, string text, int total = 1)
    {
        if (string.IsNullOrEmpty(text))
            return ("form", "is empty");

        foreach (char c in text)
        {
            if (!((c >= 0x20 && c <= 0x7E) || c == '\u00B7'))
                return ("charset", $"has U+{(int)c:X4}, outside ASCII 0x20-0x7E and U+00B7");
        }

        switch (role)
        {
            case Role.OptionalHeader:
            case Role.FaultHeader:
                string name = HeaderName(role, text);
                if (name.Length > HeaderNameBudget)
                    return ("budget", $"has a {name.Length}-character name, over the {HeaderNameBudget} budget");
                break;
            case Role.SideAction:
            case Role.Completion:
                if (text.Length > SideRowBudget)
                    return ("budget", $"is {text.Length} characters, over the {SideRowBudget} side-row budget");
                if (total > 1)
                {
                    string rendered = Rendered(text, total);
                    if (rendered.Length > RenderedSideRowBudget)
                        return ("budget", $"renders as \"{rendered}\", {rendered.Length} characters, over the {RenderedSideRowBudget} budget with its counter");
                }
                break;
            default:
                int budget = role == Role.Status ? StatusBudget : total > 1 ? CountedActionBudget : ActionBudget;
                if (text.Length > budget)
                    return ("budget", $"is {text.Length} characters, over the {budget} budget");
                break;
        }

        switch (role)
        {
            case Role.Action:
            case Role.SideAction:
                if (!ActionShape.IsMatch(text))
                    return ("form", "is not sentence case (an uppercase letter, then lowercase)");
                if (text.IndexOf('(') >= 0 || text.IndexOf(')') >= 0)
                    return ("form", "has parentheses; the formatter owns the count");
                if (EmbeddedCounter.IsMatch(text))
                    return ("form", "embeds a digit/digit counter; the formatter owns the count");
                if (text.EndsWith(".", StringComparison.Ordinal))
                    return ("form", "ends in a period");
                break;
            case Role.Completion:
                if (!CompletionShape.IsMatch(text))
                    return ("form", "is not a two-word sentence-case completion row");
                break;
            case Role.Status:
                if (!StatusShape.IsMatch(text))
                    return ("form", "is not LABEL \u00B7 VALUE (an upper-case label)");
                break;
            case Role.OptionalHeader:
                if (!OptionalHeaderShape.IsMatch(text))
                    return ("form", "is not a bare upper-case name (A-Z0-9 words, single spaces, no dot)");
                break;
            case Role.FaultHeader:
                if (!FaultHeaderShape.IsMatch(text))
                    return ("form", "is not FAILURE or FAILURE \u00B7 NAME");
                break;
        }

        return (null, null);
    }

    /// <summary>Violations grouped by the rule they break; each entry names the source and quotes the string.</summary>
    private sealed class Ledger
    {
        internal readonly List<string> Charset = new List<string>();
        internal readonly List<string> Budget = new List<string>();
        internal readonly List<string> Form = new List<string>();

        internal void Add(string source, Role role, string text, int total = 1)
        {
            (string rule, string message) = Violation(role, text, total);
            if (rule == null)
                return;

            string entry = $"{source} {role} \"{text}\" {message}";
            (rule == "charset" ? Charset : rule == "budget" ? Budget : Form).Add(entry);
        }

        /// <summary>A side section's one row, in the role its phase draws it in.</summary>
        internal void AddSideRow(string source, in MoonContractObjective row, SideObjectivePhase phase)
        {
            Role role = phase == SideObjectivePhase.Recovered ? Role.Completion
                : row.Kind == MoonContractObjectiveKind.Status ? Role.Status : Role.SideAction;
            Add(source, role, row.Text, row.Total);
        }
    }

    private static string Join(List<string> entries) => string.Join("; ", entries);

    private static Role HeaderRole(ContractHudSideKind kind) => kind == ContractHudSideKind.Fault ? Role.FaultHeader : Role.OptionalHeader;

    private static SideObjectiveSnapshot Interior(string scope, string entry, int count, int required, bool completed, bool claimed)
        => new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, scope, entry, count, required, completed, claimed, revealed: true);

    private static SideObjectiveSnapshot TrialReading(string key, int count, int required, bool completed, bool claimed)
        => new SideObjectiveSnapshot(SideObjectiveSource.WesleyTrial, key, key, count, required, completed, claimed, revealed: true);

    /// <summary>What a section the card would draw reads as: its header, and its one row in the phase's role.</summary>
    private static void Record(Ledger ledger, List<string> shape, string source, ContractHudSideSection section)
    {
        if (!section.Reserved)
        {
            shape.Add($"{source} drew nothing in phase {section.Phase}");
            return;
        }

        if (section.CueRows.Count != 1 || section.Row.Kind == MoonContractObjectiveKind.Status)
            shape.Add($"{source} did not draw one action row under its header (phase {section.Phase})");
        ledger.Add(source, HeaderRole(section.Kind), ContractHudSideSection.Header(section.Kind, section.Title));
        ledger.AddSideRow(source, section.Row, section.Phase);
    }

    private static void WesleyReadings(Ledger ledger, List<string> shape, string source, Func<int, SideObjectiveSnapshot> reading,
        int required, int firstProgress, string planetName)
    {
        var publication = new SideObjectivePublication();
        var section = new ContractHudSideSection();
        float now = 0f;
        for (int count = firstProgress; count < required; count++)
        {
            publication.Apply(reading(count), planetName);
            section.Observe(publication.Phase, ContractHudSideKind.Optional, publication.Title, publication.Row, now);
            Record(ledger, shape, source + " progress " + count + "/" + required, section);
        }

        publication.Apply(reading(-1), planetName);
        section.Observe(publication.Phase, ContractHudSideKind.Optional, publication.Title, publication.Row, now);
        Record(ledger, shape, source + " claim", section);

        publication.Apply(reading(-2), planetName);
        section.Observe(publication.Phase, ContractHudSideKind.Optional, publication.Title, publication.Row, now);
        Record(ledger, shape, source + " recovered", section);
    }

    private static string Serial(string serial)
        => LguContractObjectiveLines.Defusal(true, serial, LguContractObjectiveLines.DetonationText(false, false, 60f), false, 0, 4, false)[1].Text;

    private static string Demon(string name)
        => LguContractObjectiveLines.Exorcism(true, name, false, 0, 4, false)[1].Text;

    internal static void Run(Action<bool, string> check)
    {
        // The rules themselves: each one must reject a string that breaks it, naming that string.
        string wide = "Insert the machine parts and the rest";
        check(Violation(Role.Action, wide) is ("budget", string wideMessage) && wideMessage.Contains("37"),
            "#1614 a main action row over the 36-character column fails the budget rule");
        check(Violation(Role.Action, "Complete the optional objective", 3).Rule == "budget"
                && Violation(Role.Action, "Complete the optional objective").Rule == null,
            "#1614 a 31-character main action row fits uncounted but fails when it can carry a counter");
        check(Violation(Role.SideAction, "Stabilise the water pressure").Rule == "budget"
                && Violation(Role.Action, "Stabilise the water pressure").Rule == null
                && Violation(Role.SideAction, "A" + new string('a', 25)).Rule == null
                && Violation(Role.SideAction, "A" + new string('a', 26)).Rule == "budget"
                && Violation(Role.SideAction, "Insert the false article", 14).Rule == null
                && Violation(Role.SideAction, "Insert the false articles", 14) is ("budget", string renderedMessage)
                && renderedMessage.Contains("14/14") && renderedMessage.Contains("31")
                && Violation(Role.Completion, "Reward recovered and claimed").Rule == "budget",
            "#1684 a side row is at most 26 characters, and at most 30 as the card renders it with its widest k/n counter");
        check(Violation(Role.Action, "Cut the wires (2/4)", 3).Rule == "form"
                && Violation(Role.Action, "Cut the wires 2/4", 3).Rule == "form"
                && Violation(Role.SideAction, "press the button").Rule == "form"
                && Violation(Role.SideAction, "Press the button.").Rule == "form"
                && Violation(Role.SideAction, "PRESS THE BUTTON").Rule == "form"
                && Violation(Role.SideAction, "Press the button", 3).Rule == null,
            "#1614 an action row with a counter, no sentence case or a trailing period fails the form rule");
        check(Violation(Role.Action, "Open the case \u2192").Rule == "charset"
                && Violation(Role.SideAction, "Open the case\u2026").Rule == "charset"
                && Violation(Role.FaultHeader, "FAILURE \u2014 SHIP POWER").Rule == "charset",
            "#1614 an arrow, an ellipsis or a dash fails the charset rule before any other");
        check(Violation(Role.OptionalHeader, "GRAND ARMORY").Rule == null
                && Violation(Role.OptionalHeader, "CROWD").Rule == null
                && Violation(Role.OptionalHeader, "OPTIONAL").Rule == null
                && Violation(Role.FaultHeader, "FAILURE \u00B7 SHIP POWER").Rule == null
                && Violation(Role.FaultHeader, "FAILURE").Rule == null
                && Violation(Role.OptionalHeader, "OPTIONAL \u00B7 CROWD").Rule == "form"
                && Violation(Role.OptionalHeader, "Grand Armory").Rule == "form"
                && Violation(Role.OptionalHeader, "GRAND  ARMORY").Rule == "form"
                && Violation(Role.FaultHeader, "SHIP POWER").Rule == "form"
                && Violation(Role.FaultHeader, "WARNING \u00B7 POWER").Rule == "form"
                && Violation(Role.FaultHeader, "FAILURE - POWER").Rule == "form",
            "#1684 an optional header is a bare upper-case name with no dot; a fault header is FAILURE or FAILURE \u00B7 NAME");
        check(Violation(Role.OptionalHeader, "EXTENDED MINESHAFT").Rule == null
                && Violation(Role.OptionalHeader, "EXTENDED MINESHAFTS").Rule == "budget"
                && Violation(Role.FaultHeader, FaultLabel + new string('A', 18)).Rule == null
                && Violation(Role.FaultHeader, FaultLabel + new string('A', 19)) is ("budget", string headerMessage)
                && headerMessage.Contains("19") && headerMessage.Contains("18"),
            "#1684 a header's name is at most 18 characters: the whole optional header, the part after FAILURE \u00B7 for a fault");
        check(Violation(Role.Status, "DEMON \u00B7 UNKNOWN").Rule == null
                && Violation(Role.Status, "SERIAL \u00B7 7F3A-22").Rule == null
                && Violation(Role.Status, "Demon: unknown").Rule == "form"
                && Violation(Role.Status, "Demon \u00B7 UNKNOWN").Rule == "form"
                && Violation(Role.Completion, "Power restored").Rule == null
                && Violation(Role.Completion, "Power Restored").Rule == "form"
                && Violation(Role.Completion, "Restored").Rule == "form",
            "#1614 a status row is an upper-case LABEL \u00B7 VALUE and a completion row is two sentence-case words");

        // #1684 A3: each rewritten LGU string, from the production builders.
        check(LguContractObjectiveLines.DetonationText(false, false, 134.9f) == "DETONATION \u00B7 02:14"
                && LguContractObjectiveLines.DetonationText(false, false, 0.4f) == "DETONATION \u00B7 00:00"
                && LguContractObjectiveLines.DetonationText(false, false, -1f) == "DETONATION \u00B7 --:--"
                && LguContractObjectiveLines.DetonationText(false, true, 134.9f) == "DETONATION \u00B7 SUSPENDED"
                && LguContractObjectiveLines.DetonationText(true, false, 134.9f) == "DETONATION \u00B7 DEVICE LOST"
                && LguContractObjectiveLines.DetonationText(true, true, -1f) == "DETONATION \u00B7 DEVICE LOST",
            "#1684 the Defusal timer reads DETONATION \u00B7 mm:ss (floored), --:-- unreadable, SUSPENDED once the wires are cut and DEVICE LOST after a detonation");
        check(Serial(null) == "SERIAL \u00B7 UNKNOWN" && Serial(string.Empty) == "SERIAL \u00B7 UNKNOWN"
                && Serial("   ") == "SERIAL \u00B7 UNKNOWN" && Serial("\u00E4\u00F6") == "SERIAL \u00B7 UNKNOWN"
                && Demon(null) == "DEMON \u00B7 UNKNOWN",
            "#1684 a serial or demon with nothing printable to show reads UNKNOWN");
        check(Serial("7f3a-\u00E422") == "SERIAL \u00B7 7F3A-22",
            "#1684 a serial drops characters outside printable ASCII and reads upper case");
        check(Demon("Abaddon the Devourer of Worlds") == "DEMON \u00B7 ABADDON THE DEVOURER"
                && Demon("Paimon, King of the West") == "DEMON \u00B7 PAIMON, KING OF THE"
                && Demon("  azazel  ") == "DEMON \u00B7 AZAZEL",
            "#1684 a demon name is trimmed and clamped to 20 characters, with no space left at the cut");
        List<MoonContractObjective> extraction = LguContractObjectiveLines.Extraction(true, true, false);
        check(extraction[2].Text == "Carry the scavenger aboard" && extraction[2].Key == "lgu.extraction.carry",
            "#1684 the Extraction carry row says aboard, never to the ship");
        List<MoonContractObjective> pending = LguContractObjectiveLines.DataRetrieval(true, false);
        List<MoonContractObjective> recovered = LguContractObjectiveLines.DataRetrieval(true, true);
        check(pending.Count == 2 && pending[0].Text == "Locate the laptop" && pending[1].Text == "Recover the survey database"
                && pending[1].Key == "lgu.data.recover" && !pending[1].IsComplete && recovered[1].IsComplete
                && !pending.Exists(row => row.Text == "Log in to the laptop"),
            "#1684 Data Retrieval draws Locate the laptop, then one Recover the survey database row that completes on recovery");
        // Return to orbit (MoonContractState.ReturnObjectiveText) is not reachable here: MoonContractState is
        // not linked into this fixture. PestControlRegression pins the shared closing row.

        // (a)-(c) Every string the shipped tables and policies can put on the card.
        var ledger = new Ledger();
        var headers = new List<(string Source, Role Role, string Text)>();
        var sideRows = new List<(string Source, Role Role, string Text, int Total)>();

        var scopes = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < SideObjectiveCopyTable.Count; i++)
        {
            SideObjectiveCopy copy = SideObjectiveCopyTable.RowAt(i);
            string source = "interior " + copy.Scope + "/" + copy.Entry;
            sideRows.Add((source + " progress", Role.SideAction, copy.Title, InteriorWidestTotal));
            sideRows.Add((source + " claim", Role.SideAction, copy.ClaimVerb, 1));
            sideRows.Add((source + " recovered", Role.Completion, copy.RecoveredText, 1));
            if (scopes.Add(copy.Scope))
                headers.Add(("interior " + copy.Scope + " header", Role.OptionalHeader, ContractHudSideSection.Header(ContractHudSideKind.Optional, SideObjectiveCopyTable.DisplayName(copy.Scope))));
        }

        SideObjectiveCopy fallback = SideObjectiveCopyTable.Fallback;
        sideRows.Add(("interior fallback progress", Role.SideAction, fallback.Title, InteriorWidestTotal));
        sideRows.Add(("interior fallback claim", Role.SideAction, fallback.ClaimVerb, 1));
        sideRows.Add(("interior fallback recovered", Role.Completion, fallback.RecoveredText, 1));
        headers.Add(("interior fallback header", Role.OptionalHeader, ContractHudSideSection.Header(ContractHudSideKind.Optional, SideObjectiveCopyTable.DisplayName(string.Empty))));

        int widestTrial = 1;
        for (int i = 0; i < SideObjectiveTrialTable.Count; i++)
        {
            SideObjectiveTrialDefinition trial = SideObjectiveTrialTable.At(i);
            string source = "trial " + trial.Key;
            widestTrial = Math.Max(widestTrial, trial.Required);
            for (int s = 0; s < trial.Steps.Length; s++)
                sideRows.Add((source + " step " + (s + 1), Role.SideAction, trial.Steps[s].Label, trial.Required));
            sideRows.Add((source + " claim", Role.SideAction, trial.Copy.ClaimVerb, 1));
            sideRows.Add((source + " recovered", Role.Completion, trial.Copy.RecoveredText, 1));
        }

        foreach (string planet in TrialPlanets)
            headers.Add(("trial header on " + (planet ?? "no level"), Role.OptionalHeader,
                ContractHudSideSection.Header(ContractHudSideKind.Optional, SideObjectivePolicy.TrialHeaderTitle(planet))));

        SideObjectiveCopy trialFallback = SideObjectiveTrialTable.Fallback;
        sideRows.Add(("trial fallback progress", Role.SideAction, trialFallback.Title, widestTrial));
        sideRows.Add(("trial fallback claim", Role.SideAction, trialFallback.ClaimVerb, 1));
        sideRows.Add(("trial fallback recovered", Role.Completion, trialFallback.RecoveredText, 1));
        sideRows.Add(("trial ticket claim", Role.SideAction, SideObjectiveTrialTable.ClaimTicket, 1));
        sideRows.Add(("trial complete", Role.Completion, SideObjectiveTrialTable.TrialCompleteText, 1));
        sideRows.Add(("interior recovered", Role.Completion, SideObjectivePolicy.RecoveredText, 1));

        headers.Add(("ship power header", Role.FaultHeader, ContractHudSideSection.Header(ContractHudSideKind.Fault, SideObjectiveLocalPolicy.ShipPowerTitle)));
        sideRows.Add(("ship power recover", Role.SideAction, SideObjectiveLocalPolicy.ShipPowerRecoverFallbackText, 1));
        sideRows.Add(("ship power install", Role.SideAction, SideObjectiveLocalPolicy.ShipPowerInstallText, 1));
        sideRows.Add(("ship power restored", Role.Completion, SideObjectiveLocalPolicy.ShipPowerRestoredText, 1));
        headers.Add(("crashed ship header", Role.OptionalHeader, ContractHudSideSection.Header(ContractHudSideKind.Optional, SideObjectiveLocalPolicy.CrashedShipTitle)));
        sideRows.Add(("crashed ship search", Role.SideAction, SideObjectiveLocalPolicy.CrashedShipSearchText, 1));
        sideRows.Add(("crashed ship searched", Role.Completion, SideObjectiveLocalPolicy.CrashedShipSearchedText, 1));

        foreach ((string source, Role role, string text) in headers)
            ledger.Add(source, role, text);
        foreach ((string source, Role role, string text, int total) in sideRows)
            ledger.Add(source, role, text, total);

        // #1684 A2: the widest header name and side row the shipped copy can draw, named.
        string longestName = string.Empty, longestRow = string.Empty, longestRendered = string.Empty;
        foreach (var (_, role, text) in headers)
        {
            string name = HeaderName(role, text ?? string.Empty);
            if (name.Length > longestName.Length)
                longestName = name;
        }
        foreach (var (_, _, text, total) in sideRows)
        {
            string bare = text ?? string.Empty;
            if (bare.Length > longestRow.Length)
                longestRow = bare;
            string rendered = Rendered(bare, total);
            if (rendered.Length > longestRendered.Length)
                longestRendered = rendered;
        }
        check(longestName.Length <= HeaderNameBudget && longestRow.Length <= SideRowBudget && longestRendered.Length <= RenderedSideRowBudget,
            $"#1684 every side header name fits {HeaderNameBudget} characters and every side row {SideRowBudget} ({RenderedSideRowBudget} rendered with its counter): "
                + $"longest name \"{longestName}\" ({longestName.Length}), longest row \"{longestRow}\" ({longestRow.Length}), "
                + $"longest rendered row \"{longestRendered}\" ({longestRendered.Length})");

        // The LGU rows in representative states, the Defusal timer through its production text.
        var detonations = new[]
        {
            LguContractObjectiveLines.DetonationText(false, false, 252.7f),
            LguContractObjectiveLines.DetonationText(false, false, -1f),
            LguContractObjectiveLines.DetonationText(false, true, 252.7f),
            LguContractObjectiveLines.DetonationText(true, false, 252.7f),
        };
        var lguRows = new List<MoonContractObjective>();
        foreach (bool located in new[] { false, true })
        {
            foreach (bool flag in new[] { false, true })
            {
                lguRows.AddRange(LguContractObjectiveLines.DataRetrieval(located, flag));
                lguRows.AddRange(LguContractObjectiveLines.Extermination(located, flag ? 5 : 3, 5, flag));
                lguRows.AddRange(LguContractObjectiveLines.Extraction(located, flag, flag));
                foreach (string demon in new[] { null, "Azazel", "a very long demon name", "Abaddon the Devourer of Worlds" })
                    lguRows.AddRange(LguContractObjectiveLines.Exorcism(located, demon, flag, 2, 4, flag));
                foreach (string serial in new[] { null, "7f3a-22", "7f3a-\u00E422" })
                {
                    foreach (string detonation in detonations)
                        lguRows.AddRange(LguContractObjectiveLines.Defusal(located, serial, detonation, flag, 2, 4, flag));
                }
            }
        }

        foreach (MoonContractObjective row in lguRows)
            ledger.Add("LGU row " + row.SignatureKey, row.Kind == MoonContractObjectiveKind.Status ? Role.Status : Role.Action, row.Text, row.Total);

        // (d) The four sources, built into sections through the one builder, in every phase.
        var shape = new List<string>();
        for (int i = 0; i < SideObjectiveCopyTable.Count; i++)
        {
            SideObjectiveCopy copy = SideObjectiveCopyTable.RowAt(i);
            WesleyReadings(ledger, shape, "interior " + copy.Scope + "/" + copy.Entry,
                count => count == -1 ? Interior(copy.Scope, copy.Entry, 3, 3, true, false)
                    : count == -2 ? Interior(copy.Scope, copy.Entry, 3, 3, true, true)
                    : Interior(copy.Scope, copy.Entry, count, 3, false, false),
                required: 3, firstProgress: 0, planetName: null);
        }

        for (int i = 0; i < SideObjectiveTrialTable.Count; i++)
        {
            SideObjectiveTrialDefinition trial = SideObjectiveTrialTable.At(i);
            int required = trial.Required;
            foreach (string planet in TrialPlanets)
            {
                WesleyReadings(ledger, shape, "trial " + trial.Key + " on " + (planet ?? "no level"),
                    count => count == -1 ? TrialReading(trial.Key, required, required, true, false)
                        : count == -2 ? TrialReading(trial.Key, required, required, true, true)
                        : TrialReading(trial.Key, count, required, false, false),
                    required, firstProgress: 0, planetName: planet);
            }
        }

        var shipPower = new ContractHudSideSection();
        var shipRows = new List<MoonContractObjective>
        {
            new MoonContractObjective(SideObjectiveLocalPolicy.ShipPowerRecoverFallbackText, 0, 1, key: "shippower.recover"),
            new MoonContractObjective(SideObjectiveLocalPolicy.ShipPowerInstallText, 0, 1, key: "shippower.install"),
        };
        foreach (int done in new[] { 0, 1, 2 })
        {
            for (int r = 0; r < shipRows.Count; r++)
            {
                MoonContractObjective row = shipRows[r];
                shipRows[r] = new MoonContractObjective(row.Text, r < done ? 1 : 0, 1, key: row.Key);
            }

            SideObjectivePhase phase = SideObjectiveLocalPolicy.Resolve(true, shipRows,
                SideObjectiveLocalPolicy.ShipPowerRestoredText, SideObjectiveLocalPolicy.ShipPowerRestoredKey, out MoonContractObjective shown);
            shipPower.Observe(phase, ContractHudSideKind.Fault, SideObjectiveLocalPolicy.ShipPowerTitle, shown, 0f);
            Record(ledger, shape, "ship power " + done + " done", shipPower);
        }

        var crash = new ContractHudSideSection();
        foreach (int searched in new[] { 0, 1 })
        {
            var crashRows = new List<MoonContractObjective>
            {
                new MoonContractObjective(SideObjectiveLocalPolicy.CrashedShipSearchText, searched, 1, key: "crashship.search"),
            };
            SideObjectivePhase phase = SideObjectiveLocalPolicy.Resolve(true, crashRows,
                SideObjectiveLocalPolicy.CrashedShipSearchedText, SideObjectiveLocalPolicy.CrashedShipSearchedKey, out MoonContractObjective shown);
            crash.Observe(phase, ContractHudSideKind.Optional, SideObjectiveLocalPolicy.CrashedShipTitle, shown, 0f);
            Record(ledger, shape, "crashed ship " + searched + " searched", crash);
        }

        check(ledger.Charset.Count == 0,
            "#1614 player-visible copy must be ASCII 0x20-0x7E plus U+00B7: " + Join(ledger.Charset));
        check(ledger.Budget.Count == 0,
            "#1684 player-visible copy is over its budget (side header name 18; side rows 26, 30 rendered with a counter; "
                + "main action rows 30 with a counter, 36 without; status 36): " + Join(ledger.Budget));
        check(ledger.Form.Count == 0,
            "#1684 player-visible copy breaks the style sheet's form (sentence-case action rows with no counter or period, "
                + "bare upper-case optional headers, FAILURE \u00B7 NAME fault headers, LABEL \u00B7 VALUE status rows, two-word completion rows): "
                + Join(ledger.Form));
        check(shape.Count == 0,
            "#1614 all four side sources draw one action row under their section header in every phase: " + Join(shape));
    }
}
