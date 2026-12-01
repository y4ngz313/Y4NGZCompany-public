using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H3): Y4NGZUI's theme slots over the vanilla round-end pages: the performance report,
    /// the XP/rank box, the fines panel, the quota banners (days left, new quota) and the fired
    /// screen, which is the Quota surface's second view. Each page is bound and cued from the vanilla
    /// call that shows it, once per call, so the theme's motion follows vanilla's timing and never
    /// drives it.
    ///
    /// <para><b>Ownership.</b> RoundReport and XpRank bind only while the ownership predicate says
    /// Y4NGZUI owns them; Contracted binds its own slots for them when installed. Fines and Quota
    /// always bind. The last report and XP roots vanilla showed are kept, so
    /// <see cref="OnOwnershipChanged"/> re-attaches them when the surface comes back to Y4NGZUI (a hot
    /// switch Vanilla to Hairline) and releases them when it goes to another owner or the stock HUD.</para>
    ///
    /// <para><b>Skipped calls.</b> Every call site takes Harmony's <c>__runOriginal</c>: a call a
    /// prefix skipped showed nothing (Contracted defers SetPlayerLevel and DisplayDaysLeft and
    /// replays them later), so it binds and cues nothing; the replay does. The XP box is the one page
    /// armed ahead of its call, at FillEndGameStats, since Y4NGZUpgrades skips SetPlayerLevel for good
    /// and fills the box itself.</para>
    ///
    /// <para><b>Source</b> (#1523 G3b). One round-end source feeds the report, XP, fines and fired slots
    /// (<see cref="HudSurfaceSlot.SetSource"/>), so each attachment those slots make reads it; the quota
    /// banners draw vanilla's own texts and take none. The caller reads vanilla's page into the source
    /// before the call site here binds and cues it.</para>
    ///
    /// <para><b>Stock report</b> (#1882). A report with more filled stock rows than the card draws (a
    /// player-count mod such as MoreCompany) goes back to stock whole: <see cref="OnReportFilled"/> reads
    /// <see cref="HudRoundEndVanillaSource.HandsReportToStock"/> once per report that ran and, when it holds,
    /// unbinds the report, XP and fines pages, which share vanilla's EndgameStats page, and forgets their roots.
    /// Until the next round end begins (<c>EndOfGameClientRpc</c>) or the next fill that ran, no call site,
    /// ownership change or theme change binds them again, so vanilla shows every row with its own animation.
    /// A round end without a fill (a moon without time) themes its fines; report and XP stay unbound until a fill.
    /// The rule holds under every theme: under Vanilla there is no attachment to drop, and a theme switched to
    /// while that report shows attaches nothing. The quota banners and the fired screen stay themed.</para>
    ///
    /// <para>Slots stay bound across rounds, since vanilla hides the pages between rounds. Engine-free
    /// apart from <see cref="Transform"/> identity and Unity's null, so GlobalUiToggleRegression runs
    /// it. Main thread only, like <see cref="HudSurfaceSlot"/>.</para>
    /// </summary>
    internal sealed class RoundEndThemeSlots
    {
        private readonly Func<HudSurface, bool> _ownsSurface;
        private readonly HudRoundEndVanillaSource _source;
        private Transform _reportRoot;
        private Transform _xpRoot;
        // #1882: the report on screen went back to stock; decided at each report fill that ran.
        private bool _stockReport;

        /// <summary>
        /// Creates five unbound slots. <paramref name="ownsSurface"/> decides whether Y4NGZUI binds
        /// RoundReport and XpRank; production passes <see cref="HudSurfaceOwnership.IsOwnedByY4ngzUi"/>.
        /// <paramref name="source"/> is set on the report, XP, fines and fired slots until <see cref="Unbind"/>,
        /// and each report fill reads its hand-back rule (#1882).
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="ownsSurface"/> or <paramref name="source"/> is null.</exception>
        internal RoundEndThemeSlots(Func<HudSurface, bool> ownsSurface, HudRoundEndVanillaSource source)
        {
            _ownsSurface = ownsSurface ?? throw new ArgumentNullException(nameof(ownsSurface));
            _source = source ?? throw new ArgumentNullException(nameof(source));
            SetSource(source);
        }

        /// <summary>The performance report page (<c>EndgameStats</c>).</summary>
        internal HudSurfaceSlot Report { get; } = new HudSurfaceSlot(HudSurface.RoundReport);

        /// <summary>The XP/rank box (<c>EndgameStats/LevelUp</c>).</summary>
        internal HudSurfaceSlot Xp { get; } = new HudSurfaceSlot(HudSurface.XpRank);

        /// <summary>The fines panel (<c>EndgameStats/Penalty</c>).</summary>
        internal HudSurfaceSlot Fines { get; } = new HudSurfaceSlot(HudSurface.Fines);

        /// <summary>The days-left and new-quota banners (<c>SpecialGraphics/ProfitQuotaMet</c>).</summary>
        internal HudSurfaceSlot Quota { get; } = new HudSurfaceSlot(HudSurface.Quota);

        /// <summary>The fired screen (<c>GameOverScreen</c>), the Quota surface's second view.</summary>
        internal HudSurfaceSlot Fired { get; } = new HudSurfaceSlot(HudSurface.Quota);

        /// <summary>
        /// <c>StartOfRound.EndOfGameClientRpc</c>: ends the previous report's stock decision before this
        /// round's fill, if any. Only resets the latch; the forgotten report and XP roots stay unbound.
        /// </summary>
        internal void OnRoundEnding()
        {
            _stockReport = false;
        }

        /// <summary>
        /// <c>HUDManager.FillEndGameStats</c>: while Y4NGZUI owns RoundReport, binds the report to
        /// <paramref name="endgameRoot"/>, refreshes it (vanilla rewrote every text) and plays Show.
        /// While Y4NGZUI owns XpRank it also binds the XP box to <paramref name="levelUpRoot"/> and plays
        /// its Show: the report clip, not SetPlayerLevel, makes the box visible, and Y4NGZUpgrades
        /// replaces SetPlayerLevel (a skipping prefix that fills the same box), so the XP frame is armed
        /// here and reveals on the box's own hidden-to-visible edge whichever mod fills it. A report the
        /// source hands back to stock (#1882) unbinds the report, XP and fines pages instead, and keeps
        /// them so until the next round end begins (<c>EndOfGameClientRpc</c>) or the next fill that ran.
        /// A skipped fill keeps the source report's stock decision without binding or cueing anything;
        /// when handed back to stock, it also releases any page themed since.
        /// </summary>
        internal void OnReportFilled(Transform endgameRoot, Transform levelUpRoot, bool ran)
        {
            if (!ran)
            {
                // #1882: no new report; the page still shows the report the source holds, so its decision stands,
                // and a fines panel themed since (a round end without a fill) lets go of the shared page.
                _stockReport = _source.HandsReportToStock;
                if (_stockReport)
                    HandReportToStock();
                return;
            }

            _stockReport = _source.HandsReportToStock;
            if (_stockReport)
            {
                HandReportToStock();
                return;
            }

            if ((object)endgameRoot != null)
            {
                _reportRoot = endgameRoot;
                if (BindOwned(Report, endgameRoot))
                {
                    Report.Refresh();
                    Report.PlayCue(HudMotionCue.Show);
                }
            }
            if ((object)levelUpRoot != null)
            {
                _xpRoot = levelUpRoot;
                if (BindOwned(Xp, levelUpRoot))
                    Xp.PlayCue(HudMotionCue.Show);
            }
        }

        /// <summary>
        /// <c>HUDManager.SetPlayerLevel</c>: the report hands over (Advance). The XP box was armed with
        /// the report, so it binds and plays Show here only when it is not yet bound to
        /// <paramref name="levelUpRoot"/>: re-arming a frame that is already revealing would restart it.
        /// Nothing while the report is back on stock (#1882).
        /// </summary>
        internal void OnLevelSet(Transform levelUpRoot, bool ran)
        {
            if (!ran || _stockReport)
                return;

            Report.PlayCue(HudMotionCue.Advance);
            if ((object)levelUpRoot == null)
                return;

            _xpRoot = levelUpRoot;
            if (ReferenceEquals(Xp.Root, levelUpRoot))
                return;
            if (BindOwned(Xp, levelUpRoot))
                Xp.PlayCue(HudMotionCue.Show);
        }

        /// <summary>
        /// <c>HUDManager.ApplyPenalty</c>: the XP box hands over (Advance), then the fines panel binds
        /// to <paramref name="penaltyRoot"/> and plays Show. Nothing while the report is back on stock
        /// (#1882): the fines panel shares its page. That decision ends at the next round end or fill that
        /// ran, so a round end without a fill (a moon without time) themes its fines.
        /// </summary>
        internal void OnPenaltyApplied(Transform penaltyRoot, bool ran)
        {
            if (!ran || _stockReport)
                return;

            Xp.PlayCue(HudMotionCue.Advance);
            if ((object)penaltyRoot == null)
                return;

            Fines.Bind(penaltyRoot);
            Fines.PlayCue(HudMotionCue.Show);
        }

        /// <summary>
        /// <c>HUDManager.DisplayDaysLeft</c>, which shows nothing for a negative
        /// <paramref name="daysLeft"/>: the fines panel hands over (Advance), then the banners bind to
        /// <paramref name="quotaRoot"/>, refresh (vanilla rewrote the days text) and play Show.
        /// </summary>
        internal void OnDaysLeftShown(Transform quotaRoot, int daysLeft, bool ran)
        {
            if (!ran || daysLeft < 0)
                return;

            Fines.PlayCue(HudMotionCue.Advance);
            if ((object)quotaRoot == null)
                return;

            Quota.Bind(quotaRoot);
            if (Quota.Attachment is IHudQuotaBannersView banners)
                banners.SetUrgent(daysLeft <= 1);
            Quota.Refresh();
            Quota.PlayCue(HudMotionCue.Show);
        }

        /// <summary>
        /// <c>HUDManager.DisplayNewDeadline</c>: binds the banners to <paramref name="quotaRoot"/> if
        /// they are not yet, refreshes them (vanilla rewrote the quota texts) and plays Advance, which
        /// arms the new-quota panel whether or not days left showed first.
        /// </summary>
        internal void OnNewDeadline(Transform quotaRoot, bool ran)
        {
            if (!ran || (object)quotaRoot == null)
                return;

            Quota.Bind(quotaRoot);
            Quota.Refresh();
            Quota.PlayCue(HudMotionCue.Advance);
        }

        /// <summary>
        /// <c>HUDManager.ShowPlayersFiredScreen</c>: showing binds the fired view to
        /// <paramref name="firedRoot"/>, refreshes it and plays Show; hiding plays Advance, which hands
        /// the fired page over to its stats page.
        /// </summary>
        internal void OnFiredScreen(Transform firedRoot, bool show, bool ran)
        {
            if (!ran)
                return;

            if (!show)
            {
                Fired.PlayCue(HudMotionCue.Advance);
                return;
            }
            if ((object)firedRoot == null)
                return;

            Fired.Bind(firedRoot);
            Fired.Refresh();
            Fired.PlayCue(HudMotionCue.Show);
        }

        /// <summary>
        /// <see cref="HudThemePackages.Changed"/>: re-resolves every slot's renderer, disposing the old
        /// attachment before attaching the new one.
        /// </summary>
        internal void Sync()
        {
            // The bound renderers' row capacity can drop without a new fill (a theme switch): the report goes back to stock before any attach.
            if (!_stockReport && _source.HandsReportToStock)
            {
                _stockReport = true;
                HandReportToStock();
            }

            Report.SyncIfChanged();
            Xp.SyncIfChanged();
            Fines.SyncIfChanged();
            Quota.SyncIfChanged();
            Fired.SyncIfChanged();
        }

        /// <summary>
        /// <see cref="HudSurfaceOwnership.OwnershipChanged"/>: unbinds RoundReport and XpRank when
        /// Y4NGZUI no longer owns them, and binds them back to the last page vanilla showed when it
        /// does again. Fines and Quota are always Y4NGZUI's and are left alone. A report back on stock
        /// (#1882) kept no root, so nothing binds.
        /// </summary>
        internal void OnOwnershipChanged()
        {
            if (!_stockReport && _source.HandsReportToStock)
            {
                _stockReport = true;
                HandReportToStock();
            }

            _reportRoot = Rebind(Report, _reportRoot);
            _xpRoot = Rebind(Xp, _xpRoot);
        }

        /// <summary>
        /// Plugin teardown: disposes every attachment, restoring the vanilla pages, forgets every root and
        /// the stock-report latch (#1882), and withdraws the source from the slots.
        /// </summary>
        internal void Unbind()
        {
            _reportRoot = null;
            _xpRoot = null;
            _stockReport = false;
            Report.Unbind();
            Xp.Unbind();
            Fines.Unbind();
            Quota.Unbind();
            Fired.Unbind();
            SetSource(null);
        }

        private void SetSource(IHudRoundEndSource source)
        {
            Report.SetSource(source);
            Xp.SetSource(source);
            Fines.SetSource(source);
            Fired.SetSource(source);
        }

        // #1882: lets go of the report, XP and fines pages, releasing every stock claim on EndgameStats, and
        // forgets the report and XP roots so an ownership change cannot bind them back.
        private void HandReportToStock()
        {
            _reportRoot = null;
            _xpRoot = null;
            Report.Unbind();
            Xp.Unbind();
            Fines.Unbind();
        }

        // Binds a report or XP slot while Y4NGZUI owns its surface; otherwise lets go of it, so the
        // theme never draws over another owner's view. Returns whether it is bound.
        private bool BindOwned(HudSurfaceSlot slot, Transform root)
        {
            if (!_ownsSurface(slot.Surface))
            {
                slot.Unbind();
                return false;
            }
            slot.Bind(root);
            return true;
        }

        // Re-applies ownership to a report or XP slot and returns the root to keep. A page destroyed
        // with its scene is forgotten rather than re-attached.
        private Transform Rebind(HudSurfaceSlot slot, Transform root)
        {
            Transform live = root != null ? root : null;
            slot.Bind((object)live != null && _ownsSurface(slot.Surface) ? live : null);
            return live;
        }
    }
}
