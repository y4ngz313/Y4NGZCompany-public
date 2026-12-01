using System;
using Y4NGZUI.Themes;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 H5: the Hairline player menu (Y4NGZUpgrades' <c>Y4NGZMenu</c>). Drives the linked
    /// <see cref="HairlinePlayerMenuLook"/> (role classification by consumer names, tone and ink mapping,
    /// text style, card selection cues, intro arms) and the production <see cref="HudStockRestoreLedger"/>
    /// through the attach, consumer write, refresh and dispose sequence. The Unity attachment itself needs
    /// the engine and is not run here.
    ///
    /// <para>#1523 H1 adds rows H1-F1 to H1-F7: the overflow-guard decision (<see cref="PlayerMenuFitRule.Fit"/>,
    /// <see cref="HairlinePlayerMenuLook.FitSpacing"/>) on numbers shaped like the four clipped Upgrades labels.
    /// The layout-group rule (<c>HairlineChrome.CreateRect</c> sets <c>ignoreLayout</c>, so chrome never joins a
    /// consumer's layout group) and the TMP measurement need the engine and are proved outside this suite.</para>
    ///
    /// <para>#1523 E1 adds rows E1-C1 to E1-C5: the backdrop cover, the menu's dim ink, price inks and the price count, the tier-rule ink and the bracket arms.</para>
    ///
    /// <para>#1523 W7 adds rows H5-M8 to H5-M10 and H1-F8: every owned line is one Hairline stroke thick, the list row's selected outline is hidden,
    /// the tier separator and access rail are replaced by owned lines, and a single-line text whose line box is taller than its rect is not kept.</para>
    /// </summary>
    internal static class HairlineUpgradesMenuRows
    {
        private const float Tolerance = 1e-4f;

        // A warm preset palette whose colors are all distinct, so a mapping that mixes them up fails.
        private static readonly PlayerMenuRgb Accent = new PlayerMenuRgb(0.99f, 0.45f, 0f);
        private static readonly PlayerMenuRgb Dim = new PlayerMenuRgb(0.40f, 0.30f, 0.20f);
        private static readonly PlayerMenuRgb Muted = new PlayerMenuRgb(0.50f, 0.45f, 0.42f);
        private static readonly PlayerMenuRgb Warning = new PlayerMenuRgb(1f, 0.80f, 0f);
        private static readonly PlayerMenuRgb Danger = new PlayerMenuRgb(0.86f, 0.13f, 0.10f);

        // Hairline's Ink and Danger (#FCFCFC, #DE0206), as the attachment writes them.
        private static readonly PlayerMenuRgb HairlineInk = PlayerMenuRgb.FromBytes(0xFC, 0xFC, 0xFC);
        private static readonly PlayerMenuRgb HairlineDanger = PlayerMenuRgb.FromBytes(0xDE, 0x02, 0x06);

        internal static void Run(Action<bool, string> assert)
        {
            RolesFollowConsumerNames(assert);
            ChromeNamesStayClearOfConsumerNames(assert);
            StockTonesMapIntoHairlineInks(assert);
            CardsAndTabsReadTheirSelectedState(assert);
            TextStyleFollowsTheRole(assert);
            LedgerRestoresTheConsumersLatestColor(assert);
            BackdropCoversTheShip(assert);
            DimTextReadsAtTheMenuDim(assert);
            PricesAreNeverRed(assert);
            TierRulesDrawAtTheTierRuleInk(assert);
            BracketArmsFrameCardsAndSections(assert);
            OverflowGuardDropsSpacingOnTabs(assert);
            OverflowGuardAutoSizesLongLabelsAboveTheFloor(assert);
            OverflowGuardNeverAutoSizesAtOrBelowTheFloor(assert);
            OverflowGuardKeepsFittingTexts(assert);
            OverflowGuardLeavesSentencesAndUnclippedTextsAlone(assert);
            OverflowGuardToleratesMeasurementNoise(assert);
            EveryOwnedLineIsOneStroke(assert);
            RowSelectedOutlineIsHidden(assert);
            TierRulesBecomeOwnedLines(assert);
            OverflowGuardChecksTheLineBoxHeight(assert);
        }

        // ------------------------------------------------------------------------------------ H5-M1

        private static void RolesFollowConsumerNames(Action<bool, string> assert)
        {
            Part(assert, "Panel", "Y4NGZMenu", PlayerMenuPart.Plate);
            Part(assert, "Panel", "Header", PlayerMenuPart.None);
            Part(assert, "Overlay", "Y4NGZMenu", PlayerMenuPart.Overlay);
            Part(assert, "Overlay", "Panel", PlayerMenuPart.None);
            Part(assert, "TierSeparator_2", "Heading", PlayerMenuPart.Rule);
            Part(assert, "TierAccessRail_2", "TierBand_2", PlayerMenuPart.Rule);
            Part(assert, "Separator", "Heading", PlayerMenuPart.Rule);
            Part(assert, "Header", "Panel", PlayerMenuPart.Header);
            Part(assert, "FooterBand", "BodyShell", PlayerMenuPart.Footer);
            Part(assert, "DetailView", "BodyShell", PlayerMenuPart.Section);
            Part(assert, "ModeRail", "BodyShell", PlayerMenuPart.Section);
            Part(assert, "Mode_UPGRADES", "ModeRail", PlayerMenuPart.Tab);
            Part(assert, "Mode_UPGRADES", "Content", PlayerMenuPart.None);
            Part(assert, "SkillNode_armor", "Content", PlayerMenuPart.Card);
            Part(assert, "Row_Stamina", "Content", PlayerMenuPart.Card);
            Part(assert, "CosCard_7", "Content", PlayerMenuPart.Card);
            Part(assert, "Suit_Orange", "Content", PlayerMenuPart.Card);
            Part(assert, "Emote_Wave", "Content", PlayerMenuPart.Card);
            Part(assert, "NodeBorder", "SkillNode_armor", PlayerMenuPart.Fill);
            Part(assert, "BorderTop", "NodeBorder", PlayerMenuPart.StockBorder);
            Part(assert, "IconPane", "SkillNode_armor", PlayerMenuPart.Fill);
            Part(assert, "Pip_3", "NodePips", PlayerMenuPart.Pip);
            Part(assert, "BorderTop", "Pip_3", PlayerMenuPart.PipOutline);
            Part(assert, "PurchaseBtn", "DetailView", PlayerMenuPart.Action);
            Part(assert, "NameAccent", "NameHdr", PlayerMenuPart.Marker);
            Part(assert, "Metric_TIER", "PlannedStatusBand", PlayerMenuPart.Metric);
            Part(assert, "PlayerPreview", "DetailView", PlayerMenuPart.Preview);
            Part(assert, "ProgBg", "RankCell", PlayerMenuPart.Track);
            Part(assert, "ProgFill", "ProgBg", PlayerMenuPart.Meter);
            Part(assert, "Handle", "SlidingArea", PlayerMenuPart.ScrollHandle);
            Part(assert, "VScrollbar", "Scroll", PlayerMenuPart.ScrollTrack);

            // Item art, mode icons and the live model are never touched.
            Part(assert, "PlayerPreviewTexture", "PlayerPreview", PlayerMenuPart.None);
            Part(assert, "Icon", "IconPane", PlayerMenuPart.None);
            Part(assert, "ModeIcon", "ModeContent", PlayerMenuPart.None);

            // A text drawn in an icon's place when no icon texture loaded is an icon too: never styled, never
            // inked. The skill node's own label beside it still is.
            assert(PlayerMenuParts.IsIconText("IconInitials") && PlayerMenuParts.IsIconText("IconMarker")
                && !PlayerMenuParts.IsIconText("NodeLabel")
                && PlayerMenuParts.ClassifyText("NodeLabel", "SkillNode_armor") == PlayerMenuText.Label,
                "H5-M1: IconInitials and IconMarker must stay stock (no font, style, case, spacing or ink); the node's NodeLabel is still a styled label.");

            // The CRT overlays are hidden wherever they sit.
            Part(assert, "PanelTexture", "Panel", PlayerMenuPart.Texture);
            Part(assert, "CrtGrime", "Panel", PlayerMenuPart.Texture);
            Part(assert, "Scanlines", "DetailView", PlayerMenuPart.Texture);

            // A section panel's own children are the consumer's; anything else came with the vanilla clone.
            assert(PlayerMenuParts.IsSectionPanel("Header", "Panel") && PlayerMenuParts.IsSectionPanel("BodyShell", "Panel"),
                "H5-M1: Header and BodyShell under Panel are the cloned section panels.");
            assert(PlayerMenuParts.ClassifySectionChild("LevelUpMeter", "Header") == PlayerMenuPart.CloneArt,
                "H5-M1: an unknown child of a section panel must be clone art.");
            assert(PlayerMenuParts.ClassifySectionChild("RankCell", "Header") == PlayerMenuPart.Fill,
                "H5-M1: RankCell under Header is the consumer's cell, classified as usual.");

            Text(assert, "Label", "ModeContent", PlayerMenuText.Tab);
            Text(assert, "Label", "PurchaseBtn", PlayerMenuText.Action);
            Text(assert, "Label", "CloseBtn", PlayerMenuText.Hint);
            Text(assert, "Hint", "FooterBand", PlayerMenuText.Hint);
            Text(assert, "Label", "CosmeticFilter_ALL", PlayerMenuText.Label);
            Text(assert, "MetricPair", "Metric_TIER", PlayerMenuText.Metric);
            Text(assert, "Name", "NameHdr", PlayerMenuText.Title);
            Text(assert, "FileTitle", "EmployeeFileCell", PlayerMenuText.Title);
            Text(assert, "Desc", "DetailView", PlayerMenuText.Paragraph);
            Text(assert, "Lore", "DetailView", PlayerMenuText.Paragraph);
            Text(assert, "EmoteInspectorMessage", "DetailView", PlayerMenuText.Paragraph);
            Text(assert, "NodeCaption", "SkillNode_armor", PlayerMenuText.Label);
        }

        private static void Part(Action<bool, string> assert, string name, string parent, PlayerMenuPart expected)
        {
            PlayerMenuPart actual = PlayerMenuParts.Classify(name, parent);
            assert(actual == expected, $"H5-M1: '{parent}/{name}' must be {expected} (got {actual}).");
        }

        private static void Text(Action<bool, string> assert, string name, string parent, PlayerMenuText expected)
        {
            PlayerMenuText actual = PlayerMenuParts.ClassifyText(name, parent);
            assert(actual == expected, $"H5-M1: text '{parent}/{name}' must be {expected} (got {actual}).");
        }

        // ------------------------------------------------------------------------------------ H5-M2

        private static void ChromeNamesStayClearOfConsumerNames(Action<bool, string> assert)
        {
            foreach (string name in HairlinePlayerMenuLook.ChromeNames)
            {
                assert(PlayerMenuParts.Classify(name, "Panel") == PlayerMenuPart.Skip,
                    $"H5-M2: chrome '{name}' must be skipped by the walk.");
                assert(Array.IndexOf(PlayerMenuParts.StockNames, name) < 0,
                    $"H5-M2: chrome '{name}' reuses a consumer name.");
            }

            // HairlineChrome.CreateBrackets names its corners HairlineBracket*.
            assert(PlayerMenuParts.Classify("HairlineBracketTL", "SkillNode_armor") == PlayerMenuPart.Skip,
                "H5-M2: bracket corners must be skipped by the walk.");
            foreach (string name in PlayerMenuParts.StockNames)
                assert(!PlayerMenuParts.IsChrome(name), $"H5-M2: consumer name '{name}' reads as Hairline chrome.");
        }

        // ------------------------------------------------------------------------------------ H5-M3

        private static void StockTonesMapIntoHairlineInks(Action<bool, string> assert)
        {
            PlayerMenuPalette palette = Palette();
            Tone(assert, palette, Accent, PlayerMenuTone.Accent);
            Tone(assert, palette, palette.Highlight, PlayerMenuTone.Highlight);
            Tone(assert, palette, Dim, PlayerMenuTone.Dim);
            Tone(assert, palette, Muted, PlayerMenuTone.Dim);
            Tone(assert, palette, palette.Lore, PlayerMenuTone.Dim);
            Tone(assert, palette, palette.LockedText, PlayerMenuTone.Dim);
            Tone(assert, palette, Warning, PlayerMenuTone.Danger);
            Tone(assert, palette, Danger, PlayerMenuTone.Danger);
            Tone(assert, palette, PlayerMenuRgb.White, PlayerMenuTone.White);
            Tone(assert, palette, PlayerMenuRgb.Mix(Accent, PlayerMenuRgb.White, PlayerMenuPalette.StockRowTextMix),
                PlayerMenuTone.Body);
            // A color tag rounds each channel to a byte; the tone must survive it.
            Tone(assert, palette, PlayerMenuRgb.FromBytes(252, 115, 0), PlayerMenuTone.Accent);

            // Accent is a text ink only for an affordable price's count (E1-C3): orange is otherwise kept for the tab underline and the selected card.
            Ink(assert, PlayerMenuText.Label, PlayerMenuTone.Accent, false, HairlineUpgradesInk.Ink);
            Ink(assert, PlayerMenuText.Label, PlayerMenuTone.Highlight, false, HairlineUpgradesInk.Ink);
            Ink(assert, PlayerMenuText.Label, PlayerMenuTone.Dim, false, HairlineUpgradesInk.MenuDim);
            Ink(assert, PlayerMenuText.Label, PlayerMenuTone.Danger, false, HairlineUpgradesInk.Danger);
            Ink(assert, PlayerMenuText.Paragraph, PlayerMenuTone.Body, false, HairlineUpgradesInk.Ink);
            Ink(assert, PlayerMenuText.Tab, PlayerMenuTone.Highlight, false, HairlineUpgradesInk.Ink);
            Ink(assert, PlayerMenuText.Tab, PlayerMenuTone.Body, false, HairlineUpgradesInk.InkDim);
            Ink(assert, PlayerMenuText.Hint, PlayerMenuTone.Accent, false, HairlineUpgradesInk.Ink);
            Ink(assert, PlayerMenuText.Hint, PlayerMenuTone.Body, false, HairlineUpgradesInk.MenuDim);
            Ink(assert, PlayerMenuText.Action, PlayerMenuTone.Body, false, HairlineUpgradesInk.Ink);
            Ink(assert, PlayerMenuText.Action, PlayerMenuTone.Body, true, HairlineUpgradesInk.InkDim);
            Ink(assert, PlayerMenuText.Action, PlayerMenuTone.Danger, true, HairlineUpgradesInk.Danger);

            assert(HairlinePlayerMenuLook.CardInk(true) == HairlineUpgradesInk.Accent
                && HairlinePlayerMenuLook.CardInk(false) == HairlineUpgradesInk.InkDim,
                "H5-M3: card brackets are Accent when selected, InkDim otherwise.");
            assert(HairlinePlayerMenuLook.ActionInk(true) == HairlineUpgradesInk.Ink
                && HairlinePlayerMenuLook.ActionInk(false) == HairlineUpgradesInk.InkDim,
                "H5-M3: an action frame is Ink, InkDim while not interactable.");
            assert(HairlinePlayerMenuLook.MetricInk(true, PlayerMenuTone.Body) == HairlineUpgradesInk.MenuDim
                && HairlinePlayerMenuLook.MetricInk(false, PlayerMenuTone.Body) == HairlineUpgradesInk.Ink
                && HairlinePlayerMenuLook.MetricInk(false, PlayerMenuTone.Danger) == HairlineUpgradesInk.Danger,
                "H5-M3: a metric's label is MenuDim, its value Ink, a warning value Danger.");
            assert(HairlinePlayerMenuLook.GlyphInk(PlayerMenuTone.Dim) == HairlineUpgradesInk.InkDim
                && HairlinePlayerMenuLook.GlyphInk(PlayerMenuTone.Danger) == HairlineUpgradesInk.Danger
                && HairlinePlayerMenuLook.GlyphInk(PlayerMenuTone.Accent) == HairlineUpgradesInk.Ink,
                "H5-M3: a glyph keeps InkDim for the dim family, Danger for a warning and Ink otherwise (it does not take MenuDim).");
            assert(Math.Abs(HairlinePlayerMenuLook.InkAlpha(0.5f, 0.55f) - 0.275f) < Tolerance,
                "H5-M3: an ink keeps the consumer's alpha times its own.");

            // "TIER  T2": the label runs to the first double space.
            var split = new PlayerMenuMetricSplit();
            string pair = "TIER  T2";
            bool[] expected = { true, true, true, true, true, false, false, false };
            for (int i = 0; i < pair.Length; i++)
            {
                bool label = split.IsLabel(pair[i]);
                assert(label == expected[i], $"H5-M3: metric character {i} ('{pair[i]}') label={expected[i]} (got {label}).");
            }
        }

        private static void Tone(Action<bool, string> assert, PlayerMenuPalette palette, PlayerMenuRgb color, PlayerMenuTone expected)
        {
            PlayerMenuTone actual = palette.Tone(color);
            assert(actual == expected, $"H5-M3: ({color.R:0.###}, {color.G:0.###}, {color.B:0.###}) must read {expected} (got {actual}).");
        }

        private static void Ink(Action<bool, string> assert, PlayerMenuText role, PlayerMenuTone tone, bool dimmed, HairlineUpgradesInk expected)
        {
            HairlineUpgradesInk actual = HairlinePlayerMenuLook.TextInk(role, tone, dimmed);
            assert(actual == expected, $"H5-M3: {role} text in {tone} (dimmed={dimmed}) must ink {expected} (got {actual}).");
        }

        // ------------------------------------------------------------------------------------ H5-M4

        private static void CardsAndTabsReadTheirSelectedState(Action<bool, string> assert)
        {
            assert(PlayerMenuParts.CardOf("SkillNode_armor") == PlayerMenuCard.SkillNode
                && PlayerMenuParts.SelectionCue(PlayerMenuCard.SkillNode) == "NodeBorder"
                && PlayerMenuParts.SelectionCueIsTint(PlayerMenuCard.SkillNode),
                "H5-M4: a skill node's selection is NodeBorder's stroke tint.");
            assert(PlayerMenuParts.IsCardSelected(PlayerMenuCard.SkillNode, true, PlayerMenuTone.White),
                "H5-M4: a white node stroke is the selected node.");
            assert(!PlayerMenuParts.IsCardSelected(PlayerMenuCard.SkillNode, true, PlayerMenuTone.Highlight),
                "H5-M4: an owned (gold) node stroke is not selected.");
            assert(PlayerMenuParts.SelectionCue(PlayerMenuCard.UpgradeRow) == "RowSelectedRail"
                && PlayerMenuParts.IsCardSelected(PlayerMenuCard.UpgradeRow, true, PlayerMenuTone.Body)
                && !PlayerMenuParts.IsCardSelected(PlayerMenuCard.UpgradeRow, false, PlayerMenuTone.Body),
                "H5-M4: an upgrade row is selected while RowSelectedRail is shown.");
            assert(PlayerMenuParts.IsCardSelected(PlayerMenuCard.Cosmetic, true, PlayerMenuTone.Highlight)
                && !PlayerMenuParts.IsCardSelected(PlayerMenuCard.Cosmetic, true, PlayerMenuTone.Accent),
                "H5-M4: a cosmetic card is selected while its BorderFrame is the highlight.");
            assert(PlayerMenuParts.IsTabSelected(PlayerMenuTone.Highlight)
                && !PlayerMenuParts.IsTabSelected(PlayerMenuTone.Body),
                "H5-M4: a mode tab is selected while its label is the stock highlight.");
        }

        // ------------------------------------------------------------------------------------ H5-M5

        private static void TextStyleFollowsTheRole(Action<bool, string> assert)
        {
            const int italic = 0x2;
            assert(HairlinePlayerMenuLook.Spacing(PlayerMenuText.Label) == HairlinePlayerMenuLook.LabelSpacing
                && HairlinePlayerMenuLook.Spacing(PlayerMenuText.Tab) == HairlinePlayerMenuLook.LabelSpacing
                && HairlinePlayerMenuLook.Spacing(PlayerMenuText.Title) == HairlinePlayerMenuLook.TitleSpacing,
                "H5-M5: labels, tabs and titles are letter-spaced.");
            assert(float.IsNaN(HairlinePlayerMenuLook.Spacing(PlayerMenuText.Paragraph)),
                "H5-M5: a sentence keeps the consumer's spacing.");
            assert(HairlinePlayerMenuLook.ThemedFontStyle(PlayerMenuText.Label, HairlinePlayerMenuLook.StyleBold)
                == HairlinePlayerMenuLook.StyleUpperCase,
                "H5-M5: a bold label becomes light upper case.");
            assert(HairlinePlayerMenuLook.ThemedFontStyle(PlayerMenuText.Label, HairlinePlayerMenuLook.StyleLowerCase | italic)
                == (HairlinePlayerMenuLook.StyleUpperCase | italic),
                "H5-M5: upper case replaces lower case and keeps the consumer's other bits.");
            assert(HairlinePlayerMenuLook.ThemedFontStyle(PlayerMenuText.Paragraph, HairlinePlayerMenuLook.StyleBold | italic) == italic,
                "H5-M5: a sentence keeps its case and only drops bold.");

            assert(HairlinePlayerMenuLook.IntroArm(10f, 0f) == 0f
                && Math.Abs(HairlinePlayerMenuLook.IntroArm(10f, 0.5f) - 5f) < Tolerance
                && HairlinePlayerMenuLook.IntroArm(10f, 2f) == 10f,
                "H5-M5: intro arms grow from nothing to full and never overshoot.");
        }

        // ------------------------------------------------------------------------------------ H5-M6

        private static void LedgerRestoresTheConsumersLatestColor(Action<bool, string> assert)
        {
            PlayerMenuPalette palette = Palette();

            // Attach: a label in the stock accent takes Hairline's Ink.
            var ledger = new HudStockRestoreLedger();
            var box = new Box(Accent);
            Track(ledger, box, palette);
            assert(box.Value.Equals(HairlineInk), "H5-M6: attach must ink the accent label Ink.");

            // The consumer writes a new color (a refused purchase turns Danger); refresh re-derives from it.
            box.Value = Danger;
            ledger.ReapplyAll();
            assert(box.Value.Equals(HairlineDanger), "H5-M6: refresh must re-derive Hairline's Danger from the consumer's write.");

            // Dispose hands back the consumer's latest value, not the stock seen at attach.
            ledger.RestoreAll();
            assert(box.Value.Equals(Danger), "H5-M6: dispose must restore the consumer's latest color.");

            // A consumer write that lands after the last refresh is its view already: dispose keeps it.
            ledger = new HudStockRestoreLedger();
            box = new Box(Accent);
            Track(ledger, box, palette);
            box.Value = Dim;
            ledger.RestoreAll();
            assert(box.Value.Equals(Dim), "H5-M6: dispose must keep a consumer write made after the theme's.");

            // A destroyed target is skipped.
            ledger = new HudStockRestoreLedger();
            box = new Box(Accent);
            Track(ledger, box, palette);
            box.Alive = false;
            box.Value = Muted;
            ledger.ReapplyAll();
            ledger.RestoreAll();
            assert(box.Value.Equals(Muted) && ledger.Failures == 0, "H5-M6: a destroyed target must be skipped, not written.");
        }

        private static void Track(HudStockRestoreLedger ledger, Box box, PlayerMenuPalette palette)
        {
            ledger.Apply(box, "color",
                () => box.Value,
                value => box.Value = value,
                stock => HairlinePlayerMenuLook.TextInk(PlayerMenuText.Label, palette.Tone(stock), false) == HairlineUpgradesInk.Danger
                    ? HairlineDanger
                    : HairlineInk,
                () => box.Alive);
        }

        // ------------------------------------------------------------------------------------ E1-C1..C5
        // #1523 E1: the Employee File's contrast pass.

        private static void BackdropCoversTheShip(Action<bool, string> assert)
        {
            assert(HairlinePlayerMenuLook.PlateAlpha == 0.90f,
                $"E1-C1: the root panel's fill must be black at 0.90 alpha so the ship stays out from behind the text (got {HairlinePlayerMenuLook.PlateAlpha}).");
            assert(HairlinePlayerMenuLook.OverlayAlpha == 0.70f,
                $"E1-C1: the full-screen overlay must be tinted black at 0.70 alpha (got {HairlinePlayerMenuLook.OverlayAlpha}).");

            float cover = 1f - (1f - HairlinePlayerMenuLook.OverlayAlpha) * (1f - HairlinePlayerMenuLook.PlateAlpha);
            assert(cover >= 0.95f,
                $"E1-C1: the overlay and the panel together must cover at least 0.95 of the ship inside the panel (got {cover:0.###}).");
            assert(HairlinePlayerMenuLook.BackingAlpha >= HairlinePlayerMenuLook.PlateAlpha,
                "E1-C1: a popup's backing must stay at least as opaque as the root panel's plate.");
        }

        private static void DimTextReadsAtTheMenuDim(Action<bool, string> assert)
        {
            assert(HairlinePlayerMenuLook.MenuDimAlpha == 0.75f,
                $"E1-C2: the menu's dim ink must be Ink at 0.75 alpha, above Hairline's InkDim (got {HairlinePlayerMenuLook.MenuDimAlpha}).");
            // The Label, metric-label, unselected-Tab and dimmed-Action cases are pinned in H5-M3.
            assert(HairlinePlayerMenuLook.TextInk(PlayerMenuText.Title, PlayerMenuTone.Dim, false) == HairlineUpgradesInk.MenuDim,
                "E1-C2: a dim Title must ink MenuDim, not InkDim.");
            assert(HairlinePlayerMenuLook.TextInk(PlayerMenuText.Hint, PlayerMenuTone.Dim, false) == HairlineUpgradesInk.MenuDim,
                "E1-C2: a dim footer hint word must ink MenuDim, not InkDim.");
        }

        private static void PricesAreNeverRed(Action<bool, string> assert)
        {
            PriceInkRow(assert, PlayerMenuTone.Danger, false, HairlineUpgradesInk.MenuDim);
            PriceInkRow(assert, PlayerMenuTone.Danger, true, HairlineUpgradesInk.MenuDim);
            PriceInkRow(assert, PlayerMenuTone.Dim, false, HairlineUpgradesInk.MenuDim);
            PriceInkRow(assert, PlayerMenuTone.Accent, true, HairlineUpgradesInk.Accent);
            PriceInkRow(assert, PlayerMenuTone.Accent, false, HairlineUpgradesInk.Ink);
            PriceInkRow(assert, PlayerMenuTone.Highlight, false, HairlineUpgradesInk.Ink);
            PriceInkRow(assert, PlayerMenuTone.Body, false, HairlineUpgradesInk.Ink);
            PriceInkRow(assert, PlayerMenuTone.White, false, HairlineUpgradesInk.Ink);

            PriceCount(assert, "2 TOKENS", 1);
            PriceCount(assert, "12 TOKENS", 2);
            PriceCount(assert, "1 TOKEN", 1);
            PriceCount(assert, "FREE", 0);
            PriceCount(assert, "OWNED", 0);
            PriceCount(assert, "3 / 12", 0);
            PriceCount(assert, "", 0);
            PriceCount(assert, null, 0);

            assert(PlayerMenuParts.IsPriceText("NodeCaption") && PlayerMenuParts.IsPriceText("Right"),
                "E1-C3: a skill tile's NodeCaption and a list row's Right are price captions.");
            assert(!PlayerMenuParts.IsPriceText("Name") && !PlayerMenuParts.IsPriceText("Label")
                && !PlayerMenuParts.IsPriceText("TreeLockText"),
                "E1-C3: Name, Label and TreeLockText are not price captions.");
        }

        private static void PriceInkRow(Action<bool, string> assert, PlayerMenuTone tone, bool countGlyph, HairlineUpgradesInk expected)
        {
            HairlineUpgradesInk actual = HairlinePlayerMenuLook.PriceInk(tone, countGlyph);
            assert(actual == expected, $"E1-C3: a price in {tone} (countGlyph={countGlyph}) must ink {expected} (got {actual}); a price is never red.");
        }

        private static void PriceCount(Action<bool, string> assert, string text, int expected)
        {
            int actual = PlayerMenuParts.PriceCountLength(text);
            assert(actual == expected, $"E1-C3: the count of the price caption '{text ?? "<null>"}' must be {expected} glyph(s) (got {actual}).");
        }

        private static void TierRulesDrawAtTheTierRuleInk(Action<bool, string> assert)
        {
            assert(HairlinePlayerMenuLook.TierRuleAlpha == 0.55f,
                $"E1-C4: tier rules must draw as Ink at 0.55 alpha (got {HairlinePlayerMenuLook.TierRuleAlpha}).");
            assert(PlayerMenuParts.TierLineOf("TierSeparator_2") != PlayerMenuLine.None
                && PlayerMenuParts.TierLineOf("TierAccessRail_2") != PlayerMenuLine.None,
                "E1-C4: TierSeparator_2 and TierAccessRail_2 are tier rules.");
            assert(PlayerMenuParts.TierLineOf("Separator") == PlayerMenuLine.None
                && PlayerMenuParts.TierLineOf("Underline") == PlayerMenuLine.None
                && PlayerMenuParts.TierLineOf("TierAccess_2") == PlayerMenuLine.None
                && PlayerMenuParts.TierLineOf(null) == PlayerMenuLine.None,
                "E1-C4: Separator, Underline and TierAccess_2 are not tier rules; they stay InkDim.");
        }

        private static void BracketArmsFrameCardsAndSections(Action<bool, string> assert)
        {
            assert(HairlinePlayerMenuLook.CardBracketArmPx == 14f,
                $"E1-C5: a card's bracket arm must be 14 px (got {HairlinePlayerMenuLook.CardBracketArmPx}).");
            assert(HairlinePlayerMenuLook.SectionBracketArmPx == 18f,
                $"E1-C5: a section's bracket arm must be 18 px (got {HairlinePlayerMenuLook.SectionBracketArmPx}).");
            // The smallest card the menu draws: the ThemeRow_ height in Upgrades' runtime-assets/source/player-menu/Editor/Y4NGZPlayerMenuAuthor.cs.
            const float SmallestCardSide = 46f;
            assert(2f * HairlinePlayerMenuLook.CardBracketArmPx < SmallestCardSide,
                "E1-C5: a card's two opposite arms must not meet along the smallest card side (46 px, the ThemeRow_ height).");
            assert(HairlinePlayerMenuLook.ActionBracketArmPx < HairlinePlayerMenuLook.CardBracketArmPx
                && HairlinePlayerMenuLook.CardBracketArmPx <= HairlinePlayerMenuLook.SectionBracketArmPx
                && HairlinePlayerMenuLook.SectionBracketArmPx <= HairlinePlayerMenuLook.PlateBracketArmPx,
                "E1-C5: bracket arms must grow from action to card to section to plate.");
        }

        // ------------------------------------------------------------------------------------ H1-F1..F7

        // Numbers are shaped like the screenshot labels: Hairline's IBM Plex Mono Light is about 0.6 em per
        // glyph, and letter spacing 10 adds 0.1 em per glyph.

        private static void Fit(
            Action<bool, string> assert, string id, string what, PlayerMenuText role, bool clips,
            float available, float needSpaced, float needUnspaced, float size, PlayerMenuFit expected)
        {
            PlayerMenuFit actual = PlayerMenuFitRule.Fit(
                role, clips, available, needSpaced, needUnspaced, size, HairlinePlayerMenuLook.FitFloorSize);
            assert(actual == expected, $"{id}: {what} must be {expected} (got {actual}).");
        }

        private static void OverflowGuardDropsSpacingOnTabs(Action<bool, string> assert)
        {
            // COSMETICS mode-rail tab: 152 wide, 164 spaced, 141 unspaced.
            Fit(assert, "H1-F1", "a Tab (COSMETICS, 152 wide) that overflows spaced but fits unspaced keeps its size and loses its spacing",
                PlayerMenuText.Tab, true, 152f, 164f, 141f, 26f, PlayerMenuFit.DropSpacing);
            // TECHNICIAN tree tab: 170 wide, 182 spaced, 156 unspaced.
            Fit(assert, "H1-F1", "a Tab (TECHNICIAN, 170 wide) that overflows spaced but fits unspaced keeps its size and loses its spacing",
                PlayerMenuText.Tab, true, 170f, 182f, 156f, 26f, PlayerMenuFit.DropSpacing);
            assert(HairlinePlayerMenuLook.FitSpacing(PlayerMenuText.Tab, PlayerMenuFit.DropSpacing) == 0f,
                "H1-F1: a Tab under DropSpacing must take letter spacing 0.");
        }

        private static void OverflowGuardAutoSizesLongLabelsAboveTheFloor(Action<bool, string> assert)
        {
            // NEXT RANK: 1500 XP header: 232 wide, size 24, 302 spaced, 259 unspaced.
            Fit(assert, "H1-F2", "a Label (NEXT RANK header, 232 wide, size 24) too long even unspaced must auto-size",
                PlayerMenuText.Label, true, 232f, 302f, 259f, 24f, PlayerMenuFit.AutoSize);
            assert(HairlinePlayerMenuLook.FitSpacing(PlayerMenuText.Label, PlayerMenuFit.AutoSize) == 0f,
                "H1-F2: a Label under AutoSize must take letter spacing 0.");
            // PURCHASE RANK action: 428 wide, size 26, 564 spaced, 484 unspaced.
            Fit(assert, "H1-F2", "an Action (PURCHASE RANK, 428 wide, size 26) too long even unspaced must auto-size",
                PlayerMenuText.Action, true, 428f, 564f, 484f, 26f, PlayerMenuFit.AutoSize);
        }

        private static void OverflowGuardNeverAutoSizesAtOrBelowTheFloor(Action<bool, string> assert)
        {
            assert(HairlinePlayerMenuLook.FitFloorSize == 20f, "H1-F3: the auto-size floor must be 20.");
            Fit(assert, "H1-F3", "the NEXT RANK overflow at the floor size (20) cannot shrink, so it only drops spacing",
                PlayerMenuText.Label, true, 232f, 302f, 259f, HairlinePlayerMenuLook.FitFloorSize, PlayerMenuFit.DropSpacing);
            Fit(assert, "H1-F3", "the NEXT RANK overflow under the floor (size 18) cannot shrink, so it only drops spacing",
                PlayerMenuText.Label, true, 232f, 302f, 259f, 18f, PlayerMenuFit.DropSpacing);
            Fit(assert, "H1-F3", "the NEXT RANK overflow just above the floor (size 21) may still auto-size",
                PlayerMenuText.Label, true, 232f, 302f, 259f, 21f, PlayerMenuFit.AutoSize);
        }

        private static void OverflowGuardKeepsFittingTexts(Action<bool, string> assert)
        {
            Fit(assert, "H1-F4", "a Label that fits with its spacing must keep it",
                PlayerMenuText.Label, true, 232f, 200f, 172f, 24f, PlayerMenuFit.Keep);
            Fit(assert, "H1-F4", "a Title that fits with its spacing must keep it",
                PlayerMenuText.Title, true, 400f, 380f, 320f, 32f, PlayerMenuFit.Keep);
            foreach (PlayerMenuText role in new[] { PlayerMenuText.Label, PlayerMenuText.Title, PlayerMenuText.Tab })
            {
                assert(HairlinePlayerMenuLook.FitSpacing(role, PlayerMenuFit.Keep) == HairlinePlayerMenuLook.Spacing(role),
                    $"H1-F4: a {role} kept as is must keep its role's letter spacing.");
            }
        }

        private static void OverflowGuardLeavesSentencesAndUnclippedTextsAlone(Action<bool, string> assert)
        {
            Fit(assert, "H1-F5", "a Paragraph (a sentence) must keep even when it overflows",
                PlayerMenuText.Paragraph, true, 232f, 302f, 259f, 24f, PlayerMenuFit.Keep);
            foreach (PlayerMenuFit fit in new[] { PlayerMenuFit.Keep, PlayerMenuFit.DropSpacing, PlayerMenuFit.AutoSize })
            {
                assert(float.IsNaN(HairlinePlayerMenuLook.FitSpacing(PlayerMenuText.Paragraph, fit)),
                    $"H1-F5: a Paragraph under {fit} must keep the consumer's letter spacing (NaN).");
            }

            Fit(assert, "H1-F6", "a text whose overflow mode does not clip must keep even when it overflows",
                PlayerMenuText.Label, false, 232f, 302f, 259f, 24f, PlayerMenuFit.Keep);
            Fit(assert, "H1-F6", "a text not laid out yet (available 0) must keep",
                PlayerMenuText.Label, true, 0f, 302f, 259f, 24f, PlayerMenuFit.Keep);
        }

        private static void OverflowGuardToleratesMeasurementNoise(Action<bool, string> assert)
        {
            // TMP rounds preferred values up to the next 0.01: a hair over the rect still fits, more does not.
            Fit(assert, "H1-F7", "a Tab 0.01 wider than its rect when spaced must keep its spacing",
                PlayerMenuText.Tab, true, 152f, 152.01f, 141f, 26f, PlayerMenuFit.Keep);
            Fit(assert, "H1-F7", "a Tab 0.03 wider than its rect when spaced must drop its spacing",
                PlayerMenuText.Tab, true, 152f, 152.03f, 141f, 26f, PlayerMenuFit.DropSpacing);
            Fit(assert, "H1-F7", "a Label 0.01 wider than its rect even unspaced must only drop spacing, not auto-size",
                PlayerMenuText.Label, true, 232f, 302f, 232.01f, 24f, PlayerMenuFit.DropSpacing);
            Fit(assert, "H1-F7", "a Label 0.03 wider than its rect even unspaced must auto-size",
                PlayerMenuText.Label, true, 232f, 302f, 232.03f, 24f, PlayerMenuFit.AutoSize);
        }

        // ------------------------------------------------------------------------------------ H1-F8

        private static void OverflowGuardChecksTheLineBoxHeight(Action<bool, string> assert)
        {
            // IBM Plex Mono's line box is about 1.3 em: 31.2 at size 24, 26 at the floor (20).
            const float box24 = 31.2f;
            LineBox(assert, "a Label whose rect (30) is shorter than its line box (31.2 at 24) must auto-size, whatever its width",
                PlayerMenuText.Label, true, 30f, box24, 24f, PlayerMenuFit.AutoSize);
            LineBox(assert, "a Title whose rect (28) is shorter than its line box (31.2 at 24) must auto-size: it fits at the floor (26)",
                PlayerMenuText.Title, true, 28f, box24, 24f, PlayerMenuFit.AutoSize);
            LineBox(assert, "a Tab at the floor size (20) whose rect (25) is shorter than its line box (26) cannot shrink: reported, not kept",
                PlayerMenuText.Tab, true, 25f, 26f, HairlinePlayerMenuLook.FitFloorSize, PlayerMenuFit.DropSpacing);
            LineBox(assert, "a Label whose rect (24) is shorter than its line box even at the floor (26) cannot be fixed by auto-size: reported, not kept",
                PlayerMenuText.Label, true, 24f, box24, 24f, PlayerMenuFit.DropSpacing);
            LineBox(assert, "a Label whose line box (31.2) fits its rect (32) must keep",
                PlayerMenuText.Label, true, 32f, box24, 24f, PlayerMenuFit.Keep);
            LineBox(assert, "a Label 0.01 taller than its rect must keep (TMP rounds preferred values up)",
                PlayerMenuText.Label, true, 31.2f, 31.21f, 24f, PlayerMenuFit.Keep);
            LineBox(assert, "a Paragraph (a sentence) must keep even when its rect is too short",
                PlayerMenuText.Paragraph, true, 20f, box24, 24f, PlayerMenuFit.Keep);
            LineBox(assert, "a text whose overflow mode does not clip must keep even when its rect is too short",
                PlayerMenuText.Label, false, 20f, box24, 24f, PlayerMenuFit.Keep);
            LineBox(assert, "a text not laid out yet (rect height 0) must keep",
                PlayerMenuText.Label, true, 0f, box24, 24f, PlayerMenuFit.Keep);

            assert(PlayerMenuFitRule.Worse(PlayerMenuFit.Keep, PlayerMenuFit.AutoSize) == PlayerMenuFit.AutoSize
                && PlayerMenuFitRule.Worse(PlayerMenuFit.AutoSize, PlayerMenuFit.DropSpacing) == PlayerMenuFit.AutoSize
                && PlayerMenuFitRule.Worse(PlayerMenuFit.Keep, PlayerMenuFit.DropSpacing) == PlayerMenuFit.DropSpacing
                && PlayerMenuFitRule.Worse(PlayerMenuFit.Keep, PlayerMenuFit.Keep) == PlayerMenuFit.Keep,
                "H1-F8: the width fit and the line box fit combine as the stronger of the two.");
        }

        private static void LineBox(
            Action<bool, string> assert, string what, PlayerMenuText role, bool clips, float availableHeight, float lineBox, float size,
            PlayerMenuFit expected)
        {
            PlayerMenuFit actual = PlayerMenuFitRule.FitLineBox(
                role, clips, availableHeight, lineBox, size, HairlinePlayerMenuLook.FitFloorSize);
            assert(actual == expected, $"H1-F8: {what} (expected {expected}, got {actual}).");
        }

        // ------------------------------------------------------------------------------------ H5-M8..M10
        // #1523 W7: the player menu's lines.

        private static void EveryOwnedLineIsOneStroke(Action<bool, string> assert)
        {
            int kinds = 0;
            foreach (PlayerMenuLine line in Enum.GetValues(typeof(PlayerMenuLine)))
            {
                if (line == PlayerMenuLine.None)
                    continue;
                kinds++;
                float stroke = HairlinePlayerMenuLook.LineStrokePx(line);
                assert(stroke == HairlineStyle.StrokePx,
                    $"H5-M8: the {line} line must be exactly Hairline's stroke ({HairlineStyle.StrokePx} px at 1080p), not {stroke}.");
            }

            assert(kinds >= 8, $"H5-M8: the table must cover every owned line kind: header, footer, metric, tier top, tier rail, rule, focus ring and bracket (found {kinds}).");
        }

        private static void RowSelectedOutlineIsHidden(Action<bool, string> assert)
        {
            // The stock 2-texel frame of a selected row is hidden under a Row_ and under the prefab's own ListRow;
            // the row's selected cue is still its RowSelectedRail, and its brackets turn Accent.
            Part(assert, "RowSelectedOutline", "Row_Stamina", PlayerMenuPart.RowOutline);
            Part(assert, "RowSelectedOutline", "ListRow", PlayerMenuPart.RowOutline);
            Part(assert, "RowSelectedRail", "Row_Stamina", PlayerMenuPart.Fill);
            assert(Array.IndexOf(PlayerMenuParts.StockNames, PlayerMenuParts.RowSelectedOutline) >= 0,
                "H5-M9: RowSelectedOutline must be a known consumer name.");
            assert(PlayerMenuParts.SelectionCue(PlayerMenuParts.CardOf("Row_Stamina")) == "RowSelectedRail"
                && HairlinePlayerMenuLook.CardInk(PlayerMenuParts.IsCardSelected(PlayerMenuCard.UpgradeRow, true, PlayerMenuTone.Body))
                    == HairlineUpgradesInk.Accent,
                "H5-M9: hiding the outline must leave the row's selection on RowSelectedRail and its brackets Accent.");
        }

        private static void TierRulesBecomeOwnedLines(Action<bool, string> assert)
        {
            Part(assert, "TierSeparator_2", "Heading", PlayerMenuPart.Rule);
            Part(assert, "TierAccessRail_2", "TierBand_2", PlayerMenuPart.Rule);
            assert(PlayerMenuParts.TierLineOf("TierSeparator_2") == PlayerMenuLine.TierTop,
                "H5-M10: a tier separator must be replaced by the band's top rule.");
            assert(PlayerMenuParts.TierLineOf("TierAccessRail_2") == PlayerMenuLine.TierRail,
                "H5-M10: a tier access rail must be replaced by the band's left rail.");
            assert(PlayerMenuParts.TierLineOf("Separator") == PlayerMenuLine.None
                && PlayerMenuParts.TierLineOf("Underline") == PlayerMenuLine.None,
                "H5-M10: a plain Separator or Underline is not a tier line; it is drawn on its own rect.");
            assert(HairlinePlayerMenuLook.LineStrokePx(PlayerMenuLine.TierTop) == HairlinePlayerMenuLook.LineStrokePx(PlayerMenuLine.TierRail),
                "H5-M10: the tier rule's two lines must be the same thickness, so the corner they share is square.");
        }

        private static PlayerMenuPalette Palette() => new PlayerMenuPalette(Accent, Dim, Muted, Warning, Danger);

        /// <summary>One consumer color; a destroyed flag.</summary>
        private sealed class Box
        {
            internal PlayerMenuRgb Value;
            internal bool Alive = true;

            internal Box(PlayerMenuRgb value) => Value = value;
        }
    }
}
