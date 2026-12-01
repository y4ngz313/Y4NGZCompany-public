using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;

// #1195: the Wesley side objective's pure policy - copy table, phase selection, rows, reveal rules
// and the published revision - driven over the production source without Unity or Netcode.
internal static class SideObjectiveChecks
{
    private static SideObjectiveSnapshot Wesley(string scope, string entry, int count = 0, int required = 3,
        bool completed = false, bool claimed = false, bool revealed = false)
        => new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, scope, entry, count, required, completed, claimed, revealed);

    internal static void Run(Action<bool, string> check)
    {
        // Copy table: all 39 entries, one per interior and key, every string player-facing.
        check(SideObjectiveCopyTable.Count == 39, "the copy table covers all 13 interiors x 3 entries");
        var pairs = new HashSet<string>(StringComparer.Ordinal);
        var perInterior = new Dictionary<string, int>(StringComparer.Ordinal);
        bool allWritten = true;
        for (int i = 0; i < SideObjectiveCopyTable.Count; i++)
        {
            SideObjectiveCopy row = SideObjectiveCopyTable.RowAt(i);
            pairs.Add(row.Scope + "|" + row.Entry);
            perInterior[row.Scope] = perInterior.TryGetValue(row.Scope, out int n) ? n + 1 : 1;
            allWritten &= IsSentenceCase(row.Title) && IsSentenceCase(row.ClaimVerb);
        }
        check(pairs.Count == 39, "no interior lists the same entry twice");
        check(perInterior.Count == 13 && AllEqual(perInterior.Values, 3), "every interior has exactly its three entries");
        check(allWritten, "every title and claim verb is non-empty sentence case, never an internal key or all caps");
        var interiorNames = new (string Scope, string Name)[]
        {
            (SideObjectiveCopyTable.GrandArmory, "Grand Armory"),
            (SideObjectiveCopyTable.AtlanteanCitadel, "Atlantean Citadel"),
            (SideObjectiveCopyTable.Carnival, "Carnival"),
            (SideObjectiveCopyTable.AstenLab, "Asten Lab"),
            (SideObjectiveCopyTable.ExpandedFacility, "Expanded Facility"),
            (SideObjectiveCopyTable.ExtendedMineshaft, "Extended Mineshaft"),
            (SideObjectiveCopyTable.FracturedComplex, "Fractured Complex"),
            (SideObjectiveCopyTable.Greenhouse, "Greenhouse"),
            (SideObjectiveCopyTable.ArtGallery, "Art Gallery"),
            (SideObjectiveCopyTable.DeepSewers, "Deep Sewers"),
            (SideObjectiveCopyTable.DilapidatedManor, "Dilapidated Manor"),
            (SideObjectiveCopyTable.RubberRooms, "Rubber Rooms"),
            (SideObjectiveCopyTable.ToyStore, "Toy Store"),
        };
        bool namesMatch = interiorNames.Length == perInterior.Count;
        foreach ((string scope, string name) in interiorNames)
            namesMatch &= SideObjectiveCopyTable.DisplayName(scope) == name;
        check(namesMatch && SideObjectiveCopyTable.DisplayName("NewInterior") == string.Empty
                && SideObjectiveCopyTable.DisplayName(null) == string.Empty,
            "each Wesley interior scope has its player-facing name; unknown ids never appear in the header");

        SideObjectiveCopy radios = SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.GrandArmory, "Radios");
        // Pressure reads the same in both interiors now (#1684); the lookup must still return each
        // interior's own row, not the first row with the key.
        bool ownRows = true;
        foreach ((string scope, string entry) in new[]
        {
            (SideObjectiveCopyTable.FracturedComplex, "Pressure"), (SideObjectiveCopyTable.Greenhouse, "Pressure"),
            (SideObjectiveCopyTable.AstenLab, "Security"), (SideObjectiveCopyTable.FracturedComplex, "Security"),
        })
        {
            SideObjectiveCopy shared = SideObjectiveCopyTable.Lookup(scope, entry);
            ownRows &= shared.Scope == scope && shared.Entry == entry;
        }
        check(ownRows, "a key two interiors share looks up each interior's own row");
        check(ReferenceEquals(SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.GrandArmory, "Lasers"), SideObjectiveCopyTable.Fallback)
                && ReferenceEquals(SideObjectiveCopyTable.Lookup("NewInterior", "Radios"), SideObjectiveCopyTable.Fallback)
                && ReferenceEquals(SideObjectiveCopyTable.Lookup(null, null), SideObjectiveCopyTable.Fallback),
            "an unknown interior or entry falls back to the generic copy instead of leaking the key");
        check(SideObjectiveCopyTable.Fallback.Title.Length > 0 && SideObjectiveCopyTable.Fallback.ClaimVerb.Length > 0,
            "the fallback still names an objective and a claim step");

        // Sight targets: the spawner entries look at the enemies, never at the empty spawn point.
        check(SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.ToyStore, "Key").Sight == SideObjectiveSightKind.SpawnedEnemy
                && SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.AstenLab, "Contamination").Sight == SideObjectiveSightKind.SpawnedEnemy,
            "the key keeper and the contaminated fleas are sighted as enemies");
        check(SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.Greenhouse, "Plasma").Sight == SideObjectiveSightKind.Prop
                && SideObjectiveCopyTable.Fallback.Sight == SideObjectiveSightKind.Prop,
            "Plasma is sighted on its cockroach patches, and an unknown entry on its props");

        // Interior resolution from the controller's own entry list.
        check(SideObjectiveCopyTable.ResolveScope("Pressure", new[] { "Towers", "Pressure", "Plasma" }, 3) == SideObjectiveCopyTable.Greenhouse
                && SideObjectiveCopyTable.ResolveScope("Pressure", new[] { "Fusebox", "Pressure", "Security" }, 3) == SideObjectiveCopyTable.FracturedComplex
                && SideObjectiveCopyTable.ResolveScope("Security", new[] { "Security", "Contamination", "Lockdown" }, 3) == SideObjectiveCopyTable.AstenLab,
            "a shared key resolves to the interior its siblings belong to");
        check(SideObjectiveCopyTable.ResolveScope("Pressure", new string[3], 0) == string.Empty,
            "a shared key with no siblings to go on does not guess an interior");
        check(SideObjectiveCopyTable.ResolveScope("Radios", new[] { "Radios", "Code", "Lasers" }, 3) == SideObjectiveCopyTable.GrandArmory
                && SideObjectiveCopyTable.ResolveScope("Radios", new string[3], 0) == SideObjectiveCopyTable.GrandArmory,
            "a key only one interior has resolves even when Wesley adds or reorders entries");
        check(SideObjectiveCopyTable.ResolveScope("Lasers", new[] { "Radios", "Code", "Lasers" }, 3) == string.Empty,
            "an unknown chosen key resolves to no interior, which reads as the generic copy");

        // Phase selection.
        check(SideObjectivePolicy.SelectPhase(SideObjectiveSnapshot.None) == SideObjectivePhase.Hidden,
            "no objective is hidden");
        check(SideObjectivePolicy.SelectPhase(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", count: 2)) == SideObjectivePhase.Hidden,
            "nothing shows before the crew's first sighting");
        check(SideObjectivePolicy.SelectPhase(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", revealed: true)) == SideObjectivePhase.Progress,
            "a sighted objective shows its progress row");
        check(SideObjectivePolicy.SelectPhase(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 3, completed: true, revealed: true)) == SideObjectivePhase.ClaimReward,
            "a completed objective becomes the claim step");
        check(SideObjectivePolicy.SelectPhase(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 3, completed: true, claimed: true, revealed: true)) == SideObjectivePhase.Recovered
                && SideObjectivePolicy.SelectPhase(Wesley(SideObjectiveCopyTable.ArtGallery, "Symbols", 0, 1, claimed: true, revealed: true)) == SideObjectivePhase.Recovered,
            "a claimed reward is recovered, even on an interior whose counter never moved");
        check(SideObjectivePolicy.SelectPhase(new SideObjectiveSnapshot(SideObjectiveSource.None, "x", "Radios", 1, 3, false, false, true)) == SideObjectivePhase.Hidden
                && SideObjectivePolicy.SelectPhase(Wesley(SideObjectiveCopyTable.GrandArmory, "", revealed: true)) == SideObjectivePhase.Hidden,
            "a snapshot with no source or no entry is no objective at all");

        // Rows: one per phase, keyed so a count change is never a new objective.
        SideObjectiveSnapshot oneOfThree = Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 1, 3, revealed: true);
        MoonContractObjective progress = SideObjectivePolicy.BuildRow(SideObjectivePhase.Progress, oneOfThree, radios);
        check(progress.Text == "Tune the frequencies" && progress.Complete == 1 && progress.Total == 3
                && progress.Key == SideObjectivePolicy.ProgressKey && !progress.IsComplete,
            "the progress row is the title with a live n/m count");
        MoonContractObjective fell = SideObjectivePolicy.BuildRow(SideObjectivePhase.Progress, Wesley(SideObjectiveCopyTable.ToyStore, "Masks", 5, 8, revealed: true),
            SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.ToyStore, "Masks"));
        MoonContractObjective fellFurther = SideObjectivePolicy.BuildRow(SideObjectivePhase.Progress, Wesley(SideObjectiveCopyTable.ToyStore, "Masks", 4, 8, revealed: true),
            SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.ToyStore, "Masks"));
        check(fellFurther.Complete == 4 && fell.SignatureKey == fellFurther.SignatureKey,
            "a falling mask count shows the lower number under the same row identity");
        MoonContractObjective negative = SideObjectivePolicy.BuildRow(SideObjectivePhase.Progress, Wesley(SideObjectiveCopyTable.ToyStore, "Masks", -1, 8, revealed: true),
            SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.ToyStore, "Masks"));
        MoonContractObjective unknownTotal = SideObjectivePolicy.BuildRow(SideObjectivePhase.Progress, Wesley("", "Lasers", 0, 0, revealed: true), SideObjectiveCopyTable.Fallback);
        check(negative.Complete == 0 && unknownTotal.Total == 1 && !unknownTotal.IsComplete,
            "a counter Wesley let go below zero reads 0, and a missing total cannot render as already done");
        MoonContractObjective claim = SideObjectivePolicy.BuildRow(SideObjectivePhase.ClaimReward, oneOfThree, radios);
        check(claim.Text == "Open the case" && claim.Complete == 0 && claim.Total == 1 && claim.Key == SideObjectivePolicy.ClaimKey,
            "the claim step is the interior's own verb, 0/1");
        MoonContractObjective recovered = SideObjectivePolicy.BuildRow(SideObjectivePhase.Recovered, oneOfThree, radios);
        check(recovered.Text == "Reward recovered" && recovered.IsComplete && recovered.Key == SideObjectivePolicy.RecoveredKey,
            "the last row reads Reward recovered, 1/1");
        check(progress.SignatureKey != claim.SignatureKey && claim.SignatureKey != recovered.SignatureKey,
            "each phase is its own row identity");
        check(SideObjectivePolicy.BuildRow(SideObjectivePhase.Hidden, oneOfThree, radios).Text == null,
            "a hidden phase has no row");

        // Host merge (#874 F8): only a sighting or an interaction reveals, never the reading. Both
        // arrive as one local report (SideObjectiveSight.Check covers hover and interact), which the
        // host commits as the published snapshot WithRevealed(true); the merge then carries it.
        SideObjectiveSnapshot published = SideObjectivePolicy.MergeHostReading(SideObjectiveSnapshot.None,
            Wesley(SideObjectiveCopyTable.ToyStore, "Masks", 2, 8));
        check(!published.Revealed && published.HasObjective && SideObjectivePolicy.SelectPhase(published) == SideObjectivePhase.Hidden,
            "a counter already at 2/8 on spawn is published unrevealed and stays hidden");
        published = SideObjectivePolicy.MergeHostReading(published, Wesley(SideObjectiveCopyTable.ToyStore, "Masks", 3, 8));
        check(!published.Revealed && published.Count == 3 && SideObjectivePolicy.NeedsLocalSighting(published),
            "progress while unseen keeps counting and stays hidden, and peers keep looking");
        check(!SideObjectivePolicy.MergeHostReading(published, Wesley(SideObjectiveCopyTable.ToyStore, "Masks", 8, 8, completed: true)).Revealed
                && !SideObjectivePolicy.MergeHostReading(SideObjectiveSnapshot.None, Wesley(SideObjectiveCopyTable.ArtGallery, "Safes", 0, 1, completed: true, claimed: true)).Revealed,
            "neither a completed counter nor a claimed reward reveals on its own");
        check(SideObjectivePolicy.AcceptSighting(published, SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.ToyStore, "Masks"),
            "a peer's sighting or interaction report for the published objective is accepted");
        published = SideObjectivePolicy.MergeHostReading(published.WithRevealed(true), Wesley(SideObjectiveCopyTable.ToyStore, "Masks", 3, 8));
        MoonContractObjective revealedRow = SideObjectivePolicy.BuildRow(SideObjectivePolicy.SelectPhase(published), published,
            SideObjectiveCopyTable.Lookup(SideObjectiveCopyTable.ToyStore, "Masks"));
        check(published.Revealed && SideObjectivePolicy.SelectPhase(published) == SideObjectivePhase.Progress && revealedRow.Complete == 3,
            "the reveal latches through the next reading and shows the count the crew already reached");
        published = SideObjectivePolicy.MergeHostReading(published, Wesley(SideObjectiveCopyTable.ToyStore, "Masks", 0, 8));
        check(published.Revealed && published.Count == 0, "the count falling back to zero keeps it revealed and shows the zero");
        SideObjectiveSnapshot other = SideObjectivePolicy.MergeHostReading(published, Wesley(SideObjectiveCopyTable.ToyStore, "Wires", 0, 1));
        check(!other.Revealed, "a different objective does not inherit the last one's reveal");
        check(!SideObjectivePolicy.MergeHostReading(published, SideObjectiveSnapshot.None).HasObjective,
            "a reading with no chosen entry publishes nothing, so Wesley's own gates keep the section hidden");

        // Sightings.
        SideObjectiveSnapshot hidden = Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 0, 3);
        check(SideObjectivePolicy.AcceptSighting(hidden, SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory, "Radios"),
            "a client's sighting of the published objective is accepted");
        check(!SideObjectivePolicy.AcceptSighting(hidden, SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory, "Code")
                && !SideObjectivePolicy.AcceptSighting(hidden, SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.Greenhouse, "Radios")
                && !SideObjectivePolicy.AcceptSighting(hidden, SideObjectiveSource.None, SideObjectiveCopyTable.GrandArmory, "Radios")
                && !SideObjectivePolicy.AcceptSighting(SideObjectiveSnapshot.None, SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory, "Radios"),
            "a sighting of any other objective, or of none, reveals nothing");
        check(SideObjectivePolicy.NeedsLocalSighting(hidden) && !SideObjectivePolicy.NeedsLocalSighting(hidden.WithRevealed(true))
                && !SideObjectivePolicy.NeedsLocalSighting(SideObjectiveSnapshot.None),
            "peers look only while there is an unrevealed objective");
        check(SideObjectivePolicy.SightCheckIntervalSeconds >= 0.2f && SideObjectivePolicy.HostPollIntervalSeconds >= 0.25f
                && SideObjectivePolicy.MaxLinecastsPerCheck <= 2,
            "at most 5 sight checks and 4 host reads a second, and at most 2 linecasts a check");

        // Dwell: 0.35 s of unbroken sight at the 5-a-second check rate.
        var dwell = new SideObjectiveSightDwell();
        check(!dwell.Observe(true, 10f) && !dwell.Observe(true, 10.2f) && dwell.Observe(true, 10.4f),
            "sight held across three checks (0.4 s) confirms");
        dwell.Reset();
        check(!dwell.Observe(true, 20f) && !dwell.Observe(false, 20.2f) && !dwell.Observe(true, 20.4f) && !dwell.Observe(true, 20.6f),
            "a glance broken by one failed check starts the dwell again");
        check(dwell.Observe(true, 20.8f), "and confirms once unbroken sight reaches the dwell");

        // Wesley controller rules.
        check(SideObjectiveWesleyInteriorRules.Completed(false, 0, 1, rewardSpawned: true)
                && SideObjectiveWesleyInteriorRules.Completed(false, 3, 3, false)
                && SideObjectiveWesleyInteriorRules.Completed(true, 1, 3, false)
                && !SideObjectiveWesleyInteriorRules.Completed(false, 2, 3, false)
                && !SideObjectiveWesleyInteriorRules.Completed(false, 0, 0, false),
            "complete on the flag, a full counter or a spawned reward; a zero total is not complete");
        check(SideObjectiveWesleyInteriorRules.RewardClaimed(true, 0, false)
                && !SideObjectiveWesleyInteriorRules.RewardClaimed(false, 0, false)
                && !SideObjectiveWesleyInteriorRules.RewardClaimed(true, 1, false)
                && !SideObjectiveWesleyInteriorRules.RewardClaimed(false, -1, false)
                && SideObjectiveWesleyInteriorRules.RewardClaimed(false, -1, true),
            "the case opens only after its collider was seen enabled; a taken reward claims on any interior");

        // Publication: revisions also distinguish two objectives whose fallback copy looks identical.
        var publication = new SideObjectivePublication();
        int revision = publication.Revision;
        check(publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 0, 3), null)
                && publication.Revision == revision + 1
                && publication.Phase == SideObjectivePhase.Hidden && publication.Title.Length == 0 && publication.Row.Text == null,
            "an unrevealed objective stays visually hidden but announces its identity to first-sight policy");
        check(!publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 1, 3), null)
                && publication.Revision == revision + 1,
            "progress before reveal stays hidden without replaying an identity arrival");
        check(publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Code"), null)
                && publication.Revision == revision + 2 && publication.Phase == SideObjectivePhase.Hidden,
            "a different hidden objective moves the revision even though both have no visible row");
        check(publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios"), null)
                && publication.Revision == revision + 3,
            "returning to a previously hidden key is a new objective identity");
        int beforeReveal = publication.Revision;
        // The moon names only a trial's header; an interior's header is its own scope on any moon.
        check(publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 0, 3, revealed: true), "328 Crowd")
                && publication.Revision == beforeReveal + 1
                && publication.Phase == SideObjectivePhase.Progress && publication.Title == "Grand Armory"
                && publication.Row.Text == "Tune the frequencies" && publication.Row.Key == SideObjectivePolicy.ProgressKey,
            "reveal publishes the interior scope (not the moon) in the header and the verb-first action as the row");
        check(!publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 0, 3, revealed: true), "328 Crowd")
                && publication.Revision == beforeReveal + 1,
            "an identical poll is not a change");
        check(publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 1, 3, revealed: true), "328 Crowd")
                && publication.Revision == beforeReveal + 2
                && publication.Row.Complete == 1,
            "a count change moves the revision");
        check(publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 3, 3, completed: true, revealed: true), "328 Crowd")
                && publication.Phase == SideObjectivePhase.ClaimReward && publication.Title == "Grand Armory"
                && publication.Row.Text == "Open the case",
            "the claim step keeps the interior header and its claim verb");
        int beforeReset = publication.Revision;
        check(publication.Reset() && publication.Phase == SideObjectivePhase.Hidden && publication.Revision == beforeReset + 1
                && publication.Title.Length == 0 && publication.Row.Text == null,
            "a reset hides the section and moves the revision forward, never back");
        check(!publication.Reset() && publication.Revision == beforeReset + 1,
            "resetting an already hidden section is not a change");
        check(publication.Apply(Wesley("NewInterior", "Radios", revealed: true), null)
                && publication.Title == string.Empty && publication.Row.Text == SideObjectiveCopyTable.FallbackTitle,
            "unknown interior scope leaves the header payload empty without leaking its internal id");
        int beforeIdentity = publication.Revision;
        check(publication.Apply(Wesley("OtherInterior", "Radios", revealed: true), null)
                && publication.Title == string.Empty && publication.Row.Text == SideObjectiveCopyTable.FallbackTitle
                && publication.Revision == beforeIdentity + 1,
            "a different objective advances the publication even when the visible fallback header and row match");
        check(!publication.Apply(Wesley("OtherInterior", "Radios", revealed: true), null)
                && publication.Revision == beforeIdentity + 1,
            "the same fallback objective does not replay a reveal on a repeated reading");
        check(publication.Apply(Wesley(SideObjectiveCopyTable.GrandArmory, "NewEntry", revealed: true), null)
                && publication.Title == "Grand Armory" && publication.Row.Text == SideObjectiveCopyTable.FallbackTitle,
            "a known interior keeps its header even when Wesley adds an unknown objective entry");

        // Snapshot identity.
        check(new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, null, "Radios", 1, 3, false, false, true)
                .Equals(new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, "", "Radios", 1, 3, false, false, true)),
            "a missing scope and an empty one are the same snapshot");
        check(!Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 1).Equals(Wesley(SideObjectiveCopyTable.GrandArmory, "Radios", 2)),
            "a count change is a different snapshot, so the host mirrors it");

        // Sight pick: the two linecasts go to the two best-aligned targets, never to a bounds
        // around the eye, and one target cannot hold both slots.
        const float range = 25f * 25f;
        var pick = new SideObjectiveSightPick();
        pick.Reset();
        check(pick.Offer(1, 0.99f, 0f, true, range) == -1 && pick.Count == 0,
            "a bounds the eye is inside is never picked, however well aligned");
        check(pick.Offer(2, 0.5f, 100f, false, range) == 0 && pick.Offer(3, 0.95f, 600f, false, range) == 0
                && pick.FirstGroup == 3 && pick.SecondGroup == 2 && pick.Count == 2,
            "a prop at the centre of the view outranks a nearer one off to the side, and the displaced one keeps the second ray");
        check(pick.Offer(3, 0.97f, 500f, false, range) == 0 && pick.FirstGroup == 3 && pick.SecondGroup == 2,
            "a better bounds of the first target replaces it without taking the second target's ray");
        check(pick.Offer(3, 0.9f, 10f, false, range) == -1 && pick.SecondGroup == 2,
            "a weaker bounds of the first target cannot take the second slot");
        check(pick.Offer(4, 0.99f, 400f, false, range) == 0 && pick.FirstGroup == 4 && pick.SecondGroup == 3,
            "a new best target pushes the old first to second and drops the old second");
        check(pick.Offer(5, 1f, range + 1f, false, range) == -1 && pick.Offer(6, 0f, 1f, false, range) == -1,
            "out of range or not in front of the view is never picked");
        pick.Reset();
        check(pick.Offer(7, 0.8f, 100f, false, range) == 0 && pick.Offer(8, 0.8f, 50f, false, range) == 0 && pick.FirstGroup == 8,
            "equal alignment prefers the nearer target");

        // Credit ledger: each step once per objective, capped at the total, claim only after completion.
        var ledger = new SideObjectiveCreditLedger();
        ledger.Begin(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.ToyStore, "Masks");
        var steps = new List<int>();
        while (ledger.TryTakeStep(2, 8, out int step))
            steps.Add(step);
        check(steps.Count == 2 && steps[0] == 1 && steps[1] == 2, "a count that jumped credits every step it covered, in order");
        check(!ledger.TryTakeStep(1, 8, out _) && !ledger.TryTakeStep(2, 8, out _),
            "a count that falls and climbs back to a credited step credits nothing");
        check(ledger.TryTakeStep(3, 8, out int third) && third == 3, "a new high credits the next step");
        int extra = 0;
        while (ledger.TryTakeStep(12, 8, out _))
            extra++;
        check(extra == 5 && !ledger.TryTakeStep(12, 8, out _), "steps stop at the required total");
        check(!ledger.TryTakeClaim(), "the claim is never credited before the completion");
        check(ledger.TryTakeCompletion() && !ledger.TryTakeCompletion() && ledger.TryTakeClaim() && !ledger.TryTakeClaim(),
            "completion and claim are each credited once");
        ledger.Begin(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.ToyStore, "Masks");
        check(!ledger.TryTakeStep(8, 8, out _) && ledger.CompletionCredited, "pointing at the same objective keeps its credits");
        ledger.Begin(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.ToyStore, "Wires");
        check(ledger.TryTakeStep(1, 1, out int first) && first == 1 && !ledger.CompletionCredited,
            "a different objective starts from nothing");
    }

    private static bool IsSentenceCase(string text)
    {
        if (string.IsNullOrEmpty(text) || !char.IsUpper(text[0]))
            return false;
        return text.Length == 1 || text != text.ToUpperInvariant();
    }

    private static bool AllEqual(IEnumerable<int> values, int expected)
    {
        foreach (int value in values)
        {
            if (value != expected)
                return false;
        }

        return true;
    }
}
