using System;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 H5: what Y4NGZUpgrades' player menu objects are to a theme: the consumer names an attachment
    /// classifies objects by, which part and text role each name is, and how a card's selected state is read.
    /// A theme maps the roles to its own looks; positions and sizes stay the consumer's.
    ///
    /// <para>Engine-free on purpose (no <c>UnityEngine</c> types): <c>GlobalUiToggleRegression</c> links this
    /// file and runs rows H5-M1 to H5-M6 against it.</para>
    /// </summary>
    internal static class PlayerMenuParts
    {
        // ---------------------------------------------------------------- Y4NGZUpgrades' names
        // Fixed literals of the #1523 H5 contract; Y4NGZUI never references Y4NGZUpgrades' types.

        internal const string MenuRoot = "Y4NGZMenu";
        internal const string Overlay = "Overlay";
        internal const string Panel = "Panel";

        /// <summary>
        /// The empty child of <see cref="Panel"/> by which a shell promises to lay out its columns for any Panel width from 1500 to 1875
        /// units; the Immersive theme writes the Panel's width only under it. Y4NGZUpgrades makes it in code, never in the prefab, so an
        /// older bundle cannot claim it, and its <c>PlayerMenuReflow</c> holds the same 1875 by value.
        /// </summary>
        internal const string WidthReflow = "WidthReflow";

        internal const string Header = "Header";
        internal const string BodyShell = "BodyShell";
        internal const string FooterBand = "FooterBand";
        internal const string FooterHint = "Hint";
        internal const string ModeRail = "ModeRail";
        internal const string ModeContent = "ModeContent";
        internal const string ModeIcon = "ModeIcon";
        internal const string CloseButton = "CloseBtn";
        internal const string ThemeButton = "ThemeButton";
        internal const string ThemeDropdown = "ThemeDropdown";
        internal const string ThemeCurrent = "ThemeCurrent";
        internal const string PaintbrushGlyph = "PaintbrushGlyph";
        internal const string Label = "Label";
        internal const string NodeCaption = "NodeCaption";
        internal const string ListRowPrice = "Right";
        internal const string Icon = "Icon";
        internal const string PanelTexture = "PanelTexture";
        internal const string CrtGrime = "CrtGrime";
        internal const string Scanlines = "Scanlines";
        internal const string BorderFrame = "BorderFrame";
        internal const string RoundedBorder = "RoundedBorder";
        internal const string KeyboardFocusRing = "KeyboardFocusRing";
        internal const string NameHeader = "NameHdr";
        internal const string NameAccent = "NameAccent";
        internal const string Name = "Name";
        internal const string MetricPair = "MetricPair";
        internal const string PlayerPreview = "PlayerPreview";
        internal const string PlayerPreviewTexture = "PlayerPreviewTexture";
        internal const string ProgressTrack = "ProgBg";
        internal const string ProgressFill = "ProgFill";
        internal const string Scrollbar = "VScrollbar";
        internal const string SlidingArea = "SlidingArea";
        internal const string ScrollHandle = "Handle";
        internal const string NodeBorder = "NodeBorder";
        internal const string RowSelectedRail = "RowSelectedRail";
        internal const string RowSelectedOutline = "RowSelectedOutline";
        internal const string OwnableSelectedRail = "OwnableSelectedRail";
        internal const string TreeTabUnderline = "TreeTabActiveUnderline";
        internal const string TextArea = "TextArea";
        internal const string IconInitials = "IconInitials";
        internal const string IconMarker = "IconMarker";

        /// <summary>A perk-tree node or UPGRADES tile's name (<c>TreeNode_</c> plus the upgrade id), its two name lines and its corner badge.</summary>
        internal const string TreeNodePrefix = "TreeNode_";
        internal const string NodeNameLine1 = "NameLine1";
        internal const string NodeNameLine2 = "NameLine2";
        internal const string NodeBadge = "Badge";
        internal const string NodeBadgePrice = "BadgePrice";

        /// <summary>A tier plate's locked-state have/gate count, which the consumer centres beside its lock glyph.</summary>
        internal const string GateCount = "HaveGate";
        internal const string GateLock = "LockGlyph";
        internal const string GateParent = "Locked";

        internal const string ModePrefix = "Mode_";
        internal const string SkillNodePrefix = "SkillNode_";
        internal const string UpgradeRowPrefix = "Row_";
        internal const string CosmeticCardPrefix = "CosCard_";
        internal const string SuitPrefix = "Suit_";
        internal const string EmotePrefix = "Emote_";
        internal const string ThemeRowPrefix = "ThemeRow_";
        internal const string PipPrefix = "Pip_";
        internal const string MetricPrefix = "Metric_";
        internal const string LevelDiamondPrefix = "LevelDiamond_";

        private static readonly string[] BorderNames =
            { BorderFrame, RoundedBorder, "BorderTop", "BorderBottom", "BorderLeft", "BorderRight" };

        private static readonly string[] TextureNames = { PanelTexture, CrtGrime, Scanlines };

        private static readonly string[] SectionNames =
            { "EmployeeFileView", "ListView", "DetailView", "TradeView", "PlayerLevelView", ModeRail };

        private static readonly string[] ActionNames =
            { "PurchaseBtn", "PlannedPurchaseBtn", "SuitAction", "EmotePurchaseBtn", "CosmeticPurchaseBtn", "SendBtn" };

        private static readonly string[] FillNames =
        {
            BodyShell, CloseButton, ThemeButton, "EmployeeFileCell", "RankCell", "BankCell", NameHeader, "DescScroll",
            "PerformanceHeader", "RecordRail", "CollectionPanel", "AmmunitionPanel", "SkillTreeGlass", "CosContentArea",
            "TierAccent", "LevelRowAccent", "IconPane", "RowSelectedFill", RowSelectedRail, OwnableSelectedRail,
            "RowDepth", "OwnableRowDepth", NodeBorder,
        };

        private static readonly string[] FillPrefixes =
        {
            "TreeTab_", "CosmeticFilter_", "RecordSection_", "PerformanceRow_", "CollectionRow_", "AmmoSummaryRow_",
            "TierBand_", "EmoteTier_", "LevelRow_", "TradeRow_",
        };

        // SuitStatusBand, PlannedStatusBand and the other inspector metric bands.
        private const string StatusBandSuffix = "StatusBand";

        private static readonly string[] RuleNames = { "Separator", "Underline" };

        internal const string TierSeparatorPrefix = "TierSeparator_";
        internal const string TierRailPrefix = "TierAccessRail_";
        internal const string TierBandPrefix = "TierBand_";

        private static readonly string[] TierRulePrefixes = { TierSeparatorPrefix, TierRailPrefix };

        private static readonly string[] GlyphNames = { "NodeLock", "NodeMaxed", "TreeLockGlyph", ThemeCurrent, "Bullet", "CollectionBar" };

        // Containers whose strokes are a glyph: the record chevron's two strokes, the collection bar's segments.
        private static readonly string[] GlyphParents = { "Chevron", "CollectionBar" };

        private static readonly string[] TitleNames =
            { "FileTitle", "PerformanceTitle", "CollectionTitle", "AmmunitionTitle", "LevelsHeader" };

        private static readonly string[] ParagraphNames =
        {
            "Desc", "Lore", "Stats", "Summary", "AbilityStatus", "AbilityControls", "LevelEffect", "DescriptionFootnote",
            "Context", "NoSuits", "NoCos", "NoEmotes", "NoMatchingCosmetics", "Leader",
        };

        // InspectorMessage and its planned, emote and cosmetic variants.
        private const string InspectorMessageSuffix = "InspectorMessage";

        // The texts Y4NGZUpgrades draws in an icon's place when no icon texture loaded: a skill node's
        // initials, a record row's marker.
        private static readonly string[] IconTextNames = { IconInitials, IconMarker };

        // The direct children Y4NGZUpgrades builds under a section panel; any other child came with the
        // cloned vanilla box.
        private static readonly string[] SectionChildNames =
        {
            PanelTexture, BorderFrame, RoundedBorder, KeyboardFocusRing, "EmployeeFileCell", "RankCell", "BankCell",
            FooterBand, ModeRail, "EmployeeFileView", "ListView", "DetailView", "TradeView", "PlayerLevelView",
        };

        /// <summary>Every consumer name this look classifies by, for the chrome-name rows.</summary>
        internal static readonly string[] StockNames =
        {
            MenuRoot, Overlay, Panel, Header, BodyShell, FooterBand, FooterHint, ModeRail, ModeContent, ModeIcon,
            CloseButton, ThemeButton, ThemeDropdown, ThemeCurrent, PaintbrushGlyph, Label, Icon, PanelTexture, CrtGrime,
            Scanlines, BorderFrame, RoundedBorder, KeyboardFocusRing, NameHeader, NameAccent, Name, MetricPair,
            PlayerPreview, PlayerPreviewTexture, ProgressTrack, ProgressFill, Scrollbar, SlidingArea, ScrollHandle,
            NodeBorder, RowSelectedRail, RowSelectedOutline, OwnableSelectedRail, TreeTabUnderline, TextArea, IconInitials, IconMarker,
            NodeCaption, ListRowPrice,
        };

        // ---------------------------------------------------------------- classification

        /// <summary>Every object the attachment adds starts with this, so no consumer name lookup ever finds one.</summary>
        internal const string ChromePrefix = "Hairline";

        /// <summary>True for a name the attachment itself created.</summary>
        internal static bool IsChrome(string name) =>
            name != null && name.StartsWith(ChromePrefix, StringComparison.Ordinal);

        /// <summary>
        /// The part a menu object is, by its name and its parent's name (null above the root). A direct child
        /// of a section panel goes through <see cref="ClassifySectionChild"/> instead.
        /// </summary>
        internal static PlayerMenuPart Classify(string name, string parent)
        {
            if (string.IsNullOrEmpty(name))
                return PlayerMenuPart.None;
            if (IsChrome(name))
                return PlayerMenuPart.Skip;
            if (name == Overlay)
                return parent == MenuRoot ? PlayerMenuPart.Overlay : PlayerMenuPart.None;
            if (name == Panel)
                return parent == MenuRoot ? PlayerMenuPart.Plate : PlayerMenuPart.None;
            if (Contains(TextureNames, name))
                return PlayerMenuPart.Texture;
            if (Contains(BorderNames, name))
                return ClassifyBorder(parent);
            if (name == Header)
                return parent == Panel ? PlayerMenuPart.Header : PlayerMenuPart.None;
            if (name == FooterBand)
                return PlayerMenuPart.Footer;
            if (Contains(SectionNames, name))
                return PlayerMenuPart.Section;
            if (name == ThemeDropdown)
                return PlayerMenuPart.Backing;
            if (name == PlayerPreview)
                return PlayerMenuPart.Preview;
            if (Contains(ActionNames, name))
                return PlayerMenuPart.Action;
            if (name == NameAccent)
                return PlayerMenuPart.Marker;
            if (name == ProgressTrack)
                return PlayerMenuPart.Track;
            if (name == ProgressFill)
                return PlayerMenuPart.Meter;
            if (name == Scrollbar)
                return PlayerMenuPart.ScrollTrack;
            if (parent == PaintbrushGlyph)
                return PlayerMenuPart.HintGlyph;
            if (name == ScrollHandle)
                return parent == SlidingArea ? PlayerMenuPart.ScrollHandle : PlayerMenuPart.None;
            if (name == RowSelectedOutline)
                return PlayerMenuPart.RowOutline;
            if (Contains(RuleNames, name) || StartsWithAny(TierRulePrefixes, name))
                return PlayerMenuPart.Rule;
            if (name == TreeTabUnderline)
                return PlayerMenuPart.Underline;
            if (Contains(GlyphNames, name) || (parent != null && Contains(GlyphParents, parent)))
                return PlayerMenuPart.Glyph;
            if (Contains(FillNames, name) || StartsWithAny(FillPrefixes, name)
                || name.EndsWith(StatusBandSuffix, StringComparison.Ordinal))
                return PlayerMenuPart.Fill;
            if (name.StartsWith(ModePrefix, StringComparison.Ordinal))
                return parent == ModeRail ? PlayerMenuPart.Tab : PlayerMenuPart.None;
            if (CardOf(name) != PlayerMenuCard.None)
                return PlayerMenuPart.Card;
            if (name.StartsWith(PipPrefix, StringComparison.Ordinal))
                return PlayerMenuPart.Pip;
            if (name.StartsWith(MetricPrefix, StringComparison.Ordinal))
                return PlayerMenuPart.Metric;
            return PlayerMenuPart.None;
        }

        /// <summary>
        /// True for the two panels <c>BuildSectionPanel</c> makes under the root panel; in game they are clones
        /// of a vanilla bordered box, whose own child pieces come along.
        /// </summary>
        internal static bool IsSectionPanel(string name, string parent) =>
            (name == Header || name == BodyShell) && parent == Panel;

        /// <summary>
        /// A direct child of a section panel: classified as usual when Y4NGZUpgrades builds it, otherwise a
        /// piece of the cloned vanilla box (<see cref="PlayerMenuPart.CloneArt"/>; the attachment hides it
        /// only when it holds no control and no shown text).
        /// </summary>
        internal static PlayerMenuPart ClassifySectionChild(string name, string section)
        {
            if (IsChrome(name))
                return PlayerMenuPart.Skip;
            if (Contains(SectionChildNames, name))
                return Classify(name, section);
            return PlayerMenuPart.CloneArt;
        }

        private static PlayerMenuPart ClassifyBorder(string parent)
        {
            if (parent == null)
                return PlayerMenuPart.StockBorder;
            if (parent.StartsWith(PipPrefix, StringComparison.Ordinal))
                return PlayerMenuPart.PipOutline;
            if (parent.StartsWith(LevelDiamondPrefix, StringComparison.Ordinal))
                return PlayerMenuPart.MarkerOutline;
            if (parent == KeyboardFocusRing)
                return PlayerMenuPart.FocusRing;
            return PlayerMenuPart.StockBorder;
        }

        /// <summary>
        /// True for a text the consumer draws in an icon's place (a skill node's initials, a record row's
        /// marker). It is an icon, and icons are never themed: the attachment leaves its font, style, case,
        /// spacing and color alone and hooks no ink.
        /// </summary>
        internal static bool IsIconText(string name) => Contains(IconTextNames, name);

        /// <summary>A perk-tree node or UPGRADES tile (<see cref="TreeNodePrefix"/>), or the older <c>SkillNode_</c>.</summary>
        internal static bool IsTreeNode(string name) =>
            name != null && (name.StartsWith(TreeNodePrefix, StringComparison.Ordinal)
                || name.StartsWith(SkillNodePrefix, StringComparison.Ordinal));

        /// <summary>One of a perk-tree node's two name lines.</summary>
        internal static bool IsNodeNameLine(string name, string parent) =>
            (name == NodeNameLine1 || name == NodeNameLine2) && IsTreeNode(parent);

        /// <summary>A small node's corner price text, the narrowest slot a number takes.</summary>
        internal static bool IsBadgePrice(string name, string parent) => name == NodeBadgePrice && parent == NodeBadge;

        /// <summary>A tier plate's have/gate count (<see cref="GateCount"/> in the plate's locked face).</summary>
        internal static bool IsGateCount(string name, string parent) => name == GateCount && parent == GateParent;

        /// <summary>
        /// Which line a tier band's stock rule is replaced by: its separator by the top rule, its access rail by the
        /// left rail, anything else <see cref="PlayerMenuLine.None"/>.
        /// </summary>
        internal static PlayerMenuLine TierLineOf(string name)
        {
            if (name == null)
                return PlayerMenuLine.None;
            if (name.StartsWith(TierSeparatorPrefix, StringComparison.Ordinal))
                return PlayerMenuLine.TierTop;
            return name.StartsWith(TierRailPrefix, StringComparison.Ordinal) ? PlayerMenuLine.TierRail : PlayerMenuLine.None;
        }

        /// <summary>The text role of a TMP text, by its name and its parent's name.</summary>
        internal static PlayerMenuText ClassifyText(string name, string parent)
        {
            if (name == Label)
            {
                if (parent == ModeContent)
                    return PlayerMenuText.Tab;
                if (parent == CloseButton)
                    return PlayerMenuText.Hint;
                if (parent != null && Contains(ActionNames, parent))
                    return PlayerMenuText.Action;
                return PlayerMenuText.Label;
            }

            if (name == FooterHint && parent == FooterBand)
                return PlayerMenuText.Hint;
            if (name == MetricPair)
                return PlayerMenuText.Metric;
            if (Contains(TitleNames, name) || (name == Name && parent == NameHeader))
                return PlayerMenuText.Title;
            if (Contains(ParagraphNames, name) || (name != null && name.EndsWith(InspectorMessageSuffix, StringComparison.Ordinal))
                || ((name == "Text" || name == "Placeholder") && parent == TextArea))
                return PlayerMenuText.Paragraph;
            return PlayerMenuText.Label;
        }

        /// <summary>
        /// True for a price caption: a skill tile's <c>NodeCaption</c> or a list row's <c>Right</c>. Both names
        /// occur nowhere else in the menu; the text stays a <see cref="PlayerMenuText.Label"/>.
        /// </summary>
        internal static bool IsPriceText(string name) => name == NodeCaption || name == ListRowPrice;

        /// <summary>
        /// The length of a price caption's count: the leading run of ASCII digits, when a space and a letter
        /// follow it ("2 TOKENS" is 1, "12 TOKENS" 2). Any other caption (FREE, OWNED, "3 / 12") has no count: 0.
        /// </summary>
        internal static int PriceCountLength(string text)
        {
            if (text == null)
                return 0;

            int digits = 0;
            while (digits < text.Length && text[digits] >= '0' && text[digits] <= '9')
                digits++;

            if (digits == 0 || digits + 1 >= text.Length)
                return 0;
            return text[digits] == ' ' && char.IsLetter(text[digits + 1]) ? digits : 0;
        }

        /// <summary>The card kind of a name, or <see cref="PlayerMenuCard.None"/>.</summary>
        internal static PlayerMenuCard CardOf(string name)
        {
            if (name == null)
                return PlayerMenuCard.None;
            if (name.StartsWith(SkillNodePrefix, StringComparison.Ordinal))
                return PlayerMenuCard.SkillNode;
            if (name.StartsWith(UpgradeRowPrefix, StringComparison.Ordinal))
                return PlayerMenuCard.UpgradeRow;
            if (name.StartsWith(CosmeticCardPrefix, StringComparison.Ordinal))
                return PlayerMenuCard.Cosmetic;
            if (name.StartsWith(SuitPrefix, StringComparison.Ordinal) || name.StartsWith(EmotePrefix, StringComparison.Ordinal))
                return PlayerMenuCard.Ownable;
            if (name.StartsWith(ThemeRowPrefix, StringComparison.Ordinal))
                return PlayerMenuCard.ThemeRow;
            return PlayerMenuCard.None;
        }

        /// <summary>The direct child of a card that carries its selected state.</summary>
        internal static string SelectionCue(PlayerMenuCard card)
        {
            switch (card)
            {
                case PlayerMenuCard.SkillNode: return NodeBorder;
                case PlayerMenuCard.UpgradeRow: return RowSelectedRail;
                case PlayerMenuCard.Cosmetic: return BorderFrame;
                case PlayerMenuCard.Ownable: return OwnableSelectedRail;
                case PlayerMenuCard.ThemeRow: return ThemeCurrent;
                default: return null;
            }
        }

        /// <summary>True when the cue's stroke color carries the state; otherwise the cue being shown does.</summary>
        internal static bool SelectionCueIsTint(PlayerMenuCard card) =>
            card == PlayerMenuCard.SkillNode || card == PlayerMenuCard.Cosmetic;

        /// <summary>
        /// Whether a card is selected: a skill node's stroke turns white, a cosmetic card's turns the highlight
        /// (selected or equipped), an upgrade or ownable row shows its selected rail, the current theme row
        /// carries its badge. <paramref name="cueTone"/> is read only for the tinted cues.
        /// </summary>
        internal static bool IsCardSelected(PlayerMenuCard card, bool cueShown, PlayerMenuTone cueTone)
        {
            if (!cueShown)
                return false;
            switch (card)
            {
                case PlayerMenuCard.SkillNode: return cueTone == PlayerMenuTone.White;
                case PlayerMenuCard.Cosmetic: return cueTone == PlayerMenuTone.Highlight;
                case PlayerMenuCard.UpgradeRow:
                case PlayerMenuCard.Ownable:
                case PlayerMenuCard.ThemeRow: return true;
                default: return false;
            }
        }

        /// <summary>A selected mode tab: its label is drawn in the stock highlight.</summary>
        internal static bool IsTabSelected(PlayerMenuTone labelTone) => labelTone == PlayerMenuTone.Highlight;

        private static bool Contains(string[] names, string name)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] == name)
                    return true;
            }

            return false;
        }

        private static bool StartsWithAny(string[] prefixes, string name)
        {
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (name.StartsWith(prefixes[i], StringComparison.Ordinal))
                    return true;
            }

            return false;
        }
    }
}
