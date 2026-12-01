namespace Y4NGZUI.Themes.Shared
{
    /// <summary>#1523 H5: what one object of Y4NGZUpgrades' player menu is to a theme, by its GameObject name.</summary>
    internal enum PlayerMenuPart
    {
        /// <summary>Left as the consumer draws it: icons, the live preview, unknown parts.</summary>
        None,

        /// <summary>A theme's own chrome: never classified, never walked.</summary>
        Skip,

        /// <summary>
        /// The full-screen <c>Overlay</c> under the menu root: tinted black at Hairline's <c>OverlayAlpha</c>.
        /// It stays a raycast target (it catches the clicks outside the panel), so it is never hidden.
        /// </summary>
        Overlay,

        /// <summary>The menu's root <c>Panel</c>: a see-through black fill and Ink brackets outside its corners.</summary>
        Plate,

        /// <summary>A popup's plate (the theme chooser's list): a near-opaque black fill and InkDim brackets.</summary>
        Backing,

        /// <summary>The CRT panel texture, grime and scanline overlays: hidden.</summary>
        Texture,

        /// <summary>A stock frame stroke: hidden (its color stays readable, a skill node's selection lives there).</summary>
        StockBorder,

        /// <summary>A piece of the vanilla box a section panel was cloned from: hidden with its subtree.</summary>
        CloneArt,

        /// <summary>The header band: plate hidden, an Ink rule under it.</summary>
        Header,

        /// <summary>The footer band: plate hidden, an Ink rule above it.</summary>
        Footer,

        /// <summary>A view container or the mode rail: plate hidden, InkDim corner brackets.</summary>
        Section,

        /// <summary>A plate or stock adornment with no Hairline counterpart: hidden.</summary>
        Fill,

        /// <summary>A mode rail tab: plate hidden, an Accent underline under the selected tab's label.</summary>
        Tab,

        /// <summary>A card or list row: plate hidden, corner brackets in Accent when selected, InkDim otherwise.</summary>
        Card,

        /// <summary>An inspector action button: plate hidden, Ink brackets, InkDim while not interactable.</summary>
        Action,

        /// <summary>The player preview's frame: plate hidden, InkDim brackets around it.</summary>
        Preview,

        /// <summary>One inspector metric: an InkDim rule under it.</summary>
        Metric,

        /// <summary>An owned tier pip: a filled Ink square.</summary>
        Pip,

        /// <summary>An unowned tier pip's stock square outline: Ink, so the pip reads hollow.</summary>
        PipOutline,

        /// <summary>A level marker's stock outline: inked by its stock tone.</summary>
        MarkerOutline,

        /// <summary>
        /// The keyboard focus ring's stock outline sprite (a 2-texel line and a halo): hidden; an owned complete
        /// Ink rectangle of <see cref="PlayerMenuLine.FocusRing"/> strokes is drawn in its place.
        /// </summary>
        FocusRing,

        /// <summary>
        /// A stock separator or underline: <c>Separator</c>, <c>Underline</c>, and a tier band's
        /// <c>TierSeparator_*</c> / <c>TierAccessRail_*</c> (authored 1 and 3 units thick). Hairline hides it and draws
        /// an owned line of <see cref="PlayerMenuLine"/> thickness instead: InkDim on its own rect, or for a tier rule
        /// (<see cref="PlayerMenuParts.TierLineOf"/>) Ink at Hairline's <c>TierRuleAlpha</c> on
        /// the band, top rule and left rail meeting square at its top-left corner.
        /// </summary>
        Rule,

        /// <summary>A list row's <c>RowSelectedOutline</c> (a stock 2-texel frame): hidden; the card's brackets carry the selection.</summary>
        RowOutline,

        /// <summary>The stock underline of an active segment tab: Accent.</summary>
        Underline,

        /// <summary>The inspector name marker: Accent.</summary>
        Marker,

        /// <summary>The rank progress track: Ink at Hairline's <c>TrackAlpha</c>.</summary>
        Track,

        /// <summary>The rank progress fill: Accent.</summary>
        Meter,

        /// <summary>A scrollbar's track: hidden.</summary>
        ScrollTrack,

        /// <summary>A scrollbar's handle: Ink at Hairline's <c>HandleAlpha</c>.</summary>
        ScrollHandle,

        /// <summary>A vector glyph, badge or bar segment: inked by its stock tone.</summary>
        Glyph,

        /// <summary>A stroke of a header control's glyph (the theme chooser's brush): InkDim, like the close control.</summary>
        HintGlyph,
    }

    /// <summary>#1523 H5: how a player menu text is set: its case, spacing and ink rule.</summary>
    internal enum PlayerMenuText
    {
        /// <summary>Labels, captions, values: upper case, letter-spaced.</summary>
        Label,

        /// <summary>Headings: upper case, wider spacing.</summary>
        Title,

        /// <summary>Sentences: the consumer's case and spacing.</summary>
        Paragraph,

        /// <summary>A mode rail tab label: InkDim, Ink while its tab is selected.</summary>
        Tab,

        /// <summary>Footer hint and close control: MenuDim, the key names Ink.</summary>
        Hint,

        /// <summary>An action button label: Ink, InkDim while the button is not interactable.</summary>
        Action,

        /// <summary>A metric pair: the label words MenuDim, the value Ink.</summary>
        Metric,
    }

    /// <summary>#1523 H1: what the overflow guard does to a restyled text that no longer fits its rect.</summary>
    internal enum PlayerMenuFit
    {
        /// <summary>Fits with the role's letter spacing (or the guard does not apply): nothing changes.</summary>
        Keep,

        /// <summary>Fits once letter spacing is 0; also the end state when the text cannot shrink (consumer size at or under the floor).</summary>
        DropSpacing,

        /// <summary>Still too long at spacing 0: spacing 0 and TMP auto-size from the consumer's size down to the theme's floor size.</summary>
        AutoSize,
    }

    /// <summary>#1523 W7: one kind of line the player menu attachment draws itself; the theme gives every kind one stroke thickness.</summary>
    internal enum PlayerMenuLine
    {
        None,
        HeaderRule,
        FooterRule,
        MetricRule,

        /// <summary>A tier band's top rule, where the stock separator was.</summary>
        TierTop,

        /// <summary>A tier band's left rail, from under its top rule to the band's bottom.</summary>
        TierRail,

        /// <summary>The line drawn on a stock <c>Separator</c> or <c>Underline</c>.</summary>
        Rule,

        /// <summary>One side of the keyboard focus ring's rectangle.</summary>
        FocusRing,

        /// <summary>One arm of a card, section, plate or action bracket.</summary>
        Bracket,
    }

    /// <summary>#1523 H5: a card kind, by how the consumer marks its selected state.</summary>
    internal enum PlayerMenuCard
    {
        None,

        /// <summary><c>SkillNode_*</c>: the selected node's <c>NodeBorder</c> stroke turns white.</summary>
        SkillNode,

        /// <summary><c>Row_*</c>: <c>RowSelectedRail</c> is active on the selected row.</summary>
        UpgradeRow,

        /// <summary><c>CosCard_*</c>: a selected or equipped card's <c>BorderFrame</c> is the highlight tint.</summary>
        Cosmetic,

        /// <summary><c>Suit_*</c> and <c>Emote_*</c>: the selected row is built with an <c>OwnableSelectedRail</c>.</summary>
        Ownable,

        /// <summary><c>ThemeRow_*</c>: the current preset's row carries the <c>ThemeCurrent</c> badge.</summary>
        ThemeRow,
    }

    /// <summary>#1523 H5: the meaning of a stock color, classed against the live preset palette.</summary>
    internal enum PlayerMenuTone
    {
        /// <summary>Body and near-white text, sale and other positive tints.</summary>
        Body,

        /// <summary>The preset accent.</summary>
        Accent,

        /// <summary>The accent lifted toward white (the stock Gold): selected tab, owned, maxed.</summary>
        Highlight,

        /// <summary>White: the selected skill node's stroke.</summary>
        White,

        /// <summary>Dim, muted, lore, locked, and any dark tint.</summary>
        Dim,

        /// <summary>Warning or danger.</summary>
        Danger,
    }
}
