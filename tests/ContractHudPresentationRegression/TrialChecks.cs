using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;

// #1198: the Wesley's Moons trials' hand-made step tables and the rules that turn probe readings
// into the side-objective snapshot, driven over the production source without Unity or Netcode.
internal static class TrialChecks
{
    private static SideObjectiveTrialDefinition Trial(string key) => SideObjectiveTrialTable.Find(key);

    private static int[] Ticks(SideObjectiveTrialDefinition definition)
    {
        var ticks = new int[definition.Steps.Length];
        for (int i = 0; i < ticks.Length; i++)
            ticks[i] = definition.Steps[i].Ticks;
        return ticks;
    }

    private static bool Same(int[] a, params int[] b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
                return false;
        }

        return true;
    }

    /// <summary>Latched step values for a definition, all zero.</summary>
    private static int[] Values(SideObjectiveTrialDefinition definition) => new int[definition.StepProbeCount];

    private static SideObjectiveSnapshot TrialSnapshot(string key, int count, int required, bool completed = false, bool claimed = false)
        => new SideObjectiveSnapshot(SideObjectiveSource.WesleyTrial, key, key, count, required, completed, claimed, revealed: true);

    internal static void Run(Action<bool, string> check)
    {
        // The source is a wire value other peers decode: appended after the interiors, never renumbered.
        check((byte)SideObjectiveSource.WesleyTrial == 2 && (byte)SideObjectiveSource.WesleyInterior == 1,
            "the trial source is appended as wire value 2 without moving the interior's 1");

        // The six trials and their step tables.
        check(SideObjectiveTrialTable.Count == 6, "all six Wesley's Moons trials have a table");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        bool complete = true;
        for (int i = 0; i < SideObjectiveTrialTable.Count; i++)
        {
            SideObjectiveTrialDefinition definition = SideObjectiveTrialTable.At(i);
            keys.Add(definition.Key);
            complete &= definition.Steps.Length > 0
                && definition.Completion != null && definition.Completion.Probes.Length > 0
                && definition.SightTargets.Length > 0
                && !string.IsNullOrEmpty(definition.Copy.Title)
                && char.IsUpper(definition.Copy.Title[0])
                && definition.Copy.Title.Substring(1) == definition.Copy.Title.Substring(1).ToLowerInvariant();
        }

        check(keys.SetEquals(new[] { "Release", "Crowed", "Descent", "Extort", "Narcotic", "Roart" }),
            "the six trials are Release, Crowed, Descent, Extort, Narcotic and Roart");
        check(complete, "every trial has steps, a completion, sight targets and a sentence-case name");

        check(Same(Ticks(Trial("Release")), 3, 1, 1) && Trial("Release").Required == 5,
            "Release: three machine parts, the generator, the button");
        check(Same(Ticks(Trial("Crowed")), 3, 1, 1, 1) && Trial("Crowed").Required == 6,
            "Crowed: three radio channels, the button, the generator, the button again");
        check(Same(Ticks(Trial("Descent")), 8, 1, 3, 1, 1) && Trial("Descent").Required == 14,
            "Descent: eight false articles, the button, three valves, the button, the big valve");
        check(Same(Ticks(Trial("Extort")), 3, 3, 1, 1) && Trial("Extort").Required == 8,
            "Extort: three of six grinders, three gore buckets, the button, the blue key");
        check(Same(Ticks(Trial("Narcotic")), 1, 2) && Trial("Narcotic").Required == 3,
            "Narcotic: the one live fuel inlet of four, two acid canisters");
        check(Same(Ticks(Trial("Roart")), 1, 1, 3, 1) && Trial("Roart").Required == 6,
            "Roart: remove the body, place it, three blade cuts, collect the head");

        // The counters are the TriggerCounters whose entry counts the table's ticks are checked against.
        SideObjectiveTrialStep parts = Trial("Release").Steps[0];
        SideObjectiveTrialStep articles = Trial("Descent").Steps[0];
        check(parts.IsCounter && parts.Probes[0].Anchor == "TrialVictimThing" && parts.Probes[0].Path == "InsertTrigger"
                && articles.IsCounter && articles.Probes[0].Path == "ArticleInserter" && articles.Ticks == 8,
            "Release's parts and Descent's articles are read from their TriggerCounters");

        // Rewards: five trials drop their own ticket; Roart drops none and is claimed by the burial.
        check(Trial("Release").TicketItemName == "Reshape the incapable ticket"
                && Trial("Extort").TicketItemName == "Grind the deluded ticket"
                && Trial("Roart").TicketItemName == null,
            "the claim follows the trial's own ticket, and Roart has none");

        // Identification.
        check(SideObjectiveTrialTable.Identify(new[] { "TicketMachine 1", "TrialVictimThing(Clone)" }, "ReleaseScene") == Trial("Release"),
            "a network-spawned marker is matched without its (Clone) suffix");
        check(SideObjectiveTrialTable.Identify(new[] { "Trial", "GrinderMachineContainer (3)" }, "ExtortScene") == Trial("Extort"),
            "a numbered grinder copy identifies Extort");
        check(SideObjectiveTrialTable.Identify(new[] { "Trial" }, "ExtortScene") == null
                && !SideObjectiveTrialTable.HasUnknown(new[] { "Trial" }),
            "Extort's gate leaves only the network-less Trial root: no trial, and not an unknown one");
        check(SideObjectiveTrialTable.Identify(Array.Empty<string>(), "RoartScene") == Trial("Roart"),
            "Roart has no marker and is found by its scene");
        check(SideObjectiveTrialTable.Identify(new[] { "HangingCross" }, "Level1Experimentation") == Trial("Crowed"),
            "an indoor trial is found by its interior's markers on any moon (Only on trial moons off)");
        check(SideObjectiveTrialTable.Identify(new[] { "NewTrialThing" }, "NewScene") == null
                && SideObjectiveTrialTable.HasUnknown(new[] { "NewTrialThing" })
                && SideObjectiveTrialTable.Identify(null, null) == null,
            "markers that match no table are an unknown trial, not a guess");
        check(!SideObjectiveTrialRules.MatchesAnchor("GrinderMachineContainerX", "GrinderMachineContainer")
                && !SideObjectiveTrialRules.MatchesAnchor("GrinderMachineContainer (3", "GrinderMachineContainer")
                && SideObjectiveTrialRules.MatchesAnchor("GrinderMachineContainer (5)(Clone)", "GrinderMachineContainer"),
            "an anchor matches itself and its numbered copies only");

        // #1614: the current step the scan pin marks, from the published aggregate count.
        SideObjectiveTrialDefinition releaseSteps = Trial("Release");
        check(SideObjectiveTrialTable.CurrentStep(releaseSteps, 0, 5) == 0
                && SideObjectiveTrialTable.CurrentStep(releaseSteps, releaseSteps.Steps[0].Ticks - 1, 5) == 0
                && SideObjectiveTrialTable.CurrentStep(releaseSteps, releaseSteps.Steps[0].Ticks, 5) == 1,
            "a multi-tick step stays current until its last tick, and the next step starts at its boundary");
        check(SideObjectiveTrialTable.CurrentStep(releaseSteps, 4, 5) == releaseSteps.Steps.Length - 1
                && SideObjectiveTrialTable.CurrentStep(Trial("Descent"), 8, 14) == 1
                && SideObjectiveTrialTable.CurrentStep(Trial("Descent"), 13, 14) == 4,
            "the last unreached tick names the last step, and eight articles move Descent to its first button");
        check(SideObjectiveTrialTable.CurrentStep(releaseSteps, 5, 5) == -1
                && SideObjectiveTrialTable.CurrentStep(releaseSteps, 7, 5) == -1,
            "every tick reached has no current step");
        check(SideObjectiveTrialTable.CurrentStep(releaseSteps, 0, 1) == -1
                && SideObjectiveTrialTable.CurrentStep(null, 0, 5) == -1,
            "a degraded 0/1 reading or an unknown trial has no current step");

        // Step mapping.
        SideObjectiveTrialDefinition release = Trial("Release");
        int[] releaseValues = Values(release);
        releaseValues[0] = 2;
        check(SideObjectiveTrialRules.Tally(release, releaseValues, degraded: false).Count == 2
                && SideObjectiveTrialRules.Tally(release, releaseValues, degraded: false).Required == 5,
            "two machine parts read as 2 of 5");
        releaseValues[0] = 9;
        releaseValues[1] = 1;
        releaseValues[2] = 1;
        check(SideObjectiveTrialRules.Tally(release, releaseValues, degraded: false).Count == 5,
            "a counter past its entries is capped at the step's ticks");

        SideObjectiveTrialDefinition extort = Trial("Extort");
        int[] extortValues = Values(extort);
        extortValues[0] = 1;
        extortValues[3] = 1;
        check(SideObjectiveTrialRules.Tally(extort, extortValues, degraded: false).Count == 2,
            "each fuelled grinder is one tick, whichever copies the seed kept");
        for (int i = 0; i < 6; i++)
            extortValues[i] = 1;
        check(SideObjectiveTrialRules.Tally(extort, extortValues, degraded: false).Count == 3,
            "grinder alternatives cannot count past the three that exist");

        SideObjectiveTrialDefinition narcotic = Trial("Narcotic");
        int[] narcoticValues = Values(narcotic);
        narcoticValues[2] = 1;
        narcoticValues[0] = SideObjectiveTrialRules.Unresolved;
        check(SideObjectiveTrialRules.Tally(narcotic, narcoticValues, degraded: false).Count == 1,
            "any one of the four fuel inlets completes the fuel step, and an unresolved one never ticks");

        check(SideObjectiveTrialRules.Tally(narcotic, narcoticValues, degraded: true).Count == 0
                && SideObjectiveTrialRules.Tally(narcotic, narcoticValues, degraded: true).Required == 1,
            "a changed trial falls back to reveal plus completion: 0 of 1");
        check(SideObjectiveTrialRules.IsDegraded(new[] { 0, SideObjectiveTrialRules.Unresolved })
                && !SideObjectiveTrialRules.IsDegraded(new[] { 0, 3 }),
            "any unresolved step probe is a changed trial");
        check(SideObjectiveTrialRules.CompletionReadable(new[] { SideObjectiveTrialRules.Unresolved, 0 })
                && !SideObjectiveTrialRules.CompletionReadable(new[] { SideObjectiveTrialRules.Unresolved })
                && !SideObjectiveTrialRules.CompletionReadable(Array.Empty<int>()),
            "a completion needs one resolved probe, else the trial stands down");

        // Latches: trial steps never go back, and a probe whose object has gone keeps its value.
        check(SideObjectiveTrialRules.Latch(1, 0) == 1 && SideObjectiveTrialRules.Latch(2, 3) == 3
                && SideObjectiveTrialRules.Latch(4, SideObjectiveTrialRules.Unresolved) == 4
                && SideObjectiveTrialRules.Latch(SideObjectiveTrialRules.Unresolved, 0) == 0,
            "the host latch only rises and survives a lost object");
        check(SideObjectiveTrialRules.InactiveReached(seenActive: true, activeNow: false)
                && !SideObjectiveTrialRules.InactiveReached(seenActive: false, activeNow: false),
            "an object that starts hidden cannot complete a hide step");
        check(SideObjectiveTrialRules.ColliderOffReached(true, true, false)
                && !SideObjectiveTrialRules.ColliderOffReached(true, false, false)
                && !SideObjectiveTrialRules.ColliderOffReached(false, true, false),
            "a disabled trigger counts only on the live copy, after it was seen enabled");

        // Claims.
        check(!SideObjectiveTrialRules.RewardClaimed(release, completed: true, ticketTaken: false)
                && SideObjectiveTrialRules.RewardClaimed(release, completed: true, ticketTaken: true)
                && !SideObjectiveTrialRules.RewardClaimed(release, completed: false, ticketTaken: true),
            "a trial with a ticket is claimed when the ticket is taken, never before completion");
        check(SideObjectiveTrialRules.RewardClaimed(Trial("Roart"), completed: true, ticketTaken: false)
                && !SideObjectiveTrialRules.RewardClaimed(Trial("Roart"), completed: false, ticketTaken: false),
            "Roart is claimed by the burial itself");

        // One source at a time.
        var interior = new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.ExpandedFacility, "Crank", 1, 3, false, false, false);
        SideObjectiveSnapshot trial = TrialSnapshot("Release", 1, 5);
        check(SideObjectiveTrialRules.SelectReading(interior, trial).Source == SideObjectiveSource.WesleyInterior
                && SideObjectiveTrialRules.SelectReading(SideObjectiveSnapshot.None, trial).Source == SideObjectiveSource.WesleyTrial
                && !SideObjectiveTrialRules.SelectReading(SideObjectiveSnapshot.None, SideObjectiveSnapshot.None).HasObjective,
            "the interior secondary keeps the card when both run; the trial shows otherwise");

        // The card rows through the same publication the interiors use. #1684: a trial's header payload is
        // the moon it is on, whichever trial it is, by the catalogue spelling ("328 Crowd" reads "Crowd").
        const string planet = "328 Crowd";
        const string moonHeader = "Crowd";
        var publication = new SideObjectivePublication();
        publication.Apply(TrialSnapshot("Release", 0, 5), planet);
        MoonContractObjective firstStep = publication.Row;
        check(publication.Title == moonHeader && firstStep.Text == "Insert the machine parts"
                && firstStep.Complete == 0 && firstStep.Total == 5,
            "Release starts with its first step label and the trial-wide 0/5 count");
        publication.Apply(TrialSnapshot("Release", 2, 5), planet);
        check(publication.Row.Text == "Insert the machine parts" && publication.Row.Complete == 2,
            "a partially complete multi-tick step keeps its action label at 2/5");
        publication.Apply(TrialSnapshot("Release", 3, 5), planet);
        MoonContractObjective gasStep = publication.Row;
        check(gasStep.Text == "Use the gas tank" && gasStep.Complete == 3 && gasStep.Total == 5
                && gasStep.SignatureKey == firstStep.SignatureKey,
            "at the three-tick boundary the current step changes without losing aggregate count or row identity");
        publication.Apply(TrialSnapshot("Release", 4, 5), planet);
        check(publication.Row.Text == "Press the button" && publication.Row.Complete == 4
                && publication.Row.SignatureKey == firstStep.SignatureKey,
            "the final step is selected at its cumulative boundary");
        publication.Apply(TrialSnapshot("Release", 5, 5), planet);
        check(publication.Phase == SideObjectivePhase.Progress && publication.Row.Text == SideObjectiveTrialTable.Fallback.Title
                && publication.Row.Complete == 5 && publication.Row.Total == 5,
            "all ticks before the completion signal use a generic verb, not the completion status as an action");
        publication.Apply(TrialSnapshot("Release", 0, 1), planet);
        check(publication.Title == moonHeader && publication.Row.Text == SideObjectiveTrialTable.Fallback.Title
                && publication.Row.Complete == 0 && publication.Row.Total == 1,
            "a degraded trial still has its moon header but no invented current step");
        publication.Apply(TrialSnapshot("Descent", 9, 14), planet);
        check(publication.Phase == SideObjectivePhase.Progress && publication.Title == moonHeader
                && publication.Row.Text == "Turn the valve" && publication.Row.Complete == 9 && publication.Row.Total == 14
                && publication.Row.Key == SideObjectivePolicy.ProgressKey,
            "Descent's third action follows its eight article ticks and first press with aggregate 9/14");
        publication.Apply(TrialSnapshot("Descent", 14, 14, completed: true), planet);
        check(publication.Phase == SideObjectivePhase.ClaimReward && publication.Row.Text == SideObjectiveTrialTable.ClaimTicket,
            "a completed trial asks for its ticket");
        publication.Apply(TrialSnapshot("Descent", 14, 14, completed: true, claimed: true), planet);
        check(publication.Phase == SideObjectivePhase.Recovered && publication.Row.Text == SideObjectivePolicy.RecoveredText,
            "a taken ticket is a recovered reward");
        publication.Apply(TrialSnapshot("Roart", 6, 6, completed: true, claimed: true), planet);
        check(publication.Title == moonHeader && publication.Row.Text == SideObjectiveTrialTable.TrialCompleteText,
            "Roart, which drops nothing, finishes as a completed trial rather than a recovered reward");
        publication.Apply(TrialSnapshot("NewTrial", 0, 1), planet);
        check(publication.Title == moonHeader && publication.Row.Text == SideObjectiveTrialTable.Fallback.Title,
            "#1684: a trial key this peer does not know still names its moon and uses generic action copy, never the key");
        publication.Apply(TrialSnapshot("NewTrial", 0, 1), null);
        check(publication.Title == SideObjectivePolicy.TrialHeader && publication.Row.Text == SideObjectiveTrialTable.Fallback.Title,
            "#1684: a trial read with no level loaded keeps the TRIAL header");
        publication.Apply(new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory, "Radios", 3, 3, true, true, true), planet);
        check(publication.Title == "Grand Armory" && publication.Row.Text == SideObjectivePolicy.RecoveredText,
            "an interior keeps its own scope header and recovered row after a trial");
    }
}
