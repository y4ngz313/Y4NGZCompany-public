using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;

// #1614: which readings sound an in-card section's cues. The two slots below run the real reveal
// policies, ContractHudSideSection and ContractHudSideSection.AnnouncedCompletion in the order
// ContractHUDManager.SideObjective.cs's two observe sites run them; their counts are the reveal
// cues and the completion cues (with the checkbox strike and the scan pin's completion) the card
// would play. RevealUnderway stands for the slot's pending or typing reveal.
internal static class SideCueChecks
{
    private static SideObjectiveSnapshot Radios(int count, bool completed = false, bool claimed = false, bool revealed = true)
        => new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory, "Radios",
            count, 3, completed, claimed, revealed);

    /// <summary>ObserveWesleySection: Contract S once per revision, the host reveal rule, then the edge.</summary>
    private sealed class WesleySlot
    {
        private readonly SideObjectivePublication _publication = new SideObjectivePublication();
        private readonly ContractHudSideRevealPolicy _reveal = new ContractHudSideRevealPolicy();
        private int _revision = int.MinValue;
        private SideObjectivePhase _revealPhase;
        internal readonly ContractHudSideSection Section = new ContractHudSideSection();
        internal readonly List<ContractHudAudioKind> RevealCues = new List<ContractHudAudioKind>();
        internal int Completions;
        /// <summary>The row's reveal is pending or typing: a reveal edge sets it, a changed phase stops it,
        /// and <see cref="RevealPlayed"/> is the reveal finishing on a card the player watches.</summary>
        internal bool RevealUnderway;

        internal void Publish(in SideObjectiveSnapshot snapshot, float now)
        {
            _publication.Apply(snapshot, null);
            if (_publication.Revision == _revision)
                return;
            _revision = _publication.Revision;
            bool underway = RevealUnderway;
            bool continuing = underway && _publication.Phase == _revealPhase;
            bool newlyRevealed = _reveal.Observe(snapshot, _publication.Phase);
            RevealUnderway = continuing || newlyRevealed;
            if (newlyRevealed)
            {
                _revealPhase = _publication.Phase;
                RevealCues.Add(ContractHudAudioPolicy.SideReveal(ContractHudSideKind.Optional));
            }
            ContractHudSideStage before = Section.Stage;
            Section.Observe(_publication.Phase, ContractHudSideKind.Optional, _publication.Title, _publication.Row, now);
            if (ContractHudSideSection.AnnouncedCompletion(before, Section.Stage, underway))
                Completions++;
        }

        internal void RevealPlayed() => RevealUnderway = false;

        /// <summary>A revision move that repeats the reading the section already holds.</summary>
        internal void Republish(in SideObjectiveSnapshot snapshot, float now)
        {
            _revision = int.MinValue;
            Publish(snapshot, now);
        }

        /// <summary>The card's Hide (ResetSideSection): the section forgets, any reveal stops, and the next tick
        /// re-reads the current revision as a first sighting; the per-round reveal history stays.</summary>
        internal void HideCard()
        {
            Section.Reset();
            RevealUnderway = false;
            _revision = int.MinValue;
        }
    }

    /// <summary>ObserveLocalSideSlot for the ship-power FAULT: the local reveal rule, the early return on
    /// an unchanged reading, then the edge.</summary>
    private sealed class ShipPowerSlot
    {
        private readonly ContractHudLocalRevealPolicy _reveal = new ContractHudLocalRevealPolicy();
        private SideObjectivePhase _revealPhase;
        internal readonly ContractHudSideSection Section = new ContractHudSideSection();
        internal readonly List<ContractHudAudioKind> RevealCues = new List<ContractHudAudioKind>();
        internal int Completions;
        /// <summary>As <see cref="WesleySlot.RevealUnderway"/>.</summary>
        internal bool RevealUnderway;

        /// <summary>One poll: <paramref name="done"/> of the recover and install steps, or nothing.</summary>
        internal void Poll(bool visible, int done, float now)
        {
            var rows = new List<MoonContractObjective>
            {
                new MoonContractObjective(SideObjectiveLocalPolicy.ShipPowerRecoverFallbackText, done >= 1 ? 1 : 0, 1,
                    key: SideObjectiveLocalPolicy.ShipPowerRecoverKey),
                new MoonContractObjective(SideObjectiveLocalPolicy.ShipPowerInstallText, done >= 2 ? 1 : 0, 1, key: "shippower.install"),
            };
            SideObjectivePhase phase = SideObjectiveLocalPolicy.Resolve(visible, rows,
                SideObjectiveLocalPolicy.ShipPowerRestoredText, SideObjectiveLocalPolicy.ShipPowerRestoredKey, out MoonContractObjective row);
            bool newlyRevealed = _reveal.Observe(phase, now);
            bool underway = RevealUnderway;
            bool continuing = !newlyRevealed && underway && phase == _revealPhase;
            ContractHudSideStage before = Section.Stage;
            if (!Section.Observe(phase, ContractHudSideKind.Fault, SideObjectiveLocalPolicy.ShipPowerTitle, row, now) && !newlyRevealed)
                return;
            RevealUnderway = continuing || newlyRevealed;
            if (newlyRevealed)
            {
                _revealPhase = phase;
                RevealCues.Add(ContractHudAudioPolicy.SideReveal(ContractHudSideKind.Fault));
            }
            if (ContractHudSideSection.AnnouncedCompletion(before, Section.Stage, underway))
                Completions++;
        }

        internal void RevealPlayed() => RevealUnderway = false;

        /// <summary>A new lobby or a join (ContractHUDManager.ReseedLocalRevealsOnNewSession).</summary>
        internal void NewSession(float now, float seedSeconds) => _reveal.Reseed(now + seedSeconds);
    }

    // ContractHUDManager.SideObjective.cs's SideSessionSeedSeconds.
    private const float SessionSeedSeconds = 10f;

    internal static void Run(Action<bool, string> check)
    {
        check(ContractHudSideSection.CompletedEdge(ContractHudSideStage.Shown, ContractHudSideStage.Recovered)
                && !ContractHudSideSection.CompletedEdge(ContractHudSideStage.Hidden, ContractHudSideStage.Collapsed)
                && !ContractHudSideSection.CompletedEdge(ContractHudSideStage.Recovered, ContractHudSideStage.Recovered)
                && !ContractHudSideSection.CompletedEdge(ContractHudSideStage.Shown, ContractHudSideStage.Hidden)
                && !ContractHudSideSection.CompletedEdge(ContractHudSideStage.Hidden, ContractHudSideStage.Shown),
            "#1614 only a drawn section turning Recovered is a completion; a first sighting, a repeat, a removal or a reveal is not");

        // A live OPTIONAL run: hidden seed, the crew's reveal, progress, the claim step, the claim.
        var live = new WesleySlot();
        live.Publish(Radios(0, revealed: false), 1f);
        live.Publish(Radios(0), 2f);
        // The row types in on the watching card.
        live.RevealPlayed();
        live.Publish(Radios(1), 3f);
        live.Publish(Radios(3, completed: true), 4f);
        check(live.RevealCues.Count == 1 && live.RevealCues[0] == ContractHudAudioKind.OptionalReveal
                && live.Completions == 0 && live.Section.Stage == ContractHudSideStage.Shown,
            "#1614 a live OPTIONAL run reveals once with the new-objective cue; progress and the claim step are no completion");
        live.Publish(Radios(3, completed: true, claimed: true), 5f);
        check(live.Completions == 1 && live.Section.Stage == ContractHudSideStage.Recovered,
            "#1614 the claim that turns the drawn section Recovered is exactly one completion");

        live.Republish(Radios(3, completed: true, claimed: true), 6f);
        live.Section.Tick(5f + ContractHudSideSection.RecoveredHoldSeconds);
        bool fading = live.Section.Stage == ContractHudSideStage.Fading;
        live.Republish(Radios(3, completed: true, claimed: true), 8.1f);
        live.Section.Tick(5f + ContractHudSideSection.RecoveredHoldSeconds + ContractHudSideSection.FadeSeconds);
        bool collapsed = live.Section.Stage == ContractHudSideStage.Collapsed;
        live.Republish(Radios(3, completed: true, claimed: true), 9f);
        live.Publish(SideObjectiveSnapshot.None, 10f);
        check(fading && collapsed && live.Section.Stage == ContractHudSideStage.Hidden
                && live.Completions == 1 && live.RevealCues.Count == 1,
            "#1614 repeated Recovered readings, the hold's fade and collapse and the hidden reading after them cue nothing");

        var removed = new WesleySlot();
        removed.Publish(Radios(0, revealed: false), 1f);
        removed.Publish(Radios(1), 2f);
        removed.Publish(SideObjectiveSnapshot.None, 3f);
        check(removed.RevealCues.Count == 1 && removed.Completions == 0 && removed.Section.Stage == ContractHudSideStage.Hidden,
            "#1614 a drawn section removed by a round reset plays no completion");

        // Hydration and late join: the first reading this peer takes is not a live transition.
        var lateRecovered = new WesleySlot();
        lateRecovered.Publish(Radios(3, completed: true, claimed: true), 1f);
        check(lateRecovered.RevealCues.Count == 0 && lateRecovered.Completions == 0
                && lateRecovered.Section.Stage == ContractHudSideStage.Collapsed,
            "#1614 a first reading already recovered goes Hidden to Collapsed and plays neither cue");
        var hydrated = new WesleySlot();
        hydrated.Publish(Radios(1), 1f);
        hydrated.Publish(Radios(2), 2f);
        hydrated.Publish(Radios(3, completed: true), 3f);
        check(hydrated.RevealCues.Count == 0 && hydrated.Completions == 0 && hydrated.Section.Stage == ContractHudSideStage.Shown,
            "#1614 a first reading already in progress shows without a reveal cue (the host reveal was never armed)");
        hydrated.Publish(Radios(3, completed: true, claimed: true), 4f);
        check(hydrated.RevealCues.Count == 0 && hydrated.Completions == 1,
            "#1614 a hydrated section's later live claim is its one completion");

        // A card hide re-reads every section as a first sighting.
        var reopened = new WesleySlot();
        reopened.Publish(Radios(0, revealed: false), 1f);
        reopened.Publish(Radios(1), 2f);
        reopened.HideCard();
        reopened.Publish(Radios(1), 3f);
        check(reopened.RevealCues.Count == 1 && reopened.Completions == 0 && reopened.Section.Stage == ContractHudSideStage.Shown,
            "#1614 a card hide and reopen redraws a section in progress without a second reveal cue");
        reopened.Publish(Radios(3, completed: true, claimed: true), 4f);
        reopened.HideCard();
        reopened.Publish(Radios(3, completed: true, claimed: true), 5f);
        check(reopened.Completions == 1 && reopened.Section.Stage == ContractHudSideStage.Collapsed,
            "#1614 a card hide during the recovered hold does not replay the completion");

        // The ship-power FAULT, read locally every poll.
        var power = new ShipPowerSlot();
        power.Poll(visible: false, done: 0, now: 1f);
        power.Poll(visible: true, done: 0, now: 2f);
        power.RevealPlayed();
        power.Poll(visible: true, done: 0, now: 2.1f);
        power.Poll(visible: true, done: 1, now: 3f);
        check(power.RevealCues.Count == 1 && power.RevealCues[0] == ContractHudAudioKind.FaultReveal && power.Completions == 0,
            "#1614 a fault that appears after a hidden seed reveals exactly once, with the FAULT warning cue");
        power.Poll(visible: true, done: 2, now: 4f);
        power.Poll(visible: true, done: 2, now: 4.1f);
        check(power.Completions == 1 && power.RevealCues.Count == 1 && power.Section.Stage == ContractHudSideStage.Recovered,
            "#1614 power restored on a drawn fault is exactly one completion, and its repeated polls add none");
        var seeded = new ShipPowerSlot();
        seeded.Poll(visible: true, done: 0, now: 1f);
        var restoredFirst = new ShipPowerSlot();
        restoredFirst.Poll(visible: true, done: 2, now: 1f);
        check(seeded.RevealCues.Count == 0 && seeded.Section.Stage == ContractHudSideStage.Shown
                && restoredFirst.RevealCues.Count == 0 && restoredFirst.Completions == 0
                && restoredFirst.Section.Stage == ContractHudSideStage.Collapsed,
            "#1614 a fault already up, or already restored, at a peer's first poll plays no cue");

        // A completion before the row was announced (its reveal still pending or typing).
        check(ContractHudSideSection.AnnouncedCompletion(ContractHudSideStage.Shown, ContractHudSideStage.Recovered, revealUnderway: false)
                && !ContractHudSideSection.AnnouncedCompletion(ContractHudSideStage.Shown, ContractHudSideStage.Recovered, revealUnderway: true)
                && !ContractHudSideSection.AnnouncedCompletion(ContractHudSideStage.Hidden, ContractHudSideStage.Collapsed, revealUnderway: false),
            "#1614 a completion is announced only on a drawn row whose reveal has played");
        var quickFix = new ShipPowerSlot();
        quickFix.Poll(visible: false, done: 0, now: 1f);
        quickFix.Poll(visible: true, done: 0, now: 2f);
        quickFix.Poll(visible: true, done: 2, now: 2.05f);
        quickFix.Poll(visible: true, done: 2, now: 2.15f);
        check(quickFix.Completions == 0 && quickFix.Section.Stage == ContractHudSideStage.Recovered,
            "#1614 power restored while the fault's reveal is still pending or typing plays no confirm, strike or pin completion");
        var quickClaim = new WesleySlot();
        quickClaim.Publish(Radios(0, revealed: false), 1f);
        quickClaim.Publish(Radios(0), 2f);
        quickClaim.Publish(Radios(3, completed: true, claimed: true), 2.1f);
        check(quickClaim.Completions == 0 && quickClaim.Section.Stage == ContractHudSideStage.Recovered,
            "#1614 an OPTIONAL claimed before its reveal finished typing is not announced as a completion");

        // A join's catch-up readings are hydration: the manager outlives lobbies, the menu reads no fault
        // (arming the rule), and ShipSystems reads "not broken" until the host's power snapshot lands.
        var joined = new ShipPowerSlot();
        joined.Poll(visible: false, done: 0, now: 1f);
        joined.NewSession(2f, SessionSeedSeconds);
        joined.Poll(visible: false, done: 0, now: 2f);
        joined.Poll(visible: true, done: 0, now: 2.3f);
        check(joined.RevealCues.Count == 0 && joined.Section.Stage == ContractHudSideStage.Shown,
            "#1614 a fault read inside a join's seed window shows without a reveal");
        joined.Poll(visible: true, done: 0, now: 2f + SessionSeedSeconds + 1f);
        joined.Poll(visible: true, done: 1, now: 2f + SessionSeedSeconds + 2f);
        check(joined.RevealCues.Count == 0,
            "#1614 a fault that arrived inside the seed window stays silent after the window ends");
        var later = new ShipPowerSlot();
        later.Poll(visible: false, done: 0, now: 1f);
        later.NewSession(2f, SessionSeedSeconds);
        later.Poll(visible: false, done: 0, now: 5f);
        later.Poll(visible: false, done: 0, now: 2f + SessionSeedSeconds);
        later.Poll(visible: true, done: 0, now: 2f + SessionSeedSeconds + 5f);
        later.Poll(visible: true, done: 1, now: 2f + SessionSeedSeconds + 6f);
        check(later.RevealCues.Count == 1 && later.RevealCues[0] == ContractHudAudioKind.FaultReveal,
            "#1614 a fault that starts after the seed window reveals exactly once");
        var relobby = new ShipPowerSlot();
        relobby.Poll(visible: false, done: 0, now: 1f);
        relobby.NewSession(2f, SessionSeedSeconds);
        relobby.Poll(visible: false, done: 0, now: 30f);
        relobby.NewSession(40f, SessionSeedSeconds);
        relobby.Poll(visible: false, done: 0, now: 40f);
        relobby.Poll(visible: true, done: 0, now: 41f);
        check(relobby.RevealCues.Count == 0 && relobby.Section.Stage == ContractHudSideStage.Shown,
            "#1614 a new lobby mid-session reopens the seed window, so its catch-up fault is silent too");
        var firstAfterWindow = new ShipPowerSlot();
        firstAfterWindow.NewSession(0f, SessionSeedSeconds);
        firstAfterWindow.Poll(visible: true, done: 0, now: 50f);
        check(firstAfterWindow.RevealCues.Count == 0 && firstAfterWindow.Section.Stage == ContractHudSideStage.Shown,
            "#1614 a peer's first-ever reading, after the window too, is still a silent seed");
    }
}
