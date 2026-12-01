using System;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 H5: Hairline's look for Y4NGZUpgrades' player menu (sheet <c>34_hairline_player_menu</c>): the
    /// inks each part and text takes, the text case and spacing, and the chrome sizes. The consumer names and
    /// the classification live in <see cref="PlayerMenuParts"/>. Positions and sizes stay the consumer's.
    ///
    /// <para>Engine-free on purpose (no <c>UnityEngine</c> types): <c>GlobalUiToggleRegression</c> links this
    /// file and runs rows H5-M1 to H5-M6 against it.</para>
    /// </summary>
    internal static class HairlinePlayerMenuLook
    {
        // ---------------------------------------------------------------- chrome names
        // Every object the attachment adds starts with PlayerMenuParts.ChromePrefix, so no consumer name lookup ever finds one.

        internal const string MotionHost = "HairlineMenuMotion";
        internal const string Brackets = "HairlineMenuBrackets";
        internal const string HeaderRule = "HairlineMenuHeaderRule";
        internal const string FooterRule = "HairlineMenuFooterRule";
        internal const string MetricRule = "HairlineMenuMetricRule";
        internal const string TabUnderline = "HairlineMenuTabUnderline";
        internal const string TierTopRule = "HairlineMenuTierTopRule";
        internal const string TierRail = "HairlineMenuTierRail";
        internal const string RuleLine = "HairlineMenuRuleLine";
        internal const string FocusSide = "HairlineMenuFocusSide";

        /// <summary>Every GameObject name the attachment creates itself (CreateBrackets names its corners <c>HairlineBracket*</c>).</summary>
        internal static readonly string[] ChromeNames =
        {
            MotionHost, Brackets, HeaderRule, FooterRule, MetricRule, TabUnderline, TierTopRule, TierRail, RuleLine, FocusSide,
        };

        /// <summary>
        /// The two stock plates behind the perk tree (<c>TreeArea/TabStrip</c> and <c>TreeArea/TreeGlass</c>): the consumer tints them from
        /// its palette's input colour (a dark orange under the stock preset). The shared classifier does not know them; Hairline treats them
        /// as <see cref="PlayerMenuPart.Fill"/>, hidden like every other stock plate, so the tree sits on the same near-black
        /// <see cref="PlateAlpha"/> panel as the rest of the menu.
        /// </summary>
        internal static bool IsTreeBacking(string name, string parent) =>
            (name == "TabStrip" || name == "TreeGlass") && parent == "TreeArea";

        // ---------------------------------------------------------------- inks and sizes

        /// <summary>
        /// The root panel's fill: black at this alpha. Under the full-screen overlay (<see cref="OverlayAlpha"/>)
        /// the panel covers the ship at <c>1 - (1 - OverlayAlpha) * (1 - PlateAlpha)</c>.
        /// </summary>
        internal const float PlateAlpha = 0.90f;

        /// <summary>The full-screen overlay behind the panel: black at this alpha.</summary>
        internal const float OverlayAlpha = 0.70f;

        /// <summary>A popup's fill: black at this alpha, so the list stays legible over the menu body.</summary>
        internal const float BackingAlpha = 0.92f;

        /// <summary>The rank progress track: Ink at this alpha.</summary>
        internal const float TrackAlpha = 0.2f;

        /// <summary>A scrollbar handle: Ink at this alpha.</summary>
        internal const float HandleAlpha = 0.55f;

        /// <summary>
        /// The menu's secondary text (dim labels, hints, metric label words): Ink at this alpha. Hairline's own
        /// <c>InkDim</c> is too faint for the busy menu body and is never edited for it.
        /// </summary>
        internal const float MenuDimAlpha = 0.75f;

        /// <summary>A tier separator or access rail: Ink at this alpha (the stock rules stay InkDim).</summary>
        internal const float TierRuleAlpha = 0.55f;

        /// <summary>TMP <c>characterSpacing</c> (em/100) of labels, tabs, captions and button labels.</summary>
        internal const float LabelSpacing = 10f;

        /// <summary>TMP <c>characterSpacing</c> (em/100) of headings.</summary>
        internal const float TitleSpacing = 20f;

        // Chrome sizes in 1080p px, scaled with HairlineChrome.LocalPer1080Px.
        internal const float PlateBracketArmPx = 24f;
        internal const float PlateBracketOutsetPx = 10f;
        internal const float SectionBracketArmPx = 18f;
        internal const float PreviewBracketArmPx = 18f;
        internal const float CardBracketArmPx = 14f;
        internal const float ActionBracketArmPx = 8f;
        internal const float BackingBracketArmPx = 10f;
        internal const float HeaderRuleInsetPx = 8f;
        internal const float UnderlinePx = 2f;
        internal const float UnderlineGapPx = 3f;
        internal const float UnderlineInsetPx = 6f;

        /// <summary>
        /// The thickness, in 1080p px, of an owned line of <paramref name="kind"/>: Hairline's one stroke
        /// (<see cref="HairlineStyle.StrokePx"/>) for every kind, so no rule, rail, bracket arm or ring side is
        /// thicker or thinner than another. The tab underline (<see cref="UnderlinePx"/>) and the scrollbar handle
        /// are not lines of this table.
        /// </summary>
        internal static float LineStrokePx(PlayerMenuLine kind)
        {
            switch (kind)
            {
                case PlayerMenuLine.None: return 0f;
                default: return HairlineStyle.StrokePx;
            }
        }

        /// <summary>The intro: brackets grow their arms from 0 to full over this many seconds.</summary>
        internal const float IntroSeconds = 0.25f;

        // TMP FontStyles bits (the enum is TMP's; these are its values).
        internal const int StyleBold = 0x1;
        internal const int StyleLowerCase = 0x8;
        internal const int StyleUpperCase = 0x10;
        internal const int StyleSmallCaps = 0x20;

        // ---------------------------------------------------------------- inks

        /// <summary>A card's brackets: Accent on the selected card (the sheet's one orange card), InkDim otherwise.</summary>
        internal static HairlineUpgradesInk CardInk(bool selected) => selected ? HairlineUpgradesInk.Accent : HairlineUpgradesInk.InkDim;

        /// <summary>An action button's frame: Ink, InkDim while it is not interactable.</summary>
        internal static HairlineUpgradesInk ActionInk(bool interactable) => interactable ? HairlineUpgradesInk.Ink : HairlineUpgradesInk.InkDim;

        /// <summary>
        /// The ink the glyphs of one stock <paramref name="tone"/> draw in. Accent is a text ink only for the count
        /// of an affordable price (<see cref="PriceInk"/>); the sheet keeps orange for the tab underline and the
        /// selected card. A tab label is Ink only while selected (the stock highlight), InkDim otherwise; the
        /// footer hint and close control draw MenuDim with Ink key names; an action label follows its button
        /// (<paramref name="dimmed"/> when not interactable); every other text is MenuDim for the dim family and
        /// Ink otherwise. Danger stays Danger except on the hint roles.
        /// </summary>
        internal static HairlineUpgradesInk TextInk(PlayerMenuText role, PlayerMenuTone tone, bool dimmed)
        {
            switch (role)
            {
                case PlayerMenuText.Tab:
                    return PlayerMenuParts.IsTabSelected(tone) ? HairlineUpgradesInk.Ink : HairlineUpgradesInk.InkDim;
                case PlayerMenuText.Hint:
                    return tone == PlayerMenuTone.Accent || tone == PlayerMenuTone.Highlight
                        ? HairlineUpgradesInk.Ink
                        : HairlineUpgradesInk.MenuDim;
                case PlayerMenuText.Action:
                    if (tone == PlayerMenuTone.Danger)
                        return HairlineUpgradesInk.Danger;
                    return dimmed ? HairlineUpgradesInk.InkDim : HairlineUpgradesInk.Ink;
                default:
                    if (tone == PlayerMenuTone.Danger)
                        return HairlineUpgradesInk.Danger;
                    return tone == PlayerMenuTone.Dim ? HairlineUpgradesInk.MenuDim : HairlineUpgradesInk.Ink;
            }
        }

        /// <summary>
        /// A price caption's ink: never red. Upgrades draws an unaffordable price in its Warning (Danger here) and
        /// an affordable one in its Accent, so Danger and the dim family read MenuDim; an affordable price is Ink
        /// with its count (<paramref name="countGlyph"/>) in Accent; OWNED and every other tone read Ink.
        /// </summary>
        internal static HairlineUpgradesInk PriceInk(PlayerMenuTone tone, bool countGlyph)
        {
            switch (tone)
            {
                case PlayerMenuTone.Danger:
                case PlayerMenuTone.Dim:
                    return HairlineUpgradesInk.MenuDim;
                case PlayerMenuTone.Accent:
                    return countGlyph ? HairlineUpgradesInk.Accent : HairlineUpgradesInk.Ink;
                default:
                    return HairlineUpgradesInk.Ink;
            }
        }

        /// <summary>A metric pair's glyph: the label words MenuDim, the value inked like a label of its tone.</summary>
        internal static HairlineUpgradesInk MetricInk(bool labelWord, PlayerMenuTone tone) =>
            labelWord ? HairlineUpgradesInk.MenuDim : TextInk(PlayerMenuText.Label, tone, false);

        /// <summary>
        /// A glyph, bar segment or level marker outline: Danger stays Danger, the dim family is InkDim (a stroke,
        /// not text, so it does not take MenuDim), Ink otherwise.
        /// </summary>
        internal static HairlineUpgradesInk GlyphInk(PlayerMenuTone tone)
        {
            if (tone == PlayerMenuTone.Danger)
                return HairlineUpgradesInk.Danger;
            return tone == PlayerMenuTone.Dim ? HairlineUpgradesInk.InkDim : HairlineUpgradesInk.Ink;
        }

        /// <summary>An inked color's alpha: the stock alpha (the consumer's fades and dims) times the ink's.</summary>
        internal static float InkAlpha(float stockAlpha, float inkAlpha) => stockAlpha * inkAlpha;

        // ---------------------------------------------------------------- text style

        /// <summary>Every role but sentences is set in upper case.</summary>
        internal static bool IsUpperCase(PlayerMenuText role) => role != PlayerMenuText.Paragraph;

        /// <summary>The letter spacing a role takes, or NaN to keep the consumer's (sentences).</summary>
        internal static float Spacing(PlayerMenuText role)
        {
            switch (role)
            {
                case PlayerMenuText.Paragraph: return float.NaN;
                case PlayerMenuText.Title: return TitleSpacing;
                default: return LabelSpacing;
            }
        }

        /// <summary>Smallest size the overflow guard lets TMP auto-size a label down to; never below.</summary>
        internal const float FitFloorSize = 20f;

        /// <summary>
        /// The shared fit also measures the texts that overflow their rect (the perk tree's labels, names and tabs, the tier plates'
        /// captions, the requirement rows), so none draws past its slot: the consumer authors them with Overflow, which TMP never cuts.
        /// </summary>
        internal const bool FitOverflow = true;

        /// <summary>
        /// Smallest size a perk node's name lines and a small node's corner price may reach. The consumer fits a name line at 11 units a
        /// glyph squeezed by up to 1, so a line holds at most ten glyphs of the tile's width less 10; IBM Plex Mono is 0.6 em wide, so
        /// ten glyphs at this size are 96 units, inside the 102 of the smallest tile.
        /// </summary>
        internal const float TileTextFitFloorSize = 16f;

        /// <summary>The smallest size the overflow guard lets TMP auto-size the text <paramref name="name"/> under <paramref name="parent"/> down to.</summary>
        internal static float FitFloor(string name, string parent) =>
            PlayerMenuParts.IsNodeNameLine(name, parent) || PlayerMenuParts.IsBadgePrice(name, parent) ? TileTextFitFloorSize : FitFloorSize;

        /// <summary>
        /// The letter spacing a role takes under a fit: NaN for sentences (keep the consumer's), 0 for
        /// <see cref="PlayerMenuFit.DropSpacing"/> and <see cref="PlayerMenuFit.AutoSize"/>, else <see cref="Spacing"/>.
        /// </summary>
        internal static float FitSpacing(PlayerMenuText role, PlayerMenuFit fit)
        {
            if (role == PlayerMenuText.Paragraph)
                return float.NaN;
            return fit == PlayerMenuFit.Keep ? Spacing(role) : 0f;
        }

        // ---------------------------------------------------------------- tier plate count

        /// <summary>
        /// The widest have/gate count a locked tier plate shows: ranks owned below the highest gate (the live gates are 2, 7 and 11), five glyphs.
        /// </summary>
        internal const string GateReference = "00/00";

        /// <summary>The consumer's gap between a plate's lock glyph and its count, and the room kept between the pair and each plate edge, units.</summary>
        internal const float GateGapUnits = 5f, GateInsetUnits = 2f;

        /// <summary>
        /// The size a plate's have/gate count takes: <paramref name="stockSize"/>, or smaller so that <see cref="GateReference"/> (measured
        /// <paramref name="referenceWidth"/> wide at <paramref name="stockSize"/> and no letter spacing) plus the lock glyph, the gap and the
        /// inset on both sides fits <paramref name="plateWidth"/>. The consumer centres the pair from the count's measured width, so the size
        /// holds for every string and never moves with it.
        /// </summary>
        internal static float GateSize(float stockSize, float referenceWidth, float plateWidth, float lockWidth)
        {
            float room = plateWidth - 2f * GateInsetUnits - lockWidth - GateGapUnits;
            return room > 0f && referenceWidth > room ? stockSize * room / referenceWidth : stockSize;
        }

        // ---------------------------------------------------------------- perk node marks

        /// <summary>IBM Plex Mono's ascent, em: a Top-aligned text's first baseline sits this far under its rect top.</summary>
        internal const float PlexAscentEm = 1.025f;

        /// <summary>Menu units a perk node's lowest name ink keeps above its rank pips.</summary>
        internal const float NameClearUnits = 3f;

        /// <summary>Menu units a node's corner mark keeps from the icon it was moved off.</summary>
        internal const float MarkClearUnits = 1f;

        /// <summary>
        /// Menu units a perk node's two name lines go up so the lowest ink of line 2 (its baseline, upper case) sits
        /// <see cref="NameClearUnits"/> above the pip row's top <paramref name="pipsTop"/>; <paramref name="line2Top"/> and
        /// <paramref name="pipsTop"/> are measured down from the node's top. 0 when it already clears.
        /// </summary>
        internal static float NameLift(float line2Top, float pipsTop, float fontSize) =>
            Math.Max(0f, line2Top + PlexAscentEm * fontSize + NameClearUnits - pipsTop);

        /// <summary>
        /// How far a corner mark (a rect, any common origin) moves to stop covering an icon: along the axis it overlaps least, away from the
        /// icon's centre, by the overlap plus <see cref="MarkClearUnits"/>; (0, 0) when it does not overlap.
        /// </summary>
        internal static void MarkShift(
            float markLeft, float markBottom, float markRight, float markTop,
            float iconLeft, float iconBottom, float iconRight, float iconTop, out float dx, out float dy)
        {
            dx = 0f;
            dy = 0f;
            float overlapX = Math.Min(markRight, iconRight) - Math.Max(markLeft, iconLeft);
            float overlapY = Math.Min(markTop, iconTop) - Math.Max(markBottom, iconBottom);
            if (overlapX <= 0f || overlapY <= 0f)
                return;

            if (overlapX <= overlapY)
                dx = (markLeft + markRight < iconLeft + iconRight ? -1f : 1f) * (overlapX + MarkClearUnits);
            else
                dy = (markBottom + markTop < iconBottom + iconTop ? -1f : 1f) * (overlapY + MarkClearUnits);
        }

        /// <summary>
        /// The TMP font style a role takes over the consumer's (<paramref name="stock"/>, TMP <c>FontStyles</c>
        /// bits): never bold (the sheet's light weight); upper-case roles drop lower case and small caps and add
        /// upper case. Every other bit is the consumer's.
        /// </summary>
        internal static int ThemedFontStyle(PlayerMenuText role, int stock)
        {
            int style = stock & ~StyleBold;
            if (IsUpperCase(role))
                style = (style & ~(StyleLowerCase | StyleSmallCaps)) | StyleUpperCase;
            return style;
        }

        // ---------------------------------------------------------------- motion

        /// <summary>A bracket arm's length at intro progress <paramref name="t01"/> (0 hidden, 1 the rest pose).</summary>
        internal static float IntroArm(float arm, float t01) => arm * (t01 < 0f ? 0f : t01 > 1f ? 1f : t01);
    }
}
