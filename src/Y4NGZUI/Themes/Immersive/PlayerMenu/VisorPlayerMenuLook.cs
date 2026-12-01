using System;
using UnityEngine;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Which ink a part or text takes; the colour of each is <see cref="ImmersiveStyle"/>'s.</summary>
    internal enum VisorMenuInkKind
    {
        /// <summary>The theme draws nothing here.</summary>
        None,

        /// <summary>Not touched: the consumer's own colour and sprite stay.</summary>
        Stock,

        /// <summary>The graphic is hidden.</summary>
        Hidden,

        /// <summary>Alpha 0 with its raycast target kept, so it still catches clicks.</summary>
        Clear,

        /// <summary><see cref="ImmersiveStyle.Frame"/>.</summary>
        Frame,

        /// <summary><see cref="ImmersiveStyle.Accent"/>.</summary>
        Accent,

        /// <summary><see cref="ImmersiveStyle.Warning"/>.</summary>
        Warning,

        /// <summary><see cref="ImmersiveStyle.Plate"/>.</summary>
        Plate,

        /// <summary><see cref="VisorPlayerMenuLook.WashedPlate"/>: the plate under the accent wash.</summary>
        PlateWash,
    }

    /// <summary>One ink decision: a kind and a level, the 0..1 multiplier on its alpha.</summary>
    internal readonly struct VisorMenuInk : IEquatable<VisorMenuInk>
    {
        internal readonly VisorMenuInkKind Kind;
        internal readonly float Level;

        internal VisorMenuInk(VisorMenuInkKind kind, float level)
        {
            Kind = kind;
            Level = level;
        }

        public bool Equals(VisorMenuInk other) => Kind == other.Kind && Level == other.Level;

        public override bool Equals(object obj) => obj is VisorMenuInk other && Equals(other);

        public override int GetHashCode() => (int)Kind * 397 ^ Level.GetHashCode();

        public override string ToString() => Kind + "@" + Level.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// What the attachment reads from the live menu at walk time for the owner of one part or text: its selection, hover, keyboard
    /// focus and tone. A flag the menu does not show stays false.
    /// </summary>
#pragma warning disable CS0649 // the attachment assigns every field from the live menu
    internal struct VisorMenuState
    {
        internal bool Selected;
        internal bool Hovered;
        internal bool Focused;

        /// <summary>Owned, equipped or maxed.</summary>
        internal bool Complete;

        /// <summary>Behind a rank gate or a missing requirement.</summary>
        internal bool Locked;

        /// <summary>The wallet cannot pay the price (the chip or price is in Warning tone).</summary>
        internal bool CannotAfford;

        /// <summary>The control is not interactable.</summary>
        internal bool Disabled;

        /// <summary>The stock tone is Danger.</summary>
        internal bool Danger;

        /// <summary>The stock tone is Dim (muted, lore, locked, any dark tint).</summary>
        internal bool Dim;

        /// <summary>The part belongs to a perk-tree node (<c>TreeNode_*</c>), which is blue only while hovered or focused.</summary>
        internal bool PerkNode;

        /// <summary>The part sits under an Employee File performance row (<see cref="VisorPlayerMenuLook.RecordRowPrefix"/>).</summary>
        internal bool RecordRow;
    }
#pragma warning restore CS0649

    /// <summary>The edge of a rect a rule is drawn along.</summary>
    internal enum VisorMenuRuleEdge
    {
        None,
        Top,
        Bottom,
        Left,
        Right,
    }

    /// <summary>What the theme does to one menu part; <see cref="VisorMenuInkKind.None"/> in a field means it draws nothing there.</summary>
    internal struct VisorMenuPartLook
    {
        /// <summary>The part's own graphic (a selected tile's is the accent wash).</summary>
        internal VisorMenuInk Image;

        /// <summary>The theme's outline graphic stretched to the part's rect.</summary>
        internal VisorMenuInk Outline;

        /// <summary>A rule along <see cref="RuleEdge"/> of the part's rect.</summary>
        internal VisorMenuInk Rule;

        internal VisorMenuRuleEdge RuleEdge;

        /// <summary>Four L brackets at the rect's corners (menu units, 0 for none) and their ink.</summary>
        internal float BracketArm;

        internal VisorMenuInk Bracket;

        /// <summary>A bar inside the rect's bottom edge (the equipped cosmetic card's).</summary>
        internal VisorMenuInk Bar;

        /// <summary>The part's whole subtree is hidden with it.</summary>
        internal bool HidesSubtree;

        /// <summary>The outline sits wholly outside the part's rect (a perk node's), so it never reaches what is drawn inside it.</summary>
        internal bool OutlineOutside;
    }

    /// <summary>How one menu text is set.</summary>
    internal struct VisorMenuTextLook
    {
        /// <summary>The text's own ink (a metric pair's label words).</summary>
        internal VisorMenuInk Ink;

        /// <summary>The marked runs inside the text: a hint's key names, a metric pair's values; <see cref="VisorMenuInkKind.None"/> for the rest.</summary>
        internal VisorMenuInk MarkedInk;

        internal bool UpperCase;

        /// <summary>TMP <c>characterSpacing</c> (hundredths of an em); NaN keeps the menu's own.</summary>
        internal float Spacing;

        /// <summary>The smallest size the shared fit may auto-size the text to, menu units.</summary>
        internal float FitFloor;
    }

    /// <summary>
    /// The Immersive look of Y4NGZUpgrades' player menu: which ink every part and text takes by its role (the shared
    /// <see cref="PlayerMenuParts"/> classifier) and the state the menu shows, and the text case, spacing and fit floor. Positions and
    /// sizes stay the menu's; the place rule is <see cref="VisorPlayerMenuPlace"/>. Engine-free; no allocation.
    /// <para>
    /// <b>Blue select</b> is a selected rail item, tab, row or card (outline, wash, text and icon in <see cref="ImmersiveStyle.Accent"/>);
    /// a perk-tree node is blue select only while hovered or keyboard-focused, never for selected alone. Accent is otherwise only
    /// for headers, values and the active segment's underline. Warning is for a price the wallet cannot pay and for the Danger tone.
    /// </para>
    /// </summary>
    internal static class VisorPlayerMenuLook
    {
        // ------------------------------------------------------------------------------------------------ names

        /// <summary>A perk-tree node's name in the live menu (<c>PurchaseMenu.BindTreeNode</c>); the UPGRADES page's tiles are the same prefab.</summary>
        internal const string TreeNodePrefix = PlayerMenuParts.TreeNodePrefix;

        /// <summary>The inspector column's section (the U frames' left column rule); the mode rail is <see cref="PlayerMenuParts.ModeRail"/>.</summary>
        internal const string InspectorSection = "DetailView";

        /// <summary>Every object the Immersive attachment adds starts with this, so the walk skips it and no consumer name lookup finds one.</summary>
        internal const string ChromePrefix = "Immersive";

        internal const string NodeNameLine1 = PlayerMenuParts.NodeNameLine1;
        internal const string NodeNameLine2 = PlayerMenuParts.NodeNameLine2;
        internal const string PreviewImage = PlayerMenuParts.PlayerPreviewTexture;

        // The live menu's names the shared classifier does not know (export upgrades-main-1f3cc14f, Gui/PlayerMenuPaths.cs).
        internal const string RowPlatePrefix = "RowPlate_";
        internal const string FocusTag = "FocusTag";
        internal const string Badge = PlayerMenuParts.NodeBadge;
        internal const string LockedGroup = PlayerMenuParts.GateParent;
        internal const string LinesLit = "LinesLit", LinesDim = "LinesDim", LinePrefix = "Line_";
        internal const string PurchaseFlash = "PurchaseFlash";
        internal const string PopupCard = "Card", OkButton = "OkBtn";
        internal const string MetricLine = "MetricLine";
        private const string PopupRoot = "Popup", TooltipRoot = "Tooltip", CloneSuffix = "(Clone)";
        private const string IconPaneName = "IconPane";

        /// <summary>The Employee File's performance rows (<c>PerformanceRow_1</c> and on): the picture and marker under one take <see cref="RecordIconLevel"/>.</summary>
        internal const string RecordRowPrefix = "PerformanceRow_";
        private const string ScrollSuffix = "Scroll";

        // Plates and strips of the live menu with no counterpart in the U frames: hidden, as is a scroll view's own plate (a name ending
        // in Scroll). A hidden raycast target keeps its raycast.
        private static readonly string[] HiddenNames = { "TabStrip", "TreeGlass", "HeadingStrip", "PreviewSurface", "TierDepth", "Viewport" };

        /// <summary>
        /// The live menu's names the theme leaves as the menu draws them, each on purpose, as <c>parent/name</c> (<c>*</c>: any parent; a
        /// name ending in <c>_</c> matches by prefix). Row IPM-A1 holds every bind name of the live menu to a decision or to this list.
        /// </summary>
        internal static readonly string[] StockOnPurpose =
        {
            // The root: no graphic of its own; its scaler is the place rule's and its group the menu's open and close fade.
            "*/" + PlayerMenuParts.MenuRoot,
            // Containers with no graphic of their own; their children carry the decisions. LinesLit's and LinesDim's groups draw the
            // tree lines at 0.6 and 0.3, and a KeyboardFocusRing's group is the menu's focus fade the theme's brackets fade with.
            "*/TreeArea", "*/RowPlates", "*/Open", "*/Locked", "*/LinesDim", "*/LinesLit", "*/Nodes", "*/TreeTabs", "*/UpgradesPage",
            "*/Content", "*/PopupLayer", "*/Pips", "*/Badge", "*/KeyboardFocusRing", "*/CosmeticFilters", "*/CardGrid",
            "*/ProgressPips", "*/RequiresBlock", "*/RequiresRow_", "*/LevelRows", "*/CollectionRow_", "*/AmmoSummaryRow_",
            "*/Chevron", "*/Buttons", "*/Popup(Clone)",
            // A cosmetic's or a collection card's thumbnail keeps its colours, and a preset's swatch. A performance row's icon and its
            // marker text (IconPane/IconMarker, found in no other card) take Frame ink instead.
            "IconPane/Icon", "*/Swatch",
            // The click-away catchers behind a popup and the theme chooser: the popup's dimmer stays the menu's.
            "*/Dismiss", "*/ThemeDismiss",
        };

        // Fill parts that are tiles in the U frames: the class and filter tabs and the Employee File home cell (blue select when active).
        private static readonly string[] TileFillPrefixes = { "TreeTab_", "CosmeticFilter_", HomeCell };

        /// <summary>The Employee File home cell: a tile whose title the menu draws in the highlight while its view shows.</summary>
        internal const string HomeCell = "EmployeeFileCell";

        /// <summary>
        /// Header texts, in Accent: the round 2 README's "Blue: every element and its role" header rows by the part-name map of the round 1
        /// README and <c>Gui/PlayerMenuPaths.cs</c>: the Employee File title, the three panel titles. The inspector name (<c>Name</c> under
        /// <c>NameHdr</c>) and a popup title (<c>Title</c> under <c>Card</c>) are matched by parent in <see cref="IsHeader"/>.
        /// </summary>
        internal static readonly string[] HeaderNames = { "FileTitle", "PerformanceTitle", "CollectionTitle", "AmmunitionTitle" };

        /// <summary>
        /// Value texts, in Accent, by the same sources; <see cref="ValueParents"/> holds each name's parent prefix (null: any parent): the
        /// wallet and next-rank XP, a row plate's price (open or locked), a node's price chip and a small node's badge price, a level row's
        /// cost, an Employee File stat value and the run line, a collection count and total, an ammunition count, a cosmetic card's price
        /// or status, a list row's price and a tile's price caption.
        /// </summary>
        internal static readonly string[] ValueNames =
        {
            "Currency", "RankXp", "Price", "Chip", "BadgePrice", "LevelCost", "Value", "PerformanceRoundSummary", "Count",
            "CollectionTotal", "Amount", "Status", "Right", "NodeCaption", "Price",
        };

        internal static readonly string[] ValueParents =
        {
            null, null, "Open", null, null, "LevelRow_", RecordRowPrefix, null, "CollectionRow_",
            null, "AmmoSummaryRow_", "CosCard_", null, null, LockedGroup,
        };

        // The wallet's own texts: the menu pulses them in the Danger tone on a refused purchase; they keep their value ink through it.
        private static readonly string[] WalletNames = { "Currency", "RankXp" };

        /// <summary>The wallet's own texts (<c>Currency</c>, <c>RankXp</c>): never in Warning.</summary>
        internal static bool IsWallet(string name) => Array.IndexOf(WalletNames, name) >= 0;

        // Section headers in frame ink with the header spacing: DESCRIPTION, LEVELS, the rank line RANK n / m, the requirements heading.
        private static readonly string[] SectionHeaderNames = { "SummaryHeader", "LevelsHeader", "RankStatus", "RequiresHeading" };

        // ------------------------------------------------------------------------------------------------ numbers

        internal const float PlateLevel = 0.90f, OverlayLevel = 0.70f, BackingLevel = 0.97f, NodeBackingLevel = 1f, BackingOutlineLevel = 0.6f;
        internal const float RecordIconLevel = 0.75f;
        internal const float PlateBracketArm = 30f, PlateBracketLevel = 0.6f;
        internal const float TileNormal = 0.4f, TileSelected = 0.8f, TileComplete = 0.5f, TileLocked = 0.2f, TileCannotAfford = 0.3f;
        internal const float WashLevel = 0.10f;
        internal const float LabelNormal = 0.7f, LabelSelected = 0.8f, LabelComplete = 0.75f, LabelLocked = 0.45f;
        internal const float IconLocked = 0.3f, LockedPrice = 0.35f;
        internal const float FocusOutsetPx = 5f, FocusArmPx = 9f, FocusLevel = 0.95f;
        internal const float PreviewBracketArm = 16f, PreviewBracketLevel = 0.6f;
        internal const float OkLevel = 0.9f, ValueLevel = 0.9f, HeaderLevel = 0.9f;
        internal const float HeaderRuleLevel = 0.6f, FooterRuleLevel = 0.6f, SectionRuleLevel = 0.4f, MetricRuleLevel = 0.3f;
        internal const float RuleLevel = 0.3f, TierRuleLevel = 0.4f, TrackLevel = 0.25f, MeterLevel = 0.9f, HandleLevel = 0.4f;
        internal const float PipLevel = 0.9f, PipOutlineLevel = 0.6f, HintGlyphLevel = 0.6f, UnderlineLevel = 0.8f;
        internal const float GlyphLevel = 0.9f, GlyphDimLevel = 0.35f;
        internal const float ActionOutline = 0.6f, ActionLabel = 0.9f, ActionDisabled = 0.35f, ActionCannotAfford = 0.3f;
        internal const float SentenceLevel = 0.8f, HintLevel = 0.6f, HintKeyLevel = 0.9f, MetricValueLevel = 0.9f;

        /// <summary>A lock or link glyph, a purchase flash, a tree line (its layer's group draws it at 0.6 or 0.3), the focused node's tag.</summary>
        internal const float LockLevel = 0.45f, FlashLevel = 0.6f, LineLevel = 1f, FocusTagLevel = 0.8f;

        /// <summary>TMP <c>characterSpacing</c> (hundredths of an em): titles and section headers, labels, tabs and actions, values, metric values and hints.</summary>
        internal const float TitleSpacing = 14f, LabelSpacing = 9f, ValueSpacing = 5f;

        /// <summary>The smallest size the shared fit may take a text to, menu units; a perk node's name lines may go to the second.</summary>
        internal const float FitFloorSize = 20f, NodeNameFitFloorSize = 18f;

        /// <summary>The shared fit also measures the texts that overflow their rect (the perk tree's labels, names and tabs), so none draws past its slot.</summary>
        internal const bool FitOverflow = true;

        /// <summary>IBM Plex Mono's ascent and cap height, em; the line box is 1.3 em.</summary>
        internal const float PlexAscentEm = 1.025f, PlexCapEm = 0.698f;

        /// <summary>Menu units a perk node's lowest name ink keeps above its pip row: over the text's 2.2 px dark edge.</summary>
        internal const float NameClearUnits = 3f;

        /// <summary>The node outline's ink strip, frame px: the frame's design rule width.</summary>
        internal const float StrokePx = 1.6f;

        // ------------------------------------------------------------------------------------------------ state

        /// <summary>Whether the owner reads as the selected item: a perk-tree node only while hovered or focused, anything else when selected.</summary>
        internal static bool BlueSelect(in VisorMenuState s) => s.PerkNode ? s.Hovered || s.Focused : s.Selected;

        // ------------------------------------------------------------------------------------------------ parts

        /// <summary>
        /// The part a menu object is: the shared classification, except that an object the Immersive attachment made itself
        /// (<see cref="ChromePrefix"/>) is skipped and a live perk-tree node (<see cref="TreeNodePrefix"/>) is a
        /// <see cref="PlayerMenuPart.Card"/>; the shared names know only the older <c>SkillNode_</c>.
        /// </summary>
        internal static PlayerMenuPart Classify(string name, string parent)
        {
            if (name != null && name.StartsWith(ChromePrefix, StringComparison.Ordinal))
                return PlayerMenuPart.Skip;
            return IsTreeNode(name) ? PlayerMenuPart.Card : PlayerMenuParts.Classify(name, parent);
        }

        /// <summary>
        /// The look of the object <paramref name="name"/> under <paramref name="parent"/>: the live menu's own names first
        /// (<see cref="Live"/>), then the shared classification. A name neither knows is <see cref="PlayerMenuPart.None"/>, so stock.
        /// </summary>
        internal static VisorMenuPartLook Of(string name, string parent, in VisorMenuState s) =>
            Live(name, parent, s, out VisorMenuPartLook look) ? look : Part(Classify(name, parent), name, parent, s);

        /// <summary>
        /// The live menu's parts the shared names do not know: a perk node's plate a solid backing over the tree lines
        /// and its frame hidden, its check in frame ink and its lock and link dimmer; a small node's badge plate hidden under a tile
        /// outline; a row plate's outline at the tile levels; the focus
        /// tag's outline; the tree lines in frame ink; a purchase flash; the scanline gutters, strips, scroll plates and viewports
        /// hidden; the upgrades page's scroll track and handle; a requirement's or level's diamond as a glyph; the popup card and the
        /// tooltip as backings (the popup's outline in Warning for a refused purchase) with the card's accent bar as a glyph; the popup's
        /// OK button as an action.
        /// </summary>
        private static bool Live(string name, string parent, in VisorMenuState s, out VisorMenuPartLook look)
        {
            look = new VisorMenuPartLook();
            if (name == null)
                return false;

            if (IsTreeNode(parent))
            {
                switch (name)
                {
                    case "Plate":
                        look.Image = Ink(BlueSelect(s) ? VisorMenuInkKind.PlateWash : VisorMenuInkKind.Plate, NodeBackingLevel);
                        return true;
                    case "Frame":
                        look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                        return true;
                    case "Check":
                        look.Image = Ink(VisorMenuInkKind.Frame, GlyphLevel);
                        return true;
                    case "Lock":
                    case "Link":
                        look.Image = Ink(VisorMenuInkKind.Frame, LockLevel);
                        return true;
                }
            }

            if (parent == Badge)
            {
                switch (name)
                {
                    case "BadgePlate":
                        look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                        Tile(ref look, s, cosmeticCard: false);
                        return true;
                    case "BadgeFrame":
                        look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                        return true;
                    case "BadgeCheck":
                        look.Image = Ink(VisorMenuInkKind.Frame, GlyphLevel);
                        return true;
                    case "BadgeLock":
                        look.Image = Ink(VisorMenuInkKind.Frame, LockLevel);
                        return true;
                }
            }

            if (IsRowPlate(name))
            {
                Tile(ref look, s, cosmeticCard: false);
                return true;
            }

            if ((name == "Plate" || name == "Frame") && (IsRowPlate(parent) || parent == FocusTag))
            {
                look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                return true;
            }

            if (name == "LockGlyph" && parent == LockedGroup)
            {
                look.Image = Ink(VisorMenuInkKind.Frame, LockLevel);
                return true;
            }

            if (name == FocusTag)
            {
                look.Outline = Ink(VisorMenuInkKind.Frame, FocusTagLevel);
                return true;
            }

            if ((parent == LinesLit || parent == LinesDim) && name.StartsWith(LinePrefix, StringComparison.Ordinal))
            {
                look.Image = Ink(VisorMenuInkKind.Frame, LineLevel);
                return true;
            }

            if (name == PurchaseFlash)
            {
                look.Image = Ink(VisorMenuInkKind.Frame, FlashLevel);
                return true;
            }

            if ((parent == PlayerMenuParts.Scanlines && name.StartsWith("Gutter_", StringComparison.Ordinal))
                || Array.IndexOf(HiddenNames, name) >= 0
                || (name.Length > ScrollSuffix.Length && name.EndsWith(ScrollSuffix, StringComparison.Ordinal)))
            {
                look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                return true;
            }

            if (name == "ScrollTrack")
            {
                look = Part(PlayerMenuPart.ScrollTrack, name, parent, s);
                return true;
            }

            if (name == "ScrollHandle" && parent == "ScrollTrack")
            {
                look = Part(PlayerMenuPart.ScrollHandle, name, parent, s);
                return true;
            }

            if ((name == "Diamond" && parent != null && parent.StartsWith("RequiresRow_", StringComparison.Ordinal))
                || name.StartsWith(PlayerMenuParts.LevelDiamondPrefix, StringComparison.Ordinal)
                || (name == "AccentBar" && parent == PopupCard))
            {
                look = Part(PlayerMenuPart.Glyph, name, parent, s);
                return true;
            }

            if (IsPopupCard(name, parent))
            {
                look = Part(PlayerMenuPart.Backing, name, parent, s);
                if (s.Danger)
                    look.Outline = Ink(VisorMenuInkKind.Warning, BackingOutlineLevel);
                return true;
            }

            if (IsPrefabRoot(name, TooltipRoot))
            {
                look = Part(PlayerMenuPart.Backing, name, parent, s);
                return true;
            }

            if (name == OkButton)
            {
                look = Part(PlayerMenuPart.Action, name, parent, s);
                return true;
            }

            return false;
        }

        /// <summary>The text role of a TMP text: the shared one, except the inspector's metric line (a metric) and the popup's OK label (an action).</summary>
        internal static PlayerMenuText TextRole(string name, string parent)
        {
            if (name == MetricLine)
                return PlayerMenuText.Metric;
            if (name == PlayerMenuParts.Label && parent == OkButton)
                return PlayerMenuText.Action;
            return PlayerMenuParts.ClassifyText(name, parent);
        }

        /// <summary>
        /// True when <see cref="StockOnPurpose"/> lists <paramref name="name"/> under <paramref name="parent"/>; a performance row's icon
        /// and marker (<paramref name="recordRow"/>) are decided and never listed.
        /// </summary>
        internal static bool IsStockOnPurpose(string name, string parent, bool recordRow = false)
        {
            if (recordRow && IsRecordIcon(name, parent))
                return false;
            if (name == null)
                return false;
            for (int i = 0; i < StockOnPurpose.Length; i++)
            {
                string entry = StockOnPurpose[i];
                int slash = entry.IndexOf('/');
                bool anyParent = slash == 1 && entry[0] == '*';
                if (!anyParent && (parent == null || parent.Length != slash || string.CompareOrdinal(entry, 0, parent, 0, slash) != 0))
                    continue;
                int length = entry.Length - slash - 1;
                bool prefix = entry[entry.Length - 1] == '_';
                if (prefix ? name.Length >= length && string.CompareOrdinal(entry, slash + 1, name, 0, length) == 0
                    : name.Length == length && string.CompareOrdinal(entry, slash + 1, name, 0, length) == 0)
                    return true;
            }

            return false;
        }

        /// <summary>An inspector action (<see cref="PlayerMenuPart.Action"/>) or the popup's OK button.</summary>
        internal static bool IsAction(string name) =>
            name == OkButton || PlayerMenuParts.Classify(name, null) == PlayerMenuPart.Action;

        /// <summary>One of the perk tree's row plates (<c>RowPlate_1</c> to <c>RowPlate_4</c>).</summary>
        internal static bool IsRowPlate(string name) => name != null && name.StartsWith(RowPlatePrefix, StringComparison.Ordinal);

        /// <summary>The popup's card (<c>Card</c> under the popup's root).</summary>
        internal static bool IsPopupCard(string name, string parent) => name == PopupCard && IsPrefabRoot(parent, PopupRoot);

        // A prefab's root as the menu instantiates it: its own name, or with Unity's clone suffix.
        private static bool IsPrefabRoot(string name, string root) =>
            name != null && name.StartsWith(root, StringComparison.Ordinal)
            && (name.Length == root.Length || (name.Length == root.Length + CloneSuffix.Length
                && string.CompareOrdinal(name, root.Length, CloneSuffix, 0, CloneSuffix.Length) == 0));

        /// <summary>The look of one part. <paramref name="name"/> and <paramref name="parent"/> matter to the parts that differ by them (sections, rules, icons).</summary>
        internal static VisorMenuPartLook Part(PlayerMenuPart part, string name, string parent, in VisorMenuState s)
        {
            var look = new VisorMenuPartLook();
            switch (part)
            {
                case PlayerMenuPart.None:
                    look.Image = Icon(name, parent, s);
                    return look;
                case PlayerMenuPart.Skip:
                    return look;
                case PlayerMenuPart.Overlay:
                    look.Image = Ink(VisorMenuInkKind.Plate, OverlayLevel);
                    return look;
                case PlayerMenuPart.Plate:
                    look.Image = Ink(VisorMenuInkKind.Plate, PlateLevel);
                    look.BracketArm = PlateBracketArm;
                    look.Bracket = Ink(VisorMenuInkKind.Frame, PlateBracketLevel);
                    return look;
                case PlayerMenuPart.Backing:
                    look.Image = Ink(VisorMenuInkKind.Plate, BackingLevel);
                    look.Outline = Ink(VisorMenuInkKind.Frame, BackingOutlineLevel);
                    return look;
                case PlayerMenuPart.Texture:
                case PlayerMenuPart.StockBorder:
                case PlayerMenuPart.Fill:
                case PlayerMenuPart.ScrollTrack:
                case PlayerMenuPart.RowOutline:
                case PlayerMenuPart.Marker:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    if (part == PlayerMenuPart.Fill && IsTileFill(name))
                        Tile(ref look, s, cosmeticCard: false);
                    return look;
                case PlayerMenuPart.CloneArt:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    look.HidesSubtree = true;
                    return look;
                case PlayerMenuPart.Header:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    look.Rule = Ink(VisorMenuInkKind.Frame, HeaderRuleLevel);
                    look.RuleEdge = VisorMenuRuleEdge.Bottom;
                    return look;
                case PlayerMenuPart.Footer:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    look.Rule = Ink(VisorMenuInkKind.Frame, FooterRuleLevel);
                    look.RuleEdge = VisorMenuRuleEdge.Top;
                    return look;
                case PlayerMenuPart.Section:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    if (name == PlayerMenuParts.ModeRail)
                    {
                        look.Rule = Ink(VisorMenuInkKind.Frame, SectionRuleLevel);
                        look.RuleEdge = VisorMenuRuleEdge.Right;
                    }
                    else if (name == InspectorSection)
                    {
                        look.Rule = Ink(VisorMenuInkKind.Frame, SectionRuleLevel);
                        look.RuleEdge = VisorMenuRuleEdge.Left;
                    }

                    return look;
                case PlayerMenuPart.Tab:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    Tile(ref look, s, cosmeticCard: false);
                    return look;
                case PlayerMenuPart.Card:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    look.OutlineOutside = IsTreeNode(name);
                    Tile(ref look, s, cosmeticCard: name != null && name.StartsWith(PlayerMenuParts.CosmeticCardPrefix, StringComparison.Ordinal));
                    // A perk node's wash is carried by its backing (Live), which covers the node's own graphic.
                    if (look.OutlineOutside)
                        look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    return look;
                case PlayerMenuPart.Action:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    look.Outline = Ink(VisorMenuInkKind.Frame, s.CannotAfford ? ActionCannotAfford : s.Disabled ? ActionDisabled : ActionOutline);
                    return look;
                case PlayerMenuPart.Preview:
                    look.Image = Ink(VisorMenuInkKind.Hidden, 1f);
                    look.BracketArm = PreviewBracketArm;
                    look.Bracket = Ink(VisorMenuInkKind.Frame, PreviewBracketLevel);
                    return look;
                case PlayerMenuPart.Metric:
                    look.Image = Ink(VisorMenuInkKind.Stock, 1f);
                    look.Rule = Ink(VisorMenuInkKind.Frame, MetricRuleLevel);
                    look.RuleEdge = VisorMenuRuleEdge.Bottom;
                    return look;
                case PlayerMenuPart.Pip:
                    look.Image = Ink(VisorMenuInkKind.Frame, PipLevel);
                    return look;
                case PlayerMenuPart.PipOutline:
                    look.Image = Ink(VisorMenuInkKind.Frame, PipOutlineLevel);
                    return look;
                case PlayerMenuPart.MarkerOutline:
                case PlayerMenuPart.Glyph:
                    look.Image = s.Danger ? Ink(VisorMenuInkKind.Warning, GlyphLevel)
                        : Ink(VisorMenuInkKind.Frame, s.Dim ? GlyphDimLevel : GlyphLevel);
                    return look;
                case PlayerMenuPart.FocusRing:
                    look.Image = Ink(VisorMenuInkKind.Clear, 1f);
                    look.BracketArm = FocusArmPx;
                    look.Bracket = Ink(VisorMenuInkKind.Frame, FocusLevel);
                    return look;
                case PlayerMenuPart.Rule:
                    look.Image = Ink(VisorMenuInkKind.Frame, PlayerMenuParts.TierLineOf(name) == PlayerMenuLine.None ? RuleLevel : TierRuleLevel);
                    return look;
                case PlayerMenuPart.Underline:
                    look.Image = Ink(VisorMenuInkKind.Accent, UnderlineLevel);
                    return look;
                case PlayerMenuPart.Track:
                    look.Image = Ink(VisorMenuInkKind.Frame, TrackLevel);
                    return look;
                case PlayerMenuPart.Meter:
                    look.Image = Ink(VisorMenuInkKind.Frame, MeterLevel);
                    return look;
                case PlayerMenuPart.ScrollHandle:
                    look.Image = Ink(VisorMenuInkKind.Frame, HandleLevel);
                    return look;
                case PlayerMenuPart.HintGlyph:
                    look.Image = Ink(VisorMenuInkKind.Frame, HintGlyphLevel);
                    return look;
                default:
                    throw new ArgumentOutOfRangeException(nameof(part), part, "VisorPlayerMenuLook has no decision for this part.");
            }
        }

        // A tile's or card's outline by its state (blue select, locked, cannot afford, complete, normal), the accent wash on blue select
        // and the equipped cosmetic card's bar.
        private static void Tile(ref VisorMenuPartLook look, in VisorMenuState s, bool cosmeticCard)
        {
            if (BlueSelect(s))
            {
                look.Image = Ink(VisorMenuInkKind.Accent, WashLevel);
                look.Outline = Ink(VisorMenuInkKind.Accent, TileSelected);
            }
            else
            {
                look.Outline = Ink(VisorMenuInkKind.Frame,
                    s.Locked ? TileLocked : s.CannotAfford ? TileCannotAfford : s.Complete ? TileComplete : TileNormal);
            }

            if (cosmeticCard && s.Complete)
                look.Bar = Ink(VisorMenuInkKind.Frame, OkLevel);
        }

        // The icons that take an ink: the rail's ModeIcon and the Icon of a perk-tree node or UPGRADES tile, frame ink at the owner's label
        // level, blue select when the owner is, IconLocked when it is locked; the Icon of an Employee File performance row, frame ink at
        // RecordIconLevel. The live preview's image is cleared (the preview's own brackets stand in its place); every other icon and
        // picture (cosmetic and collection thumbnails) stays stock.
        private static VisorMenuInk Icon(string name, string parent, in VisorMenuState s)
        {
            if (name == PreviewImage)
                return Ink(VisorMenuInkKind.Clear, 1f);
            if (s.RecordRow && IsRecordIcon(name, parent))
                return Ink(VisorMenuInkKind.Frame, RecordIconLevel);
            if (name != PlayerMenuParts.ModeIcon && !(name == PlayerMenuParts.Icon && IsTreeNode(parent)))
                return Ink(VisorMenuInkKind.Stock, 1f);
            if (BlueSelect(s))
                return Ink(VisorMenuInkKind.Accent, LabelSelected);
            return Ink(VisorMenuInkKind.Frame, s.Locked ? IconLocked : s.Complete ? LabelComplete : LabelNormal);
        }

        /// <summary>A performance row's picture or the marker text standing in for it (<c>IconPane/Icon</c>, <c>IconPane/IconMarker</c>).</summary>
        internal static bool IsRecordIcon(string name, string parent) =>
            parent == IconPaneName && (name == PlayerMenuParts.Icon || name == PlayerMenuParts.IconMarker);

        // ------------------------------------------------------------------------------------------------ text

        /// <summary>
        /// The ink, case, spacing and fit floor of one text. <paramref name="s"/> is its owner's state (the tile it sits in, the price's
        /// affordability). A text drawn in an icon's place stays stock, except a record row's marker (frame ink at
        /// <see cref="RecordIconLevel"/>); a perk node's name lines keep the menu's own spacing.
        /// </summary>
        internal static VisorMenuTextLook Text(PlayerMenuText role, string name, string parent, in VisorMenuState s)
        {
            var look = new VisorMenuTextLook
            {
                UpperCase = role != PlayerMenuText.Paragraph,
                Spacing = float.NaN,
                FitFloor = FitFloor(name, parent),
                MarkedInk = Ink(VisorMenuInkKind.None, 0f),
            };

            if (PlayerMenuParts.IsIconText(name))
            {
                look.Ink = s.RecordRow && IsRecordIcon(name, parent) ? Ink(VisorMenuInkKind.Frame, RecordIconLevel) : Ink(VisorMenuInkKind.Stock, 1f);
                look.UpperCase = false;
                return look;
            }

            bool nodeName = IsNodeNameLine(name, parent);
            bool header = IsHeader(name, parent);
            bool value = IsValue(name, parent);
            bool wallet = IsWallet(name);
            bool blue = BlueSelect(s);

            if (!nodeName)
            {
                switch (role)
                {
                    case PlayerMenuText.Paragraph:
                        break;
                    case PlayerMenuText.Title:
                        look.Spacing = TitleSpacing;
                        break;
                    case PlayerMenuText.Hint:
                    case PlayerMenuText.Metric:
                        look.Spacing = ValueSpacing;
                        break;
                    case PlayerMenuText.Label:
                    case PlayerMenuText.Tab:
                    case PlayerMenuText.Action:
                        look.Spacing = LabelSpacing;
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(role), role, "VisorPlayerMenuLook has no decision for this text role.");
                }

                if (header || Array.IndexOf(SectionHeaderNames, name) >= 0)
                    look.Spacing = TitleSpacing;
                else if (value)
                    look.Spacing = ValueSpacing;
            }

            if (header)
            {
                look.Ink = Ink(VisorMenuInkKind.Accent, HeaderLevel);
                return look;
            }

            if (value)
            {
                if (s.Complete)
                    look.Ink = Ink(VisorMenuInkKind.Frame, OkLevel);
                else if (!wallet && (s.Danger || s.CannotAfford))
                    look.Ink = Ink(VisorMenuInkKind.Warning, ValueLevel);
                else if (s.Locked)
                    look.Ink = Ink(VisorMenuInkKind.Frame, LockedPrice);
                else
                    look.Ink = Ink(VisorMenuInkKind.Accent, ValueLevel);
                return look;
            }

            bool warn = s.Danger && !nodeName;
            switch (role)
            {
                case PlayerMenuText.Paragraph:
                    look.Ink = Ink(warn ? VisorMenuInkKind.Warning : VisorMenuInkKind.Frame, SentenceLevel);
                    break;
                case PlayerMenuText.Hint:
                    look.Ink = Ink(VisorMenuInkKind.Frame, HintLevel);
                    look.MarkedInk = Ink(VisorMenuInkKind.Frame, HintKeyLevel);
                    break;
                case PlayerMenuText.Metric:
                    look.Ink = Ink(VisorMenuInkKind.Frame, LabelNormal);
                    look.MarkedInk = Ink(warn ? VisorMenuInkKind.Warning : VisorMenuInkKind.Frame, MetricValueLevel);
                    break;
                case PlayerMenuText.Action:
                    look.Ink = Ink(s.CannotAfford || warn ? VisorMenuInkKind.Warning : VisorMenuInkKind.Frame, s.Disabled ? ActionDisabled : ActionLabel);
                    break;
                default:
                    look.Ink = blue && !s.Danger && role != PlayerMenuText.Title
                        ? Ink(VisorMenuInkKind.Accent, LabelSelected)
                        : Ink(warn ? VisorMenuInkKind.Warning : VisorMenuInkKind.Frame, LabelLevel(s));
                    break;
            }

            return look;
        }

        /// <summary>
        /// The ink of a metric pair's value (<paramref name="metricLabel"/> is the pair's label word): a cost in Accent, the rest frame
        /// ink, either in Warning when the wallet cannot pay or the stock tone is Danger.
        /// </summary>
        internal static VisorMenuInk MetricValueInk(string metricLabel, in VisorMenuState s)
        {
            if (s.Danger || s.CannotAfford)
                return Ink(VisorMenuInkKind.Warning, ValueLevel);
            if (metricLabel == "COST" && !s.Complete)
                return Ink(VisorMenuInkKind.Accent, ValueLevel);
            return Ink(VisorMenuInkKind.Frame, MetricValueLevel);
        }

        /// <summary>The smallest size the shared fit may auto-size a text to: <see cref="NodeNameFitFloorSize"/> for a perk node's name lines, else <see cref="FitFloorSize"/>.</summary>
        internal static float FitFloor(string name, string parent) => IsNodeNameLine(name, parent) ? NodeNameFitFloorSize : FitFloorSize;

        /// <summary>
        /// The letter spacing a text takes under a fit: NaN keeps the menu's own (sentences, a perk node's name lines, whatever the fit), 0
        /// once the fit drops spacing or auto-sizes, else the look's spacing.
        /// </summary>
        internal static float SpacingUnderFit(in VisorMenuTextLook look, PlayerMenuFit fit) =>
            float.IsNaN(look.Spacing) ? float.NaN : fit == PlayerMenuFit.Keep ? look.Spacing : 0f;

        /// <summary>A header text in Accent: the Employee File and panel titles, the inspector name and a popup title.</summary>
        internal static bool IsHeader(string name, string parent) =>
            Array.IndexOf(HeaderNames, name) >= 0
            || (name == PlayerMenuParts.Name && parent == PlayerMenuParts.NameHeader)
            || (name == "Title" && parent == "Card");

        /// <summary>A value text in Accent (<see cref="ValueNames"/> by parent).</summary>
        internal static bool IsValue(string name, string parent)
        {
            for (int i = 0; i < ValueNames.Length; i++)
            {
                if (ValueNames[i] != name)
                    continue;
                string prefix = ValueParents[i];
                if (prefix == null || (parent != null && parent.StartsWith(prefix, StringComparison.Ordinal)))
                    return true;
            }

            return false;
        }

        /// <summary>The name lines of a perk-tree node: they keep the menu's own squeeze and fit down to <see cref="NodeNameFitFloorSize"/>.</summary>
        internal static bool IsNodeNameLine(string name, string parent) => PlayerMenuParts.IsNodeNameLine(name, parent);

        /// <summary>A perk-tree node or UPGRADES tile (<see cref="TreeNodePrefix"/>), or the older <c>SkillNode_</c>.</summary>
        internal static bool IsTreeNode(string name) => PlayerMenuParts.IsTreeNode(name);

        /// <summary>A Fill part that is a tile: a class or filter tab (blue select by its underline) or the home cell.</summary>
        internal static bool IsTileFill(string name)
        {
            if (name == null)
                return false;
            for (int i = 0; i < TileFillPrefixes.Length; i++)
            {
                if (name.StartsWith(TileFillPrefixes[i], StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private static float LabelLevel(in VisorMenuState s) => s.Locked ? LabelLocked : s.Complete ? LabelComplete : LabelNormal;

        /// <summary>
        /// The alpha one part's vertex ink writes (0..1) and whether it replaces the stock vertex alpha. A plate (the panel, the overlay, a
        /// card, a perk node's backing) replaces it, so its level is what it draws at whatever alpha the consumer authored; every other
        /// ink multiplies the stock alpha by <see cref="ImmersiveStyle.InkAlphaMax"/> times its level, and hidden or clear writes 0.
        /// </summary>
        internal static float InkAlpha(in VisorMenuInk ink, out bool replacesStock)
        {
            float level = !(ink.Level > 0f) ? 0f : ink.Level > 1f ? 1f : ink.Level;
            replacesStock = IsPlate(ink.Kind);
            switch (ink.Kind)
            {
                case VisorMenuInkKind.Plate:
                case VisorMenuInkKind.PlateWash:
                    return level;
                case VisorMenuInkKind.Frame:
                case VisorMenuInkKind.Accent:
                case VisorMenuInkKind.Warning:
                    return ImmersiveStyle.InkAlphaMax * level;
                default:
                    return 0f;
            }
        }

        /// <summary>Frame px a node outline's stroke and dark edge reach inward of its centre line: the dark edge's feathered edge (its halo draws outward only).</summary>
        internal static float OutlineInnerReachPx()
        {
            VisorFrameEdge.Band(VisorFrameEdge.HalfWidth(StrokePx), out _, out float outer);
            return outer;
        }

        /// <summary>
        /// Menu units a node outline's centre line sits outside the node's rect (<paramref name="unitsPerPx"/>: menu units per frame px),
        /// so everything it draws inward ends on the rect's edge, whatever the scale.
        /// </summary>
        internal static float OutlineOutset(float unitsPerPx) => OutlineInnerReachPx() * unitsPerPx;

        /// <summary>
        /// The first line's baseline of a Top-aligned IBM Plex Mono text of <paramref name="fontSize"/> whose rect top is <paramref name="lineTop"/>,
        /// measured down from the same origin.
        /// </summary>
        internal static float NameBaseline(float lineTop, float fontSize) => lineTop + PlexAscentEm * fontSize;

        /// <summary>
        /// Menu units a perk node's name lines go up so the lowest ink of line 2 (its baseline, upper case) sits <see cref="NameClearUnits"/>
        /// above the pip row's top <paramref name="pipsTop"/>; <paramref name="line2Top"/> and both are measured down from the node's top.
        /// 0 when it already clears.
        /// </summary>
        internal static float NameLift(float line2Top, float pipsTop, float fontSize) =>
            Math.Max(0f, NameBaseline(line2Top, fontSize) + NameClearUnits - pipsTop);

        /// <summary>A plate ink: the plate colour or the plate under the wash.</summary>
        internal static bool IsPlate(VisorMenuInkKind kind) => kind == VisorMenuInkKind.Plate || kind == VisorMenuInkKind.PlateWash;

        /// <summary>The renderer tint every state of a themed perk node's Button takes (its colour block's state colours), so the backing draws exactly its ink: white, whatever the node's state or dim.</summary>
        internal static readonly Color32 NeutralTint = new Color32(255, 255, 255, 255);

        /// <summary><see cref="ImmersiveStyle.Plate"/> with <see cref="ImmersiveStyle.Accent"/> composited over it at <see cref="WashLevel"/>: a hovered or focused perk node's backing.</summary>
        internal static Color32 WashedPlate
        {
            get
            {
                Color32 plate = ImmersiveStyle.Plate, accent = ImmersiveStyle.Accent;
                return new Color32(Mix(plate.r, accent.r), Mix(plate.g, accent.g), Mix(plate.b, accent.b), 255);
            }
        }

        private static byte Mix(byte under, byte over) => (byte)(under * (1f - WashLevel) + over * WashLevel + 0.5f);

        private static VisorMenuInk Ink(VisorMenuInkKind kind, float level) => new VisorMenuInk(kind, level);
    }
}
