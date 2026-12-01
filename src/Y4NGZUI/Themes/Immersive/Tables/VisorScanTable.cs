using System;
using System.Globalization;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The scan under the Immersive frame, frame px at 2560 x 1440 (x right, y down). A marker's own px are frame px about its
    /// centre; its colour is baked into its part. The names' colours are <see cref="ImmersiveStyle"/>'s; a part's level is
    /// the one the authoring sheet draws it at.
    /// </summary>
    internal static class VisorScanTable
    {
        // ----------------------------------------------------------------------------------------------- the markers

        internal const string ScrapPart = "scan-ring";
        internal const string LocationPart = "scan-diamond";

        /// <summary>
        /// An enemy's marker: the warning triangle, which is the notification line's warning mark too
        /// (<c>ImmersiveThemePackage.WarningTriangle</c> reads this name).
        /// </summary>
        internal const string EnemyPart = "warning-triangle";

        internal const float ScrapPartLevel = 0.9f;
        internal const float LocationPartLevel = 0.9f;
        internal const float EnemyPartLevel = 1f;

        /// <summary>
        /// How far under the node point the enemy part's origin sits: the middle of the triangle's centre line is this far
        /// above the part's origin (near its base), so the triangle is centred on the node point.
        /// </summary>
        internal const float EnemyMarkerDrop = 8.125f;

        // ----------------------------------------------------------------------------------------------- the labels

        internal const float NameCap = 13f;
        internal const float NameSpacing = 1.5f;
        internal const float NameLevelOverValue = 0.92f; // a scrap name over its value line
        internal const float NameLevelAlone = 1f; // a name alone, or over a sub line
        internal const float ValueCap = 16f;
        internal const float ValueLevel = 1f;

        /// <summary>An enemy's or a general node's sub line: the name's cap and spacing at this level, in the frame's ink.</summary>
        internal const float SubLevel = 0.92f;

        // Baselines about the marker's centre: a name over a second line, the second line (a value or a sub text), and a
        // name alone.
        internal const float NameBaselineTwoLines = -3f;
        internal const float ValueBaseline = 17f;
        internal const float NameBaselineAlone = 5f;

        internal const float SideOffset = 20f; // the text starts this far right of the marker, or ends this far left of it
        internal const float BoxGrow = 4f; // the label box is the text box grown this much on each side
        internal const float StepPx = 4f; // a step moves a label this far up
        internal const int MaxStep = 63; // a side's steps 0 to 63 fit one 64-bit mask

        // The leader of a stepped label: from beside the marker to the label's near end.
        internal const float LeaderFromX = 13f;
        internal const float LeaderFromY = -6f;
        internal const float LeaderEndGap = 5f;
        internal const float LeaderWidth = 1.6f;
        internal const float LeaderLevel = 0.5f;

        /// <summary>A label's text and leader keep this many px from every ink box and from the picture's usable edge.</summary>
        internal const float InkClear = 8f;

        /// <summary>A label that takes a new place needs this many px more than <see cref="InkClear"/>, so glass sway does not move it back and forth.</summary>
        internal const float InkSway = 4f;

        /// <summary>A label's place must stay bad this long before the label moves away from it.</summary>
        internal const float AwayHold = 0.1f;

        /// <summary>A nearer place must be clear for this long before a label moves back to it, with <see cref="HoldSpare"/> px to spare.</summary>
        internal const float HoldSeconds = 0.35f;

        internal const float HoldSpare = 8f;

        /// <summary>The drawn label slides to its place on its side at this many px a second, in the frame px of the resting glass plane the labels are placed on (Under, 2560 x 1440).</summary>
        internal const float MoveSpeed = 240f;

        /// <summary>A label fades out and in over this long to change side, and to leave or take a place when none is clear.</summary>
        internal const float LabelFade = 0.12f;

        // ----------------------------------------------------------------------------------------------- times and the ring

        internal const float NodeFadeIn = 0.12f;
        internal const float NodeFadeOut = 0.23f;

        /// <summary>The ring's length; equals <c>ScanPrefabRules.SweepSeconds</c>, which VS-S1 pins.</summary>
        internal const float SweepSeconds = 0.6f;

        internal const float SweepFromRadius = 339f; // screen px on a 1440-high screen
        internal const float SweepWidth = 1.6f;
        internal const float SweepLevel = 0.6f; // falls to 0 over the sweep
        internal const float ScreenHalfHeight = 720f;

        // ----------------------------------------------------------------------------------------------- the HUD light

        /// <summary>
        /// The HUD light lights the scan's ink: each drawn node's marker, label and leader take its stencil-writing materials
        /// under the node's own light region. The ring's ink takes the same material but the ring has no region of its own.
        /// False leaves the whole scan, the ring included, in stock materials, unlit.
        /// </summary>
        internal const bool LightOverScan = true;

        /// <summary>A marker's ink reaches this far from the node point each way, frame px (the enemy triangle's halo is the widest).</summary>
        internal const float MarkerReach = 28f;

        /// <summary>A node's light box is its ink's box grown this much, frame px, for the light's glow.</summary>
        internal const float LightPad = 4f;

        /// <summary>A node's light is laid over its box grown this much more and snapped outward to <see cref="LightSnap"/>, and moved only when the box leaves it.</summary>
        internal const float LightSlack = 48f;

        internal const float LightSnap = 32f;

        /// <summary>At most this many nodes' lights move in one frame, the ones whose boxes stick out furthest first.</summary>
        internal const int LightMovesPerFrame = 3;

        // ----------------------------------------------------------------------------------------------- per kind

        internal static string PartName(ScanLabelClass kind) =>
            kind == ScanLabelClass.Scrap ? ScrapPart : kind == ScanLabelClass.Enemy ? EnemyPart : LocationPart;

        internal static float PartLevel(ScanLabelClass kind) =>
            kind == ScanLabelClass.Scrap ? ScrapPartLevel : kind == ScanLabelClass.Enemy ? EnemyPartLevel : LocationPartLevel;

        /// <summary>How far under the node point the part's origin is placed.</summary>
        internal static float PartDrop(ScanLabelClass kind) => kind == ScanLabelClass.Enemy ? EnemyMarkerDrop : 0f;

        /// <summary>The name's ink: the warning colour for an enemy, the frame's for the rest.</summary>
        internal static Color32 NameColour(ScanLabelClass kind) =>
            kind == ScanLabelClass.Enemy ? ImmersiveStyle.Warning : ImmersiveStyle.Frame;

        // ----------------------------------------------------------------------------------------------- label geometry

        /// <summary>The name's level: lower over a scrap value line, full alone or over a sub line.</summary>
        internal static float NameLevel(bool overValue) => overValue ? NameLevelOverValue : NameLevelAlone;

        /// <summary>A scrap label always has its value line; any other has its sub line while the sub text is not blank.</summary>
        internal static bool TwoLines(ScanLabelClass kind, string subtext) =>
            kind == ScanLabelClass.Scrap || !string.IsNullOrWhiteSpace(subtext);

        /// <summary>The name's baseline about the marker, <paramref name="step"/> steps up (a fraction while the label slides).</summary>
        internal static float NameBaseline(bool twoLines, float step) => (twoLines ? NameBaselineTwoLines : NameBaselineAlone) - StepPx * step;

        /// <summary>The second line's baseline (a value or a sub text) about the marker, <paramref name="step"/> steps up.</summary>
        internal static float ValueBaselineAt(float step) => ValueBaseline - StepPx * step;

        /// <summary>The text's near ink x about the marker: its start on the right, its start for a text of <paramref name="width"/> that ends at the offset on the left.</summary>
        internal static float TextStart(int side, float width) => side > 0 ? SideOffset : -SideOffset - width;

        /// <summary>The text box (the name and, with two lines, the second line) about the marker. <paramref name="side"/> is +1 right, -1 left.</summary>
        internal static void TextBox(int side, float width, bool twoLines, float step, out float left, out float top, out float right, out float bottom)
        {
            left = TextStart(side, width);
            right = left + width;
            top = NameBaseline(twoLines, step) - NameCap;
            bottom = twoLines ? ValueBaselineAt(step) : NameBaseline(false, step);
        }

        /// <summary>The label box: the text box grown by <see cref="BoxGrow"/> on each side.</summary>
        internal static void LabelBox(int side, float width, bool twoLines, float step, out float left, out float top, out float right, out float bottom)
        {
            TextBox(side, width, twoLines, step, out left, out top, out right, out bottom);
            left -= BoxGrow;
            top -= BoxGrow;
            right += BoxGrow;
            bottom += BoxGrow;
        }

        /// <summary>A label beside its marker (step 0) has no leader.</summary>
        internal static bool HasLeader(float step) => step > 0f;

        /// <summary>The leader's two ends about the marker, for a stepped label: beside the marker, and the text box's vertical middle <see cref="LeaderEndGap"/> out of the text's near end.</summary>
        internal static void Leader(int side, bool twoLines, float step, out float fromX, out float fromY, out float toX, out float toY)
        {
            TextBox(side, 0f, twoLines, step, out _, out float top, out _, out float bottom);
            fromX = side > 0 ? LeaderFromX : -LeaderFromX;
            fromY = LeaderFromY;
            toX = side > 0 ? SideOffset - LeaderEndGap : LeaderEndGap - SideOffset;
            toY = (top + bottom) / 2f;
        }

        // ----------------------------------------------------------------------------------------------- the ring and the texts

        /// <summary>The ring's end radius: the screen's half diagonal, screen px, for a screen <paramref name="aspect"/> wide to 1440 high.</summary>
        internal static float HalfDiagonal(float aspect) =>
            MathF.Sqrt(ScreenHalfHeight * aspect * ScreenHalfHeight * aspect + ScreenHalfHeight * ScreenHalfHeight);

        /// <summary>The name line: the node's header in capitals.</summary>
        internal static string NameText(string header) =>
            string.IsNullOrEmpty(header) ? string.Empty : header.ToUpperInvariant();

        /// <summary>The sub line of an enemy or a general node: its sub text in capitals, empty while blank.</summary>
        internal static string SubText(string subtext) =>
            string.IsNullOrWhiteSpace(subtext) ? string.Empty : subtext.ToUpperInvariant();

        /// <summary>The value line of a scrap node: <c>$</c> and its value.</summary>
        internal static string ValueText(int scrapValue) => "$" + scrapValue.ToString(CultureInfo.InvariantCulture);

        /// <summary>The total's words: <c>TOTAL · 9 ITEMS</c>, <c>TOTAL · 1 ITEM</c>.</summary>
        internal static string TotalWords(int items) =>
            "TOTAL \u00B7 " + items.ToString(CultureInfo.InvariantCulture) + (items == 1 ? " ITEM" : " ITEMS");
    }
}
