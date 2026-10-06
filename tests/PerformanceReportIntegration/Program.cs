using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZUpgrades;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static int Paid(IEnumerable<PerformanceReportNoteEntry> entries) => entries.Sum(entry => entry.Amount);
static string Render(IEnumerable<PerformanceReportNoteEntry> entries) => string.Join("\n", entries.Select(entry => entry.Render()));
// #1200: the Your XP panel is the paired surface's full account of one slot, with room for
// everything unless a test gives it less. Listed + Other work + hidden crew XP = Shift total.
static PerformanceReportXpPanelPlan Panel(int slot, IEnumerable<PerformanceReportNoteEntry> acts, float room = 1000f)
{
    Check(PerformanceReportXpLedger.TryGetPanelSources(slot, acts, out var panelSources, out int panelTotal, out int panelHidden),
        "a slot with a snapshot has a Your XP panel");
    return PerformanceReportXpPanelPlanner.Plan(panelSources, panelTotal, panelHidden, _ => 10f, room);
}
static int Shift(PerformanceReportXpPanelPlan plan) => Paid(plan.Listed) + plan.OtherWork + plan.Hidden;

// Screenshot 2: actual Upgrades source labels and Company objective coexist without filler.
var survival = new ProgressionReportSource("survival", ProgressionReportSourceKind.Survival, "extracted", 3, 23, 0);
var completion = new ProgressionReportSource("contract.ContractCompleted", ProgressionReportSourceKind.Contract,
    ProgressionReportLineKeys.OutcomeLabel("ContractCompleted"), 1, 38, 1);
var sources = new[] { survival, completion };
Check(PerformanceReportXpLedger.RecordSources(0, sources.Select(s => s.Key).ToArray(),
    sources.Select(s => ProgressionReportNotePlan.DescribeSource(s, 1)).ToArray(), sources.Select(s => s.Amount).ToArray(), 91), "snapshot accepted");
var objective = new PerformanceReportNoteEntry("Planted 2 survey beacons", 30, 110);
var panel = Panel(0, new[] { objective });
Check(panel.Listed.Count == 3 && Paid(panel.Listed) == 91 && panel.OtherWork == 0 && panel.Total == 91,
    "survey report must reconcile with the round total");
Check(Render(panel.Entries).Contains("Contract bonus") && Render(panel.Entries).Contains("Planted 2 survey beacons"),
    "objective and explicit outcome are both listed");
var notes = PerformanceReportXpLedger.ComposeRow(0, new[] { objective }, "", 1);
Check(notes.Count == 1 && notes[0].Label == "Planted 2 survey beacons", "the Notes row beside the panel leads with the objective");
// A shorter panel collapses its lowest entries; omitted sources are represented exactly once.
panel = Panel(0, new[] { objective }, room: 20f);
Check(panel.Listed.Count == 1 && panel.Listed[0].Amount == 38 && panel.OtherWork == 53 && Shift(panel) == 91,
    "compact panel accounting");
// Missing action prose must not lose an awarded amount.
panel = Panel(0, Array.Empty<PerformanceReportNoteEntry>());
Check(Shift(panel) == 91 && panel.OtherWork == 30, "unmatched amount reconciliation");
// Real Coroner-style text wins over Company's generic death, beside the panel and without it.
var died = new PerformanceReportNoteEntry("Died inside; cause unknown", 0, 900);
foreach (int lines in new[] { 1, 2 })
{
    notes = PerformanceReportXpLedger.ComposeRow(0, new[] { died, objective }, "Notes:\nCause of Death:\n* Mauled by a Bracken.", lines);
    Check(notes.Count == lines + 1 && notes[0].Label.Contains("Bracken") && notes[1].Label == "Planted 2 survey beacons",
        "the cause of death stays with the row's top lines");
    Check(!Render(notes).Contains("cause unknown"), "do not duplicate death");
}
Check(!Render(Panel(0, new[] { died, objective }).Entries).Contains("cause unknown"), "a death is not an XP source");
notes = PerformanceReportXpLedger.ComposeRow(0, new[] { died, objective }, "Cause of Death:", 1);
Check(notes[0].Label.Contains("cause unknown"), "an orphan foreign heading cannot suppress death");
var untrustedName = new PerformanceReportNoteEntry("<color=red>Delivered</color> a\nlong\titem", 8, 80);
Check(untrustedName.Label == "Delivered a long item", "markup and newlines cannot escape the line budget");
// Stable snapshot replacement, independent player slots and round clearing.
PerformanceReportXpLedger.RecordSources(0, sources.Select(s => s.Key).ToArray(),
    sources.Select(s => ProgressionReportNotePlan.DescribeSource(s, 1)).ToArray(), sources.Select(s => s.Amount).ToArray(), 91);
Check(Shift(Panel(0, new[] { objective })) == 91 && Paid(Panel(0, new[] { objective }).Listed) == 91,
    "repeat publication is not an extra grant");
Check(!PerformanceReportXpLedger.HasPlayer(1), "local XP must not leak to a remote slot");
Check(!PerformanceReportXpLedger.RecordSources(0, new[] { "bad" }, new[] { "Bad" }, new[] { 200 }, 91), "reject impossible snapshot");

// Shortening retains the amount. Exercise many widths and a long third-party item name.
var longNote = new PerformanceReportNoteEntry("Delivered an exceptionally long named industrial apparatus", 12345, 80);
foreach (int width in Enumerable.Range(22, 50))
{
    string fitted = PerformanceReportXpLedger.FitLine(longNote, width, text => text.Length);
    Check(fitted.Length <= width && fitted.EndsWith("(12345 XP)"), "fitted prose retains the full XP suffix");
}
// Legacy/standalone composer recognizes both generations of Company bullets and remains idempotent.
var xpNotes = ProgressionReportNotePlan.BuildXpNotes(sources, 1, int.MaxValue);
string foreign = "Notes:\n> Planted 2 survey beacons (30 XP)\n> 2m inside the facility.\n";
string composed = ProgressionReportNotePlan.ComposeNotes(foreign, xpNotes, 4, totalXp: 91);
Check(composed.Contains("Planted 2 survey beacons"), "current Company bullet is an act line, not a removable heading");
Check(ProgressionReportNotePlan.ComposeNotes(composed, xpNotes, 4, totalXp: 91) == composed, "delayed pass is idempotent");
// #493 (Upgrades): the remainder takes only a free line; it never evicts a named note.
var composedLines = composed.Split('\n');
Check(composedLines.Any(line => line.Contains("Contract bonus") && ProgressionReportNotePlan.ReadXpAmount(line) == 38)
      && !composed.Contains("Other work") && composedLines.Sum(ProgressionReportNotePlan.ReadXpAmount) == 68,
    "standalone full slot keeps the named note and omits the remainder");
string roomy = ProgressionReportNotePlan.ComposeNotes(foreign, xpNotes.Take(1).ToArray(), 5, totalXp: 91);
Check(roomy.Split('\n').Any(line => line.StartsWith("> Other work") && ProgressionReportNotePlan.ReadXpAmount(line) == 23)
      && roomy.Split('\n').Sum(ProgressionReportNotePlan.ReadXpAmount) == 91,
    "standalone free line carries the remainder and reconciles");
// #1199: Company's suffix lost its '+' (the Notes font has no plus glyph). The standalone
// reader must keep reconciling both the new and the shipped-legacy spelling.
Check(ProgressionReportNotePlan.ReadXpAmount("> Planted 2 survey beacons (30 XP)") == 30
      && ProgressionReportNotePlan.ReadXpAmount("> Planted 2 survey beacons (+30 XP)") == 30,
    "both generations of the Company XP suffix parse");
Check(ProgressionReportNotePlan.ComposeNotes("Notes:\n", Array.Empty<string>(), 4, totalXp: 30).Contains("Other work <color=#6FE7A8>(30 XP)</color>"), "contract-only fallback has an honest amount");
// #456: Upgrades' own lines lost their '+' too, and the outcome line no longer repeats the
// contract name the report's title bar already shows.
Check(ProgressionReportLineKeys.OutcomeLabel("ContractFailed") == "Contract bonus"
      && ProgressionReportLineKeys.OutcomeLabel("SurveyDronePlaced") == "Other contract work",
    "the outcome line names the bonus and the tail names the work");
Check(!Render(PerformanceReportXpLedger.ComposeRow(0, new[] { objective }, "", 2)).Contains("+")
      && !PerformanceReportXpPanelPlanner.FormatAmount(91).Contains("+"),
    "no line on the paired surface carries a '+'");

// Compare the real Company event enum with Upgrades' configurable catalog, not a second hand-written list.
string company = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
string events = File.ReadAllText(Path.Combine(company, "src/Y4NGZCompany/Contracts/_Shared/ContractProgressionEventKind.cs"));
var published = Regex.Matches(events, @"^\s*(Lgu\w+)\s*=\s*\d+", RegexOptions.Multiline).Select(m => m.Groups[1].Value).Order().ToArray();
Check(published.SequenceEqual(LguContractXpCatalog.Awards.Select(a => a.Kind).Order()), "every published LGU event has exactly one configurable award");
foreach (var award in LguContractXpCatalog.Awards)
{
    Check(award.BaseXp > 0 && LguContractXpCatalog.TryGet(award.Kind, out _), "LGU payout lookup");
    Check(ProgressionReportLineKeys.MapEventKindToLineKey(award.Kind) == PerformanceReportXpAmounts.SubObjective(award.Kind), "LGU award reaches the actual Company line key");
}
foreach (float multiplier in new[] { .5f, 1f, 1.25f, 1.5f, 2f })
{
    var raw = LguContractXpCatalog.Awards.Select(a => a.BaseXp).ToArray();
    int total = ProgressionEconomyMath.ScaleContractXp(raw.Sum(), multiplier);
    Check(ProgressionEconomyMath.DistributeScaledXp(raw, total).Sum() == total, "risk rounding reconciles across LGU kinds");
}
Check(PerformanceReportMotion.SweepPosition(0, 1) < PerformanceReportMotion.SweepPosition(1, 1), "increased quota scans up");
Check(PerformanceReportMotion.SweepPosition(0, -1) > PerformanceReportMotion.SweepPosition(1, -1), "decreased quota scans down");

// #1201 (Lawson, 2026-09-22): a crew award is hidden from the Notes and from "Other work" but
// still counts in the shift total. One real round through both sides: the player planted one
// beacon themselves (15), received a crew-wide beacon payout (15) and the crew-wide completion
// (40), survived (20), and earned 10 XP no line names. Upgrades buckets and keys it; Company
// composes it.
const int crewSlot = 2;
var crewOrder = new List<string>
{
    ProgressionReportLineKeys.ContractBucket("SurveyDronePlaced", crewWide: false),
    ProgressionReportLineKeys.ContractBucket("SurveyDronePlaced", crewWide: true),
    ProgressionReportLineKeys.ContractBucket("ContractCompleted", crewWide: true)
};
var crewRaw = new Dictionary<string, int> { { crewOrder[0], 15 }, { crewOrder[1], 15 }, { crewOrder[2], 40 } };
var crewLines = ProgressionReportLineKeys.BuildContractLineAmounts(crewOrder, crewRaw, 70);
foreach (var line in crewLines)
    PerformanceReportXpAmounts.RecordAmount(crewSlot, line.Key, line.Value);
int beaconLine = PerformanceReportXpAmounts.AmountFor(crewSlot, PerformanceReportXpAmounts.SubObjective("SurveyDronePlaced"));
Check(beaconLine == 15, "the player's own beacon line carries only its own act, not the crew payout");
var crewSources = new[]
{
    new ProgressionReportSource("survival", ProgressionReportSourceKind.Survival, "extracted", 3, 20, 0),
    new ProgressionReportSource(ProgressionReportLineKeys.ContractSourceKey(crewOrder[2]), ProgressionReportSourceKind.Contract,
        ProgressionReportLineKeys.OutcomeLabel(crewOrder[2]), 1, 40, 1)
};
Check(PerformanceReportXpLedger.RecordSources(crewSlot, crewSources.Select(s => s.Key).ToArray(),
    crewSources.Select(s => ProgressionReportNotePlan.DescribeSource(s, 1)).ToArray(), crewSources.Select(s => s.Amount).ToArray(), 100),
    "a snapshot with a crew outcome is accepted");
var beacon = new PerformanceReportNoteEntry("Planted a survey beacon", beaconLine, 110);
panel = Panel(crewSlot, new[] { beacon });
Check(panel.Listed.Any(n => n.Label == "Planted a survey beacon" && n.Amount == 15), "the attributed act is listed");
Check(!Render(panel.Entries).Contains("Contract bonus"), "the crew-wide outcome is hidden");
Check(panel.OtherWork == 10, "Other work excludes the hidden crew XP");
Check(PerformanceReportXpLedger.HiddenCrewWideXp(crewSlot) == 55 && panel.Hidden == 55, "the crew payout and crew outcome are the hidden XP");
Check(Shift(panel) == 100 && panel.Total == 100, "the shift total is unchanged");
Check(!PerformanceReportXpLedger.RecordSources(crewSlot, new[] { "survival", "crew.contract.ContractCompleted" },
    new[] { "Survived the shift", "Contract bonus" }, new[] { 20, 90 }, 100), "hidden XP still has to fit inside the total");
// Solo: the host never marks anything crew-wide, so the same round shows its outcome and its payout.
const int soloSlot = 3;
var soloOrder = new List<string> { "SurveyDronePlaced", "ContractCompleted" };
foreach (var line in ProgressionReportLineKeys.BuildContractLineAmounts(soloOrder,
             new Dictionary<string, int> { { "SurveyDronePlaced", 30 }, { "ContractCompleted", 40 } }, 70))
    PerformanceReportXpAmounts.RecordAmount(soloSlot, line.Key, line.Value);
Check(PerformanceReportXpLedger.RecordSources(soloSlot, new[] { "survival", ProgressionReportLineKeys.ContractSourceKey("ContractCompleted") },
    new[] { "Survived the shift", "Contract bonus" }, new[] { 20, 40 }, 100), "solo snapshot accepted");
panel = Panel(soloSlot,
    new[] { new PerformanceReportNoteEntry("Planted 2 survey beacons",
        PerformanceReportXpAmounts.AmountFor(soloSlot, PerformanceReportXpAmounts.SubObjective("SurveyDronePlaced")), 110) });
Check(PerformanceReportXpLedger.HiddenCrewWideXp(soloSlot) == 0 && Render(panel.Entries).Contains("Contract bonus (40 XP)")
      && Render(panel.Entries).Contains("Planted 2 survey beacons (30 XP)") && Shift(panel) == 100, "solo rounds show everything");

// Upgrades #458: a crewmate's report reaches this viewer as one share and is recorded for the
// crewmate's own slot through the same two seams - the real Upgrades wire form, decoded here and
// recorded into the real Company ledger. The crewmate restored the breaker (45), survived (20),
// replaced the ship battery (20), and received a crew beacon share (15) and the crew outcome (40).
const int remoteSlot = 1;
string localBefore = Render(Panel(0, new[] { objective }).Entries);
string localRowBefore = Render(PerformanceReportXpLedger.ComposeRow(0, new[] { objective }, "", 1));
var remoteSources = new[]
{
    new ProgressionReportSource("survival", ProgressionReportSourceKind.Survival, "extracted", 3, 20, 0),
    new ProgressionReportSource("ship.battery.replaced", ProgressionReportSourceKind.ShipBatteryReplaced, "", 1, 20, 1),
    new ProgressionReportSource(ProgressionReportLineKeys.CrewWidePrefix + ProgressionReportLineKeys.ContractSourceKey("ContractCompleted"),
        ProgressionReportSourceKind.Contract, ProgressionReportLineKeys.OutcomeLabel("ContractCompleted"), 1, 40, 2)
};
var remoteLines = new[]
{
    new KeyValuePair<string, int>(PerformanceReportXpAmounts.SubObjective("BlackoutBreakerRestored"), 45),
    new KeyValuePair<string, int>(PerformanceReportXpAmounts.LineKeys.CrewWidePrefix + PerformanceReportXpAmounts.SubObjective("SurveyDronePlaced"), 15)
};
Check(!PerformanceReportXpLedger.HasPlayer(remoteSlot), "before the share arrives the remote slot has no snapshot");
byte[] wire = ProgressionReportShare.FromRound(3, 77, remoteSlot, 140, remoteSources, 2, remoteLines).Encode();
Check(wire != null, "the crewmate's share fits the cap");
Check(ProgressionReportShare.TryDecode(wire, out ProgressionReportShare share), "the crewmate's share decodes");
Check(share.RecordInto(PerformanceReportXpLedger.RecordSources, PerformanceReportXpAmounts.RecordAmount), "Company accepts the crewmate's snapshot");
Check(PerformanceReportXpLedger.HasPlayer(remoteSlot), "the remote slot now renders from its snapshot");
var breaker = new PerformanceReportNoteEntry("Restored the breaker box",
    PerformanceReportXpAmounts.AmountFor(remoteSlot, PerformanceReportXpAmounts.SubObjective("BlackoutBreakerRestored")), 110);
Check(breaker.Amount == 45, "the crewmate's act line carries the crewmate's own amount");
var remoteRow = PerformanceReportXpLedger.ComposeRow(remoteSlot, new[] { breaker }, "", 2);
Check(remoteRow.Count == 2 && remoteRow[0].Label == "Restored the breaker box" && remoteRow[0].Amount == 45
      && remoteRow[1].Amount == 20, "a remote row shows the crewmate's top two lines with amounts");
Check(!Render(remoteRow).Contains("Contract bonus") && PerformanceReportXpLedger.HiddenCrewWideXp(remoteSlot) == 55,
    "the crewmate's crew awards stay hidden on this viewer's report");
Check(Render(Panel(0, new[] { objective }).Entries) == localBefore
      && Render(PerformanceReportXpLedger.ComposeRow(0, new[] { objective }, "", 1)) == localRowBefore
      && PerformanceReportXpLedger.HiddenCrewWideXp(0) == 0,
    "a crewmate's share leaves the local slot's panel and row untouched");
PerformanceReportXpAmounts.Clear();
PerformanceReportXpLedger.Clear();
Check(!PerformanceReportXpLedger.HasPlayer(0), "next round drops the previous ledger");
Console.WriteLine("Cross-repository performance report integration checks passed.");
