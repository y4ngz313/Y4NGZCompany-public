using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// #1523 G3b: the production box builder, final-value formatter and Contracted source writer.
// Unity's staged layout is not simulated here; C12 covers its actual attachment-type gate.
internal static partial class RoundEndSourceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        WritesFinalReportValues(check);
        ExplicitValuesOverrideTheFooter(check);
        OutcomeStampTakesTheTitlesOutcome(check);
        OnlyAPrefabAttachmentSelectsThePrefabPath(check);
        NewFillClearsTheReportButLateNotesDoNot(check);
        FillSeedsBothTenantsBeforeShow(check);
        PresentationChangesTrackPrefabModeRatherThanThemeOwnership(check);
        ImportedStockSlotsReceiveContractedNotes(check);
        StockReportKeepsLateNotesIdentity(check);
        RunRevealSequenceChecks(check);
        Reset();
    }

    private static void Reset()
    {
        HudSurfaceOwnership.ResetForTests();
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();
        HUDManager.Instance = null;
        StartOfRound.Instance = null;
        PerformanceReportXpLedger.Clear();
        PerformanceReportXpAmounts.Clear();
    }

    private static void WritesFinalReportValues(Action<bool, string> check)
    {
        Reset();
        HUDManager hud = MakeHud();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        ContractPerformanceReportData report = MakeReport();
        report.PlayerNotes = new[] { "> Retrieved scrap (40 XP)", null, null, "> Fell behind" };
        PerformanceReportXpLedger.RecordSources(0, new[] { "contract.scrap" }, new[] { "Retrieved scrap" }, new[] { 40 }, 40);
        string composed = string.Join("\n", PerformanceReportXpLedger.ComposeNotes(
            0, Array.Empty<PerformanceReportNoteEntry>(), report.PlayerNotes[0], "> Mauled by a dog", _ => 20f, 120f));
        var notes = new[] { composed, null, null, "Notes:\n> Fell behind\n> Shift total: 0 XP" };
        List<ContractPerformanceReportBox> boxes = BuildBoxes(report);
        binding.PublishReport(report, report.Title, notes, boxes);
        HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;

        check(FooterEquals(state, new[] { "SCRAP", "CONTRACT", "DEATHS", "QUOTA" },
                new[] { "435/600", "SUCCESS", "2", "482" }),
            "H3-C10: the writer must publish the four non-grade cells in owner order at final values, with no HAZARD PAY cell; CONTRACT reads its word and DEATHS the body count, never a percent.");
        check(NoQualifiers(state),
            "#1684 S5: the row has no qualifier band, so every cell's Qualifier must be null and the view disables that line.");
        check(state.GradeOverride == "S" && state.EffectiveGrade == "S" && state.Grade == "C"
                && state.Title == "CONTRACT COMPLETE",
            "H3-C10: grade belongs only to the separate override and the displayed contract title must replace vanilla's title.");
        check(state.RowCount == 3 && state.Rows[0].Notes == composed && state.Rows[0].Notes != report.PlayerNotes[0]
                && state.Rows[1].Slot == 2 && state.Rows[1].Notes == "vanilla slot 2"
                && state.Rows[2].Notes == notes[3],
            "H3-C10: composed Notes (Coroner and XP included) must reach their slots while an unwritten slot retains its vanilla Notes.");
        binding.Unbind();
    }

    // #1523 G3e: a contract round's outcome moves from the themed title to the stamp: "<CONTRACT> · SUCCESSFUL" publishes
    // the contract name over a SUCCESSFUL success stamp, a failed round FAILURE as a failure, and a round without a
    // contract keeps its title with no stamp.
    private static void OutcomeStampTakesTheTitlesOutcome(Action<bool, string> check)
    {
        Reset();
        HUDManager hud = MakeHud();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        ContractPerformanceReportData report = MakeReport();
        List<ContractPerformanceReportBox> boxes = BuildBoxes(report);
        HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;

        report.HasContract = true;
        report.Completed = true;
        report.Title = "BLACKOUT AUDIT \u00B7 SUCCESSFUL";
        binding.PublishReport(report, report.Title, null, boxes);
        bool success = state.Title == "BLACKOUT AUDIT" && state.Outcome == "SUCCESSFUL" && state.OutcomeSuccess;

        report.Completed = false;
        report.Title = "BLACKOUT AUDIT \u00B7 FAILURE";
        binding.PublishReport(report, report.Title, null, boxes);
        bool failure = state.Title == "BLACKOUT AUDIT" && state.Outcome == "FAILURE" && !state.OutcomeSuccess;

        report.HasContract = false;
        report.Title = "PERFORMANCE REPORT";
        binding.PublishReport(report, report.Title, null, boxes);
        bool none = state.Title == "PERFORMANCE REPORT" && string.IsNullOrEmpty(state.Outcome);
        check(success && failure && none,
            "G3e: a contract round must publish the contract name as the title and its outcome as the stamp (SUCCESSFUL a success, FAILURE a failure); a round without a contract must publish no stamp.");
        binding.Unbind();
    }

    private static void ExplicitValuesOverrideTheFooter(Action<bool, string> check)
    {
        Reset();
        HUDManager hud = MakeHud();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        ContractPerformanceReportData report = MakeReport();
        report.GradeOverride = null;
        report.CrewLosses = PerformanceReportCells.Casualties(0);
        report.Directive.ValueOverride = "WAIVED";
        List<ContractPerformanceReportBox> boxes = BuildBoxes(report);
        boxes[0].ValueOverride = "NO SCRAP";
        binding.PublishReport(report, " ", null, boxes);
        HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;

        check(FooterEquals(state, new[] { "SCRAP", "CONTRACT", "DEATHS", "QUOTA" },
                new[] { "NO SCRAP", "WAIVED", "0", "482" }),
            "H3-C11: explicit values override amounts and words, and zero casualties read a plain 0.");
        check(NoQualifiers(state),
            "#1684 S5: a cell without casualties carries no qualifier either.");
        check(state.Title == "PERFORMANCE REPORT" && state.EffectiveGrade == "C",
            "H3-C11: an empty displayed title falls back to PERFORMANCE REPORT and no grade override leaves vanilla's grade intact.");
        binding.Unbind();
    }

    private static void OnlyAPrefabAttachmentSelectsThePrefabPath(Action<bool, string> check)
    {
        Reset();
        var prefab = new CardThemePackage(HudTheme.Hairline).With(HudSurface.RoundReport, new RoundEndViewRenderer());
        var restyle = new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.RoundReport, new CueRecordingRenderer("legacy", new List<string>()));
        HudThemePackages.Register(restyle);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        binding.BeginReport(new Transform(), null);
        check(!binding.HasPrefabView, "H3-C12: an unthemed report must stay on the legacy path.");
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(binding.Report.IsThemed && !binding.HasPrefabView,
            "H3-C12: a theme renderer that only restyles stock must still build the legacy report; IsThemed alone is not the gate.");
        HudThemePackages.Unregister(restyle);
        HudThemePackages.Register(prefab);
        check(binding.HasPrefabView, "H3-C12: an attached IHudRoundEndView selects the prefab path, without any bottom-row geometry.");
        binding.Unsubscribe();
        check(!binding.HasPrefabView, "H3-C12: release must remove the prefab eligibility immediately.");
    }

    private static void NewFillClearsTheReportButLateNotesDoNot(Action<bool, string> check)
    {
        Reset();
        HUDManager hud = MakeHud();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        ContractPerformanceReportData report = MakeReport();
        List<ContractPerformanceReportBox> boxes = BuildBoxes(report);
        var notes = new[] { "composed before ledger", null, null, null };
        binding.PublishReport(report, report.Title, notes, boxes);
        Transform root = hud.endgameStatsAnimator.transform;
        binding.OnFillEndGameStats(root, null, false);
        binding.OnFillEndGameStats(null, null, true);
        check(ReferenceEquals(binding.ReportFor(root), report) && binding.ReportFor(Node("OtherHud", null)) == null,
            "H3-C16: only this HUD's published report is eligible for a settled rebuild; skipped fills must not discard it.");
        notes[0] = "composed after ledger: Shift total 75 XP";
        binding.PublishReport(report, report.Title, notes, boxes);
        HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;
        check(state.Rows[0].Notes == notes[0] && state.Title == report.Title && state.EffectiveGrade == "S"
                && FooterEquals(state, new[] { "SCRAP", "CONTRACT", "DEATHS", "QUOTA" },
                    new[] { "435/600", "SUCCESS", "2", "482" }),
            "H3-C13: a late Notes publication must replace the previous line without losing the current title, any final footer values, or grade.");

        hud.statsUIElements.playerNotesText[0].text = "next vanilla note";
        hud.statsUIElements.gradeLetter.text = "B";
        root.Find("Text/HeaderText").GetComponent<TextMeshProUGUI>().text = "ROUND B";
        hud.statsUIElements.quotaNumerator.text = "12";
        hud.statsUIElements.quotaDenominator.text = "900";
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        check(state.Rows[0].Notes == "next vanilla note" && state.Title == "ROUND B"
                && state.GradeOverride == null && state.EffectiveGrade == "B"
                && state.FooterCells.Count == 1 && state.FooterCells[0].Value == "12 / 900",
            "H3-C13: an actual next Fill must remove every part of A's override and show vanilla B without a direct override-clear call.");
        check(binding.ReportFor(root) == null && binding.PublishedBoxes == null,
            "H3-C16: the next actual Fill must also make A ineligible for a settled theme-switch rebuild.");
        binding.Unbind();
        check(state.RowCount == 0 && state.Title == null && state.FooterCells.Count == 0
                && state.GradeOverride == null,
            "H3-C13: teardown must clear the shared source so a new HUD cannot inherit this round's report.");
    }

    private static void FillSeedsBothTenantsBeforeShow(Action<bool, string> check)
    {
        Reset();
        HUDManager hud = MakeHud();
        var report = new RoundEndViewRenderer();
        var xp = new RoundEndViewRenderer();
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.RoundReport, report).With(HudSurface.XpRank, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        Transform levelUp = Node("LevelUp", hud.endgameStatsAnimator.transform);
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, levelUp, true);
        check(report.View.TitleOnShow == "PERFORMANCE REPORT" && report.View.NotesOnShow == "vanilla slot 0"
                && xp.View.RankOnShow == "BOSS" && xp.View.ValueOnShow == "160 / 200",
            "H3-C14: both tenants' first Show must already see this fill's report and rank, not an empty or previous-round source.");
        hud.statsUIElements.playerNotesText[0].text = "skipped fill";
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, levelUp, false);
        check(((IHudRoundEndSource)binding.Report.Source).Current.Rows[0].Notes == "vanilla slot 0",
            "H3-C14: a skipped original must not refresh the source from unfilled HUD labels.");
        binding.Unbind();
    }

    // The theme slot's package is swapped between a prefab renderer and one that only restyles stock, so every
    // presentation the report can meet (prefab, themed legacy, stock) is reached with one theme.
    private static void PresentationChangesTrackPrefabModeRatherThanThemeOwnership(Action<bool, string> check)
    {
        Reset();
        HUDManager hud = MakeHud();
        var prefab = new CardThemePackage(HudTheme.Hairline).With(HudSurface.RoundReport, new RoundEndViewRenderer());
        var restyle = new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.RoundReport, new CueRecordingRenderer("legacy", new List<string>()));
        HudThemePackages.Register(prefab);
        ContractRoundEndThemeBinding.RegisterOwnership();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var changes = new List<bool>();
        var binding = new ContractRoundEndThemeBinding(null, reportPresentationChanged: changes.Add);
        binding.Subscribe();
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        ContractPerformanceReportData report = MakeReport();
        binding.PublishReport(report, report.Title, null, BuildBoxes(report));

        HudThemePackages.Unregister(prefab);
        HudThemePackages.Register(restyle);
        check(binding.Report.IsThemed && !binding.HasPrefabView && changes.Count == 1 && !changes[0],
            "H3-C15: swapping the prefab package for one that only restyles stock must request legacy presentation once and keep it while the report is themed again.");
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(changes.Count == 1,
            "H3-C15: stock and ordinary themed renderers share the legacy mode; swaps within it must not rebuild or restart a report.");
        HudThemePackages.Unregister(restyle);
        HudThemePackages.Register(prefab);
        check(changes.Count == 2 && changes[1]
                && ReferenceEquals(binding.ReportFor(hud.endgameStatsAnimator.transform), report),
            "H3-C15: the reverse transition must request prefab presentation while retaining this round's report.");
        binding.Unsubscribe();
    }

    // #1882: the publication helper uses Core's imported stock slots, including a slot beyond the card's row count.
    private static void ImportedStockSlotsReceiveContractedNotes(Action<bool, string> check)
    {
        Reset();
        HUDManager hud = MakeHud(8);
        TextMeshProUGUI[] names = hud.statsUIElements.playerNamesText;
        names[1].text = "Bea";
        names[2].text = "";
        names[3].text = "";
        names[5].text = "Faye";
        var renderer = new RoundEndViewRenderer();
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline).With(HudSurface.RoundReport, renderer));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;
        check(binding.HasPrefabView && state.RowCount == 3 && state.Rows[0].Slot == 0
                && state.Rows[1].Slot == 1 && state.Rows[2].Slot == 5,
            "H3-C34: the card must import filled stock slots 0, 1 and 5, not the blank slots between them.");

        TextMeshProUGUI[] stockNotes = hud.statsUIElements.playerNotesText;
        stockNotes[0].text = "Notes:\n> Retrieved scrap (40 XP)";
        stockNotes[1].text = "foreign late note";
        stockNotes[3].text = "unused slot's Contracted note";
        stockNotes[5].text = "Notes:\n> Completed the contract (75 XP)";
        var ownedNotes = new Dictionary<TextMeshProUGUI, bool>
        {
            [stockNotes[0]] = true,
            [stockNotes[3]] = true,
            [stockNotes[5]] = true
        };
        string[] notes = binding.CopyReportNotes(stockNotes, ownedNotes,
            new string[HudPrefabContract.RoundEndPath.RowCount]);
        ContractPerformanceReportData report = MakeReport();
        List<ContractPerformanceReportBox> boxes = BuildBoxes(report);
        binding.PublishReport(report, report.Title, notes, boxes);
        check(notes.Length > 5 && state.Rows[2].Slot == 5 && state.Rows[2].Notes == stockNotes[5].text
                && state.Rows[2].Notes != "vanilla slot 5",
            "H3-C34: publishing Contracted's notes must put slot 5's note on its card row, not retain vanilla slot 5.");
        check(state.Rows[0].Notes == stockNotes[0].text && state.Rows[1].Notes == "vanilla slot 1"
                && notes[2] == null && notes[3] == null && notes[4] == null,
            "H3-C34: only imported, Contracted-owned labels override notes; blank and foreign slots stay unwritten.");

        string[] reused = notes;
        stockNotes[5].text = "Notes:\n> Shift total: 115 XP";
        ownedNotes.Remove(stockNotes[0]);
        notes = binding.CopyReportNotes(stockNotes, ownedNotes, notes);
        binding.PublishReport(report, report.Title, notes, boxes);
        check(ReferenceEquals(notes, reused) && state.Rows[0].Notes == "vanilla slot 0"
                && state.Rows[2].Notes == stockNotes[5].text,
            "H3-C34: a late publication must reuse its buffer, clear lost note ownership and update the high slot.");

        names[5].text = "";
        binding.OnFillEndGameStats(hud.endgameStatsAnimator.transform, null, true);
        notes = binding.CopyReportNotes(stockNotes, ownedNotes, notes);
        check(ReferenceEquals(notes, reused) && notes[5] == null,
            "H3-C34: a smaller next report must reuse the grown buffer without retaining the departed slot's note.");
        binding.Unbind();
    }

    // #1882: TryApplyXpNotes is not linked here. Exercise its ReportFor gate and the same source publication
    // after the assembly has ended; the stock latch must suppress rendering, not the report's identity.
    private static void StockReportKeepsLateNotesIdentity(Action<bool, string> check)
    {
        for (int mode = 0; mode < 3; mode++)
        {
            Reset();
            string presentation = mode == 0 ? "Hairline" : mode == 1 ? "Vanilla" : "UI package absent";
            HUDManager hud = MakeHud(8);
            hud.statsUIElements.playerNamesText[1].text = "Dee";
            hud.statsUIElements.playerNamesText[4].text = "Eli";
            var cues = new List<string>();
            var warnings = new List<string>();
            var reportRenderer = new CueRecordingRenderer("RoundReport", cues);
            var xpRenderer = new CueRecordingRenderer("XpRank", cues);
            if (mode != 2)
                HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
                    .With(HudSurface.RoundReport, reportRenderer).With(HudSurface.XpRank, xpRenderer));
            if (mode != 1)
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
            ContractRoundEndThemeBinding.RegisterOwnership();
            var binding = new ContractRoundEndThemeBinding(warnings.Add);
            binding.Subscribe();
            try
            {
                Transform endgame = hud.endgameStatsAnimator.transform;
                Transform levelUp = Node("LevelUp", endgame);
                binding.OnFillEndGameStats(endgame, levelUp, true);
                ContractPerformanceReportData report = MakeReport();
                List<ContractPerformanceReportBox> boxes = BuildBoxes(report);
                TextMeshProUGUI[] stockNotes = hud.statsUIElements.playerNotesText;
                var ownedNotes = new Dictionary<TextMeshProUGUI, bool> { [stockNotes[1]] = true };
                stockNotes[1].text = "Notes:\n> Completed the contract";
                string[] notes = binding.CopyReportNotes(stockNotes, ownedNotes,
                    new string[HudPrefabContract.RoundEndPath.RowCount]);
                binding.PublishReport(report, report.Title, notes, boxes);

                ContractPerformanceReportData current = binding.ReportFor(endgame);
                check(ReferenceEquals(current, report) && binding.ReportFor(Node("OtherHud", null)) == null,
                    "H3-C35: an overflow report must retain this HUD's publication identity for late XP notes, not another HUD's (" + presentation + ").");
                const string lateNotes = "Notes:\n> Completed the contract (75 XP)\n> Shift total: 75 XP";
                if (current != null)
                {
                    stockNotes[1].text = lateNotes;
                    notes = binding.CopyReportNotes(stockNotes, ownedNotes, notes);
                    binding.PublishReport(current, current.Title, notes, binding.PublishedBoxes);
                }
                HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;
                check(stockNotes[1].text == lateNotes && state.Rows[1].Slot == 1 && state.Rows[1].Notes == lateNotes,
                    "H3-C35: late XP notes must pass the published-report gate and update the stock label and source (" + presentation + ").");

                binding.BeginReport(endgame, levelUp);
                binding.BeginXp(levelUp);
                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                HudSurfaceOwnership.ModeProvider = _ => HudSurfaceMode.On;
                HudSurfaceOwnership.Resolve();
                HudSurfaceOwnership.ModeProvider = null;
                HudSurfaceOwnership.Resolve();
                check(ReferenceEquals(binding.ReportFor(endgame), report)
                        && !binding.Report.IsThemed && !binding.Xp.IsThemed
                        && (object)binding.Report.Root == null && (object)binding.Xp.Root == null
                        && reportRenderer.Attachments.Count == 0 && xpRenderer.Attachments.Count == 0
                        && cues.Count == 0 && warnings.Count == 0,
                    "H3-C35: retaining stock publication identity must not attach/cue tenants through BeginReport, BeginXp or Sync (" + presentation + ").");

                binding.ClearReportOverride();
                check(binding.ReportFor(endgame) == null,
                    "H3-C35: clearing the stock report must end its late-notes eligibility (" + presentation + ").");
                binding.PublishReport(report, report.Title, notes, boxes);
                binding.Unbind();
                check(binding.ReportFor(endgame) == null,
                    "H3-C35: teardown must clear the stock report's publication identity (" + presentation + ").");
            }
            finally
            {
                binding.Unsubscribe();
            }
        }
    }

    // #1684 S5: the round's cells from the production builders, as MoonContractRoundEndState builds them.
    internal static ContractPerformanceReportData MakeReport() => new ContractPerformanceReportData
    {
        Title = "CONTRACT COMPLETE", GradeOverride = "S",
        Directive = PerformanceReportCells.Contract(hasContract: true, completed: true),
        CrewLosses = PerformanceReportCells.Casualties(2),
        RevisedQuota = PerformanceReportCells.Quota(600, 482),
    };

    internal static List<ContractPerformanceReportBox> BuildBoxes(ContractPerformanceReportData report) =>
        ContractPerformanceReportUi.BuildBottomRowBoxes(
            new ContractPerformanceReportBox
            {
                Heading = "SCRAP", Kind = ReportPerformanceBoxKind.Collected, Amount = 435,
                SecondaryValue = "600", StartAmount = 0, HasStartAmount = true, Animate = true
            }, report, new ContractPerformanceReportBox
            {
                Heading = "GRADE", Kind = ReportPerformanceBoxKind.Grade, ValueOverride = report.GradeOverride ?? "C"
            });

    private static bool FooterEquals(HudRoundEndState state, string[] labels, string[] values)
    {
        if (state.FooterCells.Count != labels.Length)
            return false;
        for (int i = 0; i < labels.Length; i++)
        {
            HudRoundEndFooterCell cell = state.FooterCells[i];
            if (cell.IsGrade || cell.Label != labels[i] || cell.Value != values[i])
                return false;
        }
        return true;
    }

    private static bool NoQualifiers(HudRoundEndState state)
    {
        for (int i = 0; i < state.FooterCells.Count; i++)
        {
            if (state.FooterCells[i].Qualifier != null)
                return false;
        }
        return state.FooterCells.Count > 0;
    }

    internal static HUDManager MakeHud(int stockSlots = 4)
    {
        Transform root = Node("EndgameStats", null);
        Transform text = Node("Text", root);
        Text("HeaderText", text, "PERFORMANCE REPORT");
        var playerNames = new TextMeshProUGUI[stockSlots];
        var playerNotes = new TextMeshProUGUI[stockSlots];
        for (int slot = 0; slot < stockSlots; slot++)
        {
            string name = slot == 0 ? "Ada" : slot == 2 ? "Bea" : slot == 3 ? "Cy" : "";
            playerNames[slot] = Text("Name" + slot, text, name);
            playerNotes[slot] = Text("Notes" + slot, text, "vanilla slot " + slot);
        }
        var hud = new HUDManager
        {
            endgameStatsAnimator = root.gameObject.AddComponent<Animator>(),
            statsUIElements = new EndOfGameStatUIElements
            {
                playerNamesText = playerNames,
                playerNotesText = playerNotes,
                quotaNumerator = Text("QuotaNumerator", text, "435"),
                quotaDenominator = Text("QuotaDenominator", text, "600"),
                gradeLetter = Text("GradeLetter", text, "C")
            },
            playerLevelText = Text("Rank", root, "BOSS"),
            playerLevelXPCounter = Text("Xp", root, "160 / 200")
        };
        HUDManager.Instance = hud;
        return hud;
    }

    private static Transform Node(string name, Transform parent)
    {
        Transform node = new GameObject(name).transform;
        node.SetParent(parent, false);
        return node;
    }

    private static TextMeshProUGUI Text(string name, Transform parent, string value)
    {
        TextMeshProUGUI text = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.text = value;
        return text;
    }

    private sealed class RoundEndViewRenderer : HudSurfaceRenderer
    {
        internal RoundEndView View;
        public override HudSurfaceAttachment Attach(Transform root) => View = new RoundEndView();
    }

    private sealed class RoundEndView : HudSurfaceAttachment, IHudRoundEndView
    {
        private IHudRoundEndSource _source;
        internal string TitleOnShow, NotesOnShow, RankOnShow, ValueOnShow;
        // #1523 G3f: the reveal calls this view received, in order.
        internal readonly List<string> RevealCalls = new List<string>();
        public override void BindSource(IHudSurfaceSource source) => _source = source as IHudRoundEndSource;
        public override float Play(HudMotionCue cue)
        {
            if (cue == HudMotionCue.Show && _source != null)
            {
                TitleOnShow = _source.Current.Title;
                NotesOnShow = _source.Current.Rows[0].Notes;
                RankOnShow = _source.Current.RankLabel;
                ValueOnShow = _source.Current.RankValue;
            }
            return 0f;
        }
        public override void Dispose() => _source = null;
        public void SetPanel(HudRoundEndPanel panel) { }
        public void SetTitle(string text) { }
        public void SetOutcome(string text, bool success) { }
        public void SetRowCount(int count) { }
        public void SetRow(int index, string name, string notes) { }
        public void SetRowState(int index, Sprite state) { }
        public void SetFooterCells(ReadOnlySpan<HudRoundEndFooterCell> cells) { }
        public void SetAllDead(bool shown) { }
        public void SetFines(string title, string line, string total) { }
        public void SetXpRank(string rank, string value, bool promoted) { }
        public void SetXpFill(float fill) { }
        public void SetXpDetail(int gain, string next, int remaining) { }
        public void SetXpRankColor(Color? color) { }
        public void SetFired(string title, string body) { }
        public void BeginReveal() => RevealCalls.Add("Begin");
        public void RevealCell(int slot) => RevealCalls.Add("Reveal" + slot);
        public void SetCellValue(int slot, string value) => RevealCalls.Add("Value" + slot + "=" + value);
        public void ConfirmCell(int slot) => RevealCalls.Add("Confirm" + slot);
        public void EndReveal() => RevealCalls.Add("End");
    }
}
