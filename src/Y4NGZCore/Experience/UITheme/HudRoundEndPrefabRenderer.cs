using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;
using RoundEndParam = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndParam;
using RoundEndPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Draws one round-end page (#1523 G3b) as one panel of the theme's RoundEnd prefab. The prefab is one card, so the
    /// pages that share a vanilla card root (the report, XP and fines pages under <c>EndgameStats</c>) share ONE
    /// instance: the first page attached creates it, each page's attachment is a tenant of it, and the last tenant out
    /// destroys it and hands the stock view back. The fired screen has its own card root and so its own card.
    ///
    /// <para><b>Panel.</b> The card shows the LAST panel, in the order Report, XpRank, Fines (Fired alone), whose
    /// tenant is eligible: attached, not hidden by a <see cref="HudMotionCue.Hide"/> cue since its last
    /// <see cref="HudMotionCue.Show"/>, and its vanilla page visible (active, and the product of the enabled
    /// CanvasGroup alphas from the page up to the first group that ignores its parents above 0.02). Vanilla shows its
    /// pages one after another through those groups, so the card follows them without a cue. Once per frame the card
    /// moves: hidden to a panel is <c>SetPanel</c> then Show, one panel to another is <c>SetPanel</c> then Advance,
    /// a panel to none is Hide. A new card starts hidden. #1523 G3l: hidden is a level, not only an edge: on every later
    /// frame with no panel the card holds itself hidden (a Hide its Animator never took is set again), each move logs
    /// one line, and the round boundary hides the report and XP tenants until their next Show.</para>
    ///
    /// <para><b>Data.</b> Each tenant replays only its own panel's fields from the slot's
    /// <see cref="IHudRoundEndSource"/>, on bind and on every <see cref="IHudSurfaceSource.Changed"/>, and the card
    /// polls every distinct source once per frame. The report's tenant alone forwards the source's per-tile reveal
    /// beats (#1523 G3f) to the card, from the Begin it saw to its End; a bind, the card coming back, or the card no
    /// longer showing the report (hidden, or moved to another panel) settles the report instead and ends that tenant's
    /// part in the reveal. Client-local presentation; nothing here replicates.</para>
    /// </summary>
    public sealed class HudRoundEndPrefabRenderer : HudSurfaceRenderer
    {
        private readonly HudRoundEndCardRenderer _card;
        private readonly Func<Transform, Transform> _cardRootOf;
        private readonly Func<Transform, Transform> _pageOf;
        private readonly Func<string, Sprite> _stateSprite;

        /// <summary>
        /// A renderer for <paramref name="panel"/>'s page. <paramref name="cardRootOf"/> maps the slot's root to the card
        /// root: the key of the shared card and the root <paramref name="stockOf"/>'s paths are relative to (null: the
        /// page stays vanilla). <paramref name="pageOf"/> maps the slot's root to the vanilla page whose visibility shows
        /// this panel (null func or result: the slot's root). <paramref name="stockOf"/> names the stock the card hides
        /// under a card root (null func or result: nothing). The instance goes under the card root, or, with
        /// <paramref name="mountBesideCardRoot"/>, beside it, immediately before it among its siblings, so the card root
        /// and everything after it draw above the card. <paramref name="stateSprite"/> maps a row's
        /// <see cref="HudRoundEndRow.StateName"/> to the theme's own sprite (null func or result: vanilla's icon).
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="cardRootOf"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="panel"/> is not a defined panel.</exception>
        public HudRoundEndPrefabRenderer(IHudPrefabSource source, HudRoundEndPanel panel, Func<Transform, Transform> cardRootOf,
            Func<Transform, Transform> pageOf, Func<Transform, HudRoundEndStock> stockOf, bool mountBesideCardRoot,
            Func<string, Sprite> stateSprite = null)
        {
            if ((uint)panel > (uint)HudRoundEndPanel.Fired)
                throw new ArgumentOutOfRangeException(nameof(panel), panel, "Not a defined round-end panel.");

            _cardRootOf = cardRootOf ?? throw new ArgumentNullException(nameof(cardRootOf));
            _card = new HudRoundEndCardRenderer(source, stockOf, mountBesideCardRoot);
            _pageOf = pageOf;
            _stateSprite = stateSprite;
            Panel = panel;
        }

        /// <summary>The panel this renderer's tenants draw.</summary>
        public HudRoundEndPanel Panel { get; }

        /// <summary>
        /// #1523 G3i: the theme's colour for a rank tier on the XP panel's rank text, the tier being the index of the rank
        /// that text shows (0 the first of vanilla's <c>playerLevels</c>); null func or result keeps the text's authored
        /// colour, as does an unknown tier. A theme sets it in its object initializer, before the first
        /// <see cref="Attach"/>; each tenant takes it when it attaches. A property rather than a constructor parameter, so
        /// the constructor shipped Y4NGZUI builds call keeps its signature.
        /// </summary>
        public Func<int, Color?> RankTierColor { get; set; }

        /// <summary>
        /// Joins the card at <paramref name="root"/>'s card root, creating it first when there is none; the attachment is
        /// an <see cref="IHudRoundEndView"/> over the shared card. Null keeps the page vanilla (no card root, an
        /// incomplete prefab or nothing rented).
        /// </summary>
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (root == null)
                return null;
            Transform cardRoot = _cardRootOf(root);
            if (cardRoot == null)
                return null;
            Transform page = _pageOf != null ? _pageOf(root) : null;
            if (page == null)
                page = root;

            HudRoundEndCard card = HudRoundEndCard.Find(cardRoot);
            if (card == null)
            {
                HudRoundEndPrefabAttachment view = _card.AttachCard(cardRoot);
                if (view == null)
                    return null;
                card = HudRoundEndCard.Open(cardRoot, view, Panel);
            }
            return card.Join(Panel, page, _stateSprite, RankTierColor);
        }
    }

    /// <summary>
    /// The stock a round-end card hides under its card root while it lives (#1523 G3b), as paths relative to that root.
    /// A path that does not resolve yet is tried again on every refresh; one that resolves into the card's own instance
    /// is never taken. Never name a CanvasGroup vanilla's Animator writes (a page group): the Animator would fight the
    /// hold every frame. #1789: through its round-end window the card re-asserts what it holds every frame.
    /// </summary>
    public sealed class HudRoundEndStock
    {
        /// <summary>No stock hidden.</summary>
        public static HudRoundEndStock None { get; } = new HudRoundEndStock(null, null, null);

        /// <summary>Copies the three path lists (null reads as empty; null or empty paths are dropped).</summary>
        public HudRoundEndStock(IReadOnlyList<string> groups, IReadOnlyList<string> graphics, IReadOnlyList<string> keepDrawn)
            : this(groups, graphics, keepDrawn, null)
        {
        }

        /// <summary>#1789: copies the four path lists, <paramref name="childGroupsOf"/> as the other three.</summary>
        public HudRoundEndStock(IReadOnlyList<string> groups, IReadOnlyList<string> graphics, IReadOnlyList<string> keepDrawn,
            IReadOnlyList<string> childGroupsOf)
        {
            Groups = Copy(groups);
            Graphics = Copy(graphics);
            KeepDrawn = Copy(keepDrawn);
            ChildGroupsOf = Copy(childGroupsOf);
        }

        /// <summary>Nodes hidden through their CanvasGroup (one is added where there is none, and removed on release); never the card root.</summary>
        public IReadOnlyList<string> Groups { get; }

        /// <summary>
        /// Nodes whose own Graphic is disabled while the card lives (a leaf Image on a node vanilla animates). Release
        /// enables it again only when it is still disabled and vanilla had it enabled; a refresh that finds it enabled
        /// again (vanilla raised it) takes that as vanilla's wish and disables it again.
        /// </summary>
        public IReadOnlyList<string> Graphics { get; }

        /// <summary>
        /// Nodes hidden as <see cref="Graphics"/> are (no need to list them there too) that another mod's visibility
        /// probe still reads as drawn: each gets one child named <c>Y4NGZ_RoundEndProbe</c> with an enabled white Image
        /// (no raycasts) under its own CanvasGroup at alpha 0 (not interactable, no raycasts), destroyed on release.
        /// </summary>
        public IReadOnlyList<string> KeepDrawn { get; }

        /// <summary>
        /// #1789: nodes whose every direct child is hidden as <see cref="Groups"/> are, each child node itself, so a
        /// player-count mod's same-named slots are each claimed. Core enumerates the children when the card binds and on
        /// every refresh, never per frame, and skips a child whose path is also a <see cref="Graphics"/> or
        /// <see cref="KeepDrawn"/> path, one named <c>AllDead</c> (vanilla's all-dead picture, whose CanvasGroup the
        /// report's clips animate), one whose name starts with <c>Y4NGZ_</c> (a Y4NGZ object is never stock), one in the
        /// card's own instance and one already claimed.
        /// </summary>
        public IReadOnlyList<string> ChildGroupsOf { get; }

        private static IReadOnlyList<string> Copy(IReadOnlyList<string> paths)
        {
            var copy = new List<string>(paths != null ? paths.Count : 0);
            if (paths != null)
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    if (!string.IsNullOrEmpty(paths[i]))
                        copy.Add(paths[i]);
                }
            }
            return copy.AsReadOnly();
        }
    }

    /// <summary>
    /// The RoundEnd prefab renderer one card is made with (#1523 G3b): the instance goes under the card root, or
    /// immediately before it, and claims the card root's <see cref="HudRoundEndStock"/>.
    /// </summary>
    internal sealed class HudRoundEndCardRenderer : HudPrefabRenderer
    {
        private readonly Mount _mount;
        private readonly Func<Transform, HudRoundEndStock> _stockOf;

        internal HudRoundEndCardRenderer(IHudPrefabSource source, Func<Transform, HudRoundEndStock> stockOf, bool beside)
            : this(source, stockOf, new Mount(beside))
        {
        }

        private HudRoundEndCardRenderer(IHudPrefabSource source, Func<Transform, HudRoundEndStock> stockOf, Mount mount)
            : base(HudPrefabContract.RoundEnd, source, mount.Parent)
        {
            _mount = mount;
            _stockOf = stockOf;
        }

        /// <summary>The bound card for <paramref name="cardRoot"/>, or null (vanilla).</summary>
        internal HudRoundEndPrefabAttachment AttachCard(Transform cardRoot)
        {
            _mount.CardRoot = cardRoot;
            HudSurfaceAttachment attached;
            try
            {
                attached = Attach(cardRoot);
            }
            finally
            {
                _mount.CardRoot = null;
            }

            var view = attached as HudRoundEndPrefabAttachment;
            if (view != null && _mount.Beside)
                view.PlaceBefore(cardRoot);
            return view;
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding)
        {
            Transform cardRoot = _mount.CardRoot;
            HudRoundEndStock stock = _stockOf != null && cardRoot != null ? _stockOf(cardRoot) : null;
            return new HudRoundEndPrefabAttachment(binding, stock ?? HudRoundEndStock.None);
        }

        // The card root of the attach in progress, so the base's parent callback can mount beside it.
        private sealed class Mount
        {
            internal readonly bool Beside;
            internal Transform CardRoot;

            internal Mount(bool beside)
            {
                Beside = beside;
            }

            internal Transform Parent()
            {
                Transform root = CardRoot;
                if (root == null)
                    return null;
                return Beside ? root.parent : root;
            }
        }
    }

    /// <summary>
    /// The bound RoundEnd prefab (#1523 G3a/G3b): the four panels behind the selector, the report's outcome stamp (G3e),
    /// pooled rows and meter cells, the fines, XP and fired texts, the root Animator's Show, Advance and Hide (#1523 G3l:
    /// <see cref="Cue"/>, which reports whether the trigger was set) and the hidden level the card holds through it
    /// (<see cref="KeepHidden"/>), and the report's per-tile reveal (G3f) and the XP panel's entrance and rank stamp
    /// (G3h) through the Animator's optional <see cref="RoundEndParam"/> parameters, and the XP panel's optional gain
    /// and next-rank lines and rank tint (G3i). It keeps its Animator's state across deactivation. Besides the
    /// <see cref="HudRoundEndStock.Groups"/> and <see cref="HudRoundEndStock.ChildGroupsOf"/> claims the base holds, it
    /// disables each <see cref="HudRoundEndStock.Graphics"/> and <see cref="HudRoundEndStock.KeepDrawn"/> Graphic and
    /// plants each KeepDrawn probe; #1789: <see cref="HudPrefabAttachment.HoldStock"/> re-asserts all of them per frame.
    /// </summary>
    internal sealed class HudRoundEndPrefabAttachment : HudPrefabAttachment, IHudRoundEndView
    {
        internal const string ProbeName = "Y4NGZ_RoundEndProbe";
        private const string HiddenState = "Hidden";
        // #1523 G3l: the controller's other layer-0 states KeepHidden reads (UiThemesGroup3Author's RoundEnd machine),
        // and the root alpha at or under which the card is undrawn (the tenants' page threshold).
        private const string HideState = "Hide";
        private const string ShowState = "Show";
        private const string ShownState = "Shown";
        private const string AdvanceState = "Advance";
        private const float UndrawnAlpha = 0.02f;
        private const int PanelCount = (int)HudRoundEndPanel.Fired + 1;
        private const int RowCount = RoundEndPath.RowCount;
        private const int CellCount = RoundEndPath.MeterCellCount;
        private const int GradeCell = RoundEndPath.GradeCell;
        // #1523 G3h: the column form's notes: vanilla's heading (FillEndGameStats writes "Notes: \n"), Contracted's
        // closing ledger line (PerformanceReportXpLedger.ShiftTotalNoteLine, "> Shift total: N XP"), the foot it
        // becomes and the capped tail.
        private const string NotesHeading = "Notes:";
        // #1882: Coroner's heading over a dead player's cause (its default replaces the notes with
        // "Cause of Death: \n* <cause>\n"; with that option off it follows vanilla's heading).
        private const string CauseOfDeathHeading = "Cause of Death:";
        private const string ShiftTotalLine = "> Shift total:";
        private const string TotalCaption = "SHIFT TOTAL  ";
        private const string MoreSuffix = " more";
        // #1523 G3i: the XP panel's detail lines, +139 XP or -20 XP and NEXT: EMPLOYEE  757 XP.
        private const string XpSuffix = " XP";
        private const string NextCaption = "NEXT: ";
        private const string NextGap = "  ";
        // Vanilla's all-dead picture (EndgameStats/Text/AllDead): the report's clips animate its CanvasGroup and
        // HudRoundEndStamps cuts its Image, so the card never claims it.
        private const string VanillaAllDead = "AllDead";

        // Every live Graphic hold across cards: two cards on one Graphic (a theme switch) share its snapshot.
        private static readonly List<GraphicHold> Holds = new List<GraphicHold>();
        private static readonly int HiddenHash = Animator.StringToHash(HiddenState);
        private static readonly int HideHash = Animator.StringToHash(HideState);
        private static readonly int ShowHash = Animator.StringToHash(ShowState);
        private static readonly int ShownHash = Animator.StringToHash(ShownState);
        private static readonly int AdvanceHash = Animator.StringToHash(AdvanceState);

        private readonly Animator _animator;
        // The root group is the clips'; #1523 G3l: KeepHidden reads it and writes it 0 while the Animator cannot run;
        // #1523 R1: StartHidden and KeepHidden also write it 0 under a settled Hidden, which writes nothing itself.
        private readonly CanvasGroup _rootGroup;
        private readonly CanvasGroup[] _panels = new CanvasGroup[PanelCount];
        private readonly TextMeshProUGUI _title;
        private readonly TextMeshProUGUI _outcome;
        private readonly GameObject _outcomeNode;
        // The stamp's two tints, read from the prefab at bind: its own authored colour, and NO SURVIVORS' (the warning).
        private readonly Color _outcomeSuccessColor;
        private readonly Color _outcomeFailureColor;
        private readonly GameObject[] _rows = new GameObject[RowCount];
        private readonly TextMeshProUGUI[] _rowNames = new TextMeshProUGUI[RowCount];
        private readonly Image[] _rowStates = new Image[RowCount];
        // #1523 G3h: each row's optional shift total (the notes' column form while bound) and its node.
        private readonly TextMeshProUGUI[] _rowTotals = new TextMeshProUGUI[RowCount];
        private readonly GameObject[] _rowTotalNodes = new GameObject[RowCount];
        private readonly TextMeshProUGUI[] _rowNotes = new TextMeshProUGUI[RowCount];
        private readonly GameObject[] _cells = new GameObject[CellCount];
        private readonly TextMeshProUGUI[] _cellLabels = new TextMeshProUGUI[CellCount];
        private readonly TextMeshProUGUI[] _cellValues = new TextMeshProUGUI[CellCount];
        private readonly TextMeshProUGUI[] _cellQualifiers = new TextMeshProUGUI[CellCount];
        private readonly GameObject[] _cellQualifierNodes = new GameObject[CellCount];
        private readonly CanvasGroup _allDead;
        private readonly TextMeshProUGUI _finesTitle;
        private readonly TextMeshProUGUI _finesLine;
        private readonly TextMeshProUGUI _finesTotal;
        private readonly TextMeshProUGUI _rank;
        // #1523 G3i: the rank text's authored colour, which a tier colour replaces while the tier is known.
        private readonly Color _rankAuthoredColor;
        private readonly TextMeshProUGUI _xpValue;
        private readonly Image _xpFill;
        // #1523 G3i: the optional shift-gain stamp and next-rank line, and their nodes; null where the prefab has none.
        private readonly TextMeshProUGUI _xpGain;
        private readonly GameObject _xpGainNode;
        private readonly TextMeshProUGUI _xpNext;
        private readonly GameObject _xpNextNode;
        private readonly TextMeshProUGUI _firedTitle;
        private readonly TextMeshProUGUI _firedBody;
        private readonly GraphicHold[] _holds;
        // #1789: the hold the last HoldOtherStock re-asserted first, for the card's diagnostic.
        private GraphicHold _firstHeldGraphic;

        private string _titleText;
        private string _outcomeText;
        private int _outcomeActive = -1;
        private Color _outcomeColor = UnsetColor;
        private readonly int[] _rowActive = UnsetStates(RowCount);
        private readonly string[] _rowNameText = new string[RowCount];
        private readonly string[] _rowNotesText = new string[RowCount];
        // #1523 G3h: the column form's inputs as last composed (the owner's notes and the cap; 0: none yet), its foot,
        // the live row count that sets the cap, and the builder a capped body reuses.
        private readonly string[] _rowNotesSource = new string[RowCount];
        private readonly int[] _rowNotesCap = new int[RowCount];
        private readonly string[] _rowTotalText = new string[RowCount];
        private readonly int[] _rowTotalActive = UnsetStates(RowCount);
        private int _rowCount;
        private readonly StringBuilder _notesScratch = new StringBuilder();
        private readonly Sprite[] _rowSprite = new Sprite[RowCount];
        private readonly bool[] _rowSpriteKnown = new bool[RowCount];
        private readonly int[] _cellActive = UnsetStates(CellCount);
        private readonly string[] _cellLabelText = new string[CellCount];
        private readonly string[] _cellValueText = new string[CellCount];
        private readonly int[] _cellQualifierActive = UnsetStates(CellCount);
        private readonly string[] _cellQualifierText = new string[CellCount];
        // The report's per-tile reveal (#1523 G3f): each cell's settled value, the count-up text a cell shows in its place
        // while revealing (null: none; held unpainted while pending), whether a reveal runs, whether one waits for the
        // Animator to run, and whether the Animator's Revealing bool may still read true (a reveal ended while the
        // Animator could not run clears it once it runs).
        private readonly string[] _cellSettledText = new string[CellCount];
        private readonly string[] _cellRevealText = new string[CellCount];
        private bool _revealing;
        private bool _revealPending;
        private bool _revealingHeld;
        private string _finesTitleText;
        private string _finesLineText;
        private string _finesTotalText;
        private string _rankText;
        // #1523 G3i: the rank text's tint, and whether this XP entry's promotion has fired Promote.
        private Color _rankColor = UnsetColor;
        private int _rankOverrideTags = -1;
        private bool _promoteFired;
        private string _xpValueText;
        private float _xpFillCache = float.NaN;
        // #1523 G3i: the detail lines' inputs as last composed (a gain of 0 and a null next rank: none yet), their texts
        // and their activity.
        private int _xpGainValue;
        private string _xpGainText;
        private int _xpGainActive = -1;
        private string _xpNextRank;
        private int _xpNextRemaining = -1;
        private string _xpNextText;
        private int _xpNextActive = -1;
        // #1523 G3h: the panel the selector last showed (-1: none yet), which gates the XP panel's Promote.
        private int _selectedPanel = -1;
        private string _firedTitleText;
        private string _firedBodyText;
        // The instance root's activity while a card without a Hidden state waits for its first panel; -1 untouched.
        private int _rootActive = -1;

        internal HudRoundEndPrefabAttachment(HudPrefabBinding binding, HudRoundEndStock stock)
            : base(binding, stock.Groups, stock.ChildGroupsOf)
        {
            _animator = binding.Require<Animator>(string.Empty);
            _rootGroup = binding.Require<CanvasGroup>(string.Empty);
            _panels[(int)HudRoundEndPanel.Report] = Panel(binding, RoundEndPath.Report);
            _panels[(int)HudRoundEndPanel.Fines] = Panel(binding, RoundEndPath.Fines);
            _panels[(int)HudRoundEndPanel.XpRank] = Panel(binding, RoundEndPath.XpRank);
            _panels[(int)HudRoundEndPanel.Fired] = Panel(binding, RoundEndPath.Fired);

            _title = binding.RequireText(RoundEndPath.Title);
            _outcome = binding.RequireText(RoundEndPath.Outcome);
            _outcomeNode = _outcome != null ? _outcome.gameObject : null;
            binding.Require<RectTransform>(RoundEndPath.Rows);
            for (int n = 0; n < RowCount; n++)
            {
                string row = RoundEndPath.Row(n);
                RectTransform rect = binding.Require<RectTransform>(row);
                _rows[n] = rect != null ? rect.gameObject : null;
                _rowNames[n] = binding.RequireText(Child(row, RoundEndPath.Name));
                _rowStates[n] = binding.Require<Image>(Child(row, RoundEndPath.State));
                _rowNotes[n] = binding.RequireText(Child(row, RoundEndPath.Notes));
                _rowTotals[n] = binding.OptionalText(Child(row, RoundEndPath.Total));
                _rowTotalNodes[n] = _rowTotals[n] != null ? _rowTotals[n].gameObject : null;
            }

            binding.Require<RectTransform>(RoundEndPath.Meters);
            binding.Require<HorizontalLayoutGroup>(RoundEndPath.Meters);
            for (int n = 0; n < CellCount; n++)
            {
                string cell = RoundEndPath.MeterCell(n);
                RectTransform rect = binding.Require<RectTransform>(cell);
                _cells[n] = rect != null ? rect.gameObject : null;
                _cellLabels[n] = binding.RequireText(Child(cell, RoundEndPath.Label));
                _cellValues[n] = binding.RequireText(Child(cell, RoundEndPath.Value));
                _cellQualifiers[n] = binding.RequireText(Child(cell, RoundEndPath.Qualifier));
                _cellQualifierNodes[n] = _cellQualifiers[n] != null ? _cellQualifiers[n].gameObject : null;
            }

            binding.Require<RectTransform>(RoundEndPath.AllDead);
            _allDead = binding.Require<CanvasGroup>(RoundEndPath.AllDead);
            TextMeshProUGUI survivors = binding.Require<TextMeshProUGUI>(RoundEndPath.Survivors);
            _outcomeSuccessColor = _outcome != null ? _outcome.color : Color.white;
            _outcomeFailureColor = survivors != null ? survivors.color : _outcomeSuccessColor;
            // NO SURVIVORS never draws on a card; only vanilla's picture shows it, under Vanilla.
            if (survivors != null)
                survivors.enabled = false;
            binding.Require<TextMeshProUGUI>(RoundEndPath.Scrap);
            _finesTitle = binding.RequireText(RoundEndPath.FinesTitle);
            _finesLine = binding.RequireText(RoundEndPath.FinesLine);
            _finesTotal = binding.RequireText(RoundEndPath.FinesTotal);
            _rank = binding.RequireText(RoundEndPath.Rank);
            _rankAuthoredColor = _rank != null ? _rank.color : Color.white;
            _xpValue = binding.RequireText(RoundEndPath.XpValue);
            _xpFill = binding.Require<Image>(RoundEndPath.XpFill);
            // #1523 G3i: the optional detail lines SetXpDetail writes; a prefab without them (before G3h) writes neither.
            _xpGain = binding.OptionalText(RoundEndPath.XpGain);
            _xpGainNode = _xpGain != null ? _xpGain.gameObject : null;
            _xpNext = binding.OptionalText(RoundEndPath.XpNext);
            _xpNextNode = _xpNext != null ? _xpNext.gameObject : null;
            _firedTitle = binding.RequireText(RoundEndPath.FiredTitle);
            _firedBody = binding.RequireText(RoundEndPath.FiredBody);

            _holds = NewHolds(stock);
            // A card hidden with its page keeps its pose when that page's parent is deactivated and comes back.
            if (_animator != null)
                _animator.keepAnimatorStateOnDisable = true;
        }

        public void SetPanel(HudRoundEndPanel panel)
        {
            if ((uint)panel >= PanelCount)
                return;
            for (int i = 0; i < PanelCount; i++)
                WriteAlpha(_panels[i], i == (int)panel ? 1f : 0f);
            _selectedPanel = (int)panel;
        }

        public void SetTitle(string text) => WriteText(_title, ref _titleText, text);

        public void SetOutcome(string text, bool success)
        {
            bool shown = !string.IsNullOrEmpty(text);
            if (shown)
            {
                WriteText(_outcome, ref _outcomeText, text);
                WriteColor(_outcome, ref _outcomeColor, success ? _outcomeSuccessColor : _outcomeFailureColor);
            }
            WriteActive(_outcomeNode, ref _outcomeActive, shown);
        }

        public void SetRowCount(int count)
        {
            _rowCount = count < 0 ? 0 : count > RowCount ? RowCount : count;
            for (int n = 0; n < RowCount; n++)
                WriteActive(_rows[n], ref _rowActive[n], n < count);
            // #1523 G3h: a column form row composed under another cap takes the new one.
            for (int n = 0; n < _rowCount; n++)
            {
                if (_rowNotesCap[n] != 0 && _rowNotesCap[n] != NoteLineCap(_rowCount))
                    WriteColumnNotes(n, _rowNotesSource[n]);
            }
        }

        public void SetRow(int index, string name, string notes)
        {
            if ((uint)index >= RowCount)
                return;
            WriteText(_rowNames[index], ref _rowNameText[index], name);
            if (_rowTotals[index] != null)
                WriteColumnNotes(index, notes);
            else
                WriteText(_rowNotes[index], ref _rowNotesText[index], notes);
        }

        /// <summary>The column form's notes cap by row count (#1523 G3h): a column narrows as players join.</summary>
        internal static int NoteLineCap(int rows) => rows <= 1 ? 10 : rows == 2 ? 8 : 6;

        /// <summary>
        /// The column form of a row's notes (#1523 G3h): the first line dropped when it is vanilla's <c>Notes:</c>
        /// heading, then (#1882) the next first line dropped when it is Coroner's <c>Cause of Death:</c> heading alone
        /// (trimmed, any case; either heading may come without the other, and the <c>* cause</c> line under it stays), a
        /// closing Contracted shift-total line (<c>&gt; Shift total: N XP</c>) returned as
        /// <c>SHIFT TOTAL  N XP</c> (null without one), and the rest in <paramref name="body"/>, capped at
        /// <paramref name="cap"/> lines: past it, the first <paramref name="cap"/> - 1 lines and <c>+N more</c>.
        /// </summary>
        internal static string SplitColumnNotes(string notes, int cap, StringBuilder scratch, out string body)
        {
            notes = notes ?? string.Empty;
            ReadOnlySpan<char> rest = notes.AsSpan().TrimEnd();
            rest = DropHeading(rest, NotesHeading.AsSpan(), StringComparison.Ordinal);
            rest = DropHeading(rest, CauseOfDeathHeading.AsSpan(), StringComparison.OrdinalIgnoreCase);

            string total = null;
            int last = rest.LastIndexOf('\n');
            ReadOnlySpan<char> tail = (last < 0 ? rest : rest.Slice(last + 1)).Trim();
            if (tail.StartsWith(ShiftTotalLine.AsSpan(), StringComparison.Ordinal))
            {
                scratch.Length = 0;
                total = scratch.Append(TotalCaption).Append(tail.Slice(ShiftTotalLine.Length).Trim()).ToString();
                rest = last < 0 ? ReadOnlySpan<char>.Empty : rest.Slice(0, last).TrimEnd();
            }

            int lines = rest.IsEmpty ? 0 : 1;
            for (int i = 0; i < rest.Length; i++)
            {
                if (rest[i] == '\n')
                    lines++;
            }
            if (lines <= cap)
            {
                body = rest.Length == notes.Length ? notes : rest.ToString();
                return total;
            }

            int kept = Math.Max(0, cap - 1), end = 0;
            for (int n = 0; n < kept; n++)
                end += rest.Slice(end).IndexOf('\n') + 1;
            scratch.Length = 0;
            scratch.Append(rest.Slice(0, end)).Append('+').Append(lines - kept).Append(MoreSuffix);
            body = scratch.ToString();
            return total;
        }

        // #1882: rest without its first line when that line, trimmed, is heading; rest unchanged otherwise.
        private static ReadOnlySpan<char> DropHeading(ReadOnlySpan<char> rest, ReadOnlySpan<char> heading, StringComparison comparison)
        {
            int first = rest.IndexOf('\n');
            ReadOnlySpan<char> line = first < 0 ? rest : rest.Slice(0, first);
            if (!line.Trim().Equals(heading, comparison))
                return rest;
            return first < 0 ? ReadOnlySpan<char>.Empty : rest.Slice(first + 1);
        }

        public void SetRowState(int index, Sprite state)
        {
            if ((uint)index >= RowCount)
                return;
            WriteSprite(_rowStates[index], ref _rowSprite[index], ref _rowSpriteKnown[index], state);
        }

        public void SetFooterCells(ReadOnlySpan<HudRoundEndFooterCell> cells)
        {
            if (!Alive)
                return;

            int grade = -1;
            for (int i = cells.Length - 1; i >= 0; i--)
            {
                if (cells[i].IsGrade)
                {
                    grade = i;
                    break;
                }
            }

            int n = 0;
            for (int i = 0; i < cells.Length && n < GradeCell; i++)
            {
                if (i != grade)
                    WriteCell(n++, cells[i]);
            }
            for (; n < GradeCell; n++)
                WriteActive(_cells[n], ref _cellActive[n], false);

            if (grade >= 0)
                WriteCell(GradeCell, cells[grade]);
            else
                WriteActive(_cells[GradeCell], ref _cellActive[GradeCell], false);
        }

        public void SetAllDead(bool shown) =>
            WriteAlpha(_allDead, shown && HudRoundEndStamps.ScrapLost(HudRoundEndStamps.Theme) ? 1f : 0f);

        public void SetFines(string title, string line, string total)
        {
            WriteText(_finesTitle, ref _finesTitleText, title);
            WriteText(_finesLine, ref _finesLineText, line);
            WriteText(_finesTotal, ref _finesTotalText, total);
        }

        // #1523 G3i: Promote stamps the new rank in once per XP entry, at the rank-text change of a promotion (vanilla's
        // level box shakes at that write): the write must change the text from one non-empty rank to another (the first
        // write after a bind or an invalidation is not a change) while the entry raised the rank, the XP panel is
        // selected and this entry has not fired it yet. A demotion never fires it. A write with promoted false and each
        // XP entrance (PlayXpShow) let the next promotion fire it again. A theme flip never replays it: the new
        // attachment starts unfired and its first write is not a change.
        public void SetXpRank(string rank, string value, bool promoted)
        {
            string previous = _rankText;
            bool changed = WriteText(_rank, ref _rankText, rank);
            if (!promoted)
            {
                _promoteFired = false;
            }
            else if (changed && !_promoteFired && !string.IsNullOrEmpty(previous) && !string.IsNullOrEmpty(rank)
                && _selectedPanel == (int)HudRoundEndPanel.XpRank)
            {
                _promoteFired = true;
                Trigger(RoundEndParam.Promote);
            }
            WriteText(_xpValue, ref _xpValueText, value);
        }

        /// <summary>
        /// The card came up on, or moved to, the XP panel (#1523 G3h): the optional <see cref="RoundEndParam.XpShow"/>
        /// trigger plays the theme's entrance for it. Not for an XP entry the card joined already showing. #1523 G3i: each
        /// entrance lets that entry's promotion fire <see cref="RoundEndParam.Promote"/> again.
        /// </summary>
        internal void PlayXpShow()
        {
            _promoteFired = false;
            Trigger(RoundEndParam.XpShow);
        }

        public void SetXpFill(float fill)
        {
            if (!float.IsNaN(fill))
                WriteFill(_xpFill, ref _xpFillCache, fill);
        }

        // #1523 G3i: each line composed again only when its own input moved; a gain of 0 or no next rank hides its line and
        // keeps the last text, so a replay with the same values writes nothing.
        public void SetXpDetail(int gain, string next, int remaining)
        {
            if ((object)_xpGainNode != null)
            {
                if (gain != 0 && gain != _xpGainValue)
                {
                    _xpGainValue = gain;
                    WriteText(_xpGain, ref _xpGainText, GainText(gain));
                }
                WriteActive(_xpGainNode, ref _xpGainActive, gain != 0);
            }
            if ((object)_xpNextNode != null)
            {
                bool shown = !string.IsNullOrEmpty(next);
                if (remaining < 0)
                    remaining = -1;
                if (shown && (remaining != _xpNextRemaining || !string.Equals(next, _xpNextRank, StringComparison.Ordinal)))
                {
                    _xpNextRank = next;
                    _xpNextRemaining = remaining;
                    WriteText(_xpNext, ref _xpNextText, NextText(next, remaining));
                }
                WriteActive(_xpNextNode, ref _xpNextActive, shown);
            }
        }

        // #1523 G3j: a tier tint wins over <color> tags Y4NGZUpgrades writes into the copied rank text; the authored colour
        // lets them show again.
        public void SetXpRankColor(Color? color)
        {
            WriteColor(_rank, ref _rankColor, color ?? _rankAuthoredColor);
            int tags = color.HasValue ? 1 : 0;
            if ((object)_rank != null && Alive && tags != _rankOverrideTags)
            {
                _rankOverrideTags = tags;
                _rank.overrideColorTags = color.HasValue;
            }
        }

        public void SetFired(string title, string body)
        {
            WriteText(_firedTitle, ref _firedTitleText, title);
            WriteText(_firedBody, ref _firedBodyText, body);
        }

        public void BeginReveal()
        {
            if (_revealing || _revealPending)
                EndReveal();
            if (!Alive)
                return;
            // An Animator that cannot run yet holds the reveal until it runs (SyncRevealing): the owner begins it in the
            // frame it publishes the settled report, before the card may be up.
            if (AnimatorLive)
                StartReveal();
            else
                _revealPending = true;
        }

        public void RevealCell(int slot)
        {
            if ((uint)slot >= CellCount)
                return;
            if (_revealPending)
                DropPendingReveal();
            else if (_revealing && Alive)
                Trigger(RoundEndParam.Reveal[slot]);
        }

        public void SetCellValue(int slot, string value)
        {
            if ((!_revealing && !_revealPending) || (uint)slot >= CellCount)
                return;
            value = value ?? string.Empty;
            _cellRevealText[slot] = value;
            // Through the cell's own paint cache, so the settled value's repaint at the reveal's end always lands; a
            // pending reveal paints it when it starts.
            if (_revealing)
                WriteText(_cellValues[slot], ref _cellValueText[slot], value);
        }

        public void ConfirmCell(int slot)
        {
            if ((uint)slot >= CellCount)
                return;
            if (_revealPending)
                DropPendingReveal();
            else if (_revealing && Alive)
                Trigger(RoundEndParam.Confirm[slot]);
        }

        public void EndReveal()
        {
            _revealing = false;
            _revealPending = false;
            for (int n = 0; n < CellCount; n++)
            {
                if (_cellRevealText[n] == null)
                    continue;
                _cellRevealText[n] = null;
                WriteText(_cellValues[n], ref _cellValueText[n], _cellSettledText[n]);
            }
            ReleaseRevealing();
        }

        /// <summary>The instance's parent (the card root, or its parent when mounted beside it); null once released.</summary>
        internal Transform InstanceParent
        {
            get
            {
                GameObject instance = Instance;
                return instance != null ? instance.transform.parent : null;
            }
        }

        /// <summary>#1523 G3l: the root CanvasGroup's alpha, for the card's diagnostics; NaN once the instance is gone.</summary>
        internal float RootAlpha => _rootGroup != null ? _rootGroup.alpha : float.NaN;

        /// <summary>Moves the instance to immediately before <paramref name="cardRoot"/>, its sibling.</summary>
        internal void PlaceBefore(Transform cardRoot)
        {
            GameObject instance = Instance;
            if (instance == null || cardRoot == null || !ReferenceEquals(cardRoot.parent, instance.transform.parent))
                return;
            instance.transform.SetSiblingIndex(cardRoot.GetSiblingIndex());
        }

        /// <summary>
        /// Poses a new card hidden: its Animator's <c>Hidden</c> state at its end, applied now, then (#1523 R1) the root
        /// group at alpha 0, since the prefab authors it at 1 and <c>Hidden</c> is a motionless state that writes
        /// nothing; without that state (or while the Animator cannot run) the instance root stays inactive until
        /// <see cref="Reveal"/>.
        /// </summary>
        internal void StartHidden()
        {
            if (!Alive)
                return;
            if (_animator != null && _animator.isActiveAndEnabled)
            {
                int hidden = Animator.StringToHash(HiddenState);
                if (_animator.HasState(0, hidden))
                {
                    _animator.Play(hidden, 0, 1f);
                    _animator.Update(0f);
                    WriteAlpha(_rootGroup, 0f);
                    return;
                }
            }
            WriteActive(Instance, ref _rootActive, false);
        }

        /// <summary>
        /// Activates an instance root <see cref="StartHidden"/> left inactive, and starts a reveal that waited for its
        /// Animator (#1523 G3f) before the Show cue lands; nothing otherwise.
        /// </summary>
        internal void Reveal()
        {
            if (_rootActive != 0)
                return;
            WriteActive(Instance, ref _rootActive, true);
            SyncRevealing();
        }

        /// <summary>Forgets every cached value, so the next replay writes every field again.</summary>
        internal void Invalidate()
        {
            _titleText = null;
            _outcomeText = null;
            _outcomeActive = -1;
            _outcomeColor = UnsetColor;
            for (int n = 0; n < RowCount; n++)
            {
                _rowActive[n] = -1;
                _rowNameText[n] = null;
                _rowNotesText[n] = null;
                _rowNotesSource[n] = null;
                _rowNotesCap[n] = 0;
                _rowTotalText[n] = null;
                _rowTotalActive[n] = -1;
                _rowSprite[n] = null;
                _rowSpriteKnown[n] = false;
            }
            for (int n = 0; n < CellCount; n++)
            {
                _cellActive[n] = -1;
                _cellLabelText[n] = null;
                _cellValueText[n] = null;
                _cellQualifierActive[n] = -1;
                _cellQualifierText[n] = null;
            }
            _finesTitleText = null;
            _finesLineText = null;
            _finesTotalText = null;
            _rankText = null;
            _rankColor = UnsetColor;
            _rankOverrideTags = -1;
            _xpValueText = null;
            _xpFillCache = float.NaN;
            _xpGainValue = 0;
            _xpGainText = null;
            _xpGainActive = -1;
            _xpNextRank = null;
            _xpNextRemaining = -1;
            _xpNextText = null;
            _xpNextActive = -1;
            _firedTitleText = null;
            _firedBodyText = null;
        }

        /// <summary>
        /// The card's frame step for the reveal (#1523 G3f): a reveal that waited for the Animator starts once it runs,
        /// and a <c>Revealing</c> bool a reveal ended while the Animator could not run is cleared once it runs. A bool
        /// test otherwise.
        /// </summary>
        internal void SyncRevealing()
        {
            if (_revealPending)
            {
                if (AnimatorLive)
                    StartReveal();
            }
            else if (_revealingHeld && !_revealing)
            {
                ReleaseRevealing();
            }
        }

        /// <summary>
        /// #1523 G3l: drives Show, Advance or Hide as <see cref="Drive"/> does and returns whether the trigger was set:
        /// false once the instance is gone, while the Animator cannot run, when its controller lacks the trigger, and for
        /// any other cue. Show and Advance first clear a pending Hide, and Hide a pending Show and Advance, so a trigger
        /// the Animator never took cannot play the opposite move later.
        /// </summary>
        internal bool Cue(HudMotionCue cue)
        {
            if (!Alive)
                return false;
            switch (cue)
            {
                case HudMotionCue.Show:
                    ResetTrigger(Param.Hide);
                    return Trigger(Param.Show);
                case HudMotionCue.Advance:
                    ResetTrigger(Param.Hide);
                    return Trigger(Param.Advance);
                case HudMotionCue.Hide:
                    ResetTrigger(Param.Show);
                    ResetTrigger(Param.Advance);
                    return Trigger(Param.Hide);
                default:
                    return false;
            }
        }

        /// <summary>
        /// #1523 G3l: the card's hidden level, asked by the card on every frame it has no eligible tenant except the one
        /// it cued Hide on, so a Hide the Animator never took (it could not run that frame) or a later re-show cannot
        /// leave the card drawn. <see cref="HudRoundEndHold.None"/> for a released instance and for a root
        /// <see cref="StartHidden"/> left inactive. On a running Animator whose controller declares <c>Hide</c> (without
        /// it, None and the Animator is never queried): in a transition or in the <c>Hide</c> state (its clip lowers the
        /// root), <see cref="HudRoundEndHold.Hiding"/>; settled in <c>Hidden</c> (#1523 R1), a root still drawn (alpha
        /// above 0.02) is set to 0, because that state writes nothing (<see cref="HudRoundEndHold.Zeroed"/>; Hiding while
        /// a suppression holder keeps it), and an undrawn one is Hiding with nothing written; in <c>Show</c>,
        /// <c>Shown</c> or <c>Advance</c> a pending Show and Advance are cleared, then a root already undrawn snaps to the
        /// end of <c>Hidden</c> without a fade (<see cref="HudRoundEndHold.Snapped"/>; a controller without
        /// <c>Hidden</c> takes Hide instead) and a drawn one takes Hide again (<see cref="HudRoundEndHold.Reasserted"/>;
        /// None when its controller lacks the trigger); any other state (a controller without these) is left alone. An
        /// Animator that cannot run leaves the root alpha unwritten, so on an active instance a drawn root is set to 0
        /// (Zeroed; None while a suppression holder keeps it). Allocation-free.
        /// </summary>
        internal HudRoundEndHold KeepHidden()
        {
            if (!Alive || _rootActive == 0)
                return HudRoundEndHold.None;
            if (_animator != null && _animator.isActiveAndEnabled)
            {
                if (!Declares(Param.Hide))
                    return HudRoundEndHold.None;
                if (_animator.IsInTransition(0))
                    return HudRoundEndHold.Hiding;
                int state = _animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                if (state == HideHash)
                    return HudRoundEndHold.Hiding;
                if (state == HiddenHash)
                {
                    if (_rootGroup == null || _rootGroup.alpha <= UndrawnAlpha)
                        return HudRoundEndHold.Hiding;
                    WriteAlpha(_rootGroup, 0f);
                    return _rootGroup.alpha <= UndrawnAlpha ? HudRoundEndHold.Zeroed : HudRoundEndHold.Hiding;
                }
                if (state != ShowHash && state != ShownHash && state != AdvanceHash)
                    return HudRoundEndHold.None;

                ResetTrigger(Param.Show);
                ResetTrigger(Param.Advance);
                if (_rootGroup != null && _rootGroup.alpha <= UndrawnAlpha && _animator.HasState(0, HiddenHash))
                {
                    ResetTrigger(Param.Hide);
                    _animator.Play(HiddenHash, 0, 1f);
                    return HudRoundEndHold.Snapped;
                }
                return Trigger(Param.Hide) ? HudRoundEndHold.Reasserted : HudRoundEndHold.None;
            }

            GameObject instance = Instance;
            if (_rootGroup == null || instance == null || !instance.activeInHierarchy || _rootGroup.alpha <= UndrawnAlpha)
                return HudRoundEndHold.None;
            WriteAlpha(_rootGroup, 0f);
            return _rootGroup.alpha <= UndrawnAlpha ? HudRoundEndHold.Zeroed : HudRoundEndHold.None;
        }

        protected override void Drive(HudMotionCue cue) => Cue(cue);

        // A card mounted under its card root never hides its own instance.
        protected override bool ClaimsStockNode(Transform node) => !Owns(node);

        protected override void ClaimOtherStock(Transform root)
        {
            for (int i = 0; i < _holds.Length; i++)
                Hold(_holds[i], root);
        }

        protected override void ReleaseOtherStock()
        {
            for (int i = 0; i < _holds.Length; i++)
                Let(_holds[i]);
        }

        // A child-group child the card draws, vanilla's all-dead picture, or one a Graphics or KeepDrawn path names, is
        // not a group claim.
        protected override bool ClaimsStockChild(Transform child, string parent, string name)
        {
            if (Owns(child) || string.Equals(name, VanillaAllDead, StringComparison.Ordinal))
                return false;
            string path = parent + "/" + name;
            for (int i = 0; i < _holds.Length; i++)
            {
                if (string.Equals(_holds[i].Path, path, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        // #1789: Hold's per-frame half: a resolved Graphic enabled again is disabled (vanilla's wish now, as Hold takes it)
        // and a KeepDrawn probe gone missing is planted again; an unresolved, refused or destroyed node waits for the next
        // refresh. Allocation-free unless a probe is planted again.
        protected override int HoldOtherStock()
        {
            _firstHeldGraphic = null;
            int held = 0;
            for (int i = 0; i < _holds.Length; i++)
            {
                GraphicHold hold = _holds[i];
                if (hold.Node == null)
                    continue;

                bool raised = false;
                Graphic graphic = hold.Graphic;
                if (graphic != null && graphic.enabled)
                {
                    hold.WasEnabled = true;
                    graphic.enabled = false;
                    raised = true;
                }
                if (hold.KeepDrawn && hold.Probe == null)
                {
                    hold.Probe = NewProbe(hold.Node);
                    raised = true;
                }
                if (!raised)
                    continue;
                held++;
                if (_firstHeldGraphic == null)
                    _firstHeldGraphic = hold;
            }
            return held;
        }

        /// <summary>
        /// #1789: the claim the last <see cref="HudPrefabAttachment.HoldStock"/> re-asserted first, as a diagnostic key
        /// and value (<c>group</c>, <c>Text/PlayerSlot1(Clone) alpha=1.00</c>; or <c>graphic</c>, <c>BGBoxes</c>), a group
        /// before a Graphic as the hold runs; false when it re-asserted nothing. Builds strings: call it only on a frame
        /// that logs.
        /// </summary>
        internal bool DescribeHeld(out string key, out string value)
        {
            string group = FirstHeldGroup(out float alpha);
            if (group != null)
            {
                key = "group";
                value = group + " alpha=" + alpha.ToString("F2", CultureInfo.InvariantCulture);
                return true;
            }

            GraphicHold hold = _firstHeldGraphic;
            key = "graphic";
            value = hold != null ? hold.Path : null;
            return hold != null;
        }

        // #1523 G3h: a column form row's notes and foot, composed again only when the owner's notes or the cap changed.
        private void WriteColumnNotes(int index, string notes)
        {
            int cap = NoteLineCap(_rowCount);
            if (_rowNotesCap[index] == cap && string.Equals(_rowNotesSource[index], notes, StringComparison.Ordinal))
                return;
            _rowNotesSource[index] = notes;
            _rowNotesCap[index] = cap;
            string total = SplitColumnNotes(notes, cap, _notesScratch, out string body);
            WriteText(_rowNotes[index], ref _rowNotesText[index], body);
            if (total != null)
                WriteText(_rowTotals[index], ref _rowTotalText[index], total);
            WriteActive(_rowTotalNodes[index], ref _rowTotalActive[index], total != null);
        }

        private void WriteCell(int index, HudRoundEndFooterCell cell)
        {
            WriteActive(_cells[index], ref _cellActive[index], true);
            WriteText(_cellLabels[index], ref _cellLabelText[index], cell.Label);
            // #1523 G3f: a cell counting up keeps its count-up text; the reveal's end paints this value.
            _cellSettledText[index] = cell.Value;
            if (!_revealing || _cellRevealText[index] == null)
                WriteText(_cellValues[index], ref _cellValueText[index], cell.Value);
            // #1523 G3a-3: the muted third line shows only when the owner has one.
            WriteText(_cellQualifiers[index], ref _cellQualifierText[index], cell.Qualifier);
            WriteActive(_cellQualifierNodes[index], ref _cellQualifierActive[index], !string.IsNullOrEmpty(cell.Qualifier));
        }

        // Whether the root Animator runs now and so takes parameter writes.
        private bool AnimatorLive => Alive && _animator != null && _animator.isActiveAndEnabled;

        // The one gate (#1523 G3f), on a running Animator: a reveal runs only when its controller has the Revealing bool,
        // then paints the count-up text held while it waited. A card without the bool (the h9 theme) stays settled, so
        // none of its tiles hides or counts up, and the held text goes. #1523 G3h: before Revealing goes true the Animator
        // takes one zero-time evaluation with it false and every tile cue still set dropped. A reveal begun in the step
        // another ended (BeginReveal over a running one, or the source's End then Begin) would otherwise reach the
        // controller as true alone, and a tile the old reveal left shown or flashing would stay so.
        private void StartReveal()
        {
            _revealPending = false;
            if (!Declares(RoundEndParam.Revealing))
            {
                Array.Clear(_cellRevealText, 0, CellCount);
                return;
            }
            if (_revealingHeld)
                ReleaseRevealing();
            for (int n = 0; n < CellCount; n++)
            {
                ResetTrigger(RoundEndParam.Reveal[n]);
                ResetTrigger(RoundEndParam.Confirm[n]);
            }
            _animator.Update(0f);
            SetBool(RoundEndParam.Revealing, true);
            _revealing = true;
            _revealingHeld = true;
            for (int n = 0; n < CellCount; n++)
            {
                if (_cellRevealText[n] != null)
                    WriteText(_cellValues[n], ref _cellValueText[n], _cellRevealText[n]);
            }
        }

        // A cue reached a reveal still waiting for the Animator: the card stays settled for the rest of that reveal, and
        // the held count-up text, never painted, goes.
        private void DropPendingReveal()
        {
            _revealPending = false;
            Array.Clear(_cellRevealText, 0, CellCount);
        }

        // The Animator's Revealing bool back to false wherever its controller has it, outside a reveal too. One a reveal
        // set stays held while the Animator cannot take the write (not running), and SyncRevealing retries it.
        private void ReleaseRevealing()
        {
            if (Alive && SetBool(RoundEndParam.Revealing, false))
                _revealingHeld = false;
        }

        /// <summary>Whether <paramref name="node"/> is the instance's root or sits inside it; false once released.</summary>
        internal bool Owns(Transform node)
        {
            GameObject instance = Instance;
            return instance != null && node.IsChildOf(instance.transform);
        }

        // Resolves a hold once its node exists, disables its Graphic whenever it is enabled, and keeps its probe planted.
        private void Hold(GraphicHold hold, Transform root)
        {
            if (hold.Refused || root == null)
                return;
            // The node went down with its page: let the old one go and find the new one.
            if ((object)hold.Node != null && hold.Node == null)
                Let(hold);

            if ((object)hold.Node == null)
            {
                Transform node = root.Find(hold.Path);
                if (node == null)
                    return;
                Graphic graphic = node.GetComponent<Graphic>();
                if (node == root || Owns(node) || (graphic == null && !hold.KeepDrawn))
                {
                    hold.Refused = true;
                    return;
                }

                hold.Node = node;
                if (graphic != null)
                {
                    hold.Graphic = graphic;
                    hold.WasEnabled = SharedSnapshot(graphic);
                    Holds.Add(hold);
                }
            }

            Graphic held = hold.Graphic;
            if (held != null && held.enabled)
            {
                // Enabled now: as found at the claim, or raised by vanilla since, which is vanilla's wish now.
                hold.WasEnabled = true;
                held.enabled = false;
            }
            if (hold.KeepDrawn && hold.Probe == null)
                hold.Probe = NewProbe(hold.Node);
        }

        // Hands one hold back: its probe goes, and its Graphic is enabled again when it is still disabled, vanilla had it
        // enabled and no other card holds it (that one takes the snapshot instead).
        private static void Let(GraphicHold hold)
        {
            GameObject probe = hold.Probe;
            hold.Probe = null;
            hold.Node = null;
            if (probe != null)
                UnityEngine.Object.DestroyImmediate(probe);

            Graphic graphic = hold.Graphic;
            if ((object)graphic == null)
                return;
            hold.Graphic = null;
            Holds.Remove(hold);
            bool wasEnabled = hold.WasEnabled;
            hold.WasEnabled = false;
            if (graphic == null)
                return;

            for (int i = 0; i < Holds.Count; i++)
            {
                if (ReferenceEquals(Holds[i].Graphic, graphic))
                {
                    Holds[i].WasEnabled |= wasEnabled;
                    return;
                }
            }
            if (wasEnabled && !graphic.enabled)
                graphic.enabled = true;
        }

        // Another card's snapshot of graphic, so a second hold never mistakes the first one's disable for vanilla's.
        private static bool SharedSnapshot(Graphic graphic)
        {
            for (int i = 0; i < Holds.Count; i++)
            {
                if (ReferenceEquals(Holds[i].Graphic, graphic))
                    return Holds[i].WasEnabled;
            }
            return false;
        }

        // An enabled white Image another mod's probe reads as drawn, under a group that keeps it invisible and inert.
        private static GameObject NewProbe(Transform node)
        {
            var probe = new GameObject(ProbeName, typeof(RectTransform));
            probe.layer = node.gameObject.layer;
            probe.transform.SetParent(node, false);
            CanvasGroup group = probe.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            Image image = probe.AddComponent<Image>();
            image.color = Color.white;
            image.raycastTarget = false;
            return probe;
        }

        private static GraphicHold[] NewHolds(HudRoundEndStock stock)
        {
            var holds = new GraphicHold[stock.Graphics.Count + stock.KeepDrawn.Count];
            int n = 0;
            for (int i = 0; i < stock.Graphics.Count; i++)
                holds[n++] = new GraphicHold(stock.Graphics[i], false);
            for (int i = 0; i < stock.KeepDrawn.Count; i++)
                holds[n++] = new GraphicHold(stock.KeepDrawn[i], true);
            return holds;
        }

        private static CanvasGroup Panel(HudPrefabBinding binding, string path)
        {
            binding.Require<RectTransform>(path);
            return binding.Require<CanvasGroup>(path);
        }

        private static string Child(string parent, string child) => parent + "/" + child;

        // #1523 G3i: the shift-gain stamp, signed, in invariant digits.
        private static string GainText(int gain)
        {
            string digits = gain.ToString(CultureInfo.InvariantCulture);
            return gain > 0 ? "+" + digits + XpSuffix : digits + XpSuffix;
        }

        // #1523 G3i: the next-rank line, with the XP it still needs while that is known.
        private static string NextText(string next, int remaining)
        {
            string rank = next.ToUpperInvariant();
            return remaining >= 0
                ? string.Concat(NextCaption, rank, NextGap, remaining.ToString(CultureInfo.InvariantCulture), XpSuffix)
                : NextCaption + rank;
        }

        // One stock Graphic a card disables (and, for KeepDrawn, the probe it plants beside it).
        private sealed class GraphicHold
        {
            internal readonly string Path;
            internal readonly bool KeepDrawn;
            internal Transform Node;
            internal Graphic Graphic;
            internal bool WasEnabled;
            internal GameObject Probe;
            // The path resolved into the instance, to the card root, or (Graphics) to a node without a Graphic.
            internal bool Refused;

            internal GraphicHold(string path, bool keepDrawn)
            {
                Path = path;
                KeepDrawn = keepDrawn;
            }
        }
    }

    /// <summary>#1523 G3l: what one <see cref="HudRoundEndPrefabAttachment.KeepHidden"/> step did to a hidden card.</summary>
    internal enum HudRoundEndHold
    {
        /// <summary>Nothing: no instance, a root left inactive, a controller without the card's states, or no Animator and an undrawn root.</summary>
        None,

        /// <summary>The Animator is in a transition or hiding, or settled hidden with the root already undrawn.</summary>
        Hiding,

        /// <summary>The Animator sat in a shown state with the card drawn: Hide was set again.</summary>
        Reasserted,

        /// <summary>The Animator sat in a shown state with the card already undrawn: it was posed hidden, without a fade.</summary>
        Snapped,

        /// <summary>
        /// The root was drawn while the Animator could not run, or (#1523 R1) while it sat settled in a Hidden state that
        /// writes nothing: its alpha was set to 0.
        /// </summary>
        Zeroed
    }

    /// <summary>
    /// One shared round-end card (#1523 G3b): the bound prefab under one card root for the active theme package, its
    /// tenants, and the panel it shows. A relay object beside the instance drives it once per frame. #1523 G3l: every
    /// move and the first hide re-assert of a hide episode log one Info line through Core's log, and
    /// <see cref="EndRound"/> ends the report and XP presentations at the round boundary. #1789: through its round-end
    /// window, and on each cue, the card re-asserts its stock claims (<see cref="HoldStock"/>).
    /// </summary>
    internal sealed class HudRoundEndCard
    {
        private const string RelayName = "Y4NGZ_RoundEndRelay";
        // #1523 G3l: the card's diagnostics, built only when a line is written.
        private const string LogPrefix = "[Y4NGZCore] [RoundEndCard] ";

        private static readonly List<HudRoundEndCard> Live = new List<HudRoundEndCard>();
        private static readonly HudRoundEndPanel[] Order =
        {
            HudRoundEndPanel.Report, HudRoundEndPanel.XpRank, HudRoundEndPanel.Fines, HudRoundEndPanel.Fired
        };

        private static bool _pollWarned;
        private static readonly StringBuilder LogLine = new StringBuilder(256);

        private readonly List<HudRoundEndTenant> _tenants = new List<HudRoundEndTenant>(Order.Length);
        private readonly Transform _root;
        // A theme switch attaches the new theme's tenants before the old ones go: they never join the old card.
        private readonly HudThemePackage _package;
        private GameObject _relay;
        private bool _shown;
        private HudRoundEndPanel _panel;
        // #1523 G3h: an XP tenant joined while its page already showed (a theme replacement or Contracted's rebind
        // mid-XP, the theme coming on mid-page): the card takes that XP entry settled, without XpShow. The card's next
        // move, or a frame with no page showing, clears it.
        private bool _xpJoinedShowing;
        // #1523 G3l: the hide re-assert results this hide episode logged, one bit per HudRoundEndHold (the first at Info,
        // a different one later at Debug); the next Show ends the episode.
        private int _holdsLogged;
        // #1789: whether this round-end window episode logged its stock re-assert line; a frame outside the window ends
        // the episode.
        private bool _stockLogged;

        private HudRoundEndCard(Transform root, HudRoundEndPrefabAttachment view, HudRoundEndPanel first)
        {
            _root = root;
            _package = HudThemePackages.Active;
            View = view;
            _panel = first;
        }

        /// <summary>The bound prefab.</summary>
        internal HudRoundEndPrefabAttachment View { get; }

        /// <summary>The live card at <paramref name="root"/> for the active theme package, or null.</summary>
        internal static HudRoundEndCard Find(Transform root)
        {
            HudThemePackage package = HudThemePackages.Active;
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                HudRoundEndCard card = Live[i];
                // Its root or instance went down with the scene: its tenants still release it.
                if (card._root == null || !card.View.Alive)
                {
                    Live.RemoveAt(i);
                    continue;
                }
                if (ReferenceEquals(card._root, root) && ReferenceEquals(card._package, package))
                    return card;
            }
            return null;
        }

        /// <summary>
        /// #1523 G3l: the round boundary (<c>HudRoundEndRankPatches</c>: the ship leaving, the fired reset, a local
        /// disconnect). On every live card (dead ones are dropped, as <see cref="Find"/> drops them) each Report and
        /// XpRank tenant takes the Hide cue, so neither a page vanilla left visible nor a tenant still reading eligible
        /// holds the card into the next round; Contracted's report begin and Y4NGZUI's round-end slots cue Show each round
        /// and arm them again. Fines and Fired tenants are untouched: vanilla resets the ship while the fired screen
        /// shows. A card hides through its own next <see cref="Flush"/>. One Info line per card that hid an armed tenant.
        /// </summary>
        internal static void EndRound()
        {
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                HudRoundEndCard card = Live[i];
                if (card._root == null || !card.View.Alive)
                {
                    Live.RemoveAt(i);
                    continue;
                }
                card.EndPresentations();
            }
        }

        /// <summary>
        /// Whether <paramref name="candidate"/> is a live card's instance root or sits inside one, under any theme package
        /// (dead cards are dropped, as <see cref="Find"/> drops them). LethalCCTV's station focus never holds such a node.
        /// Allocation-free.
        /// </summary>
        internal static bool Encloses(Transform candidate)
        {
            if (candidate == null)
                return false;
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                HudRoundEndCard card = Live[i];
                if (card._root == null || !card.View.Alive)
                {
                    Live.RemoveAt(i);
                    continue;
                }
                if (card.View.Owns(candidate))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// A new card over <paramref name="view"/>: <paramref name="first"/>'s panel selected, the card hidden, and its
        /// relay planted beside the instance.
        /// </summary>
        internal static HudRoundEndCard Open(Transform root, HudRoundEndPrefabAttachment view, HudRoundEndPanel first)
        {
            var card = new HudRoundEndCard(root, view, first);
            try
            {
                view.SetPanel(first);
                view.StartHidden();
                var relay = new GameObject(RelayName, typeof(RectTransform));
                card._relay = relay;
                relay.transform.SetParent(view.InstanceParent, false);
                relay.AddComponent<HudRoundEndCardRelay>().Card = card;
            }
            catch
            {
                card.Close();
                throw;
            }

            Live.Add(card);
            return card;
        }

        /// <summary>
        /// A new tenant drawing <paramref name="panel"/> while <paramref name="page"/> shows, with the theme's row-state
        /// sprites and (#1523 G3i) rank tier colours.
        /// </summary>
        internal HudRoundEndTenant Join(HudRoundEndPanel panel, Transform page, Func<string, Sprite> stateSprite,
            Func<int, Color?> rankTierColor)
        {
            var tenant = new HudRoundEndTenant(this, panel, page, stateSprite, rankTierColor);
            _tenants.Add(tenant);
            if (panel == HudRoundEndPanel.XpRank && tenant.Eligible)
                _xpJoinedShowing = true;
            return tenant;
        }

        /// <summary>Drops a disposed tenant; the last one out destroys the card and hands its stock back.</summary>
        internal void Leave(HudRoundEndTenant tenant)
        {
            if (_tenants.Remove(tenant) && _tenants.Count == 0)
                Close();
        }

        /// <summary>
        /// The frame's step (the relay's LateUpdate): steps the reveal (#1523 G3f: one waiting for the Animator starts,
        /// a <c>Revealing</c> bool an ended reveal left held clears), polls every distinct source, reads every tenant's
        /// eligibility once (#1523 G3l: a Debug line on each flip), then moves the card to the last eligible panel; a
        /// card that stops showing the report settles any reveal on it. #1523 G3l: with no eligible tenant the card cues
        /// Hide on the frame it stops showing, and on every later frame holds itself hidden
        /// (<see cref="HudRoundEndPrefabAttachment.KeepHidden"/>). Each move logs one Info line, as does the first hide
        /// re-assert of a hide episode. #1789: every frame of the round-end window (<see cref="InRoundEndWindow"/>: while
        /// vanilla could draw the stock; read before the move, so the Hide frame counts) and every cued move re-asserts the
        /// stock (<see cref="HoldStock"/>), after vanilla's Animators wrote. Allocation-free while nothing logs.
        /// </summary>
        internal void Flush()
        {
            if (!View.Alive)
                return;
            View.SyncRevealing();
            PollSources();
            for (int i = 0; i < _tenants.Count; i++)
            {
                if (_tenants[i].ReadEligible())
                    LogEligibility(_tenants[i]);
            }

            // #1789: read before this frame's move flips _shown, so the frame the card hides on still holds the stock.
            bool window = InRoundEndWindow();
            if (!window)
                _stockLogged = false;

            for (int o = Order.Length - 1; o >= 0; o--)
            {
                for (int i = 0; i < _tenants.Count; i++)
                {
                    HudRoundEndTenant tenant = _tenants[i];
                    if (tenant.Panel == Order[o] && tenant.EligibleRead)
                    {
                        // #1789: a cued move already re-asserted the stock; a frame without one holds it here.
                        if (!MoveTo(Order[o]) && window)
                            HoldStock();
                        return;
                    }
                }
            }
            _xpJoinedShowing = false;
            if (_shown)
            {
                _shown = false;
                LeaveReport();
                bool driven = View.Cue(HudMotionCue.Hide);
                LogMove("Hide", driven);
                // #1789: the Hide frame re-asserts the stock too.
                HoldStock();
                return;
            }
            if (window)
                HoldStock();
            HoldHidden();
        }

        /// <summary>
        /// #1789: re-asserts the card's stock claims (<see cref="HudPrefabAttachment.HoldStock"/>): every frame of the
        /// round-end window and once on each cue. The first re-assert of a window episode logs one Info line naming the
        /// first claim it raised and how many it re-asserted that frame. Allocation-free while nothing logs.
        /// </summary>
        internal void HoldStock()
        {
            int held = View.HoldStock();
            if (held == 0 || _stockLogged)
                return;
            _stockLogged = true;

            var log = Y4NGZCore.CorePlugin.Log;
            if (log == null || !View.DescribeHeld(out string key, out string value))
                return;
            log.LogInfo(Describe("stock re-assert", key, value + " count=" + held.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>
        /// The relay came back (its parent was re-activated): every page's group chain is read again, the panel
        /// selector is re-applied and every tenant replays settled (<see cref="HudRoundEndTenant.Settle"/>: a reveal on
        /// the card ends) with nothing taken as already written.
        /// </summary>
        internal void Reenable()
        {
            if (!View.Alive)
                return;
            for (int i = 0; i < _tenants.Count; i++)
                _tenants[i].CachePageGroups();
            View.Invalidate();
            View.SetPanel(_panel);
            for (int i = 0; i < _tenants.Count; i++)
                _tenants[i].Settle();
        }

        // The card's move to panel; true when it cued one (Show or Advance), which (#1789) re-asserted the stock too.
        private bool MoveTo(HudRoundEndPanel panel)
        {
            if (!_shown)
            {
                _shown = true;
                _panel = panel;
                // #1523 G3l: a Show ends the hide episode.
                _holdsLogged = 0;
                View.Reveal();
                View.SetPanel(panel);
                bool driven = View.Cue(HudMotionCue.Show);
                PlayXpEntrance(panel);
                LogMove("Show", driven);
            }
            else if (panel != _panel)
            {
                LeaveReport();
                _panel = panel;
                View.SetPanel(panel);
                bool driven = View.Cue(HudMotionCue.Advance);
                PlayXpEntrance(panel);
                LogMove("Advance", driven);
            }
            else
            {
                return false;
            }

            HoldStock();
            return true;
        }

        // #1789: the round-end window, while vanilla could draw the stock: the card shows, or any tenant's page shows
        // (active, its group chain's alpha above 0.02) as this frame step read it (ReadEligible), whatever its cue. It
        // closes by itself when vanilla's pages fade, whoever cues the card. Allocation-free.
        private bool InRoundEndWindow()
        {
            if (_shown)
                return true;
            for (int i = 0; i < _tenants.Count; i++)
            {
                if (_tenants[i].PageShowingRead)
                    return true;
            }
            return false;
        }

        // #1523 G3l: a frame of a hidden card: the level rule; the hide episode's first re-assert logs at Info, a
        // different re-assert result later in the episode at Debug, each once.
        private void HoldHidden()
        {
            HudRoundEndHold hold = View.KeepHidden();
            if (hold != HudRoundEndHold.Reasserted && hold != HudRoundEndHold.Snapped && hold != HudRoundEndHold.Zeroed)
                return;
            int bit = 1 << (int)hold;
            if ((_holdsLogged & bit) != 0)
                return;
            bool first = _holdsLogged == 0;
            _holdsLogged |= bit;

            var log = Y4NGZCore.CorePlugin.Log;
            if (log == null)
                return;
            string line = Describe("hide re-assert", "result", hold.ToString());
            if (first)
                log.LogInfo(line);
            else
                log.LogDebug(line);
        }

        // #1523 G3l: the report and XP tenants' Hide cue at the round boundary (EndRound).
        private void EndPresentations()
        {
            int hid = 0;
            for (int i = 0; i < _tenants.Count; i++)
            {
                HudRoundEndTenant tenant = _tenants[i];
                if (tenant.Panel != HudRoundEndPanel.Report && tenant.Panel != HudRoundEndPanel.XpRank)
                    continue;
                if (!tenant.CueHidden)
                    hid++;
                tenant.Play(HudMotionCue.Hide);
            }
            if (hid == 0)
                return;

            var log = Y4NGZCore.CorePlugin.Log;
            if (log != null)
                log.LogInfo(Describe("round end", "hid", hid.ToString(CultureInfo.InvariantCulture)));
        }

        // #1523 G3l: one Info line per card move, naming whether its trigger was set.
        private void LogMove(string move, bool driven)
        {
            var log = Y4NGZCore.CorePlugin.Log;
            if (log != null)
                log.LogInfo(Describe(move, "driven", Bool(driven)));
        }

        // #1523 G3l: one Debug line per tenant eligibility flip (its first read too).
        private void LogEligibility(HudRoundEndTenant tenant)
        {
            var log = Y4NGZCore.CorePlugin.Log;
            if (log == null)
                return;
            StringBuilder line = LogLine.Clear();
            line.Append(LogPrefix).Append("tenant ");
            AppendTenant(line, tenant);
            line.Append(" panel=").Append(_panel.ToString()).Append(" shown=").Append(Bool(_shown));
            log.LogDebug(line.ToString());
        }

        // "<what> panel=<Panel> <key>=<value> shown=<bool> cardAlpha=<F2> tenants: <tenant> <tenant>..."
        private string Describe(string what, string key, string value)
        {
            StringBuilder line = LogLine.Clear();
            line.Append(LogPrefix).Append(what)
                .Append(" panel=").Append(_panel.ToString())
                .Append(' ').Append(key).Append('=').Append(value)
                .Append(" shown=").Append(Bool(_shown))
                .Append(" cardAlpha=").Append(Alpha(View.RootAlpha))
                .Append(" tenants:");
            for (int i = 0; i < _tenants.Count; i++)
            {
                line.Append(' ');
                AppendTenant(line, _tenants[i]);
            }
            return line.ToString();
        }

        // "<Panel>(active=<bool> alpha=<F2> cueHidden=<bool> eligible=<bool>)"
        private static void AppendTenant(StringBuilder line, HudRoundEndTenant tenant)
        {
            line.Append(tenant.Panel.ToString())
                .Append("(active=").Append(Bool(tenant.PageActive))
                .Append(" alpha=").Append(Alpha(tenant.PageAlpha))
                .Append(" cueHidden=").Append(Bool(tenant.CueHidden))
                .Append(" eligible=").Append(Bool(tenant.Eligible))
                .Append(')');
        }

        private static string Bool(bool value) => value ? "true" : "false";

        private static string Alpha(float value) => value.ToString("F2", CultureInfo.InvariantCulture);

        // A move to the XP panel cues its entrance (#1523 G3h), except onto an XP entry the card joined already showing.
        private void PlayXpEntrance(HudRoundEndPanel panel)
        {
            if (panel == HudRoundEndPanel.XpRank && !_xpJoinedShowing)
                View.PlayXpShow();
            _xpJoinedShowing = false;
        }

        // #1523 G3f: the card stops showing the report (it hides, or moves on to another panel) while a reveal plays on it:
        // the reveal ends settled, so the report shown again is the final one and joins none of that reveal's remaining
        // beats. A reveal begun while the report is not shown runs once it shows.
        private void LeaveReport()
        {
            if (_panel != HudRoundEndPanel.Report)
                return;
            for (int i = 0; i < _tenants.Count; i++)
            {
                if (_tenants[i].Panel == HudRoundEndPanel.Report)
                    _tenants[i].StopFollowing();
            }
        }

        private void PollSources()
        {
            for (int i = 0; i < _tenants.Count; i++)
            {
                IHudRoundEndSource source = _tenants[i].Source;
                if (source == null || PolledBefore(source, i))
                    continue;
                try
                {
                    source.Poll();
                }
                catch (Exception ex)
                {
                    if (!_pollWarned)
                    {
                        _pollWarned = true;
                        Debug.LogWarning($"[Y4NGZCore] HUD round-end source {source.GetType().Name} failed to poll: {ex.Message}");
                    }
                }
            }
        }

        private bool PolledBefore(IHudRoundEndSource source, int index)
        {
            for (int i = 0; i < index && i < _tenants.Count; i++)
            {
                if (ReferenceEquals(_tenants[i].Source, source))
                    return true;
            }
            return false;
        }

        private void Close()
        {
            Live.Remove(this);
            GameObject relay = _relay;
            _relay = null;
            try
            {
                View.Dispose();
            }
            finally
            {
                if (relay != null)
                    UnityEngine.Object.DestroyImmediate(relay);
            }
        }
    }

    /// <summary>
    /// One round-end page's hold on the shared card (#1523 G3b), the slot's attachment. It replays its own panel's fields
    /// from the slot's <see cref="IHudRoundEndSource"/>, follows its page's visibility and the Show and Hide cues, and
    /// forwards the <see cref="IHudRoundEndView"/> setters to the card. <see cref="Play"/> returns 0, so the consumer's
    /// timing never waits on the card.
    /// </summary>
    internal sealed class HudRoundEndTenant : HudSurfaceAttachment, IHudRoundEndView
    {
        private const float VisibleAlpha = 0.02f;
        private const int RowCount = RoundEndPath.RowCount;

        private static readonly HudRoundEndState Empty = new HudRoundEndState();

        private readonly HudRoundEndCard _card;
        private readonly Transform _page;
        // The page's CanvasGroups up to the first that ignores its parents, read at bind, on a Show cue (#1523 G3l) and
        // when the card comes back.
        private readonly List<CanvasGroup> _pageGroups = new List<CanvasGroup>(4);
        private readonly Func<string, Sprite> _stateSprite;
        // #1523 G3i: the theme's colour for a rank tier (HudRoundEndPrefabRenderer.RankTierColor); null: none.
        private readonly Func<int, Color?> _rankTierColor;
        private readonly string[] _spriteNames = new string[RowCount];
        private readonly Sprite[] _sprites = new Sprite[RowCount];
        private readonly HudRoundEndFooterCell[] _footer = new HudRoundEndFooterCell[RoundEndPath.MeterCellCount];
        private readonly Action _onChanged;
        private readonly Action<HudRoundEndBeat, int, string> _onBeat;
        private IHudRoundEndSource _source;
        private bool _cueHidden;
        private bool _disposed;
        // #1523 G3f: following the source's reveal, from a Begin this tenant forwarded to its End. A bind, the card
        // coming back or the card ceasing to show the report settles the card instead, so a tenant never plays the cues
        // of a reveal it joined midway or saw interrupted.
        private bool _following;
        // #1523 G3l: Eligible as the card's frame step last read it (-1: not read yet), so only a flip logs.
        private int _eligibleRead = -1;
        // #1789: the page visible as the card's frame step last read it, whatever the cue (the round-end window).
        private bool _pageShowingRead;

        internal HudRoundEndTenant(HudRoundEndCard card, HudRoundEndPanel panel, Transform page, Func<string, Sprite> stateSprite,
            Func<int, Color?> rankTierColor)
        {
            _card = card;
            Panel = panel;
            _page = page;
            _stateSprite = stateSprite;
            _rankTierColor = rankTierColor;
            _onChanged = Replay;
            _onBeat = OnBeat;
            CachePageGroups();
        }

        internal HudRoundEndPanel Panel { get; }

        internal IHudRoundEndSource Source => _source;

        /// <summary>Not hidden by a cue and its page visible; allocation-free.</summary>
        internal bool Eligible => !_disposed && !_cueHidden && PageVisible();

        /// <summary>#1523 G3l: <see cref="Eligible"/> as the card's frame step last read it (<see cref="ReadEligible"/>).</summary>
        internal bool EligibleRead => _eligibleRead == 1;

        /// <summary>
        /// #1789: the page visible (active, its group chain's alpha above 0.02) as the card's frame step last read it
        /// (<see cref="ReadEligible"/>), whatever the cue: vanilla could draw the card's stock.
        /// </summary>
        internal bool PageShowingRead => _pageShowingRead;

        /// <summary>#1523 G3l: hidden by a Hide cue since the last Show.</summary>
        internal bool CueHidden => _cueHidden;

        /// <summary>#1523 G3l: the vanilla page exists and is active in the hierarchy.</summary>
        internal bool PageActive
        {
            get
            {
                Transform page = _page;
                return page != null && page.gameObject.activeInHierarchy;
            }
        }

        /// <summary>
        /// #1523 G3l: the product of the enabled CanvasGroup alphas on the cached page chain, up to the first group that
        /// ignores its parents (1 with none); the page shows above 0.02. Allocation-free.
        /// </summary>
        internal float PageAlpha
        {
            get
            {
                float alpha = 1f;
                for (int i = 0; i < _pageGroups.Count; i++)
                {
                    CanvasGroup group = _pageGroups[i];
                    if (group == null || !group.enabled)
                        continue;
                    alpha *= group.alpha;
                    if (group.ignoreParentGroups)
                        break;
                }
                return alpha;
            }
        }

        /// <summary>
        /// Show lets the page's visibility show the panel again; Hide hides it until the next Show. Returns 0. #1523 G3l:
        /// Show also reads the page's group chain again, so a CanvasGroup added on that chain since the bind counts from
        /// this presentation on. #1789: Show, Advance and Hide each re-assert the card's stock at once
        /// (<see cref="HudRoundEndCard.HoldStock"/>).
        /// </summary>
        public override float Play(HudMotionCue cue)
        {
            if (_disposed)
                return 0f;
            if (cue == HudMotionCue.Show)
            {
                _cueHidden = false;
                CachePageGroups();
            }
            else if (cue == HudMotionCue.Hide)
            {
                _cueHidden = true;
            }
            if (cue == HudMotionCue.Show || cue == HudMotionCue.Advance || cue == HudMotionCue.Hide)
                _card.HoldStock();
            return 0f;
        }

        /// <summary>
        /// #1523 G3l: reads <see cref="Eligible"/> for the card's frame step into <see cref="EligibleRead"/>; true when it
        /// differs from the last read (the first read too). #1789: the page is read once, whatever the cue, into
        /// <see cref="PageShowingRead"/> too. Allocation-free.
        /// </summary>
        internal bool ReadEligible()
        {
            _pageShowingRead = !_disposed && PageVisible();
            int read = _pageShowingRead && !_cueHidden ? 1 : 0;
            if (read == _eligibleRead)
                return false;
            _eligibleRead = read;
            return true;
        }

        /// <summary>Re-asserts the card's stock claim (the base's groups, then the Graphics and probes).</summary>
        public override void Refresh()
        {
            if (!_disposed)
                _card.View.Refresh();
        }

        /// <summary>
        /// Follows <paramref name="source"/> when it is a round-end source (anything else reads as none) and replays it
        /// settled (<see cref="Settle"/>).
        /// </summary>
        public override void BindSource(IHudSurfaceSource source)
        {
            if (_disposed)
                return;
            var next = source as IHudRoundEndSource;
            if (!ReferenceEquals(next, _source))
            {
                Unsubscribe();
                _source = next;
                if (_source != null)
                {
                    _source.Changed += _onChanged;
                    if (OwnsReveal)
                        _source.Beat += _onBeat;
                }
            }
            Settle();
        }

        public override void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Unsubscribe();
            // #1523 G3f: a reveal that loses its tenant leaves the card settled.
            StopFollowing();
            _card.Leave(this);
        }

        /// <summary>
        /// Writes this tenant's panel's fields from its source (none: the empty state) into the card. A cell counting up
        /// in a reveal the card runs keeps its count-up text (#1523 G3f).
        /// </summary>
        internal void Replay()
        {
            if (_disposed)
                return;
            HudRoundEndPrefabAttachment view = _card.View;
            HudRoundEndState state = _source != null ? _source.Current : null;
            if (state == null)
                state = Empty;

            switch (Panel)
            {
                case HudRoundEndPanel.Report:
                    ReplayReport(view, state);
                    break;
                case HudRoundEndPanel.XpRank:
                    // #1523 G3i: the tier's tint before the rank text, so a promotion's new rank lands in its colour.
                    view.SetXpRankColor(state.RankTier >= 0 && _rankTierColor != null ? _rankTierColor(state.RankTier) : null);
                    view.SetXpRank(state.RankLabel, state.RankValue, state.RankPromoted);
                    view.SetXpFill(state.RankFill);
                    view.SetXpDetail(state.RankGain, state.RankNext, state.RankRemaining);
                    break;
                case HudRoundEndPanel.Fines:
                    view.SetFines(state.FinesTitle, state.FinesLine, state.FinesTotal);
                    break;
                case HudRoundEndPanel.Fired:
                    view.SetFired(state.FiredTitle, state.FiredBody);
                    break;
            }
        }

        /// <summary>
        /// An attach-type replay (#1523 G3f): the bind, and the card coming back. The report's tenant first stops
        /// following any reveal and ends it on the card, so the card shows the settled report; then <see cref="Replay"/>.
        /// </summary>
        internal void Settle()
        {
            if (_disposed)
                return;
            if (OwnsReveal)
            {
                _following = false;
                _card.View.EndReveal();
            }
            Replay();
        }

        /// <summary>
        /// The card stopped showing the report while this tenant followed a reveal (#1523 G3f): the reveal ends on the card,
        /// settled (one still waiting for the Animator is dropped), and the rest of its beats are ignored. Nothing while
        /// not following.
        /// </summary>
        internal void StopFollowing()
        {
            if (!_following)
                return;
            _following = false;
            _card.View.EndReveal();
        }

        internal void CachePageGroups()
        {
            _pageGroups.Clear();
            for (Transform node = _page; node != null; node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if (group == null)
                    continue;
                _pageGroups.Add(group);
                if (group.ignoreParentGroups)
                    break;
            }
        }

        public void SetPanel(HudRoundEndPanel panel)
        {
            if (!_disposed)
                _card.View.SetPanel(panel);
        }

        public void SetTitle(string text)
        {
            if (!_disposed)
                _card.View.SetTitle(text);
        }

        public void SetOutcome(string text, bool success)
        {
            if (!_disposed)
                _card.View.SetOutcome(text, success);
        }

        public void SetRowCount(int count)
        {
            if (!_disposed)
                _card.View.SetRowCount(count);
        }

        public void SetRow(int index, string name, string notes)
        {
            if (!_disposed)
                _card.View.SetRow(index, name, notes);
        }

        public void SetRowState(int index, Sprite state)
        {
            if (!_disposed)
                _card.View.SetRowState(index, state);
        }

        public void SetFooterCells(ReadOnlySpan<HudRoundEndFooterCell> cells)
        {
            if (!_disposed)
                _card.View.SetFooterCells(cells);
        }

        public void SetAllDead(bool shown)
        {
            if (!_disposed)
                _card.View.SetAllDead(shown);
        }

        public void SetFines(string title, string line, string total)
        {
            if (!_disposed)
                _card.View.SetFines(title, line, total);
        }

        public void SetXpRank(string rank, string value, bool promoted)
        {
            if (!_disposed)
                _card.View.SetXpRank(rank, value, promoted);
        }

        public void SetXpFill(float fill)
        {
            if (!_disposed)
                _card.View.SetXpFill(fill);
        }

        public void SetXpDetail(int gain, string next, int remaining)
        {
            if (!_disposed)
                _card.View.SetXpDetail(gain, next, remaining);
        }

        public void SetXpRankColor(Color? color)
        {
            if (!_disposed)
                _card.View.SetXpRankColor(color);
        }

        public void SetFired(string title, string body)
        {
            if (!_disposed)
                _card.View.SetFired(title, body);
        }

        /// <summary>The reveal calls act as the source's beats do (#1523 G3f): the report's tenant follows them, any other ignores them.</summary>
        public void BeginReveal() => OnBeat(HudRoundEndBeat.Begin, -1, null);

        public void RevealCell(int slot) => OnBeat(HudRoundEndBeat.Reveal, slot, null);

        public void SetCellValue(int slot, string value) => OnBeat(HudRoundEndBeat.Value, slot, value);

        public void ConfirmCell(int slot) => OnBeat(HudRoundEndBeat.Confirm, slot, null);

        public void EndReveal() => OnBeat(HudRoundEndBeat.End, -1, null);

        // #1523 G3f: the reveal is the report's tiles, so only the report's tenant forwards it: one source feeds several
        // tenants of one card, and the card takes each beat once.
        private bool OwnsReveal => Panel == HudRoundEndPanel.Report;

        // Begin starts following; Reveal, Value and Confirm reach the card only while following; End stops it.
        private void OnBeat(HudRoundEndBeat beat, int slot, string value)
        {
            if (_disposed || !OwnsReveal)
                return;
            HudRoundEndPrefabAttachment view = _card.View;
            switch (beat)
            {
                case HudRoundEndBeat.Begin:
                    _following = true;
                    view.BeginReveal();
                    break;
                case HudRoundEndBeat.Reveal:
                    if (_following)
                        view.RevealCell(slot);
                    break;
                case HudRoundEndBeat.Value:
                    if (_following)
                        view.SetCellValue(slot, value);
                    break;
                case HudRoundEndBeat.Confirm:
                    if (_following)
                        view.ConfirmCell(slot);
                    break;
                case HudRoundEndBeat.End:
                    if (_following)
                    {
                        _following = false;
                        view.EndReveal();
                    }
                    break;
            }
        }

        private void Unsubscribe()
        {
            if (_source == null)
                return;
            _source.Changed -= _onChanged;
            if (OwnsReveal)
                _source.Beat -= _onBeat;
            _source = null;
        }

        // The title, the outcome stamp, the rows, the meter cells (the owner's plain cells, then the grade cell while
        // there is a grade) and the all-dead flag.
        private void ReplayReport(HudRoundEndPrefabAttachment view, HudRoundEndState state)
        {
            view.SetTitle(state.Title);
            view.SetOutcome(state.Outcome, state.OutcomeSuccess);
            int count = state.RowCount;
            view.SetRowCount(count);
            IReadOnlyList<HudRoundEndRow> rows = state.Rows;
            for (int i = 0; i < count; i++)
            {
                HudRoundEndRow row = rows[i];
                view.SetRow(i, row.Name, row.Notes);
                Sprite named = NamedSprite(i, row.StateName);
                view.SetRowState(i, named != null ? named : row.State);
            }

            int cells = 0;
            List<HudRoundEndFooterCell> footer = state.FooterCells;
            for (int i = 0; i < footer.Count && cells < RoundEndPath.GradeCell; i++)
            {
                HudRoundEndFooterCell cell = footer[i];
                _footer[cells++] = new HudRoundEndFooterCell(cell.Label, cell.Value, cell.Qualifier, false);
            }
            string grade = state.EffectiveGrade;
            if (grade != null)
                _footer[cells++] = new HudRoundEndFooterCell(HudRoundEndState.GradeLabel, grade, null, true);
            view.SetFooterCells(new ReadOnlySpan<HudRoundEndFooterCell>(_footer, 0, cells));
            view.SetAllDead(state.AllDead);
        }

        // The theme's sprite for a row's state name, asked once per name per row (a miss is remembered too).
        private Sprite NamedSprite(int index, string name)
        {
            if (_stateSprite == null || string.IsNullOrEmpty(name))
                return null;
            if (!string.Equals(name, _spriteNames[index], StringComparison.Ordinal))
            {
                _spriteNames[index] = name;
                _sprites[index] = _stateSprite(name);
            }
            return _sprites[index];
        }

        private bool PageVisible() => PageActive && PageAlpha > VisibleAlpha;
    }

    /// <summary>
    /// Drives one <see cref="HudRoundEndCard"/> from its own object beside the instance (#1523 G3b), so a card whose
    /// instance waits inactive still steps: the frame's step in LateUpdate, the re-apply when its parent comes back.
    /// </summary>
    internal sealed class HudRoundEndCardRelay : MonoBehaviour
    {
        internal HudRoundEndCard Card;

        internal void LateUpdate()
        {
            HudRoundEndCard card = Card;
            if (card != null)
                card.Flush();
        }

        internal void OnEnable()
        {
            HudRoundEndCard card = Card;
            if (card != null)
                card.Reenable();
        }
    }
}
