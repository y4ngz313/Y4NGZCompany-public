using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// #1523 (H3). Contracted's round-end binding (ContractRoundEndThemeBinding): the RoundReport and
// XpRank views it binds while Contracted owns those surfaces, the cue order the round end plays, and
// the release on a theme change, an ownership change and teardown, run against the real Core UITheme
// sources; and the report walks' custom-subtree rule (PerformanceReportCustomSubtree) that keeps a
// theme's round-end chrome out of the row's vanilla measurements. Every message starts with its row id
// (H3-Cn:, G3l-Cn:, R1-Cn: or R2-Cn:) so a failure names its row.
internal static class RoundEndThemeBindingChecks
{
    private const string ContractedId = "com.y4ngz.company";

    internal static void Run(Action<bool, string> check)
    {
        ContractedOwnerPlaysTheRoundEndCues(check);
        AnotherOwnerBindsNothing(check);
        VanillaThemeAttachesNothing(check);
        ThemeSwitchReleasesAndReattaches(check);
        UnsubscribeReleasesBoth(check);
        ThemeChromeIsNotVanillaReport(check);
        ThrowingCueKeepsTheRoundEnd(check);
        SkippedFillArmsNothing(check);
        OverflowReportStaysStockUntilTheNextFill(check);
        OverflowWithoutARendererAttachesNothing(check);
        DeclaredCapacityKeepsMoreRowsThemed(check);
        UndeclaredCapacityHandsBackAboveFour(check);
        CapacityDropMidReportHandsBackBeforeAnyAttach(check);
        FillArmsXpWithoutLevelUp(check);
        EndXpHandsTheXpBoxBack(check);
        EndXpEndsBothTenantsAndTheNextRoundRearms(check);
        FinishedVanillaRoundDoesNotReplayOnHairlineSwitch(check);
        EndXpHidesTheRealCardOverHeldPages(check);
        ShipReadyDuringTheHandOffKeepsTheReportThroughEndXp(check);
        ShipReadyWithoutAHandOffClearsAtOnce(check);
        NextFillDropsLastRoundsDeferredReport(check);
        SkippedFillEndsAStaleDeferral(check);
        ClearEndsAPendingDeferral(check);
        RoundEndSourceChecks.Run(check);
        Reset();
    }

    // Ownership first: its reset drops the subscribers the package and theme resets would notify.
    private static void Reset()
    {
        HudSurfaceOwnership.ResetForTests();
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();
        HudRoundEndRowCapacity.ResetForTests();
    }

    private static CardThemePackage RoundEndPackage(HudTheme theme, HudSurfaceRenderer report, HudSurfaceRenderer xp)
        => new CardThemePackage(theme).With(HudSurface.RoundReport, report).With(HudSurface.XpRank, xp);

    private static bool OwnedByContracted(HudSurface surface)
    {
        HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(surface);
        return owner.Kind == HudSurfaceOwnerKind.ThirdParty && owner.OwnerId == ContractedId;
    }

    private static void ContractedOwnerPlaysTheRoundEndCues(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        check(OwnedByContracted(HudSurface.RoundReport) && OwnedByContracted(HudSurface.XpRank),
            "H3-C1: precondition: under Hairline Contracted's registration must own RoundReport and XpRank.");

        var endgame = new Transform();
        var levelUp = new Transform();
        binding.BeginReport(endgame, levelUp);
        check(binding.Report.IsThemed && report.Attachments.Count == 1 && ReferenceEquals(report.Attachments[0].Root, endgame)
            && binding.Xp.IsThemed && xp.Attachments.Count == 1 && ReferenceEquals(xp.Attachments[0].Root, levelUp)
            && string.Join(" ", cues) == "RoundReport:Show XpRank:Show",
            "H3-C1: the report fill must attach the RoundReport renderer to the report root and the XpRank renderer to the level-up root, and arm both (report Show, then XP Show), got '" + string.Join(" ", cues) + "'.");

        binding.RefreshReport();
        check(report.Attachments[0].Refreshes == 1,
            "H3-C1: RefreshReport must refresh the report attachment once.");

        binding.BeginXp(levelUp);
        check(binding.Xp.IsThemed && xp.Attachments.Count == 1 && xp.Attachments[0].Disposals == 0,
            "H3-C1: the level-up on the XP box the fill bound must neither re-attach nor dispose it.");

        binding.EndXp();
        check(string.Join(" ", cues) == "RoundReport:Show XpRank:Show RoundReport:Advance XpRank:Advance XpRank:Hide RoundReport:Hide",
            "H3-C1: #1523 R1 must play report Show, XP Show, report Advance, XP Advance, XP Hide, then report Hide, in that order, got '" + string.Join(" ", cues) + "'.");

        // The next round fills the same pages: the views stay bound and only the cues play again.
        cues.Clear();
        binding.BeginReport(endgame, levelUp);
        binding.BeginXp(levelUp);
        check(report.Attachments.Count == 1 && xp.Attachments.Count == 1
            && report.Attachments[0].Disposals == 0 && xp.Attachments[0].Disposals == 0
            && string.Join(" ", cues) == "RoundReport:Show XpRank:Show RoundReport:Advance",
            "H3-C1: a later round on the same roots must neither re-attach nor dispose, and must play its cues again, got '" + string.Join(" ", cues) + "'.");
        binding.Unsubscribe();
    }

    private static void AnotherOwnerBindsNothing(Action<bool, string> check)
    {
        // No Contracted registration: Y4NGZUI owns both surfaces.
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        check(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.XpRank),
            "H3-C2: precondition: without Contracted's registration Y4NGZUI must own RoundReport and XpRank.");
        binding.BeginReport(new Transform(), new Transform());
        binding.RefreshReport();
        binding.BeginXp(new Transform());
        binding.EndXp();
        check(!binding.Report.IsThemed && !binding.Xp.IsThemed && report.Attachments.Count == 0 && xp.Attachments.Count == 0
            && cues.Count == 0,
            "H3-C2: while Y4NGZUI owns the surfaces Contracted must bind nothing and play nothing.");
        binding.Unsubscribe();

        // A loaded third party registered ahead of Contracted owns both surfaces.
        Reset();
        cues.Clear();
        report = new CueRecordingRenderer("RoundReport", cues);
        xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, "example.reportmod", () => true);
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, "example.reportmod", () => true);
        ContractRoundEndThemeBinding.RegisterOwnership();
        binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var ownedEndgame = new Transform();
        var ownedLevelUp = new Transform();
        binding.BeginReport(ownedEndgame, ownedLevelUp);
        binding.BeginXp(ownedLevelUp);
        binding.EndXp();
        check(!OwnedByContracted(HudSurface.RoundReport) && report.Attachments.Count == 0 && xp.Attachments.Count == 0
            && cues.Count == 0,
            "H3-C2: when another owner comes first Contracted must bind nothing and play nothing.");
        binding.Unsubscribe();

        // Ownership moving away from Contracted mid-session releases both views; moving back
        // re-attaches the kept roots.
        Reset();
        cues.Clear();
        report = new CueRecordingRenderer("RoundReport", cues);
        xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var endgame = new Transform();
        var levelUp = new Transform();
        binding.BeginReport(endgame, levelUp);
        binding.BeginXp(levelUp);
        HudSurfaceOwnership.ModeProvider = _ => HudSurfaceMode.On;
        HudSurfaceOwnership.Resolve();
        check(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport)
            && !binding.Report.IsThemed && !binding.Xp.IsThemed
            && report.Attachments[0].Disposals == 1 && xp.Attachments[0].Disposals == 1
            && (object)binding.Report.Root == null && (object)binding.Xp.Root == null,
            "H3-C2: ownership moving to Y4NGZUI must dispose both attachments once and unbind both views.");
        HudSurfaceOwnership.ModeProvider = null;
        HudSurfaceOwnership.Resolve();
        check(report.Attachments.Count == 2 && ReferenceEquals(report.Attachments[1].Root, endgame)
            && xp.Attachments.Count == 2 && ReferenceEquals(xp.Attachments[1].Root, levelUp),
            "H3-C2: ownership returning to Contracted must re-attach both renderers to the kept roots.");
        binding.Unsubscribe();
    }

    private static void VanillaThemeAttachesNothing(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        // A Hairline package is registered but Vanilla is the requested theme.
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla
            && HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport).Kind == HudSurfaceOwnerKind.Stock
            && HudSurfaceOwnership.OwnerOf(HudSurface.XpRank).Kind == HudSurfaceOwnerKind.Stock
            && HudThemePackages.RendererFor(HudSurface.RoundReport) == null,
            "H3-C3: precondition: under Vanilla both surfaces must be Stock and RoundReport must have no renderer, which also keeps the report's mesh tint.");
        binding.BeginReport(new Transform(), new Transform());
        binding.RefreshReport();
        binding.BeginXp(new Transform());
        binding.EndXp();
        check(!binding.Report.IsThemed && !binding.Xp.IsThemed && report.Attachments.Count == 0 && xp.Attachments.Count == 0
            && cues.Count == 0,
            "H3-C3: under the Vanilla theme Contracted's round end must attach nothing and play nothing.");
        binding.Unsubscribe();
    }

    private static void ThemeSwitchReleasesAndReattaches(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var endgame = new Transform();
        var levelUp = new Transform();
        binding.BeginReport(endgame, levelUp);
        binding.BeginXp(levelUp);
        cues.Clear();

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(!binding.Report.IsThemed && !binding.Xp.IsThemed
            && report.Attachments.Count == 1 && report.Attachments[0].Disposals == 1
            && xp.Attachments.Count == 1 && xp.Attachments[0].Disposals == 1,
            "H3-C4: switching Hairline to Vanilla must dispose the report and XP attachments exactly once each.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(report.Attachments.Count == 2 && ReferenceEquals(report.Attachments[1].Root, endgame)
            && xp.Attachments.Count == 2 && ReferenceEquals(xp.Attachments[1].Root, levelUp)
            && report.Attachments[0].Disposals == 1 && xp.Attachments[0].Disposals == 1
            && binding.Report.IsThemed && binding.Xp.IsThemed,
            "H3-C4: switching back to Hairline must re-attach both renderers to the same report and level-up roots.");
        check(cues.Count == 0,
            "H3-C4: a re-attach must play no cue; the pages rest until the next round end arms them.");
        binding.Unsubscribe();

        // Roots destroyed with the HUD (a scene change) are released and never re-attached.
        Reset();
        var deadReport = new CueRecordingRenderer("RoundReport", null);
        var deadXp = new CueRecordingRenderer("XpRank", null);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, deadReport, deadXp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var destroyed = new ContractRoundEndThemeBinding(null);
        destroyed.Subscribe();
        var doomedEndgame = new Transform();
        var doomedLevelUp = new Transform();
        destroyed.BeginReport(doomedEndgame, doomedLevelUp);
        destroyed.BeginXp(doomedLevelUp);
        Transform.DestroyImmediate(doomedLevelUp);
        Transform.DestroyImmediate(doomedEndgame);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(deadReport.Attachments.Count == 1 && deadReport.Attachments[0].Disposals == 1
            && deadXp.Attachments.Count == 1 && deadXp.Attachments[0].Disposals == 1
            && !destroyed.Report.IsThemed && !destroyed.Xp.IsThemed,
            "H3-C4: roots destroyed with the HUD must be released once and never re-attached by a theme change.");
        destroyed.Unsubscribe();
    }

    private static void UnsubscribeReleasesBoth(Action<bool, string> check)
    {
        Reset();
        var order = new List<string>();
        var report = new CueRecordingRenderer("report", null, order);
        var xp = new CueRecordingRenderer("xp", null, order);
        var package = RoundEndPackage(HudTheme.Hairline, report, xp);
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var levelUp = new Transform();
        binding.BeginReport(new Transform(), levelUp);
        binding.BeginXp(levelUp);
        order.Clear();

        // Documented order: the XP box lives under the report root, so teardown releases it first.
        binding.Unsubscribe();
        check(report.Attachments[0].Disposals == 1 && xp.Attachments[0].Disposals == 1
            && !binding.Report.IsThemed && !binding.Xp.IsThemed
            && (object)binding.Report.Root == null && (object)binding.Xp.Root == null
            && string.Join(", ", order) == "xp dispose, report dispose",
            "H3-C5: teardown must dispose the XP attachment, then the report attachment, once each, and unbind both views.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudThemePackages.Unregister(package);
        HudThemePackages.Register(package);
        check(report.Attachments.Count == 1 && xp.Attachments.Count == 1,
            "H3-C5: after teardown no theme or package change may re-attach a view.");
    }

    // The FillEndGameStats postfix's gate: a fill another mod's prefix skipped arms nothing.
    private static void SkippedFillArmsNothing(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var endgame = new Transform();
        var levelUp = new Transform();

        binding.OnFillEndGameStats(endgame, levelUp, ranOriginal: false);
        binding.OnFillEndGameStats(null, levelUp, ranOriginal: true);
        check(!binding.Report.IsThemed && (object)binding.Report.Root == null && report.Attachments.Count == 0
            && !binding.Xp.IsThemed && (object)binding.Xp.Root == null && xp.Attachments.Count == 0 && cues.Count == 0,
            "H3-C8: a FillEndGameStats whose original was skipped, or that has no report root, must bind nothing and play nothing.");

        binding.OnFillEndGameStats(endgame, levelUp, ranOriginal: true);
        check(binding.Report.IsThemed && report.Attachments.Count == 1 && ReferenceEquals(report.Attachments[0].Root, endgame)
            && binding.Xp.IsThemed && xp.Attachments.Count == 1 && ReferenceEquals(xp.Attachments[0].Root, levelUp)
            && string.Join(" ", cues) == "RoundReport:Show XpRank:Show",
            "H3-C8: a FillEndGameStats that ran must bind both roots and play report Show, then XP Show, once each.");

        cues.Clear();
        binding.OnFillEndGameStats(endgame, levelUp, ranOriginal: false);
        check(binding.Report.IsThemed && report.Attachments.Count == 1 && report.Attachments[0].Disposals == 0
            && binding.Xp.IsThemed && xp.Attachments.Count == 1 && xp.Attachments[0].Disposals == 0 && cues.Count == 0,
            "H3-C8: a later skipped fill must leave both bound views exactly as they were: no dispose, no re-attach, no cue.");
        binding.Unsubscribe();
    }

    // #1882: handing back the whole report lasts through every call site and Sync, not just the overflow Fill.
    private static void OverflowReportStaysStockUntilTheNextFill(Action<bool, string> check)
    {
        Reset();
        HUDManager previousHud = HUDManager.Instance;
        HUDManager hud = RoundEndSourceChecks.MakeHud(8);
        TextMeshProUGUI[] names = hud.statsUIElements.playerNamesText;
        names[1].text = "Dee";
        var cues = new List<string>();
        var lifecycle = new List<string>();
        var warnings = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues, lifecycle);
        var xp = new CueRecordingRenderer("XpRank", cues, lifecycle);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(warnings.Add);
        binding.Subscribe();
        try
        {
            Transform endgame = hud.endgameStatsAnimator.transform;
            Transform levelUp = Node("LevelUp", endgame);
            binding.OnFillEndGameStats(endgame, levelUp, true);
            check(binding.Report.IsThemed && binding.Xp.IsThemed
                    && string.Join(" ", cues) == "RoundReport:Show XpRank:Show",
                "H3-C32: precondition: four filled rows must bind and show both Hairline tenants.");
            binding.BeginReveal();
            HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;
            cues.Clear();
            lifecycle.Clear();

            names[4].text = "Eli";
            binding.OnFillEndGameStats(endgame, levelUp, true);
            check(!binding.Report.IsThemed && !binding.Xp.IsThemed
                    && (object)binding.Report.Root == null && (object)binding.Xp.Root == null,
                "H3-C32: five filled rows must leave both report and XP unbound after Fill.");
            check(!state.Revealing && string.Join(" ", lifecycle) == "XpRank dispose RoundReport dispose"
                    && report.Attachments.Count == 1 && report.Attachments[0].Refreshes == 1 && cues.Count == 0,
                "H3-C32: the overflow Fill must end the active reveal, release XP before its report parent and skip Show/Refresh.");
            binding.BeginXp(levelUp);
            check(!binding.Report.IsThemed && !binding.Xp.IsThemed
                    && (object)binding.Report.Root == null && (object)binding.Xp.Root == null && cues.Count == 0,
                "H3-C32: BeginXp must not bind or cue either tenant while this report belongs to stock.");

            names[4].text = "";
            binding.OnFillEndGameStats(endgame, levelUp, false);
            binding.BeginXp(levelUp);
            check(!binding.Report.IsThemed && !binding.Xp.IsThemed && cues.Count == 0,
                "H3-C32: a skipped four-row Fill must leave the previous report's stock latch intact.");
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.ModeProvider = _ => HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            HudSurfaceOwnership.ModeProvider = null;
            HudSurfaceOwnership.Resolve();
            check(!binding.Report.IsThemed && !binding.Xp.IsThemed
                    && (object)binding.Report.Root == null && (object)binding.Xp.Root == null
                    && report.Attachments.Count == 1 && xp.Attachments.Count == 1 && cues.Count == 0,
                "H3-C32: switching back to a Hairline renderer and returning ownership mid-report must not rebind latched roots.");

            binding.OnFillEndGameStats(endgame, levelUp, true);
            check(binding.Report.IsThemed && binding.Xp.IsThemed
                    && ReferenceEquals(binding.Report.Root, endgame) && ReferenceEquals(binding.Xp.Root, levelUp)
                    && report.Attachments.Count == 2 && xp.Attachments.Count == 2
                    && string.Join(" ", cues) == "RoundReport:Show XpRank:Show",
                "H3-C32: the next actual four-row Fill must clear the latch and bind/show Hairline again.");

            names[4].text = "Eli";
            binding.OnFillEndGameStats(endgame, levelUp, true);
            binding.Unbind();
            cues.Clear();
            binding.BeginXp(levelUp);
            check(binding.Xp.IsThemed && string.Join(" ", cues) == "XpRank:Show" && warnings.Count == 0,
                "H3-C32: explicit Unbind must clear the stock latch so a new XP presentation can bind without warnings.");
        }
        finally
        {
            binding.Unsubscribe();
            HUDManager.Instance = previousHud;
        }
    }

    private static void OverflowWithoutARendererAttachesNothing(Action<bool, string> check)
    {
        // Both an absent UI package and the Vanilla theme have no RoundReport renderer.
        for (int mode = 0; mode < 2; mode++)
        {
            Reset();
            HUDManager previousHud = HUDManager.Instance;
            HUDManager hud = RoundEndSourceChecks.MakeHud(8);
            hud.statsUIElements.playerNamesText[1].text = "Dee";
            hud.statsUIElements.playerNamesText[4].text = "Eli";
            var cues = new List<string>();
            var warnings = new List<string>();
            var report = new CueRecordingRenderer("RoundReport", cues);
            var xp = new CueRecordingRenderer("XpRank", cues);
            if (mode == 0)
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
            else
                HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
            ContractRoundEndThemeBinding.RegisterOwnership();
            var binding = new ContractRoundEndThemeBinding(warnings.Add);
            binding.Subscribe();
            try
            {
                Transform endgame = hud.endgameStatsAnimator.transform;
                Transform levelUp = Node("LevelUp", endgame);
                check(HudThemePackages.RendererFor(HudSurface.RoundReport) == null,
                    "H3-C33: precondition: an absent UI package or Vanilla theme supplies no RoundReport renderer.");
                binding.OnFillEndGameStats(endgame, levelUp, true);
                binding.BeginXp(levelUp);
                binding.EndXp();
                check(!binding.Report.IsThemed && !binding.Xp.IsThemed
                        && report.Attachments.Count == 0 && xp.Attachments.Count == 0
                        && cues.Count == 0 && warnings.Count == 0,
                    "H3-C33: five filled rows without a RoundReport renderer must attach/cue nothing and finish without warnings.");
            }
            finally
            {
                binding.Unsubscribe();
                HUDManager.Instance = previousHud;
            }
        }
    }

    // A report renderer declaring 50 rows under Contracted's own registration, which declares it keeps them: five to eight
    // filled rows stay themed through the fill, a later change and the level-up, and every imported row, past the fourth
    // included, carries Contracted's notes.
    private static void DeclaredCapacityKeepsMoreRowsThemed(Action<bool, string> check)
    {
        var wrong = new List<string>();
        for (int rows = 5; rows <= 8; rows++)
        {
            Reset();
            HUDManager previousHud = HUDManager.Instance;
            HUDManager hud = CrewHud(rows);
            var cues = new List<string>();
            var report = new CapacityCueRenderer(HudRoundEndRowCapacity.Max, cues);
            HudThemePackages.Register(RoundEndPackage(HudTheme.Immersive, report, new CueRecordingRenderer("XpRank", cues)));
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            ContractRoundEndThemeBinding.RegisterOwnership();
            var binding = new ContractRoundEndThemeBinding(null);
            binding.Subscribe();
            try
            {
                Transform endgame = hud.endgameStatsAnimator.transform;
                Transform levelUp = Node("LevelUp", endgame);
                binding.OnFillEndGameStats(endgame, levelUp, true);
                TextMeshProUGUI[] stockNotes = hud.statsUIElements.playerNotesText;
                var owned = new Dictionary<TextMeshProUGUI, bool>();
                for (int slot = 0; slot < rows; slot++)
                {
                    stockNotes[slot].text = "Notes:\n> Contracted " + slot;
                    owned[stockNotes[slot]] = true;
                }
                string[] notes = binding.CopyReportNotes(stockNotes, owned, new string[HudRoundEndRowCapacity.Default]);
                ContractPerformanceReportData data = RoundEndSourceChecks.MakeReport();
                binding.PublishReport(data, data.Title, notes, RoundEndSourceChecks.BuildBoxes(data));
                // A package registered beside the active one raises a change with the same renderers.
                HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline));
                binding.BeginXp(levelUp);
                HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;
                bool ok = OwnedByContracted(HudSurface.RoundReport) && binding.Report.IsThemed && binding.Xp.IsThemed
                    && report.Attachments.Count == 1 && state.RowCount == rows
                    && string.Join(" ", cues) == "RoundReport:Show XpRank:Show RoundReport:Advance";
                for (int i = 0; ok && i < rows; i++)
                    ok = state.Rows[i].Slot == i && state.Rows[i].Notes == "Notes:\n> Contracted " + i;
                if (!ok)
                    wrong.Add(rows + " (rows " + state.RowCount + ", cues " + string.Join(" ", cues) + ")");
            }
            finally
            {
                binding.Unsubscribe();
                HUDManager.Instance = previousHud;
            }
        }
        check(wrong.Count == 0,
            "H3-C36: with a report renderer declaring 50 rows, five to eight filled rows must stay bound and cued through the fill, a package change and the level-up, each imported row carrying Contracted's notes (wrong: " + string.Join(", ", wrong) + ").");
    }

    // Above four rows the report still goes to stock when the capacity does not count: the report renderer declares none,
    // or Contracted owns the report without declaring (a Contracted build older than the capacity beside a new Core and UI).
    private static void UndeclaredCapacityHandsBackAboveFour(Action<bool, string> check)
    {
        for (int mode = 0; mode < 2; mode++)
        {
            Reset();
            HUDManager previousHud = HUDManager.Instance;
            HUDManager hud = CrewHud(5);
            var cues = new List<string>();
            HudSurfaceRenderer report = mode == 0
                ? new CueRecordingRenderer("RoundReport", cues)
                : (HudSurfaceRenderer)new CapacityCueRenderer(HudRoundEndRowCapacity.Max, cues);
            HudThemePackages.Register(RoundEndPackage(HudTheme.Immersive, report, new CueRecordingRenderer("XpRank", cues)));
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            if (mode == 0)
            {
                ContractRoundEndThemeBinding.RegisterOwnership();
            }
            else
            {
                HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, ContractedId, () => true);
                HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, ContractedId, () => true);
            }
            var binding = new ContractRoundEndThemeBinding(null);
            binding.Subscribe();
            try
            {
                Transform endgame = hud.endgameStatsAnimator.transform;
                Transform levelUp = Node("LevelUp", endgame);
                binding.OnFillEndGameStats(endgame, levelUp, true);
                binding.BeginXp(levelUp);
                HudRoundEndState state = ((IHudRoundEndSource)binding.Report.Source).Current;
                check(OwnedByContracted(HudSurface.RoundReport) && HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Default
                        && !binding.Report.IsThemed && !binding.Xp.IsThemed && cues.Count == 0 && state.RowCount == 4,
                    "H3-C37: five filled rows must go to stock, unbound and uncued with four rows imported, when "
                        + (mode == 0 ? "the report renderer declares no row capacity." : "Contracted owns the report without declaring the capacity (an older Contracted)."));
            }
            finally
            {
                binding.Unsubscribe();
                HUDManager.Instance = previousHud;
            }
        }
    }

    // A change mid-report that leaves the report more rows than the renderer now draws (one without the capacity swapped
    // in, or a switch to Hairline) hands it to stock at the change, before anything attaches: the new renderer never holds
    // the eight-row report, switching back keeps it stock, and the next four-row fill binds again.
    private static void CapacityDropMidReportHandsBackBeforeAnyAttach(Action<bool, string> check)
    {
        for (int mode = 0; mode < 2; mode++)
        {
            Reset();
            HUDManager previousHud = HUDManager.Instance;
            HUDManager hud = CrewHud(8);
            var cues = new List<string>();
            var lifecycle = new List<string>();
            var report = new CapacityCueRenderer(HudRoundEndRowCapacity.Max, cues, lifecycle);
            var narrow = new CueRecordingRenderer("Narrow", cues, lifecycle);
            var narrowXp = new CueRecordingRenderer("NarrowXp", cues, lifecycle);
            CardThemePackage immersive = RoundEndPackage(HudTheme.Immersive, report, new CueRecordingRenderer("XpRank", cues, lifecycle));
            HudThemePackages.Register(immersive);
            HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, narrow, narrowXp));
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            ContractRoundEndThemeBinding.RegisterOwnership();
            var binding = new ContractRoundEndThemeBinding(null);
            binding.Subscribe();
            string change = mode == 0 ? "renderer swap" : "switch to Hairline";
            try
            {
                Transform endgame = hud.endgameStatsAnimator.transform;
                Transform levelUp = Node("LevelUp", endgame);
                binding.OnFillEndGameStats(endgame, levelUp, true);
                binding.BeginReveal();
                var source = (HudRoundEndVanillaSource)binding.Report.Source;
                bool themed = binding.Report.IsThemed && binding.Xp.IsThemed && source.Current.RowCount == 8
                    && !source.HandsReportToStock;
                lifecycle.Clear();
                cues.Clear();

                if (mode == 0)
                {
                    immersive.With(HudSurface.RoundReport, narrow);
                    HudThemePackages.RefreshRenderers();
                }
                else
                {
                    UiThemeState.PublishHudTheme(HudTheme.Hairline);
                }
                check(themed && source.HandsReportToStock && !binding.Report.IsThemed && !binding.Xp.IsThemed
                        && !source.Current.Revealing && narrow.Attachments.Count == 0 && narrowXp.Attachments.Count == 0
                        && string.Join(" ", lifecycle) == "XpRank dispose RoundReport dispose" && cues.Count == 0,
                    $"H3-C38: an eight-row report must go to stock at a {change} to a renderer without the capacity: its reveal ended, XP released before the report, nothing attached to the new renderer (lifecycle '{string.Join(" ", lifecycle)}').");

                if (mode == 0)
                {
                    immersive.With(HudSurface.RoundReport, report);
                    HudThemePackages.RefreshRenderers();
                }
                else
                {
                    UiThemeState.PublishHudTheme(HudTheme.Immersive);
                }
                bool latched = !binding.Report.IsThemed && !binding.Xp.IsThemed && report.Attachments.Count == 1;
                TextMeshProUGUI[] names = hud.statsUIElements.playerNamesText;
                for (int slot = 4; slot < names.Length; slot++)
                    names[slot].text = string.Empty;
                binding.OnFillEndGameStats(endgame, levelUp, true);
                check(latched && binding.Report.IsThemed && binding.Xp.IsThemed && report.Attachments.Count == 2
                        && narrow.Attachments.Count == 0,
                    $"H3-C38: after the {change}, the declaring renderer coming back must leave the report stock until the next fill, and a four-row fill must bind it again (latched {latched}).");
            }
            finally
            {
                binding.Unsubscribe();
                HUDManager.Instance = previousHud;
            }
        }
    }

    // An eight-slot report HUD with its first rows slots filled and the rest blank.
    private static HUDManager CrewHud(int rows)
    {
        HUDManager hud = RoundEndSourceChecks.MakeHud(8);
        TextMeshProUGUI[] names = hud.statsUIElements.playerNamesText;
        for (int slot = 0; slot < names.Length; slot++)
            names[slot].text = slot < rows ? "Crew " + slot : string.Empty;
        return hud;
    }

    // Y4NGZUpgrades replaces SetPlayerLevel, so Contracted's replay never runs the original and the
    // level-up postfix never begins the XP box: the report fill arms it.
    private static void FillArmsXpWithoutLevelUp(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var endgame = new Transform();
        var levelUp = new Transform();

        binding.OnFillEndGameStats(endgame, levelUp, ranOriginal: true);
        binding.EndXp();
        check(binding.Xp.IsThemed && xp.Attachments.Count == 1 && ReferenceEquals(xp.Attachments[0].Root, levelUp)
            && string.Join(" ", cues) == "RoundReport:Show XpRank:Show XpRank:Advance XpRank:Hide RoundReport:Hide",
            "H3-C9: with no level-up run the fill must still bind the XP box and play exactly one XP Show, then EndXp its XP Advance and (#1523 G3l) XP Hide, then (#1523 R1) report Hide, got '" + string.Join(" ", cues) + "'.");

        // A level-up that does run on the box the fill armed: never re-arm a frame already revealing.
        cues.Clear();
        binding.BeginXp(levelUp);
        check(xp.Attachments.Count == 1 && xp.Attachments[0].Disposals == 0 && string.Join(" ", cues) == "RoundReport:Advance",
            "H3-C9: a level-up on the XP box the fill bound must play report Advance and no second XP Show, got '" + string.Join(" ", cues) + "'.");

        // A level-up on a box the fill did not bind binds it and arms it once.
        cues.Clear();
        var otherLevelUp = new Transform();
        binding.BeginXp(otherLevelUp);
        check(xp.Attachments.Count == 2 && xp.Attachments[0].Disposals == 1 && ReferenceEquals(xp.Attachments[1].Root, otherLevelUp)
            && string.Join(" ", cues) == "RoundReport:Advance XpRank:Show",
            "H3-C9: a level-up on a new XP root must bind it and play report Advance, then XP Show once, got '" + string.Join(" ", cues) + "'.");
        binding.Unsubscribe();
    }

    // #1523 G3l and R1: XP hand-back ends the whole round-end presentation. Advance settles the theme's XP frame;
    // XP Hide, then report Hide, take both Hairline tenants out even if vanilla leaves either page visible.
    private static void EndXpHandsTheXpBoxBack(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var levelUp = new Transform();
        binding.BeginReport(new Transform(), levelUp);
        binding.BeginXp(levelUp);
        bool armed = string.Join(" ", cues) == "RoundReport:Show XpRank:Show RoundReport:Advance";
        cues.Clear();

        binding.EndXp();
        check(armed && binding.Xp.IsThemed && xp.Attachments.Count == 1 && xp.Attachments[0].Disposals == 0
            && report.Attachments.Count == 1 && report.Attachments[0].Disposals == 0
            && string.Join(" ", cues) == "XpRank:Advance XpRank:Hide RoundReport:Hide",
            "G3l-C1: #1523 R1 EndXp must play XP Advance, then XP Hide, then report Hide, dispose neither attachment and keep the XP box themed, got '"
            + string.Join(" ", cues) + "'.");
        binding.Unsubscribe();
    }

    private static void EndXpEndsBothTenantsAndTheNextRoundRearms(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var endgame = new Transform();
        var levelUp = new Transform();
        const string roundCues = "RoundReport:Show XpRank:Show RoundReport:Advance XpRank:Advance XpRank:Hide RoundReport:Hide";

        binding.BeginReport(endgame, levelUp);
        binding.BeginXp(levelUp);
        binding.EndXp();
        check(report.Attachments[0].LastCue == HudMotionCue.Hide && xp.Attachments[0].LastCue == HudMotionCue.Hide
            && string.Join(" ", cues) == roundCues,
            "R1-C1: #1523 R1 EndXp must leave both tenants' last cue Hide, ordered report Show, XP Show, report Advance, XP Advance, XP Hide, report Hide.");

        binding.BeginReport(endgame, levelUp);
        check(report.Attachments[0].LastCue == HudMotionCue.Show && xp.Attachments[0].LastCue == HudMotionCue.Show
            && string.Join(" ", cues) == roundCues + " RoundReport:Show XpRank:Show",
            "R1-C1: #1523 R1 the next round's BeginReport must re-arm the ended report and XP tenants with Show, report first.");
        binding.BeginXp(levelUp);
        binding.EndXp();
        check(report.Attachments.Count == 1 && xp.Attachments.Count == 1
            && report.Attachments[0].Disposals == 0 && xp.Attachments[0].Disposals == 0
            && report.Attachments[0].LastCue == HudMotionCue.Hide && xp.Attachments[0].LastCue == HudMotionCue.Hide
            && string.Join(" ", cues) == roundCues + " " + roundCues,
            "R1-C1: #1523 R1 two rounds must keep the same attachments, replay the complete cue order and finish each with XP Hide then report Hide.");
        binding.Unsubscribe();
    }

    private static void FinishedVanillaRoundDoesNotReplayOnHairlineSwitch(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        var endgame = new Transform();
        var levelUp = new Transform();
        binding.BeginReport(endgame, levelUp);
        binding.BeginXp(levelUp);
        binding.EndXp();
        bool vanillaEnded = report.Attachments.Count == 0 && xp.Attachments.Count == 0 && cues.Count == 0;

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(vanillaEnded && binding.Report.IsThemed && binding.Xp.IsThemed
            && report.Attachments.Count == 1 && xp.Attachments.Count == 1
            && ReferenceEquals(report.Attachments[0].Root, endgame) && ReferenceEquals(xp.Attachments[0].Root, levelUp)
            && report.Attachments[0].LastCue == null && xp.Attachments[0].LastCue == null && cues.Count == 0,
            "R1-C2: #1523 R1 switching a finished Vanilla round to Hairline must attach to the kept roots without Show or any other replayed cue.");
        binding.Unsubscribe();
    }

    private static void EndXpHidesTheRealCardOverHeldPages(Action<bool, string> check)
    {
        Reset();
        UnityEngine.Object.EndFrame();
        HUDManager previousHud = HUDManager.Instance;
        HUDManager.Instance = null;
        Transform canvas = Node("Canvas", null);
        Transform endgame = Node("EndgameStats", canvas);
        CanvasGroup textPage = Node("Text", endgame).gameObject.AddComponent<CanvasGroup>();
        Transform levelUp = Node("LevelUp", endgame);
        CanvasGroup xpPage = levelUp.gameObject.AddComponent<CanvasGroup>();
        xpPage.alpha = 0f;
        var source = new RoundEndPrefabSource(BuildRoundEndPrefab());
        var report = new HudRoundEndPrefabRenderer(source, HudRoundEndPanel.Report,
            root => root, root => root.Find("Text"), null, true);
        var xp = new HudRoundEndPrefabRenderer(source, HudRoundEndPanel.XpRank,
            root => root.parent, null, null, true);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(null);
        binding.Subscribe();
        try
        {
            binding.BeginReport(endgame, levelUp);
            Transform card = canvas.Find(HudPrefabContract.RoundEnd);
            if (card == null)
            {
                check(false, "R1-C3: #1523 R1 the real round-end renderers must create one shared card before testing XP hand-back.");
                return;
            }

            Transform relayRoot = canvas.Find("Y4NGZ_RoundEndRelay");
            HudRoundEndCardRelay relay = relayRoot == null ? null : relayRoot.GetComponent<HudRoundEndCardRelay>();
            Animator animator = card.GetComponent<Animator>();
            CanvasGroup rootGroup = card.GetComponent<CanvasGroup>();
            if (relay == null || animator == null || rootGroup == null)
            {
                check(false, "R1-C3: #1523 R1 the real card must plant its relay beside the instance and carry its Animator and root CanvasGroup.");
                return;
            }
            relay.LateUpdate();
            bool reportShown = string.Join(",", animator.Calls) == "Play:Hidden,Show";
            // The stub records cues but does not evaluate clips: supply the Show clip's completed pose.
            animator.CurrentState = "Shown";
            rootGroup.alpha = 1f;
            binding.BeginXp(levelUp);
            xpPage.alpha = 1f;
            relay.LateUpdate();
            var reportTenant = binding.Report.Attachment as HudRoundEndTenant;
            var xpTenant = binding.Xp.Attachment as HudRoundEndTenant;
            bool bothEligible = reportTenant != null && xpTenant != null
                && reportTenant.EligibleRead && xpTenant.EligibleRead && rootGroup.alpha == 1f;

            binding.EndXp();
            relay.LateUpdate();
            // Hidden has no motion and writes no alpha. Leave the drawn root untouched when it settles.
            animator.CurrentState = "Hidden";
            relay.LateUpdate();
            relay.LateUpdate();
            check(reportShown && bothEligible && reportTenant.CueHidden && xpTenant.CueHidden
                && !reportTenant.EligibleRead && !xpTenant.EligibleRead
                && textPage.alpha == 1f && xpPage.alpha == 1f && rootGroup.alpha == 0f
                && string.Join(",", animator.Calls) == "Play:Hidden,Show,Advance,Hide",
                "R1-C3: #1523 R1 EndXp must hide both real tenants and leave the shared card at alpha 0 in motionless Hidden while the Text and LevelUp pages remain at alpha 1, without another Show or Advance.");
        }
        finally
        {
            binding.Unsubscribe();
            UnityEngine.Object.EndFrame();
            HUDManager.Instance = previousHud;
        }
    }

    // #1523 R2: the themed title of "BLACKOUT AUDIT · SUCCESSFUL" (its outcome moves to the stamp) and vanilla's header.
    private const string ContractedTitle = "BLACKOUT AUDIT";
    private const string VanillaTitle = "PERFORMANCE REPORT";

    // #1523 R2: vanilla makes the ship ready to land about 14.7 s after the round's end, while Contracted's report or its
    // hand-off to the XP box can still be on screen. While the hand-off owns the screen the teardown must leave the card's
    // data alone, and EndXp only drops the rebuild candidate: clearing the source would raise Changed and repaint the card
    // with vanilla's report during its Hide.
    private static void ShipReadyDuringTheHandOffKeepsTheReportThroughEndXp(Action<bool, string> check)
    {
        using (var f = new ShipReadyFixture())
        {
            if (!f.Ready(check, "R2-C1"))
                return;

            int changes = 0;
            Action counted = () => changes++;
            f.Source.Changed += counted;
            f.Binding.ClearReportOverrideOrDefer(handOffInFlight: true);
            f.Source.Changed -= counted;
            f.Relay.LateUpdate();
            string cardTitle = f.CardTitle;
            string cardOutcome = f.CardOutcome;
            check(cardTitle == ContractedTitle && cardOutcome == "SUCCESSFUL",
                "R2-C1: ship-ready during hand-off repainted the card with the vanilla title '" + cardTitle
                + "' (outcome stamp '" + cardOutcome + "').");
            check(f.Source.Current.Title == ContractedTitle && ReferenceEquals(f.Binding.PublishedReport, f.Report)
                    && f.Binding.PublishedBoxes != null && changes == 0,
                "R2-C1: ship-ready during hand-off dropped Contracted's report: source title '" + f.Source.Current.Title
                + "', published report kept " + ReferenceEquals(f.Binding.PublishedReport, f.Report)
                + ", source Changed raised " + changes + " time(s).");

            // The XP window hands the screen back.
            changes = 0;
            f.Source.Changed += counted;
            f.Binding.EndXp();
            f.Source.Changed -= counted;
            f.Relay.LateUpdate();
            cardTitle = f.CardTitle;
            cardOutcome = f.CardOutcome;
            check(changes == 0 && cardTitle == ContractedTitle && cardOutcome == "SUCCESSFUL"
                    && f.Source.Current.Title == ContractedTitle,
                "R2-C2: EndXp repainted the card with '" + cardTitle + "' (outcome stamp '" + cardOutcome
                + "') during its Hide (source Changed raised " + changes + ").");
            check(f.ReportTenant.CueHidden && f.XpTenant.CueHidden,
                "R2-C2: EndXp left a tenant shown: report hidden " + f.ReportTenant.CueHidden + ", XP hidden "
                + f.XpTenant.CueHidden + ".");
            check(f.Binding.PublishedReport == null && f.Binding.PublishedBoxes == null && f.Binding.ReportFor(f.Endgame) == null,
                "R2-C2: EndXp kept the deferred report as a rebuild candidate.");
        }
    }

    // #1523 R2: with no hand-off in flight (the report never showed, or was already handed back) nothing is on screen to
    // protect, so ship-ready-to-land clears at once and a later EndXp has nothing left to clear.
    private static void ShipReadyWithoutAHandOffClearsAtOnce(Action<bool, string> check)
    {
        using (var f = new ShipReadyFixture())
        {
            if (!f.Ready(check, "R2-C3"))
                return;

            int changes = 0;
            Action counted = () => changes++;
            f.Source.Changed += counted;
            f.Binding.ClearReportOverrideOrDefer(handOffInFlight: false);
            string title = f.Source.Current.Title;
            bool kept = f.Binding.PublishedReport != null;
            int atClear = changes;
            f.Binding.EndXp();
            f.Source.Changed -= counted;
            check(title == VanillaTitle && !kept && atClear == 1,
                "R2-C3: ship-ready with no hand-off in flight must clear at once: source title '" + title
                + "', published report kept " + kept + ", source Changed raised " + atClear + " time(s).");
            check(changes == atClear,
                "R2-C3: a later EndXp cleared an already cleared report again; source Changed raised "
                + (changes - atClear) + " more time(s).");
        }
    }

    // #1523 R2: the source keeps last round's deferred override after EndXp, so the next round's fill must drop it before it
    // reads vanilla's report; otherwise the next round, which may have no contract, opens on last round's title and stamp.
    private static void NextFillDropsLastRoundsDeferredReport(Action<bool, string> check)
    {
        using (var f = new ShipReadyFixture())
        {
            if (!f.Ready(check, "R2-C4"))
                return;

            f.Binding.ClearReportOverrideOrDefer(handOffInFlight: true);
            f.Binding.EndXp();
            f.Relay.LateUpdate();
            if (f.Source.Current.Title != ContractedTitle)
            {
                check(false, "R2-C4: #1523 R2 last round's deferred override must still be on the source after EndXp, got '"
                    + f.Source.Current.Title + "'.");
                return;
            }

            // The next round's FillEndGameStats on the same HUD, before Contracted publishes anything.
            f.Binding.OnFillEndGameStats(f.Endgame, f.LevelUp, true);
            f.Relay.LateUpdate();
            HudRoundEndState state = f.Source.Current;
            string cardTitle = f.CardTitle;
            bool vanillaFooter = state.FooterCells.Count == 1 && state.FooterCells[0].Label == "COLLECTED";
            check(state.Title == VanillaTitle && string.IsNullOrEmpty(state.Outcome) && state.GradeOverride == null
                    && vanillaFooter && cardTitle == VanillaTitle && f.CardOutcome == null,
                "R2-C4: last round's deferred report leaked into the next round's fill: title '" + state.Title + "', outcome '"
                + state.Outcome + "', grade override '" + state.GradeOverride + "', footer cells " + state.FooterCells.Count
                + ", card title '" + cardTitle + "', card stamp '" + f.CardOutcome + "'.");
        }
    }

    // #1523 R2: a deferral whose hand-off XpHandoff.Reset ended without EndXp must not outlive the round. Another mod's
    // prefix may skip the next round's fill (no ClearReportOverride), yet Contracted still publishes that round's report;
    // a stale flag would make that round's EndXp drop its rebuild candidate.
    private static void SkippedFillEndsAStaleDeferral(Action<bool, string> check)
    {
        using (var f = new ShipReadyFixture())
        {
            if (!f.Ready(check, "R2-C5"))
                return;

            f.Binding.ClearReportOverrideOrDefer(handOffInFlight: true);
            f.Binding.OnFillEndGameStats(f.Endgame, f.LevelUp, ranOriginal: false);
            ContractPerformanceReportData next = f.PublishNextRound();
            f.Binding.EndXp();
            check(ReferenceEquals(f.Binding.PublishedReport, next) && f.Binding.PublishedBoxes != null
                    && ReferenceEquals(f.Binding.ReportFor(f.Endgame), next),
                "R2-C5: a stale deferral from last round dropped this round's report at its EndXp (skipped fill).");
        }
    }

    // #1523 R2: any clear (disconnect, Restore, cancel) ends a pending deferral, so the next report survives its EndXp.
    private static void ClearEndsAPendingDeferral(Action<bool, string> check)
    {
        using (var f = new ShipReadyFixture())
        {
            if (!f.Ready(check, "R2-C6"))
                return;

            f.Binding.ClearReportOverrideOrDefer(handOffInFlight: true);
            f.Binding.ClearReportOverride();
            ContractPerformanceReportData next = f.PublishNextRound();
            f.Binding.EndXp();
            check(ReferenceEquals(f.Binding.PublishedReport, next) && f.Binding.PublishedBoxes != null
                    && ReferenceEquals(f.Binding.ReportFor(f.Endgame), next),
                "R2-C6: ClearReportOverride left the deferral set, so this round's EndXp dropped its report.");
        }
    }

    // #1523 R2: one round on the real card under a Hairline package: the stats fill, Contracted's published report, then
    // the hand-off to the XP box with both vanilla pages on screen. Disposing drops the card and restores the HUD.
    private sealed class ShipReadyFixture : IDisposable
    {
        internal readonly ContractRoundEndThemeBinding Binding = new ContractRoundEndThemeBinding(null);
        internal readonly ContractPerformanceReportData Report;
        internal readonly Transform Endgame;
        internal readonly Transform LevelUp;
        internal readonly IHudRoundEndSource Source;
        internal readonly Transform Card;
        internal readonly HudRoundEndCardRelay Relay;
        internal readonly HudRoundEndTenant ReportTenant;
        internal readonly HudRoundEndTenant XpTenant;
        private readonly HUDManager _previousHud;

        internal ShipReadyFixture()
        {
            Reset();
            UnityEngine.Object.EndFrame();
            _previousHud = HUDManager.Instance;
            HUDManager hud = RoundEndSourceChecks.MakeHud();
            Transform canvas = Node("Canvas", null);
            Endgame = hud.endgameStatsAnimator.transform;
            Endgame.SetParent(canvas, false);
            LevelUp = Node("LevelUp", Endgame);
            CanvasGroup xpPage = LevelUp.gameObject.AddComponent<CanvasGroup>();
            xpPage.alpha = 0f;
            var prefabs = new RoundEndPrefabSource(BuildRoundEndPrefab());
            HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline,
                new HudRoundEndPrefabRenderer(prefabs, HudRoundEndPanel.Report, root => root, root => root.Find("Text"), null, true),
                new HudRoundEndPrefabRenderer(prefabs, HudRoundEndPanel.XpRank, root => root.parent, null, null, true)));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            ContractRoundEndThemeBinding.RegisterOwnership();
            Binding.Subscribe();
            Source = (IHudRoundEndSource)Binding.Report.Source;

            Binding.OnFillEndGameStats(Endgame, LevelUp, true);
            Report = RoundEndSourceChecks.MakeReport();
            Report.HasContract = true;
            Report.Completed = true;
            Report.Title = "BLACKOUT AUDIT \u00B7 SUCCESSFUL";
            Binding.PublishReport(Report, Report.Title, null, RoundEndSourceChecks.BuildBoxes(Report));
            Card = canvas.Find(HudPrefabContract.RoundEnd);
            Transform relayRoot = canvas.Find("Y4NGZ_RoundEndRelay");
            Relay = relayRoot == null ? null : relayRoot.GetComponent<HudRoundEndCardRelay>();
            ReportTenant = Binding.Report.Attachment as HudRoundEndTenant;
            XpTenant = Binding.Xp.Attachment as HudRoundEndTenant;
            if (Relay == null)
                return;

            Relay.LateUpdate();
            Binding.BeginXp(LevelUp);
            xpPage.alpha = 1f;
            Relay.LateUpdate();
        }

        internal string CardTitle => Card.Find(HudPrefabContract.RoundEndPath.Title).GetComponent<TextMeshProUGUI>().text;

        // The stamp's text while it shows, else null.
        internal string CardOutcome
        {
            get
            {
                Transform stamp = Card.Find(HudPrefabContract.RoundEndPath.Outcome);
                return stamp.gameObject.activeSelf ? stamp.GetComponent<TextMeshProUGUI>().text : null;
            }
        }

        // A row starts from Contracted's report on the real card, or it would pass on nothing.
        internal bool Ready(Action<bool, string> check, string row)
        {
            string title = Card != null ? CardTitle : null;
            bool ready = Relay != null && ReportTenant != null && XpTenant != null
                && title == ContractedTitle && Source.Current.Title == ContractedTitle;
            if (!ready)
                check(false, row + ": #1523 R2 the real card must show Contracted's published title '" + ContractedTitle
                    + "' with its relay and both tenants before ship-ready-to-land, got '" + title + "'.");
            return ready;
        }

        // The next round's report, published on the same HUD without a fill that ran.
        internal ContractPerformanceReportData PublishNextRound()
        {
            ContractPerformanceReportData next = RoundEndSourceChecks.MakeReport();
            next.HasContract = true;
            next.Completed = false;
            next.Title = "NIGHT SHIFT AUDIT \u00B7 FAILURE";
            Binding.PublishReport(next, next.Title, null, RoundEndSourceChecks.BuildBoxes(next));
            return next;
        }

        public void Dispose()
        {
            Binding.Unsubscribe();
            UnityEngine.Object.EndFrame();
            HUDManager.Instance = _previousHud;
        }
    }

    // Build the same complete contract fixture as HudCoreCompatibilityRegression, not a production asset.
    private static GameObject BuildRoundEndPrefab()
    {
        var prefab = new GameObject(HudPrefabContract.RoundEnd);
        foreach (HudPrefabBindPoint point in HudPrefabContract.BindPoints(HudPrefabContract.RoundEnd))
        {
            Transform node = prefab.transform;
            if (point.Path.Length != 0)
            {
                foreach (string name in point.Path.Split('/'))
                    node = node.Find(name) ?? Node(name, node);
            }
            foreach (string component in point.Components)
            {
                switch (component)
                {
                    case "UnityEngine.RectTransform":
                        break;
                    case "UnityEngine.CanvasGroup":
                        node.gameObject.AddComponent<CanvasGroup>();
                        break;
                    case "UnityEngine.UI.Image":
                        node.gameObject.AddComponent<Image>();
                        break;
                    case "TMPro.TextMeshProUGUI":
                        node.gameObject.AddComponent<TextMeshProUGUI>();
                        break;
                    case "UnityEngine.UI.HorizontalLayoutGroup":
                        node.gameObject.AddComponent<HorizontalLayoutGroup>();
                        break;
                    default:
                        throw new InvalidOperationException("R1-C3: no round-end fixture stub for " + component);
                }
            }
        }
        var parameters = new List<AnimatorControllerParameter>();
        foreach (HudPrefabParameter parameter in HudPrefabContract.RequiredParameters(HudPrefabContract.RoundEnd))
            parameters.Add(new AnimatorControllerParameter { name = parameter.Name, type = (AnimatorControllerParameterType)(int)parameter.Type });
        Animator animator = prefab.AddComponent<Animator>();
        animator.parameters = parameters.ToArray();
        animator.runtimeAnimatorController = new RuntimeAnimatorController();
        animator.States.AddRange(new[] { "Hidden", "Show", "Shown", "Hide", "Advance" });
        animator.CurrentState = "Shown";
        return prefab;
    }

    private sealed class RoundEndPrefabSource : IHudPrefabSource
    {
        private readonly GameObject _prefab;

        internal RoundEndPrefabSource(GameObject prefab) => _prefab = prefab;

        public IHudPrefabLease Rent() => new Lease(_prefab);

        private sealed class Lease : IHudPrefabLease
        {
            internal Lease(GameObject prefab) => Prefab = prefab;

            public GameObject Prefab { get; private set; }

            public void Dispose() => Prefab = null;
        }
    }

    // The report hierarchy as a theme decorates it: chrome under EndgameStats/BGBoxes and a footer
    // cell under Text/QuotaNumerator, beside Contracted's own ledger row.
    private static void ThemeChromeIsNotVanillaReport(Action<bool, string> check)
    {
        Transform endgame = Node("EndgameStats", null);
        Transform bgBoxes = Node("BGBoxes", endgame);
        Transform lines = Node("Lines", endgame);
        Transform frame = Node("Y4NGZ_ThemeFrame", bgBoxes);
        Transform fill = Node("Fill", frame);
        Transform text = Node("Text", endgame);
        Transform numerator = Node("QuotaNumerator", text);
        Transform footerCell = Node("Y4NGZ_HairlineRoundEndCell", numerator);
        Transform row = Node("LGU_ContractPerformanceQuotaSummaryRow", endgame);
        Transform rowChild = Node("Heading", row);

        check(PerformanceReportCustomSubtree.Contains(frame) && PerformanceReportCustomSubtree.Contains(fill)
            && PerformanceReportCustomSubtree.Contains(footerCell),
            "H3-C6: a theme's Y4NGZ_ round-end chrome, and everything under it, must be skipped by the report's walks.");
        check(!PerformanceReportCustomSubtree.Contains(endgame) && !PerformanceReportCustomSubtree.Contains(bgBoxes)
            && !PerformanceReportCustomSubtree.Contains(lines) && !PerformanceReportCustomSubtree.Contains(text)
            && !PerformanceReportCustomSubtree.Contains(numerator),
            "H3-C6: the vanilla objects the chrome hangs under must stay vanilla, so the row still measures BGBoxes and Lines and hides the bottom-row texts.");
        check(PerformanceReportCustomSubtree.Contains(row) && PerformanceReportCustomSubtree.Contains(rowChild),
            "H3-C6: Contracted's ledger row and its children must stay skipped.");
        check(!PerformanceReportCustomSubtree.Contains(Node("LGU_Elsewhere", endgame))
            && !PerformanceReportCustomSubtree.Contains(Node("y4ngz_lowercase", endgame))
            && !PerformanceReportCustomSubtree.Contains(null),
            "H3-C6: only the row's exact name and the ordinal Y4NGZ_ prefix are custom; another LGU_ name, a lower-case prefix and no transform are not.");
    }

    private static Transform Node(string name, Transform parent)
    {
        var node = new GameObject(name).transform;
        node.SetParent(parent, false);
        return node;
    }

    private static void ThrowingCueKeepsTheRoundEnd(Action<bool, string> check)
    {
        Reset();
        var cues = new List<string>();
        var warnings = new List<string>();
        var report = new CueRecordingRenderer("RoundReport", cues, throwOnPlay: true);
        var xp = new CueRecordingRenderer("XpRank", cues);
        HudThemePackages.Register(RoundEndPackage(HudTheme.Hairline, report, xp));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractRoundEndThemeBinding.RegisterOwnership();
        var binding = new ContractRoundEndThemeBinding(warnings.Add);
        binding.Subscribe();
        bool threw = false;
        try
        {
            var levelUp = new Transform();
            binding.BeginReport(new Transform(), levelUp);
            binding.BeginXp(levelUp);
            binding.EndXp();
        }
        catch (Exception)
        {
            threw = true;
        }

        check(!threw && binding.Report.IsThemed && binding.Xp.IsThemed
            && string.Join(" ", cues) == "XpRank:Show XpRank:Advance XpRank:Hide",
            "H3-C7: a report attachment whose cues throw must not break the round end; the XP box still binds and plays.");
        check(warnings.Count == 1 && warnings[0].Contains("RoundReport"),
            "H3-C7: a throwing surface must log exactly one warning for the session, naming the surface.");
        binding.Unsubscribe();
    }
}

// A round-end renderer whose attachments journal their cues (as "<name>:<cue>") and, with a
// lifecycle log, each attach and dispose by name.
internal sealed class CueRecordingRenderer : HudSurfaceRenderer
{
    private readonly string _name;
    private readonly List<string> _cues;
    private readonly List<string> _lifecycle;
    private readonly bool _throwOnPlay;

    internal CueRecordingRenderer(string name, List<string> cues, List<string> lifecycle = null, bool throwOnPlay = false)
    {
        _name = name;
        _cues = cues;
        _lifecycle = lifecycle;
        _throwOnPlay = throwOnPlay;
    }

    internal readonly List<CueRecordingAttachment> Attachments = new List<CueRecordingAttachment>();

    public override HudSurfaceAttachment Attach(Transform root)
    {
        _lifecycle?.Add(_name + " attach");
        var attachment = new CueRecordingAttachment(root, _name, _cues, _lifecycle, _throwOnPlay);
        Attachments.Add(attachment);
        return attachment;
    }
}

internal sealed class CueRecordingAttachment : HudSurfaceAttachment
{
    private readonly string _name;
    private readonly List<string> _cues;
    private readonly List<string> _lifecycle;
    private readonly bool _throwOnPlay;

    internal CueRecordingAttachment(Transform root, string name, List<string> cues, List<string> lifecycle, bool throwOnPlay)
    {
        Root = root;
        _name = name;
        _cues = cues;
        _lifecycle = lifecycle;
        _throwOnPlay = throwOnPlay;
    }

    internal Transform Root { get; }

    internal int Disposals { get; private set; }

    internal int Refreshes { get; private set; }

    internal HudMotionCue? LastCue { get; private set; }

    public override float Play(HudMotionCue cue)
    {
        if (_throwOnPlay)
            throw new InvalidOperationException("cue failed");
        _cues?.Add(_name + ":" + cue);
        LastCue = cue;
        return 0.5f;
    }

    public override void Refresh() => Refreshes++;

    public override void Dispose()
    {
        Disposals++;
        _lifecycle?.Add(_name + " dispose");
    }
}

// A round report renderer declaring how many rows it draws, as Immersive's does; its attachments journal like
// CueRecordingRenderer's, named RoundReport.
internal sealed class CapacityCueRenderer : HudSurfaceRenderer, IHudRoundEndRowCapacity
{
    private readonly CueRecordingRenderer _journal;

    internal CapacityCueRenderer(int maxReportRows, List<string> cues, List<string> lifecycle = null)
    {
        MaxReportRows = maxReportRows;
        _journal = new CueRecordingRenderer("RoundReport", cues, lifecycle);
    }

    public int MaxReportRows { get; }

    internal List<CueRecordingAttachment> Attachments => _journal.Attachments;

    public override HudSurfaceAttachment Attach(Transform root) => _journal.Attach(root);
}
