using System;
using System.Linq;
using System.Text;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 H4: Hairline's look for Contracted's contract card and escalation belt (sheets
    /// <c>30_hairline_rest</c>, <c>31_hairline_events</c>, <c>33_hairline_motion</c>): the stock
    /// child names the attachments look up, the tint and color-tag mapping, the card's timings and the
    /// belt's dock geometry. The colors themselves come in as <see cref="HairlineContractInks"/>. The card
    /// prefab draws the belt's chrome (<c>BeltDock/Glyph</c>, <c>BeltDock/Rule</c>), so the belt builds none of
    /// its own.
    ///
    /// <para>Engine-free on purpose (<see cref="Color"/>, <see cref="Color32"/> and Core's <see cref="UiPalette"/>
    /// only): <c>GlobalUiToggleRegression</c> links this file and runs the H4 rows against it.</para>
    /// </summary>
    internal static class HairlineContractLook
    {
        // ---------------------------------------------------------------- Contracted's names
        // Fixed literals of the #1523 H4 contract; Y4NGZUI never references Contracted's types.

        internal const string CardRoot = "ContractCard";
        internal const string ContractHudRoot = "Y4NGZ_ContractHud";
        internal const string BorderFrame = "BorderFrame";
        internal const string TitleText = "TitleText";
        internal const string ObjectiveText = "ObjectiveText";
        internal const string ObjectiveCheckboxes = "ObjectiveCheckboxes";
        internal const string ContractIcon = "ContractIcon";
        internal const string AlertBelt = "AlertBelt";
        internal const string BatteryFailureRow = "BatteryFailureRow";
        internal const string BatteryFailureObjective = "BatteryFailureObjective";
        internal const string BatteryFailureMarker = "BatteryFailureMarker";
        internal const string ObjectiveDivider = "ObjectiveDivider";
        internal const string SideObjectiveSection = "SideObjectiveSection";
        internal const string SideObjectiveText = "SideObjectiveText";
        internal const string SideObjectiveCheckbox = "SideObjectiveCheckbox";
        internal const string SideObjectiveDivider = "SideObjectiveDivider";
        // #1614: Contracted's crashed-ship OPTIONAL section.
        internal const string CrashedShipSection = "CrashedShipSection";
        internal const string CrashedShipText = "CrashedShipText";
        internal const string CrashedShipCheckbox = "CrashedShipCheckbox";
        internal const string CrashedShipDivider = "CrashedShipDivider";
        internal const string BeltBacking = "BeltBacking";
        internal const string BeltLeft = "BeltLeft";
        internal const string BeltTop = "BeltTop";
        internal const string BeltRight = "BeltRight";
        internal const string BeltBottom = "BeltBottom";
        internal const string TickerViewport = "TickerViewport";
        internal const string BeltLabel = "BeltLabel";
        internal const string WarningMarker = "WarningMarker";

        // Paths under the card root, then under the belt root, as Transform.Find takes them.
        internal const string ObjectiveCheckboxesPath = ObjectiveText + "/" + ObjectiveCheckboxes;
        internal const string BatteryFailureObjectivePath = BatteryFailureRow + "/" + BatteryFailureObjective;
        internal const string BatteryFailureMarkerPath = BatteryFailureObjectivePath + "/" + BatteryFailureMarker;
        internal const string ObjectiveDividerPath = BatteryFailureRow + "/" + ObjectiveDivider;
        internal const string SideObjectiveTextPath = SideObjectiveSection + "/" + SideObjectiveText;
        internal const string SideObjectiveCheckboxPath = SideObjectiveTextPath + "/" + SideObjectiveCheckbox;
        internal const string SideObjectiveDividerPath = SideObjectiveSection + "/" + SideObjectiveDivider;
        internal const string CrashedShipTextPath = CrashedShipSection + "/" + CrashedShipText;
        internal const string CrashedShipDividerPath = CrashedShipSection + "/" + CrashedShipDivider;
        internal const string BeltLabelPath = TickerViewport + "/" + BeltLabel;

        /// <summary>Every stock name above, for the chrome-name rows.</summary>
        internal static readonly string[] StockNames =
        {
            CardRoot, ContractHudRoot, BorderFrame, TitleText, ObjectiveText, ObjectiveCheckboxes, ContractIcon, AlertBelt,
            BatteryFailureRow, BatteryFailureObjective, BatteryFailureMarker, ObjectiveDivider,
            SideObjectiveSection, SideObjectiveText, SideObjectiveCheckbox, SideObjectiveDivider,
            CrashedShipSection, CrashedShipText, CrashedShipCheckbox, CrashedShipDivider,
            BeltBacking, BeltLeft, BeltTop, BeltRight, BeltBottom, TickerViewport, BeltLabel, WarningMarker,
        };

        /// <summary>The CanvasGroup of Contracted's <see cref="ContractHudRoot"/> above <paramref name="card"/>; null when there is none.</summary>
        internal static CanvasGroup ContractHudGroup(Transform card)
        {
            for (Transform ancestor = card != null ? card.parent : null; ancestor != null; ancestor = ancestor.parent)
            {
                if (ancestor.name == ContractHudRoot)
                    return ancestor.GetComponent<CanvasGroup>();
            }
            return null;
        }

        /// <summary>
        /// #1523 S10: the card children the ContractCard prefab replaces, hidden through Core's
        /// <c>HudContractCardPrefabRenderer</c> (each node's CanvasGroup, one added where there is none).
        /// <c>ObjectiveCheckboxes</c> hides with <c>ObjectiveText</c>. Each in-card section is claimed by its text
        /// (the checkbox art under it) and its divider, never by its row: the row's CanvasGroup is Contracted's own,
        /// faded every frame, so a claim there is undone on the next frame. The sections are built after the card
        /// binds and are claimed by the next refresh. <c>AlertBelt</c> stays: Hairline docks it.
        /// </summary>
        internal static readonly string[] StockVisualPaths =
        {
            TitleText, ObjectiveText, ContractIcon, BorderFrame,
            BatteryFailureObjectivePath, ObjectiveDividerPath,
            SideObjectiveTextPath, SideObjectiveDividerPath,
            CrashedShipTextPath, CrashedShipDividerPath,
        };

        /// <summary>
        /// <see cref="StockVisualPaths"/> and the stock belt's leaves under the card root (its backing, its four rules, its
        /// warning marker and its label), for a card that prints the belt's text itself. Never <c>AlertBelt</c> or its
        /// <c>TickerViewport</c>: Contracted writes both groups every frame, so a claim there is undone on the next frame.
        /// </summary>
        internal static readonly string[] StockVisualAndBeltPaths = StockVisualPaths.Concat(new[]
        {
            AlertBelt + "/" + BeltBacking, AlertBelt + "/" + BeltLeft, AlertBelt + "/" + BeltTop, AlertBelt + "/" + BeltRight,
            AlertBelt + "/" + BeltBottom, AlertBelt + "/" + WarningMarker, AlertBelt + "/" + BeltLabelPath,
        }).ToArray();

        // ---------------------------------------------------------------- colors

        /// <summary>A rule's alpha as a fraction of the text ink's (<see cref="HairlineContractInks.Rule"/>).</summary>
        internal const float RuleAlpha = 0.85f;

        private const float TintMatch = 1f / 255f;

        // TintMatch in Color32 steps.
        private const int TintMatch32 = 1;

        // A hex color tag's opening, in the two spellings TMP reads (it hashes the tag name case-sensitively).
        private const string ColorTagOpen = "<color=#";
        private const string ColorTagOpenUpper = "<COLOR=#";

        private const string HexDigits = "0123456789ABCDEF";

        /// <summary>
        /// A stock tint in Hairline. Contracted's tints come from the color preset, so the stock is
        /// classed against <paramref name="palette"/>: its Warning becomes <paramref name="inks"/>' Warning,
        /// its Danger their Danger, its Dim their Dim, anything else (accent, white) their Text. The ink's
        /// alpha multiplies the stock's, so the opaque inks keep the stock alpha and Dim dims it.
        /// </summary>
        internal static Color MapTint(Color stock, UiPalette palette, HairlineContractInks inks)
        {
            Color target = SameRgb(stock, palette.Warning) ? inks.Warning
                : SameRgb(stock, palette.Danger) ? inks.Danger
                : SameRgb(stock, palette.Dim) ? inks.Dim
                : inks.Text;
            target.a = stock.a * target.a;
            return target;
        }

        /// <summary>
        /// Contracted's rich text with its color tags in Hairline, for a text whose <c>&lt;color&gt;</c>
        /// tags beat its <c>Graphic.color</c> (the objective rows). Each <c>&lt;color=#RRGGBB&gt;</c> and
        /// <c>&lt;color=#RRGGBBAA&gt;</c> tag (hex in either case) is classed as <see cref="MapTint"/>
        /// classes a stock tint, on the palette quantized to <see cref="Color32"/>, and rewritten as
        /// <c>#RRGGBBAA</c> with the tag's alpha (FF when it has none) times the ink's. Every other tag
        /// (named colors, <c>&lt;/color&gt;</c>, the <c>&lt;alpha=#00&gt;</c> checkbox markers) and the
        /// text stay as they are. Returns <paramref name="text"/> itself when no tag changes, so that case
        /// allocates nothing; <paramref name="scratch"/> is cleared and reused.
        /// </summary>
        internal static string RewriteColorTags(string text, UiPalette palette, HairlineContractInks inks, StringBuilder scratch)
        {
            if (text == null)
                return null;

            int copied = 0;
            int open = text.IndexOf('<');
            while (open >= 0)
            {
                int hex = open + ColorTagOpen.Length;
                int digits = IsColorTagOpen(text, open) ? CountHexDigits(text, hex) : 0;
                int close = hex + digits;
                if ((digits == 6 || digits == 8) && close < text.Length && text[close] == '>')
                {
                    var tag = new Color32(ReadHexByte(text, hex), ReadHexByte(text, hex + 2), ReadHexByte(text, hex + 4),
                        digits == 8 ? ReadHexByte(text, hex + 6) : byte.MaxValue);
                    Color32 ink = MapTint32(tag, palette, inks);
                    if (ink.r != tag.r || ink.g != tag.g || ink.b != tag.b || ink.a != tag.a)
                    {
                        if (copied == 0)
                            scratch.Clear();
                        scratch.Append(text, copied, hex - copied);
                        AppendHexByte(scratch, ink.r);
                        AppendHexByte(scratch, ink.g);
                        AppendHexByte(scratch, ink.b);
                        AppendHexByte(scratch, ink.a);
                        copied = close;
                    }

                    open = text.IndexOf('<', close);
                }
                else
                {
                    open = text.IndexOf('<', open + 1);
                }
            }

            if (copied == 0)
                return text;
            scratch.Append(text, copied, text.Length - copied);
            return scratch.ToString();
        }

        // One tag color classed as MapTint classes a stock tint, on the palette quantized to Color32; the
        // ink's alpha multiplies the tag's.
        private static Color32 MapTint32(Color32 tag, UiPalette palette, HairlineContractInks inks)
        {
            Color target = SameRgb32(tag, ToColor32(palette.Warning)) ? inks.Warning
                : SameRgb32(tag, ToColor32(palette.Danger)) ? inks.Danger
                : SameRgb32(tag, ToColor32(palette.Dim)) ? inks.Dim
                : inks.Text;
            target.a = tag.a / 255f * target.a;
            return ToColor32(target);
        }

        // As Unity's Color32 conversion makes it: each channel clamped to 0..1, times 255, rounded.
        private static Color32 ToColor32(Color color) =>
            new Color32(ToByte(color.r), ToByte(color.g), ToByte(color.b), ToByte(color.a));

        /// <summary>
        /// The new stock after a consumer wrote over a themed tint. TMP's <c>alpha</c> rewrites only the
        /// alpha of the themed color, so an unchanged themed RGB keeps the stock RGB and takes the new alpha.
        /// </summary>
        internal static Color AdoptTint(Color stock, Color current, Color written)
        {
            if (current.r == written.r && current.g == written.g && current.b == written.b)
                return UiPalette.WithAlpha(stock, current.a);
            return current;
        }

        private static bool SameRgb(Color a, Color b) =>
            MathF.Abs(a.r - b.r) <= TintMatch && MathF.Abs(a.g - b.g) <= TintMatch && MathF.Abs(a.b - b.b) <= TintMatch;

        private static bool SameRgb32(Color32 a, Color32 b) =>
            Math.Abs(a.r - b.r) <= TintMatch32 && Math.Abs(a.g - b.g) <= TintMatch32 && Math.Abs(a.b - b.b) <= TintMatch32;

        private static byte ToByte(float value) => (byte)MathF.Round(Clamp01(value) * 255f);

        private static bool IsColorTagOpen(string text, int open) =>
            string.CompareOrdinal(text, open, ColorTagOpen, 0, ColorTagOpen.Length) == 0
            || string.CompareOrdinal(text, open, ColorTagOpenUpper, 0, ColorTagOpenUpper.Length) == 0;

        // Hex digits from start, counting at most one past the eight a color tag can hold.
        private static int CountHexDigits(string text, int start)
        {
            int end = start;
            while (end < text.Length && end - start <= 8 && HexValue(text[end]) >= 0)
                end++;
            return end - start;
        }

        private static byte ReadHexByte(string text, int start) =>
            (byte)(HexValue(text[start]) << 4 | HexValue(text[start + 1]));

        private static int HexValue(char c) =>
            c >= '0' && c <= '9' ? c - '0'
            : c >= 'a' && c <= 'f' ? c - 'a' + 10
            : c >= 'A' && c <= 'F' ? c - 'A' + 10
            : -1;

        private static void AppendHexByte(StringBuilder builder, byte value) =>
            builder.Append(HexDigits[value >> 4]).Append(HexDigits[value & 0xF]);

        // ---------------------------------------------------------------- timings
        // Mirrors Contracted's arrival (ContractHudArrival.cs:11-13 WipeSeconds, HoldSeconds,
        // FlightSeconds). Contracted's timing never changes for a theme.

        internal const float WipeSeconds = 0.30f;
        internal const float HoldSeconds = 0.65f;
        internal const float FlightSeconds = 1.2f;
        internal const float IntroTotalSeconds = WipeSeconds + HoldSeconds + FlightSeconds;

        // ---------------------------------------------------------------- belt dock (card units)

        /// <summary>
        /// #1523 wave 1: along one axis, the anchors that lay a belt with Contracted's live offsets
        /// (<paramref name="offsetMin"/>, <paramref name="offsetMax"/>) exactly over a <c>BeltDock</c>
        /// <paramref name="dockSize"/> long, so the belt fills the dock whatever offsets Contracted lays it out
        /// with. False, both anchors 0, for a dock with no size on that axis.
        /// </summary>
        internal static bool DockFillAnchors(float offsetMin, float offsetMax, float dockSize,
            out float anchorMin, out float anchorMax)
        {
            if (!(dockSize > 0f))
            {
                anchorMin = 0f;
                anchorMax = 0f;
                return false;
            }
            anchorMin = -offsetMin / dockSize;
            anchorMax = 1f - offsetMax / dockSize;
            return true;
        }

        /// <summary>The prefab's warning glyph under <c>BeltDock</c>.</summary>
        internal const string BeltGlyph = "Glyph";

        internal const string OffsetMinKey = "offsetMin";

        /// <summary>The gap between the prefab's warning glyph and the belt label, in 1080p px on the docked card.</summary>
        internal const float BeltLabelGapPx = 8f;

        /// <summary>
        /// #1523 W8-3: the left edge (<c>offsetMin.x</c>) of Contracted's <c>TickerViewport</c> in the dock, in card
        /// units, so the scrolling label starts clear of the prefab's glyph: the glyph's own left inset
        /// (<paramref name="glyphX"/>), its drawn width (<paramref name="glyphWidth"/>) and <see cref="BeltLabelGapPx"/>
        /// after it. No floor at <paramref name="stockX"/> (Contracted's own inset): the label sits where the card's
        /// row text does. <paramref name="stockX"/> itself for a dock with no glyph (no size).
        /// </summary>
        internal static float BeltLabelInset(float glyphX, float glyphWidth, float stockX)
        {
            if (!(glyphWidth > 0f))
                return stockX;
            return glyphX + glyphWidth + BeltLabelGapPx / CardDockedScale;
        }

        /// <summary>
        /// Tracks the viewport's <c>offsetMin</c> in <paramref name="ledger"/> at <see cref="BeltLabelInset"/> of its
        /// stock x, keeping the stock y; <c>RestoreAll</c> hands the stock back. The ledger writes only where the live
        /// value differs. Returns false when the entry threw.
        /// </summary>
        internal static bool TrackBeltLabelInset(HudStockRestoreLedger ledger, object viewport, Func<Vector2> read,
            Action<Vector2> write, Func<bool> alive, float glyphX, float glyphWidth) =>
            ledger.Apply(viewport, OffsetMinKey, read, write,
                stock => new Vector2(BeltLabelInset(glyphX, glyphWidth, stock.x), stock.y), alive);

        // ---------------------------------------------------------------- card scale (card units)

        /// <summary>
        /// Contracted's settled card scale (Core's <c>HudContractCardWidth.DockedScale</c>): docked, one 1080p pixel
        /// is <c>1 / CardDockedScale</c> card units, whatever scale the card was attached at.
        /// </summary>
        internal const float CardDockedScale = 0.75f;

        // ---------------------------------------------------------------- full alpha under Hairline (#1523 S6)

        /// <summary>
        /// The <c>ignoreParentGroups</c> Hairline asks of <c>Y4NGZ_ContractHud</c>'s CanvasGroup. The card
        /// hangs under vanilla's <c>IngamePlayerHUD</c> group (alpha 0.7 at rest), which would otherwise
        /// multiply into every white ink; with the flag set the card's own fade (that group's alpha)
        /// still applies and the vanilla group's does not.
        /// </summary>
        internal const bool IgnoreParentGroups = true;

        internal const string IgnoreParentGroupsKey = "ignoreParentGroups";

        /// <summary>
        /// Tracks the contract HUD group's <c>ignoreParentGroups</c> in <paramref name="ledger"/> at
        /// <see cref="IgnoreParentGroups"/>: the live value is the stock, Contracted's rewrites are adopted by the
        /// next <c>ReapplyAll</c>, and <c>RestoreAll</c> hands the stock back. Returns false when the entry threw.
        /// </summary>
        internal static bool TrackIgnoreParentGroups(HudStockRestoreLedger ledger, object group, Func<bool> read,
            Action<bool> write, Func<bool> alive) =>
            ledger.Apply(group, IgnoreParentGroupsKey, read, write, _ => IgnoreParentGroups, alive);

        /// <summary>
        /// #1523 G2 (amendment 16): Hairline's card ink set. Every tone (text, dim, danger, warning) and the
        /// rule are <paramref name="white"/>, so a stock warning, danger or dim tint draws plain white and
        /// the stock alpha (animation fades included) is the only reduction left.
        /// </summary>
        internal static HairlineContractInks WhiteInks(Color white) =>
            new HairlineContractInks(white, white, white, white, white);

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }

    /// <summary>
    /// #1523 H4: the colors the card and belt draw in and map stock tints into
    /// (<see cref="HairlineContractLook.MapTint"/>). The attachments pass Hairline's fixed tokens, which
    /// never follow the color preset; the regression rows pass their own.
    /// </summary>
    internal readonly struct HairlineContractInks
    {
        internal readonly Color Text;
        internal readonly Color Dim;
        internal readonly Color Danger;
        internal readonly Color Warning;

        /// <summary>Rules and chrome strokes: by default <see cref="Text"/> at <see cref="HairlineContractLook.RuleAlpha"/> of its alpha, or the explicit rule color.</summary>
        internal readonly Color Rule;

        internal HairlineContractInks(Color text, Color dim, Color danger, Color warning)
            : this(text, dim, danger, warning, UiPalette.WithAlpha(text, text.a * HairlineContractLook.RuleAlpha))
        {
        }

        internal HairlineContractInks(Color text, Color dim, Color danger, Color warning, Color rule)
        {
            Text = text;
            Dim = dim;
            Danger = danger;
            Warning = warning;
            Rule = rule;
        }
    }
}
