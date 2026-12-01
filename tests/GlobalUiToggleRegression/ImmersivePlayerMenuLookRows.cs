using System;
using System.Globalization;
using UnityEngine;
using Y4NGZUI.Themes;
using Y4NGZUI.Themes.Immersive;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive player menu's legibility: a perk node's solid backing under its outline and over the tree lines, the outline's
    /// clearance of the pip row, name line 2 and the collection text against what sits under them, and the alpha each backing part
    /// draws at. The authored numbers are Y4NGZUpgrades' (<c>Y4NGZPlayerMenuAuthor.cs</c>, <c>PlayerMenuLayoutMetrics.cs</c>); every
    /// decision is the look's own function.
    /// </summary>
    internal static class ImmersivePlayerMenuLookRows
    {
        private const string Node = "TreeNode_pallbearer";
        private const float Tolerance = 1f / 255f + 1e-4f;

        // The authored node, menu units down from its top: the large node is 110 high; line 1 at 63..83 and line 2 at 81..101 (Foot 20,
        // Top-aligned); the icon at 5..61; the large pip row 7 high, 10 above the bottom; the small node's pips sit 5 above it.
        private const float NodeHeight = 110f, Line1Top = 63f, IconBottom = 61f, FootSize = 20f;
        internal const float Line2Top = 81f, LargePipsTop = NodeHeight - 10f;
        private const float LargePipsBottomGap = 3f, SmallPipsBottomGap = 5f;

        internal static void Run(Action<bool, string> assert)
        {
            NodeBackingDrawsSolidInEveryState(assert);
            OutlineReachesNoFurtherInThanTheNodeEdge(assert);
            NameLine2ClearsThePips(assert);
            CollectionTextClearsItsBar(assert);
            BackingPartsDrawAtTheirLevel(assert);
        }

        private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static string Hex(Color32 c) => $"#{c.r:X2}{c.g:X2}{c.b:X2}";

        // The accent wash at 0.10 over a channel of the plate, rounded (the B8 hover rule's wash level).
        private static byte Mix(byte under, byte over) => (byte)(under * 0.9f + over * 0.1f + 0.5f);

        private static VisorMenuState StateOf(int mask) => new VisorMenuState
        {
            Selected = (mask & 1) != 0,
            Hovered = (mask & 2) != 0,
            Focused = (mask & 4) != 0,
            Complete = (mask & 8) != 0,
            Locked = (mask & 16) != 0,
            CannotAfford = (mask & 32) != 0,
            Disabled = (mask & 64) != 0,
            Danger = (mask & 128) != 0,
            Dim = (mask & 256) != 0,
            PerkNode = true,
        };

        // ------------------------------------------------------------------------------------------------------ IPM-L1

        private static void NodeBackingDrawsSolidInEveryState(Action<bool, string> assert)
        {
            int differing = 0;
            string first = null;
            VisorMenuInk idle = default, washed = default;
            Color32 expectedWash = new Color32(Mix(ImmersiveStyle.Plate.r, ImmersiveStyle.Accent.r), Mix(ImmersiveStyle.Plate.g, ImmersiveStyle.Accent.g),
                Mix(ImmersiveStyle.Plate.b, ImmersiveStyle.Accent.b), 255);
            for (int mask = 0; mask < 1 << 9; mask++)
            {
                VisorMenuState s = StateOf(mask);
                VisorMenuPartLook plate = VisorPlayerMenuLook.Of("Plate", Node, s);
                VisorMenuPartLook frame = VisorPlayerMenuLook.Of("Frame", Node, s);
                VisorMenuPartLook root = VisorPlayerMenuLook.Of(Node, "Tree", s);
                // The wash shows exactly where the hover and focus rule shows blue: the plate under the accent at 0.10, else plain plate.
                bool wash = s.Hovered || s.Focused;
                if (wash)
                    washed = plate.Image;
                else
                    idle = plate.Image;
                float written = VisorPlayerMenuLook.InkAlpha(plate.Image, out bool replaces);
                bool solid = plate.Image.Kind == (wash ? VisorMenuInkKind.PlateWash : VisorMenuInkKind.Plate)
                    && plate.Image.Level == VisorPlayerMenuLook.NodeBackingLevel && replaces && written == VisorPlayerMenuLook.NodeBackingLevel;
                if (!solid || frame.Image.Kind != VisorMenuInkKind.Hidden || root.Image.Kind != VisorMenuInkKind.Hidden)
                {
                    differing++;
                    first = first ?? $"state {mask}: plate {plate.Image}, frame {frame.Image}, node {root.Image}";
                }
            }

            Color32 washColour = VisorPlayerMenuLook.WashedPlate;
            bool washColourOk = washColour.r == expectedWash.r && washColour.g == expectedWash.g && washColour.b == expectedWash.b && washColour.a == 255;
            Console.WriteLine($"IPM-L1: hovered or focused node backing {washed} in rgb {Hex(washColour)}, idle {idle} in plate rgb {Hex(ImmersiveStyle.Plate)}, the node's own graphic hidden");
            assert(washColourOk && VisorPlayerMenuLook.WashLevel == 0.10f,
                $"IPM-L1: the wash colour must be the plate under the accent at 0.10 (got {Hex(washColour)}, expected {Hex(expectedWash)}).");

            // The four cases a player sees: at rest, hovered, keyboard-focused (focus alone, no hover) and a dimmed node (the menu's
            // CannotAfford state, whose Button tint carries its 0.55 dim). Each pins the drawn colour and the drawn alpha on its own: the
            // vertex ink (a plate replaces the stock alpha 0.94) times the renderer tint the Button writes, which is the neutral tint
            // while the backing is themed, so the state never reaches it.
            Color32 tint = VisorPlayerMenuLook.NeutralTint;
            foreach ((string what, VisorMenuState s, Color32 colour) in new[]
            {
                ("rest", new VisorMenuState { PerkNode = true }, ImmersiveStyle.Plate),
                ("hover", new VisorMenuState { PerkNode = true, Hovered = true }, expectedWash),
                ("keyboard focus", new VisorMenuState { PerkNode = true, Focused = true }, expectedWash),
                ("dimmed (cannot afford)", new VisorMenuState { PerkNode = true, CannotAfford = true }, ImmersiveStyle.Plate),
            })
            {
                VisorMenuInk ink = VisorPlayerMenuLook.Of("Plate", Node, s).Image;
                Color32 inkRgb = ink.Kind == VisorMenuInkKind.PlateWash ? VisorPlayerMenuLook.WashedPlate : ImmersiveStyle.Plate;
                Color32 drawn = new Color32((byte)(inkRgb.r * tint.r / 255), (byte)(inkRgb.g * tint.g / 255), (byte)(inkRgb.b * tint.b / 255), 255);
                float alpha = Drawn(ink, 0.94f, tint.a / 255f);
                int alphaByte = (int)(alpha * 255f + 0.5f);
                Console.WriteLine($"IPM-L1: node backing at {what}: {ink} x tint {Hex(tint)}/{tint.a} drawn rgb {Hex(drawn)}, alpha {F(alpha)} (byte {alphaByte})");
                assert(drawn.r == colour.r && drawn.g == colour.g && drawn.b == colour.b,
                    $"IPM-L1: the node backing's drawn colour at {what} must be {Hex(colour)} (got {Hex(drawn)}, ink {ink}, tint {Hex(tint)}).");
                assert(alphaByte == 255,
                    $"IPM-L1: the node backing's drawn alpha at {what} must be 1.0 (byte 255) whatever the stock alpha and the Button's tint (got {F(alpha)}, byte {alphaByte}).");
            }

            // The tree lines are drawn under the nodes: TreeArea's children in the prefab are TabStrip, TreeGlass, RowPlates, LinesDim,
            // LinesLit, Nodes, FocusTag (Y4NGZPlayerMenuAuthor.cs:280-304), a fact of the consumer's prefab that no code here can read.
            VisorMenuPartLook line = VisorPlayerMenuLook.Of("Line_", "LinesLit", default);
            bool plateColour = ImmersiveStyle.Plate.r == 0x06 && ImmersiveStyle.Plate.g == 0x11 && ImmersiveStyle.Plate.b == 0x19;
            Console.WriteLine($"IPM-L1: node plate on 512 states, tree line ink {line.Image}");
            assert(differing == 0 && plateColour,
                $"IPM-L1: a perk node's Plate must be the plate colour at {VisorPlayerMenuLook.NodeBackingLevel} replacing the stock alpha in every state, and its Frame hidden ({differing} differ; {first}).");
            assert(line.Image.Kind == VisorMenuInkKind.Frame, $"IPM-L1: a tree line must stay frame ink (got {line.Image}).");

            bool outside = VisorPlayerMenuLook.Of(Node, "Tree", default).OutlineOutside
                && VisorPlayerMenuLook.Of("SkillNode_armor", "Tree", default).OutlineOutside
                && !VisorPlayerMenuLook.Of("CosCard_hat", "Grid", default).OutlineOutside
                && !VisorPlayerMenuLook.Of("TreeTab_enforcer", "Tabs", default).OutlineOutside;
            assert(outside, "IPM-L1: only a perk node's outline sits outside its rect.");
        }

        // ------------------------------------------------------------------------------------------------------ IPM-L2

        private static void OutlineReachesNoFurtherInThanTheNodeEdge(Action<bool, string> assert)
        {
            var failures = new System.Collections.Generic.List<string>();
            float gapLarge = 0f, gapSmall = 0f;
            foreach (float pxPerUnit in new[] { 0.45f, VisorPlayerMenuPlace.PxPerUnit, 1.5f })
            {
                float unitsPerPx = 1f / pxPerUnit;
                float outset = VisorPlayerMenuLook.OutlineOutset(unitsPerPx);
                // The stroke's own reach inward, from the frame's edge rule rather than the look's function.
                VisorFrameEdge.Band(VisorFrameEdge.HalfWidth(VisorPlayerMenuLook.StrokePx), out _, out float outerPx);
                float innerEdge = outset - outerPx * unitsPerPx;
                gapLarge = LargePipsBottomGap + innerEdge;
                gapSmall = SmallPipsBottomGap + innerEdge;
                if (innerEdge < -1e-3f || gapLarge < LargePipsBottomGap - 1e-3f)
                    failures.Add($"{F(pxPerUnit)} px per unit: inner reach {F(innerEdge)} units past the rect edge");
            }

            Console.WriteLine($"IPM-L2: outline inner reach on the node edge (stroke + dark edge {F(VisorPlayerMenuLook.OutlineInnerReachPx())} frame px, halo outward only); gap to the pips {F(gapLarge)} units (large node), {F(gapSmall)} (small node)");
            assert(failures.Count == 0 && VisorPlayerMenuLook.OutlineInnerReachPx() > 0f,
                "IPM-L2: a node outline's stroke and dark edge must end on or outside the node rect at every scale: " + string.Join("; ", failures));
        }

        // ------------------------------------------------------------------------------------------------------ IPM-L3

        private static void NameLine2ClearsThePips(Action<bool, string> assert)
        {
            var failures = new System.Collections.Generic.List<string>();
            float before20 = LargePipsTop - VisorPlayerMenuLook.NameBaseline(Line2Top, FootSize);
            float lift = VisorPlayerMenuLook.NameLift(Line2Top, LargePipsTop, FootSize);
            float gap20 = LargePipsTop - (VisorPlayerMenuLook.NameBaseline(Line2Top, FootSize) - lift);
            float gap18 = LargePipsTop - (VisorPlayerMenuLook.NameBaseline(Line2Top, VisorPlayerMenuLook.NodeNameFitFloorSize) - lift);
            float capTop1 = VisorPlayerMenuLook.NameBaseline(Line1Top, FootSize) - VisorPlayerMenuLook.PlexCapEm * FootSize - lift;
            float iconGap = capTop1 - IconBottom;
            if (gap20 < VisorPlayerMenuLook.NameClearUnits - 1e-3f || gap18 < VisorPlayerMenuLook.NameClearUnits - 1e-3f)
                failures.Add($"line 2 to the pips {F(gap20)} at 20, {F(gap18)} at 18");
            if (iconGap < VisorPlayerMenuLook.NameClearUnits - 1e-3f)
                failures.Add($"line 1's cap top {F(iconGap)} under the icon");
            if (VisorPlayerMenuLook.NameLift(Line2Top - 10f, LargePipsTop, FootSize) != 0f)
                failures.Add("a name that already clears must not lift");

            // The lift goes through the ledger: written on top of the stock, the stock handed back, a consumer move adopted.
            var ledger = new HudStockRestoreLedger();
            float position = 100f;
            object target = new object();
            ledger.Apply(target, "anchoredPosition", () => position, value => position = value, stock => stock + lift, () => true);
            bool lifted = Math.Abs(position - (100f + lift)) < 1e-4f;
            ledger.RestoreAll();
            bool restored = position == 100f && ledger.Failures == 0;
            if (!lifted || !restored)
                failures.Add($"ledger: lifted={lifted} ({position}), restored={restored}");

            Console.WriteLine($"IPM-L3: name line 2 lowest ink to the pip top {F(before20)} units before (size 20), {F(gap20)} after a {F(lift)} lift (size 20), {F(gap18)} at size 18; line 1's cap top {F(iconGap)} under the icon");
            assert(failures.Count == 0, "IPM-L3: name line 2's lowest ink must clear the pips by " + VisorPlayerMenuLook.NameClearUnits + " units: " + string.Join("; ", failures));
        }

        // ------------------------------------------------------------------------------------------------------ IPM-L4

        // The collection row: 36 high, the bar its bottom 3, the text boxes from the bar's top edge up (CollectionRowH, CollectionBarH,
        // CollectionTextBottom), the text Midline (TMP's geometry alignment: its ink centred in the box) at 24, upper case.
        private static void CollectionTextClearsItsBar(Action<bool, string> assert)
        {
            const float rowHeight = 36f, barHeight = 3f;
            var failures = new System.Collections.Generic.List<string>();
            float gap24 = 0f;
            foreach (float size in new[] { 24f, VisorPlayerMenuLook.FitFloorSize })
            {
                float centre = (barHeight + rowHeight) * 0.5f;
                float baseline = centre - VisorPlayerMenuLook.PlexCapEm * size * 0.5f;
                float gap = baseline - barHeight;
                if (size == 24f)
                    gap24 = gap;
                if (gap < VisorPlayerMenuLook.NameClearUnits)
                    failures.Add($"size {F(size)}: lowest ink {F(gap)} units over the bar");
            }

            Console.WriteLine($"IPM-L4: collection text lowest ink {F(gap24)} units over the bar's top edge at size 24 (INFERENCE: TMP Midline centres the ink; not measured in game)");
            assert(failures.Count == 0, "IPM-L4: the collection text's lowest ink must clear its bar by " + VisorPlayerMenuLook.NameClearUnits + " units: " + string.Join("; ", failures));
        }

        // ------------------------------------------------------------------------------------------------------ IPM-L5

        // What a graphic draws at: its vertex alpha (the ink's replacing the stock alpha, or multiplying it) times its renderer tint.
        private static float Drawn(in VisorMenuInk ink, float stockAlpha, float tintAlpha = 1f)
        {
            float written = VisorPlayerMenuLook.InkAlpha(ink, out bool replaces);
            float quantised = (float)Math.Round(written * 255f) / 255f;
            return (replaces ? quantised : stockAlpha * quantised) * tintAlpha;
        }

        private static void BackingPartsDrawAtTheirLevel(Action<bool, string> assert)
        {
            // The consumer's stock vertex alpha (Y4NGZPlayerMenuAuthor.cs:96-97, 499, 905, 938), the renderer tint's alpha and what the
            // part drew at before: the level times the stock alpha, the overlay cleared. A perk node's Plate is the one graphic whose
            // Button tints it through the renderer; the theme makes that tint neutral.
            float nodeTint = VisorPlayerMenuLook.NeutralTint.a / 255f;
            (string Name, string Parent, float Stock, float Tint, float Target, float Old)[] parts =
            {
                (PlayerMenuParts.Panel, PlayerMenuParts.MenuRoot, 0.86f, 1f, 0.90f, 0.55f * 0.86f),
                (PlayerMenuParts.Overlay, PlayerMenuParts.MenuRoot, 0.60f, 1f, 0.70f, 0f),
                ("Card", "Popup(Clone)", 0.97f, 1f, 0.97f, 0.97f * 0.97f),
                ("Tooltip(Clone)", "PopupLayer", 0.97f, 1f, 0.97f, 0.97f * 0.97f),
                ("Plate", Node, 0.94f, nodeTint, 1f, 0f),
            };

            var failures = new System.Collections.Generic.List<string>();
            var report = new System.Text.StringBuilder();
            foreach ((string name, string parent, float stock, float tint, float target, float old) in parts)
            {
                VisorMenuInk ink = VisorPlayerMenuLook.Of(name, parent, default).Image;
                float drawn = Drawn(ink, stock, tint);
                report.Append($"{name} {F(old)}->{F(drawn)} (stock {F(stock)}, tint {F(tint)}); ");
                if (ink.Kind != VisorMenuInkKind.Plate || Math.Abs(drawn - target) > Tolerance)
                    failures.Add($"{name}: ink {ink} draws {F(drawn)}, wanted {F(target)}");
            }

            // Every other ink multiplies the stock alpha as before and none replaces it; hidden and clear write 0.
            foreach (VisorMenuInkKind kind in new[] { VisorMenuInkKind.Frame, VisorMenuInkKind.Accent, VisorMenuInkKind.Warning })
            {
                float written = VisorPlayerMenuLook.InkAlpha(new VisorMenuInk(kind, 0.6f), out bool replaces);
                if (replaces || Math.Abs(written - ImmersiveStyle.InkAlphaMax * 0.6f) > 1e-6f)
                    failures.Add($"{kind}: writes {F(written)}, replaces {replaces}");
            }

            foreach (VisorMenuInkKind kind in new[] { VisorMenuInkKind.Hidden, VisorMenuInkKind.Clear, VisorMenuInkKind.Stock })
            {
                if (VisorPlayerMenuLook.InkAlpha(new VisorMenuInk(kind, 1f), out bool replaces) != 0f || replaces)
                    failures.Add($"{kind}: must write 0 and not replace");
            }

            // The detach sweep destroys every ink, and a part then draws the stock alpha it started with (the stock column above); the
            // lifted name lines' restore is IPM-L3's ledger step.
            Console.WriteLine("IPM-L5: as drawn, old->new: " + report);
            assert(failures.Count == 0, "IPM-L5: the panel must draw at 0.90, the overlay at 0.70, the popup card and tooltip at 0.97 and the perk node backing at 1.0 whatever their stock alpha: " + string.Join("; ", failures));
        }
    }
}
