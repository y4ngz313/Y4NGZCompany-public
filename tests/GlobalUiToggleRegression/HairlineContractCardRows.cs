using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules.Hud;
using Y4NGZUI.Themes.Hairline;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 S10: Hairline's contract card off-engine. Runs the production <see cref="HairlineContractCardReader"/>
    /// (source replay, refresh, dispose order), <see cref="HairlineBeltDockRegistry{TNode}"/> and
    /// <see cref="HairlineBeltPlacement{TNode}"/> (linked) against a recording stand-in for Core's ContractCard
    /// prefab attachment, a fake card hierarchy and a belt that delegates to the real placement as
    /// <c>HairlineEscalationBeltAttachment</c> does. The hot-switch row drives Core's real <see cref="HudSurfaceSlot"/>.
    /// The section-claim row holds Hairline's claim set against Contracted's card as Contracted builds and fades it,
    /// through the real <see cref="RefCountedSuppressionRegistry{TTarget}"/> Core's stock claim sits on.
    /// </summary>
    internal static class HairlineContractCardRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                ReplayMapsTheSourceOntoThePrefabRows(assert);
                ReaderFollowsItsSourceAndRefusesDirectWrites(assert);
                DisposeSendsTheBeltHomeBeforeTheCardGoes(assert);
                BeltBoundFirstDocksWhenTheDockArrives(assert);
                DockIsOfferedOnce(assert);
                RebindRedocksTheBelt(assert);
                HotSwitchReplaysOnceFromTheRetainedSource(assert);
                HideCueIsNotForwardedToThePrefab(assert);
                StockCardStaysDarkUnderContractedsSectionFade(assert);
                CardRowsPaintTheirRestLooks(assert);
                CompletedRowBeatsOrangeThenDims(assert);
                RowsThatCannotBeatPaintRestAtOnce(assert);
                ThemeSwitchMidBeatLeavesTheNewCardAtRest(assert);
                ARepeatedReplayWritesNothing(assert);
                ReaderHandsTheStateAndTheCuesToThePaint(assert);
                PaintAllocatesNothingPerFrame(assert);
            }
            finally
            {
                Reset();
                // Later rows publish Hairline: restore the suite's stub package.
                TestThemePackages.InstallCustomThemes();
            }
        }

        // ---------------------------------------------------------------- S10-CR1

        private static void ReplayMapsTheSourceOntoThePrefabRows(Action<bool, string> assert)
        {
            var view = new RecordingCard(null, null);
            var state = new HudContractCardState { Title = "WHISTLEBLOWER", HasSide = true, Fault = "BATTERY FAILURE: Swap it" };
            state.Objectives.Add(new HudCheckRow("Find the witness", HudCheckState.Done));
            state.Objectives.Add(new HudCheckRow("Escort the witness", HudCheckState.Failed));
            state.Side = new HudCheckRow("Photograph the statue 1/2", HudCheckState.Open);

            HairlineContractCardReader.Replay(view, state, null);
            bool rows = view.Title == "WHISTLEBLOWER" && view.Icon == null
                && Is(view.Objectives[0], "Find the witness", HudCheckState.Done, true)
                && Is(view.Objectives[1], "Escort the witness", HudCheckState.Failed, true)
                && Is(view.Objectives[2], null, HudCheckState.Open, false) && Is(view.Objectives[3], null, HudCheckState.Open, false);
            bool sections = Is(view.Side, "Photograph the statue 1/2", HudCheckState.Open, true)
                && view.Fault == "BATTERY FAILURE: Swap it" && view.FaultActive && !view.ResultActive;
            assert(rows && sections,
                $"S10-CR1: replay must write the title, each row's text and Open/Done/Failed mark, leave the rows past the count inactive and show the OPTIONAL and battery rows (rows {rows}, sections {sections}).");

            state.Objectives.Clear();
            for (int i = 0; i < 6; i++)
                state.Objectives.Add(new HudCheckRow("Row " + i, HudCheckState.Open));
            state.Side = new HudCheckRow("stale", HudCheckState.Done);
            state.HasSide = false;
            state.Fault = string.Empty;
            view.ObjectiveWrites = 0;
            HairlineContractCardReader.Replay(view, state, null);
            assert(view.ObjectiveWrites == 4 && view.OutOfRange == 0 && Is(view.Objectives[3], "Row 3", HudCheckState.Open, true)
                    && Is(view.Side, null, HudCheckState.Open, false) && !view.FaultActive,
                $"S10-CR1: replay must write the prefab's four rows only, drop a side row that no longer exists (whatever it held) and hide an empty battery row (writes {view.ObjectiveWrites}, past four {view.OutOfRange}, side '{view.Side.Text}').");

            state.Objectives.Clear();
            state.Result = "CONTRACT COMPLETE +120";
            HairlineContractCardReader.Replay(view, state, null);
            bool result = view.Result == "CONTRACT COMPLETE +120" && view.ResultActive && !view.Objectives[0].Active;
            HairlineContractCardReader.Replay(view, null, null);
            bool empty = view.Title == null && !view.Objectives[0].Active && !view.Side.Active && !view.FaultActive && !view.ResultActive;
            assert(result && empty,
                $"S10-CR1: a result card must show the result row with every checklist row off, and no state the empty card (result {result}, empty {empty}).");
        }

        // ---------------------------------------------------------------- S10-CR2

        private static void ReaderFollowsItsSourceAndRefusesDirectWrites(Action<bool, string> assert)
        {
            var fixture = new Fixture();
            RecordingCard inner = fixture.NewInstance();
            var reader = new HairlineContractCardReader(inner, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find);
            var source = new CardSource();
            source.Current.Title = "BLACKOUT AUDIT";
            source.Current.IconName = Catalog.Known;

            reader.BindSource(source);
            reader.BindSource(source);
            int bound = inner.Replays;
            source.Raise();
            assert(bound == 2 && inner.Replays == 3 && source.Subscribers == 1 && inner.Title == "BLACKOUT AUDIT",
                $"S10-CR2: every bind replays once, a rebind of the same source keeps one subscription, and Changed replays once (binds {bound}, after Changed {inner.Replays}, subscribers {source.Subscribers}).");
            assert(ReferenceEquals(inner.Icon, fixture.Sprites.Icon) && fixture.Sprites.Lookups == 1,
                $"S10-CR2: the contract's icon name must resolve from Hairline's catalog once, however often the same name replays (lookups {fixture.Sprites.Lookups}).");

            // A name the catalog lacks draws no icon and is not looked up again; the state's own sprite wins over its name.
            source.Current.IconName = "contract-unknown";
            source.Raise();
            source.Raise();
            bool missRemembered = inner.Icon == null && fixture.Sprites.Lookups == 2;
            var own = new Sprite();
            source.Current.Icon = own;
            source.Raise();
            bool ownWins = ReferenceEquals(inner.Icon, own);
            source.Current.Icon = null;
            source.Current.IconName = Catalog.Known;
            source.Raise();
            bool renamed = ReferenceEquals(inner.Icon, fixture.Sprites.Icon) && fixture.Sprites.Lookups == 3;
            assert(missRemembered && ownWins && renamed,
                $"S10-CR2: a name the catalog lacks must be remembered as a miss, the state's own icon must win, and a changed name must be looked up again (miss {missRemembered}, own {ownWins}, renamed {renamed}, lookups {fixture.Sprites.Lookups}).");

            // The dock shows exactly while Contracted's belt has text.
            bool restHidden = !inner.BeltShown && inner.BeltWrites > 0;
            source.Current.BeltText = "STORM INBOUND";
            source.Raise();
            bool shown = inner.BeltShown;
            source.Current.BeltText = string.Empty;
            source.Raise();
            assert(restHidden && shown && !inner.BeltShown,
                $"S10-CR2: the belt dock must be hidden while the belt has no text, shown while it has some and hidden again when it clears (rest {restHidden}, shown {shown}, cleared {!inner.BeltShown}).");

            int replays = inner.Replays;
            source.Current.BeltText = "STORM INBOUND";
            source.Raise();
            reader.BindSource(new OtherSource());
            source.Raise();
            assert(source.Subscribers == 0 && inner.Replays == replays + 2 && inner.Title == null && inner.Icon == null
                    && !inner.BeltShown,
                $"S10-CR2: a source that is not a card source must read as none: the old one is dropped and the empty card, belt dock hidden, replayed (subscribers {source.Subscribers}, replays {inner.Replays - replays}, title '{inner.Title}').");

            reader.BindSource(source);
            var view = (IHudContractCardView)reader;
            bool refused = Throws(() => view.SetTitle("x", null)) && Throws(() => view.SetObjective(0, "x", HudCheckState.Done, true))
                && Throws(() => view.SetSide("x", HudCheckState.Done, true)) && Throws(() => view.SetSideVisibleCharacters(0))
                && Throws(() => view.SetFault("x", true)) && Throws(() => view.SetResult("x", true)) && Throws(() => view.SetBeltShown(false));
            assert(refused && inner.Title == "BLACKOUT AUDIT" && inner.BeltShown && view.PreferredHeight == inner.Height
                    && ReferenceEquals(view.BeltDock, inner.Dock),
                "S10-CR2: the reader's data setters, the belt dock's included, must refuse a direct write (the source drives them), while the height and the dock come from the prefab.");

            replays = inner.Replays;
            reader.Dispose();
            source.Raise();
            assert(source.Subscribers == 0 && inner.Replays == replays && view.PreferredHeight == 0f && view.BeltDock == null
                    && reader.Play(HudMotionCue.Intro) == 0f,
                $"S10-CR2: a disposed reader must unsubscribe, replay nothing more and report no height, dock or motion (subscribers {source.Subscribers}, replays after dispose {inner.Replays - replays}).");
        }

        // ---------------------------------------------------------------- S10-CR3

        private static void DisposeSendsTheBeltHomeBeforeTheCardGoes(Action<bool, string> assert)
        {
            var fixture = new Fixture();
            RecordingCard inner = fixture.NewInstance();
            var reader = new HairlineContractCardReader(inner, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find);
            fixture.Docks.Join(fixture.BeltAttachment);
            assert(ReferenceEquals(fixture.Belt.parent, inner.Dock) && fixture.Tree.ChildCountOf(inner.Dock) == 1,
                $"S10-CR3: a belt that binds after the card must dock into the prefab's BeltDock at once (belt under {fixture.Belt.parent.name}).");

            fixture.Tree.Journal.Clear();
            reader.Dispose();
            string journal = string.Join(" > ", fixture.Tree.Journal);
            const string expected = "anchors in BeltDock > parent ContractCard > index 1 > lift released > card disposed (dock holds 0)";
            assert(journal == expected,
                $"S10-CR3: dispose must hand the belt's anchors back, re-parent it at its original sibling index and release the alpha before the prefab attachment disposes (expected '{expected}', got '{journal}').");
            assert(fixture.Tree.Names(fixture.Card) == "TitleText, AlertBelt, ObjectiveText, ContractCard(Clone)"
                    && inner.Disposals == 1 && fixture.Lift.Releases == 1,
                $"S10-CR3: the belt must be back between its stock siblings (card children: {fixture.Tree.Names(fixture.Card)}).");

            reader.Dispose();
            assert(inner.Disposals == 1 && fixture.Lift.Releases == 1 && fixture.Tree.Journal.Count == 5,
                "S10-CR3: a second dispose must do nothing.");
        }

        // ---------------------------------------------------------------- S10-CR4

        private static void BeltBoundFirstDocksWhenTheDockArrives(Action<bool, string> assert)
        {
            var fixture = new Fixture();
            var otherCard = fixture.Tree.Add(new Transform(), null, "OtherCard");
            var stray = new TestBelt(fixture.Tree, fixture.Tree.Add(new RectTransform(), otherCard, "AlertBelt"), otherCard);
            var loose = new TestBelt(fixture.Tree, fixture.Tree.Add(new RectTransform(), null, "AlertBelt"), null);
            fixture.Docks.Join(fixture.BeltAttachment);
            fixture.Docks.Join(stray);
            fixture.Docks.Join(loose);
            bool waited = ReferenceEquals(fixture.Belt.parent, fixture.Card) && fixture.Tree.Journal.Count == 0;

            RecordingCard inner = fixture.NewInstance();
            fixture.Tree.Journal.Clear();
            new HairlineContractCardReader(inner, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find);
            assert(waited && ReferenceEquals(fixture.Belt.parent, inner.Dock) && fixture.BeltAttachment.Moves == 1
                    && stray.Moves == 0 && loose.Moves == 0 && string.Join(" > ", fixture.Tree.Journal) == "parent BeltDock",
                $"S10-CR4: a belt bound before its card's dock exists must stay put, then dock once when the dock arrives; belts of another card or of none must not (waited {waited}, moves {fixture.BeltAttachment.Moves}/{stray.Moves}/{loose.Moves}).");
        }

        // ---------------------------------------------------------------- S10-CR5

        private static void DockIsOfferedOnce(Action<bool, string> assert)
        {
            var fixture = new Fixture();
            RecordingCard inner = fixture.NewInstance();
            var reader = new HairlineContractCardReader(inner, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find);
            fixture.Docks.Join(fixture.BeltAttachment);
            fixture.Tree.Journal.Clear();

            reader.Refresh();
            reader.Refresh();
            fixture.Docks.Join(fixture.BeltAttachment);
            assert(fixture.Tree.Journal.Count == 0 && fixture.BeltAttachment.Moves == 1 && inner.Refreshes == 2
                    && fixture.Lift.Reapplies == 2 && ReferenceEquals(fixture.Docks.DockFor(fixture.Card), inner.Dock),
                $"S10-CR5: a refresh must re-assert the prefab and the alpha but re-offer the same dock without moving the belt, and a second join must not dock twice (journal '{string.Join(" > ", fixture.Tree.Journal)}', moves {fixture.BeltAttachment.Moves}).");

            reader.Dispose();
            fixture.Docks.Withdraw(fixture.Card);
            int anchors = fixture.Tree.Journal.FindAll(line => line.StartsWith("anchors", StringComparison.Ordinal)).Count;
            int home = fixture.Tree.Journal.FindAll(line => line == "parent ContractCard").Count;
            assert(anchors == 1 && home == 1 && fixture.Docks.DockFor(fixture.Card) == null,
                $"S10-CR5: one dock means one undock: a later withdraw finds nothing (anchors {anchors}, re-parents {home}).");
        }

        // ---------------------------------------------------------------- S10-CR6

        private static void RebindRedocksTheBelt(Action<bool, string> assert)
        {
            var fixture = new Fixture();
            RecordingCard first = fixture.NewInstance();
            var reader = new HairlineContractCardReader(first, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find);
            fixture.Docks.Join(fixture.BeltAttachment);
            reader.Dispose();
            bool home = ReferenceEquals(fixture.Belt.parent, fixture.Card);

            RecordingCard second = fixture.NewInstance();
            new HairlineContractCardReader(second, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find);
            bool redocked = ReferenceEquals(fixture.Belt.parent, second.Dock) && fixture.BeltAttachment.Moves == 2;
            assert(home && redocked,
                $"S10-CR6: a rebind must dock the belt into the new prefab's dock after the old one sent it home (home {home}, redocked {redocked}).");

            // A different dock offered for the same card: the belt goes home first, then into the new dock.
            var replacement = fixture.Tree.Add(new RectTransform(), fixture.Card, "ReplacementDock");
            fixture.Tree.Journal.Clear();
            fixture.Docks.Offer(fixture.Card, replacement);
            string journal = string.Join(" > ", fixture.Tree.Journal);
            const string expected = "anchors in BeltDock > parent ContractCard > index 1 > parent ReplacementDock";
            assert(journal == expected && ReferenceEquals(fixture.Docks.DockFor(fixture.Card), replacement),
                $"S10-CR6: a replacing dock must undock the belt from the old dock before docking it again (expected '{expected}', got '{journal}').");
        }

        // ---------------------------------------------------------------- S10-CR7

        private static void HotSwitchReplaysOnceFromTheRetainedSource(Action<bool, string> assert)
        {
            Reset();
            var fixture = new Fixture();
            var renderer = new ReaderRenderer(fixture);
            HudThemePackages.Register(new CardPackage(renderer));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var source = new CardSource();
            source.Current.Title = "WHISTLEBLOWER";
            source.Current.Objectives.Add(new HudCheckRow("Find the witness", HudCheckState.Open));
            var slot = new HudSurfaceSlot(HudSurface.ContractCard);
            slot.SetSource(source);
            slot.Bind(fixture.Card);
            fixture.Docks.Join(fixture.BeltAttachment);
            RecordingCard first = renderer.Cards.Count == 1 ? renderer.Cards[0] : null;
            assert(first != null && first.Replays == 1 && first.Title == "WHISTLEBLOWER"
                    && ReferenceEquals(fixture.Belt.parent, first.Dock),
                $"S10-CR7: setup: Hairline must attach the reader, replay the retained source once and dock the belt (attached {renderer.Cards.Count}).");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            slot.Sync();
            source.Current.Title = "WHISTLEBLOWER (VOIDED)";
            source.Current.Objectives[0] = new HudCheckRow("Find the witness", HudCheckState.Failed);
            source.Raise();
            bool vanilla = slot.Attachment == null && first.Disposals == 1 && first.Replays == 1 && source.Subscribers == 0
                && ReferenceEquals(fixture.Belt.parent, fixture.Card) && fixture.Tree.SiblingIndexOf(fixture.Belt) == 1;

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            slot.Sync();
            RecordingCard second = renderer.Cards.Count == 2 ? renderer.Cards[1] : null;
            bool back = second != null && second.Replays == 1 && second.Title == "WHISTLEBLOWER (VOIDED)"
                && second.Objectives[0].State == HudCheckState.Failed && ReferenceEquals(fixture.Belt.parent, second.Dock);
            source.Raise();
            bool follows = second != null && second.Replays == 2 && first.Replays == 1 && source.Subscribers == 1;
            assert(vanilla && back && follows,
                $"S10-CR7: Hairline -> Vanilla -> Hairline must hand the belt home under Vanilla, then replay the slot's retained source exactly once into the new prefab (with what changed meanwhile) and re-dock the belt; only the new reader follows Changed (vanilla {vanilla}, back {back}, follows {follows}).");
            slot.Unbind();
        }

        // ---------------------------------------------------------------- S10-CR8

        private static void HideCueIsNotForwardedToThePrefab(Action<bool, string> assert)
        {
            var fixture = new Fixture();
            RecordingCard inner = fixture.NewInstance();
            var reader = new HairlineContractCardReader(inner, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find);
            var source = new CardSource();
            reader.BindSource(source);

            float hide = reader.Play(HudMotionCue.Hide);
            float intro = reader.Play(HudMotionCue.Intro);
            assert(hide == 0f && intro == 1f && inner.Cues.Count == 1 && inner.Cues[0] == HudMotionCue.Intro,
                $"S10-CR8: Contracted's Hide cue means 'reset to rest' (its own group does the fade), so the reader must not forward it to the prefab's Hide clip while Intro still plays (hide {hide}, intro {intro}, forwarded {inner.Cues.Count}).");

            // ResetPresentation's Hide, then ShowResult publishing the result row with no Intro.
            reader.Play(HudMotionCue.Hide);
            source.Current.Result = "CONTRACT COMPLETE +120";
            source.Raise();
            assert(inner.Result == "CONTRACT COMPLETE +120" && inner.ResultActive && !inner.Cues.Contains(HudMotionCue.Hide),
                $"S10-CR8: a Hide followed by a result publish must leave the result row active with no Hide played on the prefab (result '{inner.Result}', active {inner.ResultActive}).");
        }

        // ---------------------------------------------------------------- S10-CR10

        private static void CardRowsPaintTheirRestLooks(Action<bool, string> assert)
        {
            var canvas = new RecordingCanvas();
            var paint = new HairlineContractPaint(canvas, () => 0f);
            Color ink = HairlineStyle.Ink;
            Color fault = new Color32(208, 38, 27, 255);

            paint.Paint(StateOf(new[] { HudCheckState.Open, HudCheckState.Done, HudCheckState.Failed }, HudCheckState.Done), true);
            assert(canvas.Is(0, ink, 1f) && canvas.Is(1, ink, .55f) && canvas.Is(2, fault, 1f)
                    && canvas.Is(3, ink, 1f) && canvas.Is(4, ink, .55f),
                $"S10-CR10: at rest an Open row is Ink at alpha 1, a Done row (the side row too) Ink at 0.55 (never 1) and a Failed row the fault red at alpha 1, a row past the count the Open look (row 1 alpha {canvas.Alphas[1]}).");
            assert(canvas.IsHeader(fault, ink),
                "S10-CR10: a contract with a Failed objective must draw its title tag in the fault red, with Ink title and icon on it.");

            paint.Paint(StateOf(new[] { HudCheckState.Open, HudCheckState.Done }, HudCheckState.Failed), true);
            assert(canvas.IsHeader(ink, Color.black) && canvas.Is(4, fault, 1f),
                "S10-CR10: a contract with no Failed objective must draw an Ink tag with black title and icon on it, whatever the side row holds.");

            paint.Paint(null, true);
            assert(canvas.Is(0, ink, 1f) && canvas.Is(4, ink, 1f) && canvas.IsHeader(ink, Color.black),
                "S10-CR10: the empty card must paint every row Open and the plain tag.");
        }

        // ---------------------------------------------------------------- S10-CR11

        private static void CompletedRowBeatsOrangeThenDims(Action<bool, string> assert)
        {
            var canvas = new RecordingCanvas();
            float now = 0f;
            var paint = new HairlineContractPaint(canvas, () => now);
            Color accent = HairlineStyle.Accent;
            Color ink = HairlineStyle.Ink;
            paint.Paint(StateOf(new[] { HudCheckState.Open, HudCheckState.Open }, null), true);
            bool idle = !canvas.Listening && canvas.Subscribes == 0;

            paint.Paint(StateOf(new[] { HudCheckState.Done, HudCheckState.Open }, null), false);
            bool started = canvas.Listening && canvas.Is(0, accent, 1f) && canvas.Is(1, ink, 1f);

            now = .15f;
            canvas.Render();
            int writes = canvas.RowWrites;
            bool held = canvas.Is(0, accent, 1f);
            now = .299f;
            canvas.Render();
            held &= canvas.Is(0, accent, 1f) && canvas.RowWrites == writes;
            now = .3f;
            canvas.Render();
            held &= canvas.Is(0, accent, 1f);
            assert(idle && started && held && canvas.Listening,
                $"S10-CR11: a row that completes while shown must turn Accent orange at alpha 1 at once and hold it, writing nothing, until 0.3 s (idle {idle}, started {started}, held {held}).");

            now = .45f;
            canvas.Render();
            Color half = Color.Lerp(accent, ink, .5f);
            bool dimming = canvas.Is(0, half, (1f + .55f) / 2f) && canvas.Listening;
            now = .6f;
            canvas.Render();
            bool rest = canvas.Is(0, ink, .55f) && !canvas.Listening && canvas.Subscribes == 1 && canvas.Unsubscribes == 1;
            now = 1f;
            canvas.Render();
            assert(dimming && rest && canvas.Is(0, ink, .55f) && canvas.Is(1, ink, 1f),
                $"S10-CR11: from 0.3 s the row must dim over 0.3 s (halfway: the Accent-Ink midpoint at alpha 0.775), reach Ink at 0.55 at 0.6 s, release the render callback and stay (dimming {dimming}, rest {rest}).");
        }

        // ---------------------------------------------------------------- S10-CR12

        private static void RowsThatCannotBeatPaintRestAtOnce(Action<bool, string> assert)
        {
            var canvas = new RecordingCanvas();
            float now = 0f;
            var paint = new HairlineContractPaint(canvas, () => now);
            Color ink = HairlineStyle.Ink;
            Color fault = new Color32(208, 38, 27, 255);
            HudContractCardState done = StateOf(new[] { HudCheckState.Done }, null);

            paint.Paint(done, false);
            assert(canvas.Is(0, ink, .55f) && !canvas.Listening && canvas.Subscribes == 0,
                "S10-CR12: a Done row on a card's first replay (a late join, a hot switch) must paint dim with no beat.");

            paint.Paint(StateOf(new[] { HudCheckState.Open }, null), false);
            paint.Paint(done, true);
            assert(canvas.Is(0, ink, .55f) && !canvas.Listening,
                "S10-CR12: a rebind (the rest replay) must paint a row that turned Done dim, with no beat.");

            paint.Paint(StateOf(new[] { HudCheckState.Open }, null), false);
            paint.Paint(done, false);
            now = .1f;
            paint.Paint(StateOf(new[] { HudCheckState.Failed }, null), false);
            bool failed = canvas.Is(0, fault, 1f) && !canvas.Listening;

            paint.Paint(StateOf(new[] { HudCheckState.Open }, null), false);
            paint.Paint(done, false);
            paint.Paint(StateOf(new HudCheckState[0], null), false);
            bool gone = canvas.Is(0, ink, 1f) && !canvas.Listening;
            assert(failed && gone,
                $"S10-CR12: a state change or a row leaving the card mid-beat must paint its rest look at once and release the callback (failed {failed}, gone {gone}).");

            paint.Paint(StateOf(new[] { HudCheckState.Open }, null), false);
            paint.Paint(done, false);
            paint.Hide();
            bool hidden = canvas.Is(0, ink, .55f) && !canvas.Listening;
            paint.Paint(done, false);
            assert(hidden && canvas.Is(0, ink, .55f) && !canvas.Listening,
                "S10-CR12: Hide mid-beat must end the beat at the Done rest look, and the replay after it hydrate dim rather than beat again.");

            paint.Paint(StateOf(new[] { HudCheckState.Open }, null), false);
            paint.Paint(done, false);
            paint.Dispose();
            paint.Paint(StateOf(new[] { HudCheckState.Failed }, null), false);
            assert(!canvas.Listening && canvas.Subscribes == canvas.Unsubscribes && canvas.Is(0, ink, .55f),
                "S10-CR12: Dispose mid-beat must leave the card at the Done rest look, release the render callback (subscribes equal unsubscribes), and a disposed paint writes nothing after.");
        }

        // ---------------------------------------------------------------- S10-CR13

        private static void ThemeSwitchMidBeatLeavesTheNewCardAtRest(Action<bool, string> assert)
        {
            Reset();
            var fixture = new Fixture();
            var renderer = new ReaderRenderer(fixture);
            HudThemePackages.Register(new CardPackage(renderer));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var source = new CardSource();
            source.Current.Objectives.Add(new HudCheckRow("Find the witness", HudCheckState.Open));
            var slot = new HudSurfaceSlot(HudSurface.ContractCard);
            slot.SetSource(source);
            slot.Bind(fixture.Card);

            source.Current.Objectives[0] = new HudCheckRow("Find the witness", HudCheckState.Done);
            source.Raise();
            RecordingCanvas first = renderer.Canvases[0];
            bool beating = first.Listening && first.Is(0, HairlineStyle.Accent, 1f);

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            slot.Sync();
            bool released = !first.Listening && first.Subscribes == first.Unsubscribes && first.Is(0, HairlineStyle.Ink, .55f);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            slot.Sync();
            RecordingCanvas second = renderer.Canvases.Count == 2 ? renderer.Canvases[1] : null;
            renderer.Now = .1f;
            second?.Render();
            assert(beating && released && second != null && second.Is(0, HairlineStyle.Ink, .55f) && !second.Listening
                    && second.Subscribes == 0,
                $"S10-CR13: a theme switch during a beat must release the old card's render callback and give the new card the Done rest look with no beat (beating {beating}, released {released}).");
            slot.Unbind();
        }

        // ---------------------------------------------------------------- S10-CR14

        private static void ARepeatedReplayWritesNothing(Action<bool, string> assert)
        {
            var canvas = new RecordingCanvas();
            var paint = new HairlineContractPaint(canvas, () => 0f);
            HudContractCardState state = StateOf(new[] { HudCheckState.Open, HudCheckState.Done, HudCheckState.Failed }, HudCheckState.Open);
            paint.Paint(state, true);
            int rows = canvas.RowWrites;
            int headers = canvas.HeaderWrites;
            paint.Paint(state, true);
            paint.Paint(state, false);
            assert(canvas.RowWrites == rows && canvas.HeaderWrites == headers && rows == HairlineContractPaint.RowCount && headers == 1,
                $"S10-CR14: a replay of an unchanged state must write nothing: the first paint writes each of the {HairlineContractPaint.RowCount} rows and the header once (rows {canvas.RowWrites}, header {canvas.HeaderWrites}).");
        }

        // ---------------------------------------------------------------- S10-CR16

        // The engine-free model only: HairlineContractCardNodes (Canvas, Graphic, CanvasGroup) needs the engine, so its
        // writes and its willRenderCanvases subscription are not measured here.
        private static void PaintAllocatesNothingPerFrame(Action<bool, string> assert)
        {
            const int Frames = 200;
            var canvas = new RecordingCanvas();
            float now = 0f;
            var paint = new HairlineContractPaint(canvas, () => now);
            HudContractCardState open = StateOf(new[] { HudCheckState.Open, HudCheckState.Open }, HudCheckState.Open);
            HudContractCardState done = StateOf(new[] { HudCheckState.Done, HudCheckState.Open }, HudCheckState.Open);

            // Warm-up: one whole beat and its rest replays, so first-call costs are paid before measuring.
            paint.Paint(open, true);
            paint.Paint(done, false);
            for (int i = 0; i < Frames; i++)
            {
                now += .0035f;
                canvas.Render();
            }
            paint.Paint(done, false);

            // (a) A running beat, ticked until it ends past 0.6 s.
            paint.Paint(open, true);
            now = 0f;
            paint.Paint(open, false);
            paint.Paint(done, false);
            bool beating = canvas.Listening;
            int writes = canvas.RowWrites;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                now += .0035f;
                canvas.Render();
            }
            long ticks = GC.GetAllocatedBytesForCurrentThread() - before;
            bool ran = beating && canvas.RowWrites > writes && !canvas.Listening && now > .6f;

            // (b) The same state replayed at rest.
            writes = canvas.RowWrites;
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
                paint.Paint(done, false);
            long replays = GC.GetAllocatedBytesForCurrentThread() - before;

            assert(ran && ticks == 0 && replays == 0 && canvas.RowWrites == writes,
                $"S10-CR16: the paint must allocate nothing per frame: {Frames} ticks of a running beat allocated {ticks} bytes and {Frames} replays of an unchanged state at rest {replays} bytes, both required 0 (beat ran {ran}, rest writes {canvas.RowWrites - writes}).");
        }

        // ---------------------------------------------------------------- S10-CR15

        private static void ReaderHandsTheStateAndTheCuesToThePaint(Action<bool, string> assert)
        {
            var fixture = new Fixture();
            RecordingCard inner = fixture.NewInstance();
            var paint = new RecordingPaint();
            var reader = new HairlineContractCardReader(inner, fixture.Card, fixture.Docks, fixture.Lift, fixture.Sprites.Find, paint);
            var source = new CardSource();

            reader.BindSource(source);
            bool bound = paint.Paints.Count == 1 && paint.Paints[0].AtRest && ReferenceEquals(paint.Paints[0].State, source.Current);
            source.Raise();
            bool changed = paint.Paints.Count == 2 && !paint.Paints[1].AtRest && ReferenceEquals(paint.Paints[1].State, source.Current);
            float hide = reader.Play(HudMotionCue.Hide);
            bool hidden = paint.Hides == 1 && hide == 0f && inner.Cues.Count == 0;
            reader.Dispose();
            assert(bound && changed && hidden && paint.Disposals == 1 && inner.Disposals == 1,
                $"S10-CR15: the reader must hand the source's state to the paint as a rest replay on bind and as a live one on Changed, tell it Contracted's Hide cue without forwarding it, and dispose it with the card (bound {bound}, changed {changed}, hidden {hidden}, disposed {paint.Disposals}).");
        }

        private static HudContractCardState StateOf(HudCheckState[] objectives, HudCheckState? side)
        {
            var state = new HudContractCardState { Title = "WHISTLEBLOWER" };
            for (int i = 0; i < objectives.Length; i++)
                state.Objectives.Add(new HudCheckRow("Row " + i, objectives[i]));
            if (side.HasValue)
            {
                state.HasSide = true;
                state.Side = new HudCheckRow("Side", side.Value);
            }
            return state;
        }

        // ---------------------------------------------------------------- S10-CR9

        private static void StockCardStaysDarkUnderContractedsSectionFade(Action<bool, string> assert)
        {
            // Every section shown, its row group mid-fade when the refresh claims it.
            var card = new StockCard(0.5f);
            var claim = new CoreStockClaim();
            claim.Claim(card.Root, HairlineContractLook.StockVisualPaths);
            card.TickSections(1f);
            string lit = card.NotAt(0f);
            assert(lit.Length == 0 && card.Belt.DrawnAlpha() == 1f,
                $"S10-CR9: with every section shown and claimed, Contracted's per-frame fade of each section row's own CanvasGroup (TickSideSection) must leave every stock graphic but the belt drawn at 0 (still drawn: {lit}).");

            claim.Release();
            string off = card.NotAt(1f);
            int added = card.Root.GroupsBelowExcept(card.Rows);
            assert(off.Length == 0 && added == 0 && card.RowsAt(1f),
                $"S10-CR9: Hairline -> Vanilla must hand the stock card back exactly: each section row keeps Contracted's last fade (1), every stock graphic draws at 1 and no added CanvasGroup stays (not at 1: {off}; added groups left {added}).");

            claim.Claim(card.Root, HairlineContractLook.StockVisualPaths);
            card.TickSections(1f);
            lit = card.NotAt(0f);
            assert(lit.Length == 0,
                $"S10-CR9: Vanilla -> Hairline must claim the stock card again and hold it through Contracted's next section tick (still drawn: {lit}).");
            claim.Release();
        }

        // ---------------------------------------------------------------- plumbing

        private static bool Is(RowWrite row, string text, HudCheckState state, bool active) =>
            row.Text == text && row.State == state && row.Active == active;

        private static bool Throws(Action write)
        {
            try
            {
                write();
                return false;
            }
            catch (NotSupportedException)
            {
                return true;
            }
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
        }

        private struct RowWrite
        {
            internal string Text;
            internal HudCheckState State;
            internal bool Active;
        }

        /// <summary>
        /// The consumer's card root (<c>ContractCard</c>: TitleText, AlertBelt, ObjectiveText), the belt on it, the
        /// shared registry, the alpha hand-off (all journalling into the hierarchy's one record) and Hairline's sprites.
        /// </summary>
        private sealed class Fixture
        {
            internal readonly Tree Tree = new Tree();
            internal readonly Transform Card;
            internal readonly Transform Belt;
            internal readonly HairlineBeltDockRegistry<Transform> Docks = new HairlineBeltDockRegistry<Transform>();
            internal readonly TestBelt BeltAttachment;
            internal readonly Lift Lift;
            internal readonly Catalog Sprites = new Catalog();

            internal Fixture()
            {
                Card = Tree.Add(new Transform(), null, "ContractCard");
                Tree.Add(new Transform(), Card, "TitleText");
                Belt = Tree.Add(new RectTransform(), Card, "AlertBelt");
                Tree.Add(new Transform(), Card, "ObjectiveText");
                BeltAttachment = new TestBelt(Tree, Belt, Card);
                Lift = new Lift(Tree.Journal);
            }

            /// <summary>A prefab instance under the card root, holding its BeltDock, and Core's attachment to it.</summary>
            internal RecordingCard NewInstance()
            {
                Transform instance = Tree.Add(new RectTransform(), Card, "ContractCard(Clone)");
                return new RecordingCard(Tree.Add(new RectTransform(), instance, "BeltDock"), Tree);
            }
        }

        /// <summary>Ordered children with Unity's re-parent semantics (SetParent appends), journalling every move.</summary>
        private sealed class Tree : IHairlineDockNodes<Transform>
        {
            private readonly Dictionary<Transform, List<Transform>> _children =
                new Dictionary<Transform, List<Transform>>(ReferenceEqualityComparer.Instance);

            internal readonly List<string> Journal = new List<string>();

            internal T Add<T>(T node, Transform parent, string name) where T : Transform
            {
                node.name = name;
                if ((object)parent != null)
                {
                    node.parent = parent;
                    Children(parent).Add(node);
                }
                return node;
            }

            internal string Names(Transform node) => string.Join(", ", Children(node).ConvertAll(child => child.name));

            public Transform ParentOf(Transform node) => node.parent;

            public int SiblingIndexOf(Transform node) => (object)node.parent == null ? 0 : Children(node.parent).IndexOf(node);

            public int ChildCountOf(Transform node) => Children(node).Count;

            public bool Alive(Transform node) => node != null;

            public void SetParent(Transform node, Transform parent)
            {
                if ((object)node.parent != null)
                    Children(node.parent).Remove(node);
                node.parent = parent;
                Children(parent).Add(node);
                Journal.Add("parent " + parent.name);
            }

            public void SetSiblingIndex(Transform node, int index)
            {
                List<Transform> siblings = Children(node.parent);
                siblings.Remove(node);
                siblings.Insert(index, node);
                Journal.Add("index " + index);
            }

            private List<Transform> Children(Transform node)
            {
                if (!_children.TryGetValue(node, out List<Transform> list))
                {
                    list = new List<Transform>();
                    _children[node] = list;
                }
                return list;
            }
        }

        /// <summary>
        /// A belt as <c>HairlineEscalationBeltAttachment</c> joins the registry: dock and undock go through the real
        /// placement, whose layout hand-back (the attachment's anchors) journals where the belt hangs at that moment.
        /// </summary>
        private sealed class TestBelt : IHairlineBeltDockable<Transform>
        {
            private readonly HairlineBeltPlacement<Transform> _placement;

            internal TestBelt(Tree tree, Transform root, Transform card)
            {
                Card = card;
                _placement = new HairlineBeltPlacement<Transform>(tree, root,
                    () => tree.Journal.Add("anchors in " + root.parent.name));
            }

            internal int Moves;

            public Transform Card { get; }

            public void DockInto(Transform dock)
            {
                if (_placement.MoveInto(dock))
                    Moves++;
            }

            public void Undock() => _placement.Return();
        }

        private sealed class Lift : IHairlineCardLift
        {
            private readonly List<string> _journal;

            internal Lift(List<string> journal)
            {
                _journal = journal;
            }

            internal int Reapplies;
            internal int Releases;

            public void Reapply() => Reapplies++;

            public void Release()
            {
                Releases++;
                _journal.Add("lift released");
            }
        }

        /// <summary>Hairline's sprite catalog as the reader looks a name up: one contract icon, every lookup counted.</summary>
        private sealed class Catalog
        {
            internal const string Known = "contract-blackoutaudit";

            internal readonly Sprite Icon = new Sprite();
            internal int Lookups;

            internal Sprite Find(string name)
            {
                Lookups++;
                return name == Known ? Icon : null;
            }
        }

        /// <summary>Core's ContractCard prefab attachment as the reader sees it: the setters' last writes, its dock and height.</summary>
        private sealed class RecordingCard : HudSurfaceAttachment, IHudContractCardView
        {
            private readonly Tree _tree;

            internal RecordingCard(RectTransform dock, Tree tree)
            {
                Dock = dock;
                _tree = tree;
            }

            internal readonly RectTransform Dock;
            internal readonly RowWrite[] Objectives = new RowWrite[HudPrefabContract.ContractCardPath.ObjectiveCount];
            internal string Title = "unwritten";
            internal Sprite Icon;
            internal RowWrite Side;
            // #1523 W7-2: the side row's visible character count as last written (negative: all).
            internal int SideVisibleCharacters;
            internal string Fault;
            internal bool FaultActive;
            internal string Result;
            internal bool ResultActive;
            internal int Replays;
            internal bool BeltShown;
            internal int BeltWrites;
            // Any laid-out height; the reader forwards whatever the prefab reports.
            internal float Height = 96f;
            internal int ObjectiveWrites;
            internal int OutOfRange;
            internal int Refreshes;
            internal int Disposals;

            public void SetTitle(string text, Sprite icon)
            {
                Replays++;
                Title = text;
                Icon = icon;
            }

            public void SetObjective(int index, string text, HudCheckState state, bool active)
            {
                ObjectiveWrites++;
                if ((uint)index >= Objectives.Length)
                {
                    OutOfRange++;
                    return;
                }
                Objectives[index] = new RowWrite { Text = text, State = state, Active = active };
            }

            public void SetSide(string text, HudCheckState state, bool active) =>
                Side = new RowWrite { Text = text, State = state, Active = active };

            public void SetSideVisibleCharacters(int count) => SideVisibleCharacters = count;

            public void SetFault(string text, bool active)
            {
                Fault = text;
                FaultActive = active;
            }

            public void SetResult(string text, bool active)
            {
                Result = text;
                ResultActive = active;
            }

            public void SetBeltShown(bool shown)
            {
                BeltWrites++;
                BeltShown = shown;
            }

            public float PreferredHeight => Disposals > 0 ? 0f : Height;

            // Never pending: the reader rows read a laid-out card (Core's flag is HudCoreCompatibilityRegression's).
            public bool HeightIsProvisional => false;

            public RectTransform BeltDock => Disposals > 0 ? null : Dock;

            public void PlayIntro() { }

            public void PlayHide() { }

            internal readonly List<HudMotionCue> Cues = new List<HudMotionCue>();

            public override float Play(HudMotionCue cue)
            {
                Cues.Add(cue);
                return 1f;
            }

            public override void Refresh() => Refreshes++;

            // Core hands back whatever is still in the dock before the instance goes; the reader must have emptied it.
            public override void Dispose()
            {
                Disposals++;
                _tree?.Journal.Add($"card disposed (dock holds {_tree.ChildCountOf(Dock)})");
            }
        }

        private sealed class CardSource : IHudContractCardSource
        {
            public HudContractCardState Current { get; } = new HudContractCardState();

            public event Action Changed;

            internal int Subscribers => Changed == null ? 0 : Changed.GetInvocationList().Length;

            internal void Raise() => Changed?.Invoke();
        }

        /// <summary>A consumer source that is not a card source.</summary>
        private sealed class OtherSource : IHudSurfaceSource
        {
            public event Action Changed
            {
                add { }
                remove { }
            }
        }

        private sealed class CardPackage : HudThemePackage
        {
            private readonly HudSurfaceRenderer _renderer;

            internal CardPackage(HudSurfaceRenderer renderer) : base(HudTheme.Hairline, "Hairline")
            {
                _renderer = renderer;
            }

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) =>
                surface == HudSurface.ContractCard ? _renderer : null;
        }

        /// <summary>Hairline's card renderer, minus the Unity prefab: each attach is a new instance wrapped in the reader.</summary>
        private sealed class ReaderRenderer : HudSurfaceRenderer
        {
            private readonly Fixture _fixture;

            internal ReaderRenderer(Fixture fixture)
            {
                _fixture = fixture;
            }

            internal readonly List<RecordingCard> Cards = new List<RecordingCard>();
            internal readonly List<RecordingCanvas> Canvases = new List<RecordingCanvas>();

            /// <summary>The paints' clock.</summary>
            internal float Now;

            public override HudSurfaceAttachment Attach(Transform root)
            {
                RecordingCard inner = _fixture.NewInstance();
                Cards.Add(inner);
                var canvas = new RecordingCanvas();
                Canvases.Add(canvas);
                return new HairlineContractCardReader(inner, root, _fixture.Docks, _fixture.Lift, _fixture.Sprites.Find,
                    new HairlineContractPaint(canvas, () => Now));
            }
        }

        /// <summary>What the paint writes, kept; <see cref="Render"/> is the canvas's pre-render callback.</summary>
        private sealed class RecordingCanvas : IHairlineCardCanvas
        {
            private Action _beat;
            internal readonly Color[] Tints = new Color[HairlineContractPaint.RowCount];
            internal readonly float[] Alphas = new float[HairlineContractPaint.RowCount];
            internal Color Tag;
            internal Color Glyph;
            internal int RowWrites;
            internal int HeaderWrites;
            internal int Subscribes;
            internal int Unsubscribes;
            internal bool Listening;

            public void Bind(Action beat) => _beat = beat;

            public void WriteHeader(Color tag, Color glyph)
            {
                HeaderWrites++;
                Tag = tag;
                Glyph = glyph;
            }

            public void WriteRow(int row, Color tint, float alpha)
            {
                RowWrites++;
                Tints[row] = tint;
                Alphas[row] = alpha;
            }

            public void ListenToBeat(bool on)
            {
                if (on)
                    Subscribes++;
                else
                    Unsubscribes++;
                Listening = on;
            }

            internal void Render()
            {
                if (Listening)
                    _beat();
            }

            internal bool Is(int row, Color tint, float alpha) =>
                Same(Tints[row], tint) && Math.Abs(Alphas[row] - alpha) < .0001f;

            internal bool IsHeader(Color tag, Color glyph) => Same(Tag, tag) && Same(Glyph, glyph);

            private static bool Same(Color a, Color b) =>
                Math.Abs(a.r - b.r) < .0001f && Math.Abs(a.g - b.g) < .0001f && Math.Abs(a.b - b.b) < .0001f;
        }

        private sealed class RecordingPaint : IHairlineCardPaint
        {
            internal readonly List<(HudContractCardState State, bool AtRest)> Paints = new List<(HudContractCardState, bool)>();
            internal int Hides;
            internal int Disposals;

            public void Paint(HudContractCardState state, bool rest) => Paints.Add((state, rest));

            public void Hide() => Hides++;

            public void Dispose() => Disposals++;
        }

        /// <summary>
        /// Contracted's card as it builds it (ContractHUDManager.BuildCard, BuildSideSlot) and as Transform.Find walks
        /// it: the stock children under <c>ContractCard</c>, then each in-card section, a row carrying Contracted's own
        /// CanvasGroup over its text (the checkbox art under it) and its divider. Only the section rows have a group.
        /// </summary>
        private sealed class StockCard
        {
            internal readonly StockNode Root = new StockNode(HairlineContractLook.CardRoot, null);
            internal readonly StockNode Belt;
            internal readonly List<StockNode> Rows = new List<StockNode>();
            private readonly List<StockNode> _graphics = new List<StockNode>();

            internal StockCard(float rowAlpha)
            {
                Graphic(HairlineContractLook.BorderFrame, Root);
                Graphic(HairlineContractLook.TitleText, Root);
                Graphic(HairlineContractLook.ObjectiveCheckboxes, Graphic(HairlineContractLook.ObjectiveText, Root));
                Graphic(HairlineContractLook.ContractIcon, Root);
                Belt = new StockNode(HairlineContractLook.AlertBelt, Root);
                Section(rowAlpha, HairlineContractLook.BatteryFailureRow, HairlineContractLook.BatteryFailureObjective,
                    HairlineContractLook.BatteryFailureMarker, HairlineContractLook.ObjectiveDivider);
                Section(rowAlpha, HairlineContractLook.SideObjectiveSection, HairlineContractLook.SideObjectiveText,
                    HairlineContractLook.SideObjectiveCheckbox, HairlineContractLook.SideObjectiveDivider);
                Section(rowAlpha, HairlineContractLook.CrashedShipSection, HairlineContractLook.CrashedShipText,
                    HairlineContractLook.CrashedShipCheckbox, HairlineContractLook.CrashedShipDivider);
            }

            /// <summary>TickSideSection, every Update: each shown section's own group takes its row alpha.</summary>
            internal void TickSections(float alpha)
            {
                foreach (StockNode row in Rows)
                {
                    if (row.Group.Alpha != alpha)
                        row.Group.Alpha = alpha;
                }
            }

            internal bool RowsAt(float alpha) => Rows.TrueForAll(row => row.Group != null && row.Group.Alpha == alpha);

            /// <summary>The stock graphics (the belt aside) that do not draw at <paramref name="alpha"/>, by path.</summary>
            internal string NotAt(float alpha) =>
                string.Join(", ", _graphics.FindAll(node => node.DrawnAlpha() != alpha).ConvertAll(node => node.Path));

            private StockNode Graphic(string name, StockNode parent)
            {
                var node = new StockNode(name, parent);
                _graphics.Add(node);
                return node;
            }

            private void Section(float alpha, string row, string text, string marks, string divider)
            {
                var node = new StockNode(row, Root) { Group = new StockGroup(alpha) };
                Rows.Add(node);
                Graphic(marks, Graphic(text, node));
                Graphic(divider, node);
            }
        }

        /// <summary>A stock node; <see cref="Group"/> is its CanvasGroup, null for none.</summary>
        private sealed class StockNode
        {
            private readonly List<StockNode> _children = new List<StockNode>();

            internal StockNode(string name, StockNode parent)
            {
                Name = name;
                Parent = parent;
                parent?._children.Add(this);
            }

            internal readonly string Name;
            internal readonly StockNode Parent;
            internal StockGroup Group;

            /// <summary>The path from the card root, as the claim set names it.</summary>
            internal string Path => Parent == null || Parent.Parent == null ? Name : Parent.Path + "/" + Name;

            /// <summary>Transform.Find: one direct child name per '/'-separated step, the first match at each.</summary>
            internal StockNode Find(string path)
            {
                StockNode node = this;
                foreach (string name in path.Split('/'))
                {
                    node = node._children.Find(child => child.Name == name);
                    if (node == null)
                        return null;
                }
                return node;
            }

            /// <summary>What a graphic here draws at: every CanvasGroup on it and above it multiplies in.</summary>
            internal float DrawnAlpha()
            {
                float alpha = 1f;
                for (StockNode node = this; node != null; node = node.Parent)
                {
                    if (node.Group != null)
                        alpha *= node.Group.Alpha;
                }
                return alpha;
            }

            /// <summary>How many nodes under this one carry a CanvasGroup, leaving out <paramref name="owned"/>.</summary>
            internal int GroupsBelowExcept(List<StockNode> owned)
            {
                int count = 0;
                foreach (StockNode child in _children)
                {
                    if (child.Group != null && !owned.Contains(child))
                        count++;
                    count += child.GroupsBelowExcept(owned);
                }
                return count;
            }
        }

        private sealed class StockGroup
        {
            internal StockGroup(float alpha)
            {
                Alpha = alpha;
            }

            internal float Alpha;
        }

        /// <summary>
        /// Core's stock claim (HudPrefabRenderer.Claim and Release) over the real registry: each path's CanvasGroup, one
        /// added where the node has none, is held at 0 with the first observer's alpha kept; release writes that alpha
        /// back and removes the groups it added.
        /// </summary>
        private sealed class CoreStockClaim
        {
            private const string Holder = "prefab-theme";

            private readonly RefCountedSuppressionRegistry<StockGroup> _registry =
                new RefCountedSuppressionRegistry<StockGroup>("canvasGroups");
            private readonly List<StockNode> _added = new List<StockNode>();

            internal void Claim(StockNode root, IReadOnlyList<string> paths)
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    StockNode node = root.Find(paths[i]);
                    if (node == null)
                        continue;
                    if (node.Group == null)
                    {
                        node.Group = new StockGroup(1f);
                        _added.Add(node);
                    }
                    _registry.Suppress(node.Group, Holder, group => group.Alpha, (group, snapshot) => group.Alpha = 0f);
                }
            }

            internal void Release()
            {
                _registry.ReleaseAll(Holder, (group, snapshot) => group.Alpha = (float)snapshot);
                foreach (StockNode node in _added)
                    node.Group = null;
                _added.Clear();
            }
        }
    }
}
