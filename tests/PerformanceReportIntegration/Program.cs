using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZUpgrades;
using static Checks;

// Upgrades#671: the Notes contract is checked by structure here. Labels belong to Upgrades (its
// own tests pin them); this suite pins what Company composes from real Upgrades sources: the
// header, at most three lines, the fact first, "label: N XP" lines from the largest amount down,
// and nothing else. One slot's Notes as the report writes them, in a slot with room for every line.
var xpLinePattern = new Regex(@"^.+: (\d+) XP$");
var richText = new Regex("<[^>]*>");
IReadOnlyList<string> Notes(int slot, IEnumerable<PerformanceReportNoteEntry> company, string block, string foreign)
{
    IReadOnlyList<string> composed = PerformanceReportXpLedger.ComposeNotes(
        slot, company, block, foreign, text => text.Split('\n').Length * 10f, 1000f);
    if (composed.Count == 0)
        return composed;

    string shown = "[" + string.Join(" | ", composed) + "]";
    Check(composed[0] == "Notes:", "a written slot starts with the header: " + shown);
    Check(composed.Count <= 4, "a written slot is the header and at most three lines: " + shown);
    int previous = int.MaxValue;
    foreach (string line in composed.Skip(1))
    {
        Check(line.Trim().Length > 0 && line != "Notes:", "every line is a real line: " + shown);
        Check(!line.StartsWith(">", StringComparison.Ordinal), "no line carries a bullet: " + shown);
        Check(!line.Contains("Shift total", StringComparison.Ordinal) && !line.Contains("Other:", StringComparison.Ordinal),
            "no Shift total and no Other line: " + shown);
        Check(!line.Contains("\u2026", StringComparison.Ordinal) && !line.Contains("...", StringComparison.Ordinal),
            "no ellipsis: " + shown);
        Check(!line.Contains('+') && !richText.IsMatch(line), "no plus glyph and no rich text: " + shown);
        if (line.EndsWith(" XP", StringComparison.Ordinal))
        {
            Match xp = xpLinePattern.Match(line);
            Check(xp.Success, "an XP line reads 'label: N XP': " + shown);
            int amount = int.Parse(xp.Groups[1].Value);
            Check(amount <= previous, "XP lines run from the largest amount down: " + shown);
            previous = amount;
        }
    }

    return composed;
}
static int[] XpAmounts(IEnumerable<string> lines) => lines
    .Where(line => line.EndsWith(" XP", StringComparison.Ordinal))
    .Select(line => int.Parse(Regex.Match(line, @"(\d+) XP$").Groups[1].Value)).ToArray();
// A slot with a snapshot is the one whose Notes list at least one XP line.
bool HasSnapshot(int slot) => XpAmounts(Notes(slot, null, "", "")).Length > 0;

// Screenshot 2: real Upgrades sources and a Company objective coexist without filler.
var survival = new ProgressionReportSource("survival", ProgressionReportSourceKind.Survival, "extracted", 3, 23, 0);
var completion = new ProgressionReportSource("contract.ContractCompleted", ProgressionReportSourceKind.Contract,
    ProgressionReportLineKeys.OutcomeLabel("ContractCompleted"), 1, 38, 1);
var sources = new[] { survival, completion };
Check(PerformanceReportXpLedger.RecordSources(0, sources.Select(s => s.Key).ToArray(),
    sources.Select(s => ProgressionReportNotePlan.DescribeSource(s)).ToArray(), sources.Select(s => s.Amount).ToArray(), 91), "snapshot accepted");
var objective = new PerformanceReportNoteEntry("Planted 2 survey beacons", 30, 110);
var localNotes = Notes(0, new[] { objective }, "> Planted 2 survey beacons (30 XP)", "");
Check(localNotes.Count == 3 && XpAmounts(localNotes).SequenceEqual(new[] { 38, 23 }),
    "the slot lists its two snapshot sources under the header, largest first, and no act line beside them");
// Real Coroner-style text wins over Company's generic death, ahead of the sources.
var died = new PerformanceReportNoteEntry("Died inside; cause unknown", 0, 900);
const string diedBlock = "> Died inside; cause unknown.\n> Planted 2 survey beacons (30 XP)";
var notes = Notes(0, new[] { died, objective }, diedBlock, "Notes:\nCause of Death:\nMauled by a Bracken");
Check(notes.Count == 4 && notes[1] == "Mauled by a Bracken" && notes.Skip(2).SequenceEqual(localNotes.Skip(1)),
    "the cause of death stays above the slot's unchanged sources");
Check(!string.Join("\n", notes).Contains("cause unknown"), "do not duplicate death");
notes = Notes(0, new[] { died, objective }, diedBlock, "Cause of Death:");
Check(notes[1] == "Died inside; cause unknown", "an orphan foreign heading cannot suppress death");
var untrustedName = new PerformanceReportNoteEntry("<color=red>Delivered</color> a\nlong\titem", 8, 80);
Check(untrustedName.Label == "Delivered a long item", "markup and newlines cannot escape the line budget");
// Stable snapshot replacement, independent player slots and round clearing.
PerformanceReportXpLedger.RecordSources(0, sources.Select(s => s.Key).ToArray(),
    sources.Select(s => ProgressionReportNotePlan.DescribeSource(s)).ToArray(), sources.Select(s => s.Amount).ToArray(), 91);
Check(Notes(0, new[] { objective }, "", "").SequenceEqual(localNotes),
    "repeat publication neither duplicates source rows nor grants extra XP");
Check(!HasSnapshot(1), "local XP must not leak to a remote slot");
Check(!PerformanceReportXpLedger.RecordSources(0, new[] { "bad" }, new[] { "Bad" }, new[] { 200 }, 91), "reject impossible snapshot");

// Compare the real Company event enum with Upgrades' configurable catalog, not a second hand-written list.
var published = Enum.GetNames(typeof(ContractProgressionEventKind))
    .Where(name => name.StartsWith("Lgu", StringComparison.Ordinal)).Order().ToArray();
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

// #1201 (Lawson, 2026-09-22): a crew award is never listed in the Notes. One real round through
// both sides: the player planted one beacon themselves (15), received a crew-wide beacon payout
// (15) and the crew-wide completion (40), survived (20), and earned 10 XP no line names.
// Upgrades buckets and keys it; Company composes it.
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
    crewSources.Select(s => ProgressionReportNotePlan.DescribeSource(s)).ToArray(), crewSources.Select(s => s.Amount).ToArray(), 100),
    "a snapshot with a crew outcome is accepted");
var beacon = new PerformanceReportNoteEntry("Planted a survey beacon", beaconLine, 110);
var crewNotes = Notes(crewSlot, new[] { beacon }, "", "");
Check(crewNotes.Count == 2 && XpAmounts(crewNotes).SequenceEqual(new[] { 20 }),
    "the crew-wide outcome is never listed; only the player's own source stands under the header");
Check(!PerformanceReportXpLedger.RecordSources(crewSlot, new[] { "survival", "crew.contract.ContractCompleted" },
    new[] { "Source A", "Source B" }, new[] { 20, 90 }, 100), "crew-wide XP still has to fit inside the total");
// Solo: the host never marks anything crew-wide, so the same round lists its outcome.
const int soloSlot = 3;
Check(PerformanceReportXpLedger.RecordSources(soloSlot, new[] { "survival", ProgressionReportLineKeys.ContractSourceKey("ContractCompleted") },
    new[] { "Source A", "Source B" }, new[] { 20, 40 }, 100), "solo snapshot accepted");
var soloNotes = Notes(soloSlot, new[] { new PerformanceReportNoteEntry("Planted 2 survey beacons", 30, 110) }, "", "");
Check(soloNotes.Count == 3 && XpAmounts(soloNotes).SequenceEqual(new[] { 40, 20 }),
    "solo rounds list their outcome beside the other source, largest first");

// A contract's xp reward: Upgrades keeps it in a crew-wide contract bucket with no line key, so Company never lists it in
// Notes while the ledger still counts it inside the total.
Check(ProgressionReportLineKeys.MapEventKindToLineKey("ContractRewardXp") == null
      && ProgressionReportLineKeys.MapEventKindToLineKey(ProgressionReportLineKeys.ContractBucket("ContractRewardXp", crewWide: true)) == null,
    "[1955-S9-I1] contract reward XP decorates no line");
string rewardKey = ProgressionReportLineKeys.ContractSourceKey(ProgressionReportLineKeys.ContractBucket("ContractRewardXp", crewWide: true));
Check(rewardKey == "crew.contract.ContractRewardXp", "[1955-S9-I1] contract reward XP is keyed crew.contract.ContractRewardXp, not " + rewardKey);
const int rewardSlot = 7;
Check(PerformanceReportXpLedger.RecordSources(rewardSlot, new[] { "survival", rewardKey },
    new[] { "Survived the shift", "Contract reward" }, new[] { 20, 250 }, 270), "[1955-S9-I1] a snapshot holding reward XP is accepted");
var rewardNotes = Notes(rewardSlot, null, "", "");
Check(rewardNotes.Count == 2 && XpAmounts(rewardNotes).SequenceEqual(new[] { 20 }),
    "[1955-S9-I1] reward XP is never listed in Notes: [" + string.Join(" | ", rewardNotes) + "]");
Check(!PerformanceReportXpLedger.RecordSources(rewardSlot, new[] { "survival", rewardKey },
    new[] { "Survived the shift", "Contract reward" }, new[] { 20, 250 }, 100), "[1955-S9-I1] reward XP still has to fit inside the total");

// Upgrades #458: a crewmate's report reaches this viewer as one share and is recorded for the
// crewmate's own slot through the same two seams - the real Upgrades wire form, decoded here and
// recorded into the real Company ledger. The crewmate restored the breaker (45), survived (20),
// replaced the ship battery (20), and received a crew beacon share (15) and the crew outcome (40).
const int remoteSlot = 1;
string localNotesBefore = string.Join("\n", Notes(0, new[] { objective }, "", ""));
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
Check(!HasSnapshot(remoteSlot), "before the share arrives the remote slot has no snapshot");
byte[] wire = ProgressionReportShare.FromRound(3, 77, remoteSlot, 140, remoteSources, remoteLines).Encode();
Check(wire != null, "the crewmate's share fits the cap");
Check(ProgressionReportShare.TryDecode(wire, out ProgressionReportShare share), "the crewmate's share decodes");
Check(share.RecordInto(PerformanceReportXpLedger.RecordSources, PerformanceReportXpAmounts.RecordAmount), "Company accepts the crewmate's snapshot");
Check(HasSnapshot(remoteSlot), "the remote slot now renders from its snapshot");
var breaker = new PerformanceReportNoteEntry("Restored the breaker box",
    PerformanceReportXpAmounts.AmountFor(remoteSlot, PerformanceReportXpAmounts.SubObjective("BlackoutBreakerRestored")), 110);
Check(breaker.Amount == 45, "the crewmate's act line carries the crewmate's own amount");
var remoteNotes = Notes(remoteSlot, new[] { breaker }, "> Restored the breaker box (45 XP)", "");
Check(remoteNotes.Count == 3 && XpAmounts(remoteNotes).SequenceEqual(new[] { 20, 20 }),
    "a remote slot lists its own two sources under the header; the crew-wide outcome is not listed");
Check(Notes(remoteSlot, new[] { breaker }, "", "").SequenceEqual(remoteNotes),
    "the remote slot's Notes do not depend on Company's act block");
Check(string.Join("\n", Notes(0, new[] { objective }, "", "")) == localNotesBefore,
    "a crewmate's share leaves the local slot's Notes untouched");

// #671 golden round, end to end through Upgrades' real wording: the labels RecordSources receives
// come from DescribeSources, the same call the report bridge makes. Four sources, three lines: the
// 16 XP scrap-found source ranks last and is not shown.
const int goldenSlot = 4;
var goldenSources = new[]
{
    new ProgressionReportSource("monster.kill", ProgressionReportSourceKind.MonsterKill, "snipjack", 1, 24, 0),
    new ProgressionReportSource("scrap.found", ProgressionReportSourceKind.ScrapDiscovered, "", 5, 16, 1, 283),
    new ProgressionReportSource("scrap.delivered", ProgressionReportSourceKind.ScrapDelivered, "", 5, 71, 2, 283),
    new ProgressionReportSource("survival", ProgressionReportSourceKind.Survival, "extracted", 3, 27, 3)
};
Check(ProgressionReportNotePlan.DescribeSource(goldenSources[1]) == "Found 283 of scrap", "a found-scrap source states its haul as a bare number");
Check(ProgressionReportLineKeys.OutcomeLabel("contract.other") == "Extra contract work", "unclassified contract XP reads Extra contract work");
Check(PerformanceReportXpLedger.RecordSources(goldenSlot, goldenSources.Select(s => s.Key).ToArray(),
    ProgressionReportNotePlan.DescribeSources(goldenSources), goldenSources.Select(s => s.Amount).ToArray(), 160),
    "the golden round's snapshot is accepted");
var goldenNotes = Notes(goldenSlot, null, "", "");
Check(goldenNotes.SequenceEqual(new[]
    { "Notes:", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP", "Killed 1 snipjack: 24 XP" }),
    "the golden round composes its three largest lines: [" + string.Join(" | ", goldenNotes) + "]");
// A dead player: Coroner's cause takes the first line and the two largest XP lines follow.
const string brackenText = "Cause of Death:\n* Mauled by a Bracken.";
var goldenDead = Notes(goldenSlot, null, "", brackenText);
Check(goldenDead.SequenceEqual(new[] { "Notes:", "Mauled by a Bracken.", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP" }),
    "Coroner's cause stays first and only the top two XP lines follow: [" + string.Join(" | ", goldenDead) + "]");

// A crewmate's share with five sources, through the wire and the real recording seam: three XP
// lines under the header, the largest first, and the cause of death in front of two of them.
const int mateSlot = 5;
var mateSources = new[]
{
    new ProgressionReportSource("monster.kill", ProgressionReportSourceKind.MonsterKill, "hoarding bug", 3, 10, 0),
    new ProgressionReportSource("body.retrieved", ProgressionReportSourceKind.BodyRetrieval, "", 1, 25, 1),
    new ProgressionReportSource("scrap.delivered", ProgressionReportSourceKind.ScrapDelivered, "", 4, 30, 2, 412),
    new ProgressionReportSource("survival", ProgressionReportSourceKind.Survival, "extracted", 3, 20, 3),
    new ProgressionReportSource("mainframe.hack", ProgressionReportSourceKind.MainframeHack, "", 1, 15, 4)
};
byte[] mateWire = ProgressionReportShare.FromRound(3, 78, mateSlot, 120, mateSources, null).Encode();
Check(mateWire != null && ProgressionReportShare.TryDecode(mateWire, out ProgressionReportShare mateShare), "the five-source share encodes and decodes");
Check(ProgressionReportShare.TryDecode(mateWire, out mateShare) && mateShare.RecordInto(PerformanceReportXpLedger.RecordSources, PerformanceReportXpAmounts.RecordAmount),
    "Company accepts the five-source share");
var mateNotes = Notes(mateSlot, null, "", "");
Check(mateNotes.Count == 4 && XpAmounts(mateNotes).SequenceEqual(new[] { 30, 25, 20 }),
    "a five-source share composes exactly three XP lines, largest first: [" + string.Join(" | ", mateNotes) + "]");
var mateDead = Notes(mateSlot, null, "", brackenText);
Check(mateDead.Count == 4 && mateDead[1] == "Mauled by a Bracken." && XpAmounts(mateDead).SequenceEqual(new[] { 30, 25 }),
    "a dead crewmate's slot shows the cause, then its two largest XP lines: [" + string.Join(" | ", mateDead) + "]");
// #1684 S5: Contracted without Upgrades (no ledger total): a side objective's Notes line, worded by
// Company, stands under the survival fact without its bullet or its XP decoration.
const int sideSlot = 6;
string sideLine = PerformanceReportWording.DescribeSideObjective(ContractProgressionEventIds.SideObjectiveSourceTrial, "Crowd");
var sideNotes = Notes(sideSlot, new[] { died, new PerformanceReportNoteEntry(sideLine, 25, 110) },
    diedBlock.Split('\n')[0] + "\n> " + sideLine + PerformanceReportXpAmounts.FormatSuffix(25), "");
Check(sideNotes.SequenceEqual(new[] { "Notes:", "Died inside; cause unknown", "Completed the Crowd trial" }),
    "a side objective's line reaches the slot's Notes under the survival fact: [" + string.Join(" | ", sideNotes) + "]");
PerformanceReportXpAmounts.Clear();
PerformanceReportXpLedger.Clear();
Check(!HasSnapshot(0), "next round drops the previous ledger");
Console.WriteLine("Cross-repository performance report integration checks passed.");
