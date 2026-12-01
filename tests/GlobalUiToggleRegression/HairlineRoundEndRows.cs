using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (H3, G3b): Y4NGZUI's round-end call sites off-engine. <see cref="RoundEndThemeSlots"/> runs for
    /// real against Core's ownership resolver, package registry and theme slots, wired to
    /// <see cref="HudThemePackages.Changed"/> and <see cref="HudSurfaceOwnership.OwnershipChanged"/>
    /// the way the plugin wires it, with Core's real round-end source over a stub HUD (#1882: its report arrays grown
    /// past four, as MoreCompany grows them). The real Hairline round-end renderers
    /// (Core's RoundEnd prefab card) need Unity, so a recording package with one cached renderer per
    /// round-end surface stands in and journals every cue and refresh the call sites send, every attach
    /// and dispose, and the source each attachment receives.
    /// </summary>
    internal static class HairlineRoundEndRows
    {
        private const string ContractedId = "com.y4ngz.company";

        private static readonly HudSurface[] RoundEndSurfaces =
        {
            HudSurface.RoundReport, HudSurface.XpRank, HudSurface.Fines, HudSurface.Quota,
        };

        // FillEndGameStats, SetPlayerLevel, ApplyPenalty, DisplayDaysLeft(2), DisplayNewDeadline:
        // every cue and refresh the call sites send for one report-to-new-quota sequence. The XP box
        // is armed with the report, so SetPlayerLevel only hands the report over.
        private const string FullSequenceJournal =
            "RoundReport:Refresh RoundReport:Show XpRank:Show RoundReport:Advance XpRank:Advance "
            + "Fines:Show Fines:Advance Quota:Refresh Quota:Show Quota:Refresh Quota:Advance";

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                EachCallSiteBindsItsPageOnceAndCuesIt(assert);
                ContractedKeepsTheReportAndXpPages(assert);
                FullSequenceCuesInVanillaOrder(assert);
                VanillaAttachesNothing(assert);
                HotSwitchReleasesAndReattachesTheSamePages(assert);
                FiredScreenIsTheQuotaSurfacesSecondView(assert);
                SkippedVanillaCallsBindAndCueNothing(assert);
                OwnershipToAKnownOwnerReleasesReportAndXp(assert);
                XpPageArmsWithTheReportWhenSetPlayerLevelIsReplaced(assert);
                ThemeOffAndTeardownReleaseEveryRoundEndPage(assert);
                // #1882: a report with more filled stock rows than the card draws goes back to stock.
                OverflowingReportLeavesReportXpAndFinesToStock(assert);
                FourRowReportBindsAsBefore(assert);
                StockReportHoldsUntilTheNextFill(assert);
                HotSwitchMidStockReportAttachesNothing(assert);
                ReportlessRoundAfterOverflowThemesFines(assert);
                ReportlessRoundAfterRejoinThemesNewFines(assert);
                RoundEndingBeforeFillKeepsReportDecision(assert);
                SkippedFillKeepsTheSourceReportDecision(assert);
                SkippedFillReleasesFinesThemedSinceReport(assert);
                NextReportDecidesAgain(assert);
                VanillaOverflowAttachesNothing(assert);
            }
            finally
            {
                Reset();
                // Later rows publish Hairline: restore the suite's stub package.
                TestThemePackages.InstallCustomThemes();
            }
        }

        private static void EachCallSiteBindsItsPageOnceAndCuesIt(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.Slots.OnReportFilled(round.Endgame, round.LevelUp, true);
            var report = round.Slots.Report.Attachment as RecordingAttachment;
            var xp = round.Slots.Xp.Attachment as RecordingAttachment;
            assert(round.Journal.AttachesFor(HudSurface.RoundReport) == 1 && report != null
                && ReferenceEquals(report.Root, round.Endgame) && ReferenceEquals(round.Slots.Report.Root, round.Endgame)
                && report.Events == "Refresh Show",
                $"H3-R1: FillEndGameStats must bind the report to EndgameStats once, refresh it and play Show (events '{report?.Events}').");
            assert(round.Journal.AttachesFor(HudSurface.XpRank) == 1 && xp != null && xp.Surface == HudSurface.XpRank
                && ReferenceEquals(xp.Root, round.LevelUp) && xp.Events == "Show",
                $"H3-R1: FillEndGameStats must also bind the XP box to LevelUp once and arm it with Show (events '{xp?.Events}').");

            round.Slots.OnLevelSet(round.LevelUp, true);
            assert(round.Journal.AttachesFor(HudSurface.XpRank) == 1 && ReferenceEquals(round.Slots.Xp.Attachment, xp)
                && xp != null && xp.Events == "Show" && report != null && report.Events == "Refresh Show Advance",
                $"H3-R1: SetPlayerLevel must hand the report over (Advance) and neither re-attach nor re-arm the armed XP box "
                + $"(report '{report?.Events}', XP '{xp?.Events}').");

            round.Slots.OnPenaltyApplied(round.Penalty, true);
            RecordingAttachment fines = round.Journal.Last;
            assert(round.Journal.AttachesFor(HudSurface.Fines) == 1 && fines != null && fines.Surface == HudSurface.Fines
                && ReferenceEquals(fines.Root, round.Penalty) && fines.Events == "Show" && xp != null && xp.Events == "Show Advance",
                $"H3-R1: ApplyPenalty must hand the XP box over and bind the fines panel to Penalty once with Show "
                + $"(fines '{fines?.Events}', XP '{xp?.Events}').");

            round.Slots.OnDaysLeftShown(round.ProfitQuota, 3, true);
            round.Slots.OnNewDeadline(round.ProfitQuota, true);
            RecordingAttachment banners = round.Slots.Quota.Attachment as RecordingAttachment;
            assert(round.Journal.AttachesFor(HudSurface.Quota) == 1 && banners != null
                && ReferenceEquals(banners.Root, round.ProfitQuota) && banners.Events == "Refresh Show Refresh Advance",
                $"H3-R1: DisplayDaysLeft and DisplayNewDeadline must share one banners attachment on ProfitQuotaMet, "
                + $"Show then Advance (events '{banners?.Events}').");

            // The next round's report reuses the bound pages: no second attach, the report refreshed and
            // both report and XP armed again.
            round.Slots.OnReportFilled(round.Endgame, round.LevelUp, true);
            assert(round.Journal.Attaches == 4 && report != null && report.Disposals == 0 && xp != null && xp.Disposals == 0
                && report.Events == "Refresh Show Advance Refresh Show" && xp.Events == "Show Advance Show",
                $"H3-R1: the next FillEndGameStats on the same pages must not re-attach; it refreshes the report and arms "
                + $"report and XP again (report '{report?.Events}', XP '{xp?.Events}', attaches {round.Journal.Attaches}).");
        }

        private static void ContractedKeepsTheReportAndXpPages(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline, contractedInstalled: true);
            round.PlayFullSequence();
            round.Slots.OnFiredScreen(round.GameOver, true, true);
            round.Slots.OnFiredScreen(round.GameOver, false, true);
            // A hot switch away and back must not hand the pages to Y4NGZUI either.
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            round.PlayFullSequence();

            assert(HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport) == HudSurfaceOwner.ThirdParty(ContractedId)
                && HudSurfaceOwnership.OwnerOf(HudSurface.XpRank) == HudSurfaceOwner.ThirdParty(ContractedId),
                "H3-R2: precondition: with Contracted registered and loaded it must own RoundReport and XpRank.");
            assert(round.Journal.AttachesFor(HudSurface.RoundReport) == 0 && round.Journal.AttachesFor(HudSurface.XpRank) == 0
                && (object)round.Slots.Report.Root == null && (object)round.Slots.Xp.Root == null
                && !round.Journal.Cues.Contains("RoundReport:") && !round.Journal.Cues.Contains("XpRank:"),
                $"H3-R2: with Contracted present Y4NGZUI must never bind or cue RoundReport or XpRank (cues '{round.Journal.Cues}').");
            // Fines once per theme; Quota twice per theme (the banners and the fired view).
            assert(round.Journal.AttachesFor(HudSurface.Fines) == 2 && round.Journal.AttachesFor(HudSurface.Quota) == 4
                && ReferenceEquals(round.Slots.Fines.Root, round.Penalty)
                && ReferenceEquals(round.Slots.Quota.Root, round.ProfitQuota)
                && ReferenceEquals(round.Slots.Fired.Root, round.GameOver)
                && round.Slots.Fines.IsThemed && round.Slots.Quota.IsThemed && round.Slots.Fired.IsThemed,
                "H3-R2: with Contracted present Y4NGZUI must still bind and theme Fines, the quota banners and the fired screen "
                + "(re-attached once after the hot switch).");
        }

        private static void FullSequenceCuesInVanillaOrder(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.PlayFullSequence();
            assert(round.Journal.Cues == FullSequenceJournal && round.Journal.Attaches == 4,
                $"H3-R3: one round end must journal exactly '{FullSequenceJournal}' over four attaches "
                + $"(got '{round.Journal.Cues}', {round.Journal.Attaches} attaches).");
        }

        private static void VanillaAttachesNothing(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Vanilla);
            round.PlayFullSequence();
            round.Slots.OnFiredScreen(round.GameOver, true, true);
            round.Slots.OnFiredScreen(round.GameOver, false, true);
            assert(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && NoRoundEndRenderer(),
                "H3-R4: precondition: Vanilla must resolve no round-end renderer.");
            assert(round.Journal.Attaches == 0 && round.Journal.Cues.Length == 0
                && !round.Slots.Report.IsThemed && !round.Slots.Xp.IsThemed && !round.Slots.Fines.IsThemed
                && !round.Slots.Quota.IsThemed && !round.Slots.Fired.IsThemed,
                $"H3-R4: under Vanilla the whole round end must attach nothing and cue nothing (cues '{round.Journal.Cues}').");
        }

        private static void HotSwitchReleasesAndReattachesTheSamePages(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            // A fired screen from an earlier run stays bound, like every round-end page.
            round.Slots.OnFiredScreen(round.GameOver, true, true);
            round.Slots.OnFiredScreen(round.GameOver, false, true);
            round.Slots.OnReportFilled(round.Endgame, round.LevelUp, true);
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            round.Slots.OnDaysLeftShown(round.ProfitQuota, 1, true);
            List<RecordingAttachment> first = round.Journal.Snapshot();
            assert(first.Count == 5 && round.Journal.Live == 5,
                "H3-R5: precondition: mid-sequence under Hairline the report, XP, fines, banners and fired pages must be attached.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            bool disposedOnce = true;
            foreach (RecordingAttachment attachment in first)
                disposedOnce &= attachment.Disposals == 1;
            assert(disposedOnce && round.Journal.Live == 0 && round.Journal.Attaches == 5,
                $"H3-R5: Hairline->Vanilla mid-sequence must dispose every bound attachment exactly once and attach nothing "
                + $"(order {round.Journal.Lifecycle}).");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            List<RecordingAttachment> all = round.Journal.Snapshot();
            bool sameRoots = all.Count == 10;
            for (int i = 5; sameRoots && i < all.Count; i++)
                sameRoots = all[i].Disposals == 0 && HasPrevious(first, all[i]);
            disposedOnce = true;
            foreach (RecordingAttachment attachment in first)
                disposedOnce &= attachment.Disposals == 1;
            assert(sameRoots && disposedOnce && round.Journal.Live == 5 && round.Journal.DisposedBeforeReattach(5),
                $"H3-R5: Vanilla->Hairline must re-attach every page to the same root once, after every old attachment was "
                + $"disposed, and never dispose an old one again (order {round.Journal.Lifecycle}).");

            // The rest of the sequence reaches the re-attached banners, not the released ones.
            round.Slots.OnNewDeadline(round.ProfitQuota, true);
            var banners = round.Slots.Quota.Attachment as RecordingAttachment;
            assert(banners != null && !first.Contains(banners) && banners.Events == "Refresh Advance",
                $"H3-R5: after the switch back DisplayNewDeadline must cue the re-attached banners (events '{banners?.Events}').");
        }

        private static void FiredScreenIsTheQuotaSurfacesSecondView(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.Slots.OnDaysLeftShown(round.ProfitQuota, 2, true);
            var banners = round.Slots.Quota.Attachment as RecordingAttachment;

            round.Slots.OnFiredScreen(round.GameOver, true, true);
            var fired = round.Slots.Fired.Attachment as RecordingAttachment;
            assert(fired != null && banners != null && !ReferenceEquals(fired, banners) && fired.Surface == HudSurface.Quota
                && ReferenceEquals(fired.Root, round.GameOver) && ReferenceEquals(banners.Root, round.ProfitQuota)
                && ReferenceEquals(round.Slots.Quota.Root, round.ProfitQuota) && fired.Events == "Refresh Show",
                $"H3-R6: ShowPlayersFiredScreen(true) must bind its own Quota attachment to GameOverScreen, apart from the "
                + $"banners, refresh it and play Show (events '{fired?.Events}').");

            round.Slots.OnFiredScreen(round.GameOver, false, true);
            assert(fired != null && fired.Events == "Refresh Show Advance" && banners != null && banners.Events == "Refresh Show"
                && round.Journal.AttachesFor(HudSurface.Quota) == 2 && fired.Disposals == 0,
                $"H3-R6: ShowPlayersFiredScreen(false) must play Advance on the fired view only and keep it bound "
                + $"(fired '{fired?.Events}', banners '{banners?.Events}').");
        }

        private static void SkippedVanillaCallsBindAndCueNothing(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.PlayFullSequence(ran: false);
            round.Slots.OnFiredScreen(round.GameOver, true, false);
            round.Slots.OnFiredScreen(round.GameOver, false, false);
            assert(round.Journal.Attaches == 0 && round.Journal.Cues.Length == 0
                && (object)round.Slots.Report.Root == null && (object)round.Slots.Xp.Root == null
                && (object)round.Slots.Fines.Root == null && (object)round.Slots.Quota.Root == null
                && (object)round.Slots.Fired.Root == null,
                $"H3-R7: a vanilla call a prefix skipped (__runOriginal false) must bind and cue nothing (cues '{round.Journal.Cues}').");

            // The replay that does run binds as usual; a skipped hand-over still cues nothing.
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            round.Slots.OnDaysLeftShown(round.ProfitQuota, 2, false);
            round.Slots.OnDaysLeftShown(round.ProfitQuota, -1, true);
            assert(round.Journal.Cues == "Fines:Show" && (object)round.Slots.Quota.Root == null,
                $"H3-R7: a skipped DisplayDaysLeft and a negative daysLeft (vanilla shows nothing) must neither advance the "
                + $"fines panel nor bind the banners (cues '{round.Journal.Cues}').");
        }

        private static void OwnershipToAKnownOwnerReleasesReportAndXp(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.Slots.OnReportFilled(round.Endgame, round.LevelUp, true);
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            round.Slots.OnDaysLeftShown(round.ProfitQuota, 2, true);
            var report = round.Slots.Report.Attachment as RecordingAttachment;
            var xp = round.Slots.Xp.Attachment as RecordingAttachment;
            var fines = round.Slots.Fines.Attachment as RecordingAttachment;
            var banners = round.Slots.Quota.Attachment as RecordingAttachment;

            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, ContractedId, () => true);
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, ContractedId, () => true);
            assert(report != null && xp != null && report.Disposals == 1 && xp.Disposals == 1
                && (object)round.Slots.Report.Root == null && (object)round.Slots.Xp.Root == null,
                "H3-R8: an ownership change to a registered owner must unbind RoundReport and XpRank, disposing each once.");
            assert(fines != null && banners != null && fines.Disposals == 0 && banners.Disposals == 0
                && ReferenceEquals(round.Slots.Fines.Attachment, fines) && ReferenceEquals(round.Slots.Quota.Attachment, banners),
                "H3-R8: an ownership change must leave the fines panel and the quota banners bound.");

            round.Slots.OnReportFilled(round.Endgame, round.LevelUp, true);
            round.Slots.OnLevelSet(round.LevelUp, true);
            assert(round.Journal.AttachesFor(HudSurface.RoundReport) == 1 && round.Journal.AttachesFor(HudSurface.XpRank) == 1
                && report != null && report.Disposals == 1,
                "H3-R8: once another owner holds them, later report and XP calls must not bind them again.");
        }

        private static void XpPageArmsWithTheReportWhenSetPlayerLevelIsReplaced(Action<bool, string> assert)
        {
            // Y4NGZUpgrades replaces SetPlayerLevel with a skipping prefix and fills the same LevelUp box.
            var round = new Round(HudTheme.Hairline);
            round.Slots.OnReportFilled(round.Endgame, round.LevelUp, true);
            round.Slots.OnLevelSet(round.LevelUp, false);
            var xp = round.Slots.Xp.Attachment as RecordingAttachment;
            assert(xp != null && ReferenceEquals(xp.Root, round.LevelUp) && round.Journal.AttachesFor(HudSurface.XpRank) == 1
                && round.Journal.CountOf("XpRank:Show") == 1
                && round.Journal.Cues == "RoundReport:Refresh RoundReport:Show XpRank:Show",
                $"H3-R10: with SetPlayerLevel skipped the report fill must still bind the XP box to LevelUp and arm it exactly "
                + $"once, and the skipped call must cue nothing (cues '{round.Journal.Cues}').");

            round.Slots.OnLevelSet(round.LevelUp, true);
            assert(round.Journal.CountOf("XpRank:Show") == 1 && round.Journal.AttachesFor(HudSurface.XpRank) == 1
                && ReferenceEquals(round.Slots.Xp.Attachment, xp) && xp != null && xp.Events == "Show"
                && round.Journal.Cues == "RoundReport:Refresh RoundReport:Show XpRank:Show RoundReport:Advance",
                $"H3-R10: a later SetPlayerLevel that runs must only hand the report over, never play a second XpRank Show "
                + $"(cues '{round.Journal.Cues}').");

            // A report filled without a LevelUp box leaves the XP page to SetPlayerLevel, which binds and arms it once.
            var late = new Round(HudTheme.Hairline);
            late.Slots.OnReportFilled(late.Endgame, null, true);
            late.Slots.OnLevelSet(late.LevelUp, true);
            late.Slots.OnLevelSet(late.LevelUp, true);
            var lateXp = late.Slots.Xp.Attachment as RecordingAttachment;
            assert(lateXp != null && ReferenceEquals(lateXp.Root, late.LevelUp) && lateXp.Events == "Show"
                && late.Journal.AttachesFor(HudSurface.XpRank) == 1,
                $"H3-R10: an XP box the report fill did not arm must be bound and armed once by SetPlayerLevel "
                + $"(events '{lateXp?.Events}').");
        }

        private static void ThemeOffAndTeardownReleaseEveryRoundEndPage(Action<bool, string> assert)
        {
            // (a) HUD Theme = Vanilla mid-report: report and XP armed, fines shown, an earlier fired screen bound.
            var round = new Round(HudTheme.Hairline);
            round.Slots.OnFiredScreen(round.GameOver, true, true);
            round.Slots.OnReportFilled(round.Endgame, round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            round.Slots.OnDaysLeftShown(round.ProfitQuota, 2, true);
            List<RecordingAttachment> bound = round.Journal.Snapshot();
            assert(bound.Count == 5 && round.Journal.Live == 5 && FedTheSource(round),
                "H3-R11: precondition: under Hairline the report, XP, fines and fired pages must be attached with the "
                + "round-end source, and the quota banners without it.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            assert(DisposedOnce(bound) && round.Journal.Live == 0 && NoAttachment(round.Slots) && KeepsTheSource(round),
                $"H3-R11: HUD Theme = Vanilla mid-report must dispose every round-end attachment exactly once, leave no "
                + $"attachment alive and keep the source on its slots (order {round.Journal.Lifecycle}).");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(round.Journal.Live == 5 && FedTheSource(round),
                "H3-R11: switching back to Hairline must re-attach the pages and hand the new attachments the same source.");

            // (b) Plugin teardown (RoundEndThemePatches.Teardown) under Hairline after a whole round end.
            var torn = new Round(HudTheme.Hairline);
            torn.PlayFullSequence();
            torn.Slots.OnFiredScreen(torn.GameOver, true, true);
            bound = torn.Journal.Snapshot();
            torn.Slots.Unbind();
            RoundEndThemeSlots slots = torn.Slots;
            assert(bound.Count == 5 && DisposedOnce(bound) && torn.Journal.Live == 0 && NoAttachment(slots)
                    && (object)slots.Report.Root == null && (object)slots.Xp.Root == null && (object)slots.Fines.Root == null
                    && (object)slots.Quota.Root == null && (object)slots.Fired.Root == null
                    && slots.Report.Source == null && slots.Xp.Source == null && slots.Fines.Source == null
                    && slots.Fired.Source == null,
                $"H3-R11: teardown must dispose every round-end attachment exactly once, forget every root and withdraw "
                + $"the source (order {torn.Journal.Lifecycle}).");

            // Theme changes after teardown reach nothing.
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(torn.Journal.Attaches == 5 && torn.Journal.Live == 0,
                "H3-R11: after teardown a theme switch must attach nothing.");
        }

        // #1882 (A2): an overflowing report (five rows, the least; eight, MoreCompany's full lobby) binds no report, XP or
        // fines page through the whole round end, and a report that overflows after a themed one disposes those three
        // attachments, which releases their stock claims. The quota banners and the fired screen stay themed.
        private static void OverflowingReportLeavesReportXpAndFinesToStock(Action<bool, string> assert)
        {
            foreach (int players in new[] { 5, Round.StockSlots })
            {
                var round = new Round(HudTheme.Hairline);
                round.PlayFullSequence(players);
                round.Slots.OnFiredScreen(round.GameOver, true, true);
                assert(LeftToStock(round.Slots) && round.Journal.AttachesFor(HudSurface.Quota) == 2
                    && round.Slots.Quota.IsThemed && round.Slots.Fired.IsThemed
                    && round.Journal.Cues == "Quota:Refresh Quota:Show Quota:Refresh Quota:Advance Quota:Refresh Quota:Show",
                    $"H3-R14: a report with {players} filled stock rows must bind and cue no report, XP or fines page through "
                    + $"FillEndGameStats, SetPlayerLevel and ApplyPenalty, and still theme the quota banners and the fired "
                    + $"screen (cues '{round.Journal.Cues}').");
            }

            var later = new Round(HudTheme.Hairline);
            later.PlayFullSequence(4);
            List<RecordingAttachment> themed = later.Journal.Snapshot();
            string cued = later.Journal.Cues;
            later.FillReport(Round.StockSlots);
            later.Slots.OnLevelSet(later.LevelUp, true);
            later.Slots.OnPenaltyApplied(later.Penalty, true);
            bool released = themed.Count == 4;
            foreach (RecordingAttachment attachment in themed)
                released &= attachment.Disposals == (attachment.Surface == HudSurface.Quota ? 0 : 1);
            assert(released && LeftToStock(later.Slots) && later.Journal.Cues == cued && later.Journal.Attaches == 4
                && later.Journal.Live == 1,
                $"H3-R14: an overflowing report after a themed one must dispose the report, XP and fines attachments once, "
                + $"releasing their stock claims, and attach and cue nothing new, keeping the banners (order {later.Journal.Lifecycle}).");
        }

        // #1882 (A3): four filled rows, in the first four slots or spread over eight with blanks between, bind and cue
        // every page as before.
        private static void FourRowReportBindsAsBefore(Action<bool, string> assert)
        {
            foreach (int stride in new[] { 1, 2 })
            {
                var round = new Round(HudTheme.Hairline);
                round.PlayFullSequence(4, stride);
                assert(round.Journal.Cues == FullSequenceJournal && round.Journal.Attaches == 4
                    && ReferenceEquals(round.Slots.Report.Root, round.Endgame) && ReferenceEquals(round.Slots.Xp.Root, round.LevelUp)
                    && ReferenceEquals(round.Slots.Fines.Root, round.Penalty),
                    $"H3-R15: a report with four filled stock rows (one in every {stride} of eight slots) must bind and cue "
                    + $"exactly '{FullSequenceJournal}' (got '{round.Journal.Cues}', {round.Journal.Attaches} attaches).");
            }
        }

        // #1882 (A4): the hand-back is decided at the fill: neither the later call sites nor a skipped fill, an ownership
        // change away from Y4NGZUI and back, or a theme switch away and back binds the pages while that report shows.
        private static void StockReportHoldsUntilTheNextFill(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.FillReport(Round.StockSlots);
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.FillReport(4, ran: false);
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            assert(LeftToStock(round.Slots) && round.Journal.Attaches == 0,
                $"H3-R16: after an overflowing fill neither SetPlayerLevel, a skipped fill nor ApplyPenalty may bind the "
                + $"report, XP or fines page (cues '{round.Journal.Cues}').");

            bool contracted = true;
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, ContractedId, () => contracted);
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, ContractedId, () => contracted);
            HudSurfaceOwnership.Resolve();
            contracted = false;
            HudSurfaceOwnership.Resolve();
            bool owned = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.XpRank);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(owned && LeftToStock(round.Slots) && round.Journal.Attaches == 0,
                $"H3-R16: an ownership change away from Y4NGZUI and back, and a theme switch away and back, must not bind the "
                + $"report, XP or fines page of a report on stock (order {round.Journal.Lifecycle}).");
        }

        // #1882 (A4): a report that went to stock stays there while it shows, whichever theme it was filled under. One
        // filled under Vanilla attaches nothing when Hairline is switched to mid-report (the theme sync and the ownership
        // change both reach the slots), and the next four-row fill binds; one filled under Hairline attaches nothing
        // across a switch to Vanilla and back. The quota banners theme as ever.
        private static void HotSwitchMidStockReportAttachesNothing(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Vanilla);
            round.FillReport(Round.StockSlots);
            round.Slots.OnLevelSet(round.LevelUp, true);
            HudSurfaceOwnership.Resolve();
            bool stockOwned = !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            bool owned = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.XpRank);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            round.Slots.OnDaysLeftShown(round.ProfitQuota, 2, true);
            round.Slots.OnNewDeadline(round.ProfitQuota, true);
            assert(stockOwned && owned && NoReportAttach(round.Journal) && NoReportCue(round.Journal.Cues)
                && round.Slots.Quota.IsThemed,
                $"H3-R19: a report that overflowed under Vanilla must attach no report, XP or fines page when Hairline is "
                + $"switched to while it shows, through the theme sync, the ownership change and the later call sites "
                + $"(order {round.Journal.Lifecycle}, cues '{round.Journal.Cues}').");

            round.FillReport(4);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            var report = round.Slots.Report.Attachment as RecordingAttachment;
            assert(report != null && report.Events == "Refresh Show" && ReferenceEquals(report.Root, round.Endgame)
                && round.Journal.AttachesFor(HudSurface.RoundReport) == 1 && round.Journal.AttachesFor(HudSurface.XpRank) == 1
                && round.Journal.AttachesFor(HudSurface.Fines) == 1 && round.Slots.Xp.IsThemed && round.Slots.Fines.IsThemed,
                $"H3-R19: the next four-row fill under Hairline must bind and arm the report, XP and fines pages "
                + $"(report '{report?.Events}', order {round.Journal.Lifecycle}).");

            var themed = new Round(HudTheme.Hairline);
            themed.FillReport(Round.StockSlots);
            themed.Slots.OnLevelSet(themed.LevelUp, true);
            HudSurfaceOwnership.Resolve();
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            themed.Slots.OnPenaltyApplied(themed.Penalty, true);
            themed.Slots.OnDaysLeftShown(themed.ProfitQuota, 2, true);
            themed.Slots.OnNewDeadline(themed.ProfitQuota, true);
            assert(NoReportAttach(themed.Journal) && NoReportCue(themed.Journal.Cues) && themed.Slots.Quota.IsThemed,
                $"H3-R19: a report that overflowed under Hairline must attach no report, XP or fines page across a switch "
                + $"to Vanilla and back while it shows (order {themed.Journal.Lifecycle}, cues '{themed.Journal.Cues}').");
        }

        // #1882: a moon without time skips the fill and level calls, but still shows fines when players died.
        private static void ReportlessRoundAfterOverflowThemesFines(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.PlayFullSequence(5);
            string cued = round.Journal.Cues;
            string lifecycle = round.Journal.Lifecycle;
            round.Slots.OnRoundEnding();
            assert(LeftToStock(round.Slots) && round.Journal.Cues == cued && round.Journal.Lifecycle == lifecycle,
                "H3-R20: starting the next round end must only reset the stock decision, without rebinding the old pages.");

            round.Slots.OnPenaltyApplied(round.Penalty, true);
            var fines = round.Slots.Fines.Attachment as RecordingAttachment;
            assert(fines != null && fines.Events == "Show" && ReferenceEquals(fines.Root, round.Penalty)
                && ReferenceEquals(round.Slots.Fines.Root, round.Penalty) && round.Slots.Fines.IsThemed
                && round.Journal.AttachesFor(HudSurface.Fines) == 1
                && (object)round.Slots.Report.Root == null && (object)round.Slots.Xp.Root == null
                && !round.Slots.Report.IsThemed && !round.Slots.Xp.IsThemed
                && round.Journal.AttachesFor(HudSurface.RoundReport) == 0 && round.Journal.AttachesFor(HudSurface.XpRank) == 0
                && round.Journal.Cues == cued + " Fines:Show",
                $"H3-R20: a no-fill round end after overflow must theme only its fines, bound to Penalty with Show "
                + $"(fines '{fines?.Events}', cues '{round.Journal.Cues}').");

            bool contracted = true;
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, ContractedId, () => contracted);
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, ContractedId, () => contracted);
            HudSurfaceOwnership.Resolve();
            contracted = false;
            HudSurfaceOwnership.Resolve();
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.XpRank)
                && (object)round.Slots.Report.Root == null && (object)round.Slots.Xp.Root == null
                && !round.Slots.Report.IsThemed && !round.Slots.Xp.IsThemed
                && round.Journal.AttachesFor(HudSurface.RoundReport) == 0 && round.Journal.AttachesFor(HudSurface.XpRank) == 0
                && !round.Journal.Cues.Contains("RoundReport:") && !round.Journal.Cues.Contains("XpRank:"),
                $"H3-R20: ownership changes and theme sync after the reset must not rebind or cue the previous report or XP "
                + $"(order {round.Journal.Lifecycle}, cues '{round.Journal.Cues}').");
        }

        // #1882: disconnect/rejoin rebuilds the HUD, not the process-wide slots or their stock-report decision.
        private static void ReportlessRoundAfterRejoinThemesNewFines(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.PlayFullSequence(5);
            HUDManager previousHud = round.Hud;
            Transform previousEndgame = round.Endgame;
            Transform previousLevelUp = round.LevelUp;
            Transform previousPenalty = round.Penalty;
            string cued = round.Journal.Cues;
            round.ReplaceHud();
            round.Slots.OnRoundEnding();
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            var fines = round.Slots.Fines.Attachment as RecordingAttachment;
            assert(!ReferenceEquals(round.Hud, previousHud) && !ReferenceEquals(round.Endgame, previousEndgame)
                && !ReferenceEquals(round.LevelUp, previousLevelUp) && !ReferenceEquals(round.Penalty, previousPenalty)
                && fines != null && fines.Events == "Show" && ReferenceEquals(fines.Root, round.Penalty)
                && ReferenceEquals(round.Slots.Fines.Root, round.Penalty) && round.Slots.Fines.IsThemed
                && round.Journal.AttachesFor(HudSurface.Fines) == 1
                && (object)round.Slots.Report.Root == null && (object)round.Slots.Xp.Root == null
                && !round.Slots.Report.IsThemed && !round.Slots.Xp.IsThemed
                && round.Journal.AttachesFor(HudSurface.RoundReport) == 0 && round.Journal.AttachesFor(HudSurface.XpRank) == 0
                && round.Journal.Cues == cued + " Fines:Show",
                $"H3-R21: rejoining with the same slots and no report fill must theme the new HUD's Penalty root with Show, "
                + $"leaving report and XP unbound and uncued (fines '{fines?.Events}', cues '{round.Journal.Cues}').");
        }

        // #1882: the host runs the RPC's send and execute stages; both resets precede the fill that decides this report.
        private static void RoundEndingBeforeFillKeepsReportDecision(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.Slots.OnRoundEnding();
            round.Slots.OnRoundEnding();
            round.FillReport(5);
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            assert(LeftToStock(round.Slots) && NoReportAttach(round.Journal) && NoReportCue(round.Journal.Cues),
                $"H3-R22: two round-end resets before an overflowing fill must still leave that report, XP and fines to stock "
                + $"(order {round.Journal.Lifecycle}, cues '{round.Journal.Cues}').");

            round.Slots.OnRoundEnding();
            round.Slots.OnRoundEnding();
            round.FillReport(4);
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            var fines = round.Slots.Fines.Attachment as RecordingAttachment;
            assert(fines != null && fines.Events == "Show" && ReferenceEquals(fines.Root, round.Penalty)
                && ReferenceEquals(round.Slots.Fines.Root, round.Penalty) && round.Slots.Fines.IsThemed
                && ReferenceEquals(round.Slots.Report.Root, round.Endgame) && round.Slots.Report.IsThemed
                && ReferenceEquals(round.Slots.Xp.Root, round.LevelUp) && round.Slots.Xp.IsThemed
                && round.Journal.AttachesFor(HudSurface.RoundReport) == 1 && round.Journal.AttachesFor(HudSurface.XpRank) == 1
                && round.Journal.AttachesFor(HudSurface.Fines) == 1
                && round.Journal.Cues == "RoundReport:Refresh RoundReport:Show XpRank:Show RoundReport:Advance XpRank:Advance Fines:Show",
                $"H3-R22: two round-end resets before the next four-row fill must bind and cue every page as before "
                + $"(fines '{fines?.Events}', cues '{round.Journal.Cues}').");
        }

        // #1882: unlike a round end with no fill call, a skipped fill still shows the report the source holds.
        private static void SkippedFillKeepsTheSourceReportDecision(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.PlayFullSequence(5);
            string cued = round.Journal.Cues;
            string lifecycle = round.Journal.Lifecycle;
            round.Slots.OnRoundEnding();
            round.FillReport(4, ran: false);
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            assert(LeftToStock(round.Slots) && NoReportAttach(round.Journal) && NoReportCue(round.Journal.Cues)
                && round.Journal.Cues == cued && round.Journal.Lifecycle == lifecycle,
                $"H3-R23: a skipped fill after the round-end reset must keep the overflowing report's stock decision, "
                + $"without attaching or cueing report, XP or fines (order {round.Journal.Lifecycle}, cues '{round.Journal.Cues}').");

            var themed = new Round(HudTheme.Hairline);
            themed.PlayFullSequence(4);
            var previousFines = themed.Slots.Fines.Attachment as RecordingAttachment;
            cued = themed.Journal.Cues;
            lifecycle = themed.Journal.Lifecycle;
            themed.Slots.OnRoundEnding();
            themed.FillReport(5, ran: false);
            bool unchanged = themed.Journal.Cues == cued && themed.Journal.Lifecycle == lifecycle;
            themed.Slots.OnPenaltyApplied(themed.Penalty, true);
            var fines = themed.Slots.Fines.Attachment as RecordingAttachment;
            assert(unchanged && fines != null && ReferenceEquals(fines, previousFines) && fines.Events == "Show Advance Show"
                && ReferenceEquals(fines.Root, themed.Penalty) && ReferenceEquals(themed.Slots.Fines.Root, themed.Penalty)
                && themed.Slots.Fines.IsThemed && themed.Journal.AttachesFor(HudSurface.Fines) == 1,
                $"H3-R23: a skipped fill after a four-row report must bind and cue nothing itself, then theme the fines as before "
                + $"(fines '{fines?.Events}', order {themed.Journal.Lifecycle}).");
        }

        // #1882: a no-fill round end may theme fines before a skipped fill shows the old overflowing report again.
        private static void SkippedFillReleasesFinesThemedSinceReport(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.PlayFullSequence(5);
            round.Slots.OnRoundEnding();
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            var fines = round.Slots.Fines.Attachment as RecordingAttachment;
            assert(fines != null && fines.Disposals == 0 && fines.Events == "Show" && round.Slots.Fines.IsThemed
                && ReferenceEquals(fines.Root, round.Penalty) && ReferenceEquals(round.Slots.Fines.Root, round.Penalty),
                $"H3-R24: a no-fill round end after overflow must first theme its fines "
                + $"(fines '{fines?.Events}', disposals {fines?.Disposals}).");

            int attached = round.Journal.Attaches;
            string cued = round.Journal.Cues;
            round.Slots.OnRoundEnding();
            round.FillReport(4, ran: false);
            assert(fines != null && fines.Disposals == 1 && LeftToStock(round.Slots)
                && round.Journal.Attaches == attached && round.Journal.Cues == cued && round.Journal.Live == 1,
                $"H3-R24: a skipped fill showing the old overflowing report must dispose the intervening fines exactly once, "
                + $"release the shared page and attach or cue nothing new (order {round.Journal.Lifecycle}).");

            string lifecycle = round.Journal.Lifecycle;
            round.Slots.OnLevelSet(round.LevelUp, true);
            round.Slots.OnPenaltyApplied(round.Penalty, true);
            assert(fines != null && fines.Disposals == 1 && LeftToStock(round.Slots)
                && round.Journal.Attaches == attached && round.Journal.Cues == cued && round.Journal.Lifecycle == lifecycle,
                $"H3-R24: level and penalty after the skipped fill must leave report, XP and fines on stock, "
                + $"without another dispose, attachment or cue (order {round.Journal.Lifecycle}, cues '{round.Journal.Cues}').");
        }

        // #1882 (A5): every fill that ran decides again. Across a round boundary, across a theme switch between rounds and
        // for a client whose first report is this one (a late joiner), a four-row report binds Hairline and an
        // overflowing one goes to stock.
        private static void NextReportDecidesAgain(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Hairline);
            round.PlayFullSequence(Round.StockSlots);
            round.PlayFullSequence(4);
            assert(round.Journal.Cues == "Quota:Refresh Quota:Show Quota:Refresh Quota:Advance " + FullSequenceJournal
                && round.Journal.AttachesFor(HudSurface.RoundReport) == 1 && round.Journal.AttachesFor(HudSurface.XpRank) == 1
                && round.Journal.AttachesFor(HudSurface.Fines) == 1,
                $"H3-R17: the round after an overflowing report, a four-row report must bind and cue every page again "
                + $"(cues '{round.Journal.Cues}').");

            var switched = new Round(HudTheme.Hairline);
            switched.PlayFullSequence(Round.StockSlots);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            bool held = LeftToStock(switched.Slots) && NoReportCue(switched.Journal.Cues);
            switched.FillReport(4);
            var report = switched.Slots.Report.Attachment as RecordingAttachment;
            var xp = switched.Slots.Xp.Attachment as RecordingAttachment;
            assert(held && report != null && report.Events == "Refresh Show" && ReferenceEquals(report.Root, switched.Endgame)
                && xp != null && xp.Events == "Show" && ReferenceEquals(xp.Root, switched.LevelUp),
                $"H3-R17: after a theme switch away and back between rounds, the next four-row fill must bind and arm the "
                + $"report and XP pages under Hairline (report '{report?.Events}', XP '{xp?.Events}').");

            var overflowing = new Round(HudTheme.Hairline);
            overflowing.FillReport(5);
            var joined = new Round(HudTheme.Hairline);
            joined.FillReport(4);
            var joinedReport = joined.Slots.Report.Attachment as RecordingAttachment;
            assert(LeftToStock(overflowing.Slots) && overflowing.Journal.Attaches == 0
                && joinedReport != null && joinedReport.Events == "Refresh Show"
                && joined.Journal.AttachesFor(HudSurface.XpRank) == 1,
                "H3-R17: slots whose first report overflows must leave it to stock, and slots whose first report has four "
                + "rows must bind and arm it (a late joiner's first report).");
        }

        // #1882 (A6): under Vanilla no theme draws the report. An overflowing one goes to stock there too, and attaches
        // and cues nothing, exactly as a four-row one: both show vanilla's own page. The roots the slots keep may
        // differ; nothing draws over either.
        private static void VanillaOverflowAttachesNothing(Action<bool, string> assert)
        {
            var four = new Round(HudTheme.Vanilla);
            four.PlayFullSequence(4);
            four.Slots.OnFiredScreen(four.GameOver, true, true);
            bool fourBare = four.Journal.Attaches == 0 && four.Journal.Cues.Length == 0 && NoAttachment(four.Slots);
            var round = new Round(HudTheme.Vanilla);
            round.PlayFullSequence(Round.StockSlots);
            round.Slots.OnFiredScreen(round.GameOver, true, true);
            assert(fourBare && round.Journal.Attaches == 0 && round.Journal.Cues.Length == 0 && NoAttachment(round.Slots),
                $"H3-R18: under Vanilla an overflowing report must attach and cue nothing, as a four-row report does "
                + $"(cues '{round.Journal.Cues}', {round.Journal.Attaches} attaches).");
        }

        // #1882: the report, XP and fines pages left to stock: no root kept and no attachment.
        private static bool LeftToStock(RoundEndThemeSlots slots) =>
            (object)slots.Report.Root == null && (object)slots.Xp.Root == null && (object)slots.Fines.Root == null
            && !slots.Report.IsThemed && !slots.Xp.IsThemed && !slots.Fines.IsThemed;

        // #1882: no cue or refresh reached the report, XP or fines page.
        private static bool NoReportCue(string cues) =>
            !cues.Contains("RoundReport:") && !cues.Contains("XpRank:") && !cues.Contains("Fines:");

        // #1882: the journal holds no report, XP or fines attachment.
        private static bool NoReportAttach(RoundEndJournal journal) =>
            journal.AttachesFor(HudSurface.RoundReport) == 0 && journal.AttachesFor(HudSurface.XpRank) == 0
            && journal.AttachesFor(HudSurface.Fines) == 0;

        // The report, XP, fines and fired attachments hold the round's source; the banners none.
        private static bool FedTheSource(Round round)
        {
            RoundEndThemeSlots slots = round.Slots;
            return SourceOf(slots.Report) == round.Source && SourceOf(slots.Xp) == round.Source
                && SourceOf(slots.Fines) == round.Source && SourceOf(slots.Fired) == round.Source
                && slots.Quota.Attachment is RecordingAttachment banners && banners.Source == null
                && slots.Quota.Source == null;
        }

        private static bool KeepsTheSource(Round round)
        {
            RoundEndThemeSlots slots = round.Slots;
            return slots.Report.Source == round.Source && slots.Xp.Source == round.Source
                && slots.Fines.Source == round.Source && slots.Fired.Source == round.Source;
        }

        private static IHudSurfaceSource SourceOf(HudSurfaceSlot slot) =>
            slot.Attachment is RecordingAttachment attachment ? attachment.Source : null;

        private static bool NoAttachment(RoundEndThemeSlots slots) =>
            !slots.Report.IsThemed && !slots.Xp.IsThemed && !slots.Fines.IsThemed && !slots.Quota.IsThemed
            && !slots.Fired.IsThemed;

        private static bool DisposedOnce(List<RecordingAttachment> attachments)
        {
            foreach (RecordingAttachment attachment in attachments)
            {
                if (attachment.Disposals != 1)
                    return false;
            }
            return true;
        }

        private static bool HasPrevious(List<RecordingAttachment> previous, RecordingAttachment next)
        {
            foreach (RecordingAttachment old in previous)
            {
                if (ReferenceEquals(old.Slot, next.Slot) && ReferenceEquals(old.Root, next.Root))
                    return true;
            }
            return false;
        }

        private static bool NoRoundEndRenderer()
        {
            foreach (HudSurface surface in RoundEndSurfaces)
            {
                if (HudThemePackages.RendererFor(surface) != null)
                    return false;
            }
            return true;
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
        }

        /// <summary>
        /// One round end: fresh Core state, the recording package registered, the theme published,
        /// the slots wired to the two Core events as the plugin wires them, and one root per page.
        /// </summary>
        private sealed class Round
        {
            // #1882: MoreCompany's grown report arrays.
            internal const int StockSlots = 8;

            internal Round(HudTheme theme, bool contractedInstalled = false)
            {
                Reset();
                if (contractedInstalled)
                {
                    HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, ContractedId, () => true);
                    HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, ContractedId, () => true);
                }
                ReplaceHud();
                Journal = new RoundEndJournal();
                HudThemePackages.Register(new RoundEndPackage(Journal));
                UiThemeState.PublishHudTheme(theme);
                Slots = new RoundEndThemeSlots(HudSurfaceOwnership.IsOwnedByY4ngzUi, Source);
                Journal.Slots = Slots;
                RoundEndThemeSlots slots = Slots;
                HudSurfaceOwnership.OwnershipChanged += slots.OnOwnershipChanged;
                HudThemePackages.Changed += slots.Sync;
            }

            internal RoundEndJournal Journal { get; }
            internal RoundEndThemeSlots Slots { get; }
            internal HudRoundEndVanillaSource Source { get; } = new HudRoundEndVanillaSource();
            internal HUDManager Hud { get; private set; }
            internal TextMeshProUGUI[] Names { get; private set; }
            internal Transform Endgame { get; private set; }
            internal Transform LevelUp { get; private set; }
            internal Transform Penalty { get; private set; }
            internal Transform ProfitQuota { get; private set; }
            internal Transform GameOver { get; private set; }

            // A new lobby builds new HUD roots, while the plugin's slots and event subscriptions persist.
            internal void ReplaceHud()
            {
                Names = new TextMeshProUGUI[StockSlots];
                for (int slot = 0; slot < StockSlots; slot++)
                    Names[slot] = new TextMeshProUGUI();
                Hud = new HUDManager { statsUIElements = new EndOfGameStatUIElements { playerNamesText = Names } };
                Endgame = new Transform();
                LevelUp = new Transform();
                Penalty = new Transform();
                ProfitQuota = new Transform();
                GameOver = new Transform();
            }

            internal void PlayFullSequence(bool ran = true)
            {
                Slots.OnReportFilled(Endgame, LevelUp, ran);
                Slots.OnLevelSet(LevelUp, ran);
                Slots.OnPenaltyApplied(Penalty, ran);
                Slots.OnDaysLeftShown(ProfitQuota, 2, ran);
                Slots.OnNewDeadline(ProfitQuota, ran);
            }

            // #1882: the same sequence over a report vanilla filled with `players` names, one in every `stride` slots.
            internal void PlayFullSequence(int players, int stride = 1)
            {
                FillReport(players, stride: stride);
                Slots.OnLevelSet(LevelUp, true);
                Slots.OnPenaltyApplied(Penalty, true);
                Slots.OnDaysLeftShown(ProfitQuota, 2, true);
                Slots.OnNewDeadline(ProfitQuota, true);
            }

            // #1882: FillEndGameStats as RoundEndThemePatches drives it: vanilla writes `players` names (one in every
            // `stride` stock slots, the rest blank) and the source reads them, both only when the call ran, then the
            // call site runs.
            internal void FillReport(int players, bool ran = true, int stride = 1)
            {
                if (ran)
                {
                    for (int slot = 0; slot < StockSlots; slot++)
                        Names[slot].text = slot % stride == 0 && slot / stride < players ? "Employee " + slot : string.Empty;
                    Source.ReadReport(Hud);
                }
                Slots.OnReportFilled(Endgame, LevelUp, ran);
            }
        }

        /// <summary>Every attachment the package made, and every cue, refresh, attach and dispose, in order.</summary>
        private sealed class RoundEndJournal
        {
            private readonly List<string> _cues = new List<string>();
            private readonly List<string> _lifecycle = new List<string>();
            private readonly List<RecordingAttachment> _attachments = new List<RecordingAttachment>();

            internal RoundEndThemeSlots Slots { get; set; }
            internal int Attaches => _attachments.Count;
            internal int Live { get; private set; }
            internal RecordingAttachment Last => _attachments.Count > 0 ? _attachments[_attachments.Count - 1] : null;
            internal string Cues => string.Join(" ", _cues);
            internal string Lifecycle => string.Join(" ", _lifecycle);

            internal List<RecordingAttachment> Snapshot() => new List<RecordingAttachment>(_attachments);

            internal int AttachesFor(HudSurface surface)
            {
                int count = 0;
                foreach (RecordingAttachment attachment in _attachments)
                {
                    if (attachment.Surface == surface)
                        count++;
                }
                return count;
            }

            internal int CountOf(string cue)
            {
                int count = 0;
                foreach (string entry in _cues)
                {
                    if (string.Equals(entry, cue, StringComparison.Ordinal))
                        count++;
                }
                return count;
            }

            // True when every dispose in the lifecycle comes before attach number firstNew + 1.
            internal bool DisposedBeforeReattach(int firstNew)
            {
                int reattach = _lifecycle.IndexOf("A" + (firstNew + 1));
                int lastDispose = _lifecycle.FindLastIndex(e => e.StartsWith("D", StringComparison.Ordinal));
                return reattach >= 0 && lastDispose < reattach;
            }

            internal RecordingAttachment Attached(HudSurface surface, Transform root)
            {
                // The slot the root belongs to tells the fired view from the banners on one surface.
                HudSurfaceSlot slot = SlotFor(surface, root);
                var attachment = new RecordingAttachment(this, surface, slot, root, _attachments.Count + 1);
                _attachments.Add(attachment);
                Live++;
                _lifecycle.Add("A" + attachment.Id);
                return attachment;
            }

            internal void Cue(RecordingAttachment attachment, string what) => _cues.Add(attachment.Surface + ":" + what);

            internal void Disposed(RecordingAttachment attachment)
            {
                Live--;
                _lifecycle.Add("D" + attachment.Id);
            }

            private HudSurfaceSlot SlotFor(HudSurface surface, Transform root)
            {
                RoundEndThemeSlots slots = Slots;
                if (slots == null)
                    return null;
                if (surface == HudSurface.Quota)
                    return ReferenceEquals(slots.Fired.Root, root) ? slots.Fired : slots.Quota;
                return surface == HudSurface.RoundReport ? slots.Report
                    : surface == HudSurface.XpRank ? slots.Xp
                    : slots.Fines;
            }
        }

        /// <summary>Shaped like <c>HairlineThemePackage</c>'s round-end half: one cached renderer per round-end surface.</summary>
        private sealed class RoundEndPackage : HudThemePackage
        {
            private readonly HudRendererCache _renderers;

            internal RoundEndPackage(RoundEndJournal journal)
                : base(HudTheme.Hairline, "Hairline")
            {
                var map = new Dictionary<HudSurface, Func<HudSurfaceRenderer>>();
                foreach (HudSurface surface in RoundEndSurfaces)
                {
                    HudSurface captured = surface;
                    map.Add(surface, () => new RecordingRenderer(journal, captured));
                }
                _renderers = new HudRendererCache(map);
            }

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => _renderers.Get(surface);
        }

        private sealed class RecordingRenderer : HudSurfaceRenderer
        {
            private readonly RoundEndJournal _journal;
            private readonly HudSurface _surface;

            internal RecordingRenderer(RoundEndJournal journal, HudSurface surface)
            {
                _journal = journal;
                _surface = surface;
            }

            public override HudSurfaceAttachment Attach(Transform root) => _journal.Attached(_surface, root);
        }

        private sealed class RecordingAttachment : HudSurfaceAttachment
        {
            private readonly RoundEndJournal _journal;
            private readonly List<string> _events = new List<string>();

            internal RecordingAttachment(RoundEndJournal journal, HudSurface surface, HudSurfaceSlot slot, Transform root, int id)
            {
                _journal = journal;
                Surface = surface;
                Slot = slot;
                Root = root;
                Id = id;
            }

            internal HudSurface Surface { get; }
            internal HudSurfaceSlot Slot { get; }
            internal Transform Root { get; }
            internal int Id { get; }
            internal int Disposals { get; private set; }
            internal IHudSurfaceSource Source { get; private set; }

            /// <summary>This attachment's own cues and refreshes, in order.</summary>
            internal string Events => string.Join(" ", _events);

            public override float Play(HudMotionCue cue)
            {
                _events.Add(cue.ToString());
                _journal.Cue(this, cue.ToString());
                return 0f;
            }

            public override void Refresh()
            {
                _events.Add("Refresh");
                _journal.Cue(this, "Refresh");
            }

            public override void BindSource(IHudSurfaceSource source)
            {
                Source = source;
            }

            public override void Dispose()
            {
                Disposals++;
                if (Disposals == 1)
                    _journal.Disposed(this);
            }
        }
    }
}
