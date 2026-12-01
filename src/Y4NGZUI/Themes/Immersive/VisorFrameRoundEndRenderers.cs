using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws <see cref="HudSurface.RoundReport"/> on the Immersive frame: the report block of the round-end page
    /// (<see cref="VisorFrameRoundEndPage"/>) over vanilla's EndgameStats root. The page draws every crew row the state
    /// holds, so the source imports up to <see cref="HudRoundEndRowCapacity.Max"/> rows before it hands a report to stock.
    /// </summary>
    [ImmersiveSurface(HudSurface.RoundReport)]
    internal sealed class VisorFrameRoundReportRenderer : VisorFrameRenderer, IHudRoundEndRowCapacity
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        public int MaxReportRows => HudRoundEndRowCapacity.Max;

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameRoundEndAttachment.Open(HudRoundEndPanel.Report, root, _attachments);
    }

    /// <summary>Draws <see cref="HudSurface.XpRank"/> on the Immersive frame: the round-end page's XP block over vanilla's LevelUp root.</summary>
    [ImmersiveSurface(HudSurface.XpRank)]
    internal sealed class VisorFrameXpRankRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameRoundEndAttachment.Open(HudRoundEndPanel.XpRank, root, _attachments);
    }

    /// <summary>Draws <see cref="HudSurface.Fines"/> on the Immersive frame: the round-end page's fines block over vanilla's Penalty root.</summary>
    [ImmersiveSurface(HudSurface.Fines)]
    internal sealed class VisorFrameFinesRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameRoundEndAttachment.Open(HudRoundEndPanel.Fines, root, _attachments);
    }

    /// <summary>
    /// One round-end panel's hold on its stock page (the report, the XP or the fines): it hides the panel's stock leaves
    /// (<see cref="VisorRoundEndStock"/>), reads whether the stock page shows, and hands everything else to its feed
    /// (<see cref="VisorRoundEndPageFeed"/>), whose setters are this view's. The page draws; this attachment's own glass
    /// root stays empty. On a challenge file it claims, feeds and draws nothing.
    /// </summary>
    internal sealed class VisorFrameRoundEndAttachment : VisorFrameAttachment, IHudRoundEndView
    {
        private static readonly Func<int> ReadLocalSlot = LocalSlot;
        private static readonly Func<int, string> ReadStockNotes = StockNotes;

        private readonly HudRoundEndPanel _panel;
        private readonly Transform _page;
        private readonly VisorRoundEndPageFeed _feed;
        private CanvasGroup[] _ancestors;
        private VisorRoundEndStock _stock;

        private VisorFrameRoundEndAttachment(HudRoundEndPanel panel, Transform page, bool drawn)
            : base(panel == HudRoundEndPanel.Report ? "RoundReport" : panel == HudRoundEndPanel.Fines ? "RoundFines" : "RoundXp")
        {
            _panel = panel;
            _page = page;
            _ancestors = page.GetComponentsInParent<CanvasGroup>(true);
            if (drawn)
            {
                bool report = panel == HudRoundEndPanel.Report;
                _feed = new VisorRoundEndPageFeed(
                    VisorFrameRoundEndPage.Model,
                    panel,
                    report ? ReadLocalSlot : null,
                    report ? ReadStockNotes : null);
            }
        }

        /// <summary>The panel this attachment holds.</summary>
        internal HudRoundEndPanel Panel => _panel;

        /// <summary>The panel's feed of the page; null on a challenge file.</summary>
        internal VisorRoundEndPageFeed Feed => _feed;

        /// <summary>
        /// The attachment for <paramref name="panel"/>'s vanilla root, opened on the glass; null for any other root (the
        /// panel then stays stock) and without a glass plane.
        /// </summary>
        internal static HudSurfaceAttachment Open(HudRoundEndPanel panel, Transform root, List<VisorFrameAttachment> owner)
        {
            Transform page = PageOf(panel, root, HUDManager.Instance);
            if (page == null)
                return null;

            StartOfRound round = StartOfRound.Instance;
            bool challenge = round != null && round.isChallengeFile;
            return VisorFrameAttachment.Open(new VisorFrameRoundEndAttachment(panel, page, !challenge), root, owner);
        }

        /// <summary>The frame's font, for the page the attachments share.</summary>
        internal static TMP_FontAsset FrameFont() => Font();

        /// <summary>
        /// The panel's stock page shows: active, and its groups' alpha (up to the first that ignores its parents) above
        /// <see cref="VisorRoundEndTable.VisibleAlpha"/>. One read of the cached groups.
        /// </summary>
        internal bool StockShows() => VisorQuotaStock.Alpha(_page, _ancestors) > VisorRoundEndTable.VisibleAlpha;

        /// <summary>Hides again the stock leaves vanilla raised since (<see cref="VisorRoundEndStock.Hold"/>).</summary>
        internal void HoldStock() => _stock?.Hold();

        /// <summary>The feed follows a round-end source (anything else clears the panel's fields).</summary>
        public override void BindSource(IHudSurfaceSource source) => _feed?.Bind(source as IHudRoundEndSource);

        /// <summary>Show reads the page's groups again and arms the panel's block; 0 seconds.</summary>
        public override float Play(HudMotionCue cue)
        {
            if (_feed == null)
                return 0f;
            if (cue == HudMotionCue.Show)
                _ancestors = _page.GetComponentsInParent<CanvasGroup>(true);
            _feed.Play(cue);
            VisorFrameRoundEndPage.Wake();
            return 0f;
        }

        /// <summary>The page draws and takes the light; this attachment's root holds nothing.</summary>
        public override void UseLight(VisorHudLight light)
        {
        }

        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot)
        {
            if (_feed == null)
                return null;
            _stock = new VisorRoundEndStock(_panel, stockRoot);
            return _stock;
        }

        // Made or rebuilt: the block arms (late while the stock page shows, else while a report is live), and the page
        // builds and wakes.
        protected override void Build(RectTransform root)
        {
            if (_feed == null)
                return;
            _feed.Attached(StockShows(), VisorFrameRoundEndPage.ReportLive);
            VisorFrameRoundEndPage.Join(this);
        }

        // The dispose: the source goes and the panel's block leaves the page in the call.
        protected override void ReleaseOtherStock()
        {
            if (_feed == null)
                return;
            _feed.Detach();
            VisorFrameRoundEndPage.Leave(this);
        }

        public void SetPanel(HudRoundEndPanel panel)
        {
        }

        public void SetTitle(string text) => _feed?.SetTitle(text);

        public void SetOutcome(string text, bool success) => _feed?.SetOutcome(text, success);

        public void SetRowCount(int count) => _feed?.SetRowCount(count);

        public void SetRow(int index, string name, string notes) => _feed?.SetRow(index, name, notes);

        /// <summary>The page draws a row's state from its state name, not the icon.</summary>
        public void SetRowState(int index, Sprite state)
        {
        }

        public void SetFooterCells(ReadOnlySpan<HudRoundEndFooterCell> cells) => _feed?.SetFooterCells(cells);

        public void SetAllDead(bool shown) => _feed?.SetAllDead(shown);

        public void SetFines(string title, string line, string total) => _feed?.SetFines(title, line, total);

        public void SetXpRank(string rank, string value, bool promoted) => _feed?.SetXpRank(rank, value, promoted);

        public void SetXpFill(float fill) => _feed?.SetXpFill(fill);

        public void SetXpDetail(int gain, string next, int remaining) => _feed?.SetXpDetail(gain, next, remaining);

        /// <summary>No tier colour is drawn.</summary>
        public void SetXpRankColor(Color? color)
        {
        }

        /// <summary>The fired screen is the quota surface's.</summary>
        public void SetFired(string title, string body)
        {
        }

        public void BeginReveal() => _feed?.BeginReveal();

        public void RevealCell(int slot) => _feed?.RevealCell(slot);

        public void SetCellValue(int slot, string value) => _feed?.SetCellValue(slot, value);

        /// <summary>The page draws no flash.</summary>
        public void ConfirmCell(int slot)
        {
        }

        public void EndReveal() => _feed?.EndReveal();

        // The stock page a panel's block follows: the report's Text under EndgameStats, the XP's LevelUp and the fines'
        // Penalty roots themselves; null for a root that is not the panel's.
        private static Transform PageOf(HudRoundEndPanel panel, Transform root, HUDManager hud)
        {
            if (root == null || hud == null)
                return null;
            switch (panel)
            {
                case HudRoundEndPanel.Report:
                    return root == RoundEndRoots.Report(hud) ? root.Find(HairlineRoundEndStock.ReportPage) : null;
                case HudRoundEndPanel.XpRank:
                    return root == RoundEndRoots.LevelUp(hud) ? root : null;
                case HudRoundEndPanel.Fines:
                    return root == RoundEndRoots.Penalty(hud) ? root : null;
                default:
                    return null;
            }
        }

        private static int LocalSlot()
        {
            StartOfRound round = StartOfRound.Instance;
            GameNetworkManager network = GameNetworkManager.Instance;
            if (round == null || round.allPlayerScripts == null || network == null || network.localPlayerController == null)
                return -1;
            return Array.IndexOf(round.allPlayerScripts, network.localPlayerController);
        }

        private static string StockNotes(int slot)
        {
            HUDManager hud = HUDManager.Instance;
            TextMeshProUGUI[] texts = hud != null && hud.statsUIElements != null ? hud.statsUIElements.playerNotesText : null;
            if (texts == null || slot < 0 || slot >= texts.Length || texts[slot] == null)
                return null;
            return texts[slot].text;
        }
    }
}
