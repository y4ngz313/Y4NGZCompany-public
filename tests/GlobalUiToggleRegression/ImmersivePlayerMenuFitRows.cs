using System;
using System.Collections.Generic;
using Y4NGZUI.Themes;
using Y4NGZUI.Themes.Immersive;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive player menu's text fit: the shared guard's own decisions (<see cref="PlayerMenuFitRule"/>) on the perk
    /// nodes' name lines and the class tabs, with their authored overflow mode and Immersive's spacing and floors
    /// (<see cref="VisorPlayerMenuLook"/>), when the guard measures a text again after the menu rewrites it, and which rules a
    /// clipping and an overflowing text get. Widths follow TMP's preferred-width arithmetic for a monospaced font.
    /// </summary>
    internal static class ImmersivePlayerMenuFitRows
    {
        // IBM Plex Mono: every glyph advances 0.6 em; the line box is 1.3 em (Y4NGZUpgrades
        // runtime-assets/source/player-menu/Editor/PlayerMenuLayoutMetrics.cs LineBoxEm, measured 31 at 24).
        private const float PlexAdvanceEm = 0.6f, PlexLineBoxEm = 1.3f;

        // The game's 3270 terminal font, which the menu gives every label it builds before the theme walks it
        // (Y4NGZUpgrades src/Y4NGZUpgrades/Gui/PlayerMenuBinder.cs ApplyRuntimeFont): 0.54 em a glyph (Gui/SkillTreeTabFit.cs, TECHNICIAN 140 at 26).
        private const float TerminalAdvanceEm = 0.54f;

        // TMP_FontAsset.boldSpacing (hundredths of an em) added after every bold glyph: TMP's default, which
        // asset-pipeline/UiThemesFontAssets.cs keeps when it bakes the theme fonts.
        private const float BoldSpacing = 7f;

        // TMPro.FontStyles.Bold and UpperCase, as the guard's key reads them.
        private const int Bold = 1, UpperCase = 16;

        // The perk tree's labels are Overflow texts (Y4NGZPlayerMenuAuthor.cs TreeText); LevelCost is an Ellipsis one (Text).
        private const bool TreeTextClips = false, LevelCostClips = true;

        // A large node's name line: Foot size 20 (PlayerMenuLayoutMetrics.Foot), 20 tall and inset 5 each side (Author.cs BuildTreeNodeLarge).
        private const float NameLineSize = 20f, NameLineHeight = 20f, NameLineInset = 10f;

        // The class tab bar (Gui/SkillTreeTabFit.cs's constants and Author.cs BuildTreeTab): list 772 wide, padded 8, tabs 6 apart and 48
        // tall, the label inset 8 each side and 2 from the top, 26 when TECHNICIAN at 26 is narrower than the tab less 10, else 24.
        private const float ListWidth = 772f, RowPadding = 8f, TabSpacing = 6f, TabHeight = 48f, TabLabelInset = 8f, TabLabelTop = 2f;
        private const float LargeLabelSize = 26f, SmallLabelSize = 24f, LabelMargin = 10f;
        private const string Technician = "TECHNICIAN";

        // LevelCost's slot: Foot 20, at least 24 tall (Author.cs BuildInspector); the theme's line box at 20.
        private const float LevelCostSize = 20f, LevelCostMinHeight = 24f;

        internal static void Run(Action<bool, string> assert)
        {
            NodeNamesFitAtTheFloor(assert);
            TechnicianFitsItsTab(assert);
            AReflowedBoxFitsAgain(assert);
            ARewriteOfTheSameLabelFitsAgain(assert);
            NameLinesShareOneSize(assert);
            OnlyAClippingTextGetsTheLineBoxRule(assert);
        }

        // TMP_Text.CalculatePreferredValues for one unwrapped line of a monospaced font: every glyph's advance, and the letter
        // spacing (plus the bold spacing) after every glyph but the last, both in hundredths of an em.
        private static float LineWidth(int glyphs, float advanceEm, float size, float spacing, bool bold) =>
            glyphs * advanceEm * size + (glyphs - 1) * (spacing + (bold ? BoldSpacing : 0f)) * size / 100f;

        // Where TMP auto-size (TextMeshProUGUI.GenerateTextMesh) settles one line between the floor and the stock size: the largest
        // size at which it is no wider and its line box no taller than the rect (TMP shrinks for both, whatever the overflow mode),
        // never under the floor. The width scales with the size; TMP lands within its 0.05 search step under this.
        private static float AutoSizeLands(float stock, float floor, float widthAtStock, float available, float height) =>
            Math.Max(floor, Math.Min(Math.Min(stock, height / PlexLineBoxEm), stock * available / widthAtStock));

        private static int StyleOf(bool bold) => UpperCase | (bold ? Bold : 0);

        // ------------------------------------------------------------------------------------------------- IPM-F1

        // Every figure here is in menu units, so it holds at any panel width and any drawn size: the scaler's one factor scales a
        // text and its box alike (VisorPlayerMenuPlace.ScaleFactor; about 0.748 px per unit at 1920x1440 with LCUltrawide).

        // Perk display names of all four trees, upper-cased: the export's src/Y4NGZUpgrades/UpgradeCatalogTable.cs Ordered (lines 279-557):
        // the native perks, then the lgu_* ones of Enforcer, Ghost, Technician and Foreman.
        private static readonly string[] PerkNames =
        {
            "PALLBEARER", "LETHAL HANDS", "TOOL BELT", "NINE LIVES",
            "LIGHT FEET", "SIXTH SENSE", "CHAMELEON", "ESCAPE ARTIST", "LONE WOLF", "SHADOW STEP",
            "FIELD MECHANIC", "SCAVENGER", "FIELD OPERATIONS", "DEATHBOUND", "COURIER DRONE",
            "BUDDY SYSTEM", "PING", "WORKLIGHTS", "SUPERVISOR", "OVERACHIEVER", "INSPIRE",
            "BACK MUSCLES", "STIMPACK", "BEEKEEPER", "PROTEIN POWDER", "DEEPER POCKETS", "EXPLOSION RESISTANCE", "EFFECTIVE BANDAIDS",
            "BULLET RESISTANCE", "HOLLOW POINT", "LONG BARREL", "SLEIGHT OF HAND", "SILVER BULLETS",
            "RUNNING SHOES", "STRONG LEGS", "BIGGER LUNGS", "CARBON KNEEJOINTS", "HIKING BOOTS", "REINFORCED BOOTS", "RUBBER BOOTS",
            "TRACTION BOOTS", "CLIMBING GLOVES", "OXYGEN CANISTERS", "CLAY GLASSES", "FEDORA SUIT",
            "BETTER SCANNER", "QUICK HANDS", "MECHANICAL ARMS", "LITHIUM BATTERIES", "NV HEADSET BATTERIES", "LOCKSMITH", "ALUMINIUM COILS",
            "JET FUEL", "JETPACK THRUSTERS",
            "MEDICAL NANOBOTS", "WALKIE GPS", "SICK BEATS", "TZP BUFFER", "WEED GENETIC MANIPULATION",
        };

        // Gui/SkillTreeLayout.cs LineWidthAt, NameLines, NameSpacing and LargeWidthForName, in the menu's reference pixels.
        private static double LineWidthAt(int length, double spacing) => 11 * length + spacing * (length - 1);

        private static List<string> NameLines(string name, double width)
        {
            var lines = new List<string>();
            foreach (string word in name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                int last = lines.Count - 1;
                if (last >= 0 && LineWidthAt(lines[last].Length + 1 + word.Length, -1) <= width - 10)
                    lines[last] += " " + word;
                else
                    lines.Add(word);
            }

            return lines;
        }

        private static double NameSpacing(string line, double width)
        {
            double natural = LineWidthAt(line.Length, 0);
            return natural <= width - 10 ? 0 : Math.Max(-1, (width - 10 - natural) / Math.Max(1, line.Length - 1));
        }

        private static double LargeWidthForName(string name)
        {
            string[] words = name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            for (double width = 112; ; width += 2)
            {
                int count = 0, length = 0;
                bool fits = true;
                foreach (string word in words)
                {
                    if (count > 0 && LineWidthAt(length + 1 + word.Length, -1) <= width - 10)
                        length += 1 + word.Length;
                    else
                    {
                        count++;
                        length = word.Length;
                    }

                    if (LineWidthAt(length, -1) > width - 10)
                        fits = false;
                }

                if (count <= 2 && fits)
                    return width;
            }
        }

        // Every perk name line, an Overflow text, is measured with the menu's squeeze (the look keeps it), never loses it and fits its
        // line at or above the name floor; one that auto-sizes still does after the menu writes its squeeze again from TMP's size.
        private static void NodeNamesFitAtTheFloor(Action<bool, string> assert)
        {
            float floor = VisorPlayerMenuLook.FitFloor(VisorPlayerMenuLook.NodeNameLine1, "TreeNode_pallbearer");
            assert(floor == 18f && VisorPlayerMenuLook.FitFloor(PlayerMenuParts.Label, PlayerMenuParts.ModeContent) == 20f,
                $"IPM-F1: node name lines fit down to 18 units and every other text to 20 (got {floor}).");

            var failures = new List<string>();
            float tightest = float.MaxValue, tightestLands = 0f;
            string tightestName = string.Empty;
            int lineCount = 0, kept = 0, shrunk = 0, atFloor = 0;
            foreach (string name in PerkNames)
            {
                string parent = VisorPlayerMenuLook.TreeNodePrefix + name;
                double width = LargeWidthForName(name);
                float available = (float)width - NameLineInset;
                List<string> lines = NameLines(name, width);
                for (int i = 0; i < lines.Count; i++)
                {
                    string line = lines[i];
                    string lineName = i == 0 ? VisorPlayerMenuLook.NodeNameLine1 : VisorPlayerMenuLook.NodeNameLine2;
                    PlayerMenuText role = VisorPlayerMenuLook.TextRole(lineName, parent);
                    VisorMenuTextLook look = VisorPlayerMenuLook.Text(role, lineName, parent, default);
                    lineCount++;
                    if (!PlayerMenuFitRule.Measures(role, TreeTextClips, VisorPlayerMenuLook.FitOverflow, out bool lineBox) || lineBox)
                    {
                        failures.Add($"{name}/{line}: not measured for width alone ({role})");
                        continue;
                    }

                    // The menu's squeeze in hundredths of an em of the size it reads (PurchaseMenu.SkillTree.cs, a name line's
                    // characterSpacing from SkillTreeLayout.NameSpacing); the look keeps it.
                    double squeeze = NameSpacing(line, width);
                    float spacing = float.IsNaN(look.Spacing) ? (float)(squeeze * 100 / NameLineSize) : look.Spacing;
                    float needSpaced = LineWidth(line.Length, PlexAdvanceEm, NameLineSize, spacing, false);
                    float needUnspaced = LineWidth(line.Length, PlexAdvanceEm, NameLineSize, 0f, false);
                    PlayerMenuFit fit = PlayerMenuFitRule.Fit(
                        role, TreeTextClips, available, needSpaced, needUnspaced, NameLineSize, look.FitFloor, VisorPlayerMenuLook.FitOverflow);
                    float needs = fit == PlayerMenuFit.Keep ? NameLineSize : NameLineSize * available / needSpaced;
                    float lands = fit == PlayerMenuFit.AutoSize
                        ? AutoSizeLands(NameLineSize, look.FitFloor, needSpaced, available, NameLineHeight)
                        : NameLineSize;
                    if (!float.IsNaN(VisorPlayerMenuLook.SpacingUnderFit(look, fit)) || fit == PlayerMenuFit.DropSpacing || needs < look.FitFloor - 1e-3f)
                        failures.Add($"{name}/{line}: {fit}, needs {needs:0.###} in {available} (width {width})");

                    if (fit == PlayerMenuFit.Keep)
                        kept++;
                    if (fit == PlayerMenuFit.AutoSize)
                    {
                        shrunk++;
                        if (lands == look.FitFloor)
                            atFloor++;

                        // The menu's next bind writes the squeeze from the auto-sized size: the guard measures again and still shrinks.
                        float rewritten = float.IsNaN(look.Spacing) ? (float)(squeeze * 100 / lands) : look.Spacing;
                        var last = new PlayerMenuFitRule.FitKey(line, available, NameLineHeight, true, NameLineSize, spacing, UpperCase);
                        var now = new PlayerMenuFitRule.FitKey(line, available, NameLineHeight, true, NameLineSize, rewritten, UpperCase);
                        PlayerMenuFit again = PlayerMenuFitRule.MustRefit(true, last, now)
                            ? PlayerMenuFitRule.Fit(role, TreeTextClips, available, LineWidth(line.Length, PlexAdvanceEm, NameLineSize, rewritten, false),
                                needUnspaced, NameLineSize, look.FitFloor, VisorPlayerMenuLook.FitOverflow)
                            : fit;
                        if (again != PlayerMenuFit.AutoSize)
                            failures.Add($"{name}/{line}: {again} after the menu's squeeze at {lands:0.##} ({rewritten:0.###})");
                    }

                    if (needs < tightest)
                    {
                        tightest = needs;
                        tightestLands = lands;
                        tightestName = $"{name} (line {line}, box {available})";
                    }
                }
            }

            Console.WriteLine($"IPM-F1: {PerkNames.Length} perk names, {lineCount} name lines: {kept} keep {NameLineSize}, {shrunk} auto-size "
                + $"({atFloor} land at the floor {floor}: the {NameLineHeight}-unit line is shorter than the {PlexLineBoxEm} em line box); "
                + $"tightest {tightestName} needs {tightest:0.###}, lands {tightestLands:0.###}");
            assert(failures.Count == 0 && lineCount == 98 && kept == 65 && shrunk == 33 && atFloor == 33 && Math.Abs(tightest - 18.209f) < 0.002f,
                $"IPM-F1: every node name line must be measured, keep the menu's squeeze and fit its box at {floor} or above; {lineCount} lines, "
                + $"{kept} keep, {shrunk} auto-size, {atFloor} at the floor (pinned 98, 65, 33, 33); tightest {tightestName} needs {tightest:0.####} "
                + "(pinned 18.209): " + string.Join("; ", failures));
        }

        // ------------------------------------------------------------------------------------------------- IPM-F5

        // One name line's own fit, as F1 decides it: the role's rules over the line's box and the menu's squeeze.
        private static PlayerMenuFit NameLineFit(string parent, int index, string line, double width, out float needSpaced, out float floor)
        {
            string lineName = index == 0 ? VisorPlayerMenuLook.NodeNameLine1 : VisorPlayerMenuLook.NodeNameLine2;
            PlayerMenuText role = VisorPlayerMenuLook.TextRole(lineName, parent);
            VisorMenuTextLook look = VisorPlayerMenuLook.Text(role, lineName, parent, default);
            float spacing = float.IsNaN(look.Spacing) ? (float)(NameSpacing(line, width) * 100 / NameLineSize) : look.Spacing;
            needSpaced = LineWidth(line.Length, PlexAdvanceEm, NameLineSize, spacing, false);
            floor = look.FitFloor;
            return PlayerMenuFitRule.Fit(role, TreeTextClips, (float)width - NameLineInset, needSpaced,
                LineWidth(line.Length, PlexAdvanceEm, NameLineSize, 0f, false), NameLineSize, floor, VisorPlayerMenuLook.FitOverflow);
        }

        // Both lines of a two-line perk name apply the stronger of their two fits (PlayerMenuFitRule.PairedFit, the function the guard
        // calls), so they draw at one size; a one-line name has no partner and keeps its own. Line 2 clears the pips at that size.
        private static void NameLinesShareOneSize(Action<bool, string> assert)
        {
            var failures = new List<string>();
            int at20 = 0, at18 = 0, oneLine = 0, pulled = 0;
            float tightestGap = float.MaxValue;
            foreach (string name in PerkNames)
            {
                string parent = VisorPlayerMenuLook.TreeNodePrefix + name;
                double width = LargeWidthForName(name);
                List<string> lines = NameLines(name, width);
                var own = new PlayerMenuFit[lines.Count];
                var need = new float[lines.Count];
                var floors = new float[lines.Count];
                for (int i = 0; i < lines.Count; i++)
                    own[i] = NameLineFit(parent, i, lines[i], width, out need[i], out floors[i]);

                var size = new float[lines.Count];
                for (int i = 0; i < lines.Count; i++)
                {
                    PlayerMenuFit applied = PlayerMenuFitRule.PairedFit(own[i], lines.Count > 1 ? own[1 - i] : PlayerMenuFit.Keep);
                    size[i] = applied == PlayerMenuFit.AutoSize
                        ? AutoSizeLands(NameLineSize, floors[i], need[i], (float)width - NameLineInset, NameLineHeight)
                        : NameLineSize;
                    if (own[i] != PlayerMenuFit.AutoSize && applied == PlayerMenuFit.AutoSize)
                        pulled++;
                }

                if (lines.Count == 1)
                {
                    oneLine++;
                    if (size[0] != (own[0] == PlayerMenuFit.AutoSize ? AutoSizeLands(NameLineSize, floors[0], need[0], (float)width - NameLineInset, NameLineHeight) : NameLineSize))
                        failures.Add($"{name}: a one-line name changed by pairing ({size[0]})");
                    continue;
                }

                if (size[0] != size[1])
                    failures.Add($"{name}: line sizes {size[0]} and {size[1]}");
                if (size[1] < NameLineSize)
                    at18++;
                else
                    at20++;

                float gap = ImmersivePlayerMenuLookRows.LargePipsTop
                    - (VisorPlayerMenuLook.NameBaseline(ImmersivePlayerMenuLookRows.Line2Top, size[1])
                        - VisorPlayerMenuLook.NameLift(ImmersivePlayerMenuLookRows.Line2Top, ImmersivePlayerMenuLookRows.LargePipsTop, NameLineSize));
                tightestGap = Math.Min(tightestGap, gap);
                if (gap < VisorPlayerMenuLook.NameClearUnits - 1e-3f)
                    failures.Add($"{name}: line 2 to the pips {gap:0.###} at {size[1]}");
            }

            Console.WriteLine($"IPM-F5: {PerkNames.Length} perk names: {oneLine} one-line (unchanged), {at20} two-line at {NameLineSize}, {at18} two-line at the floor; "
                + $"{pulled} lines pulled down to their partner's size; line 2 to the pips at least {tightestGap:0.###} units");
            assert(failures.Count == 0 && oneLine == 20 && at20 == 25 && at18 == 14 && pulled == 11,
                $"IPM-F5: both lines of every two-line node must share one size and line 2 must clear the pips at it ({oneLine} one-line, {at20} at 20, {at18} at 18, {pulled} pulled; pinned 20, 25, 14, 11): "
                + string.Join("; ", failures));
        }

        // ------------------------------------------------------------------------------------------------- IPM-F2

        // Gui/SkillTreeTabFit.cs TabWidth and LabelSize at the authored width (k 1).
        private static float TabWidth(int tabs) => (ListWidth - RowPadding - TabSpacing * (tabs - 1)) / tabs;

        private static float LabelSize(int tabs, float widthAtLarge) =>
            widthAtLarge < TabWidth(tabs) - LabelMargin ? LargeLabelSize : SmallLabelSize;

        private readonly struct TabRender
        {
            internal readonly float MenuWidth, Size, Lands, Width;
            internal readonly PlayerMenuFit Fit;
            internal readonly bool Refit;

            internal TabRender(float menuWidth, float size, bool refit, PlayerMenuFit fit, float lands, float width)
            {
                MenuWidth = menuWidth;
                Size = size;
                Refit = refit;
                Fit = fit;
                Lands = lands;
                Width = width;
            }

            internal bool Same(in TabRender other) =>
                Size == other.Size && Fit == other.Fit && Math.Abs(Lands - other.Lands) < 1e-4f && Math.Abs(Width - other.Width) < 1e-3f;

            public override string ToString() =>
                $"menu {MenuWidth:0.##} at 26 picks {Size}, {(Refit ? "measured" : "kept")}: {Fit}, lands {Lands:0.###}, {Width:0.##} wide";
        }

        // TECHNICIAN in the 4- and 5-tab bars, regular and bold (the active tab, PurchaseMenu.SkillTree.cs), through the menu's
        // re-renders: each bind turns auto-size off, writes 26, measures and writes 26 or 24 (SkillTreeTabFit.LabelSize); the
        // guard measures again when MustRefit says so. A tab the menu just built measures in its own font at spacing 0; a pooled tab
        // that last showed a shorter name measures in the theme's at the look's spacing. Both settle where the label fits its tab.
        private static void TechnicianFitsItsTab(Action<bool, string> assert)
        {
            const string name = PlayerMenuParts.Label, parent = "TreeTab_Technician";
            PlayerMenuText role = VisorPlayerMenuLook.TextRole(name, parent);
            VisorMenuTextLook look = VisorPlayerMenuLook.Text(role, name, parent, default);
            float floor = look.FitFloor, labelHeight = TabHeight - TabLabelTop;
            bool measures = PlayerMenuFitRule.Measures(role, TreeTextClips, VisorPlayerMenuLook.FitOverflow, out bool lineBox);
            assert(measures && !lineBox && look.Spacing == 9f && floor == 20f,
                $"IPM-F2: a tab label is measured for width alone at spacing 9 and floor 20 (measured {measures}, line box {lineBox}, spacing {look.Spacing}, floor {floor}).");

            // tabs, bold, fresh: the steady size and width.
            var pins = new (int Tabs, bool Bold, bool Fresh, PlayerMenuFit Fit, float Lands, float Width)[]
            {
                (4, false, true, PlayerMenuFit.DropSpacing, 26f, 156f),
                (4, false, false, PlayerMenuFit.Keep, 24f, 163.44f),
                (4, true, true, PlayerMenuFit.AutoSize, 25.716f, 170.5f),
                (4, true, false, PlayerMenuFit.AutoSize, 25.716f, 170.5f),
                (5, false, true, PlayerMenuFit.AutoSize, 22f, 132f),
                (5, false, false, PlayerMenuFit.AutoSize, 22f, 132f),
                (5, true, true, PlayerMenuFit.AutoSize, 20f, 132.6f),
                (5, true, false, PlayerMenuFit.AutoSize, 20f, 132.6f),
            };

            int n = Technician.Length;
            foreach (var pin in pins)
            {
                float tab = TabWidth(pin.Tabs), label = tab - 2f * TabLabelInset;
                float advance = pin.Fresh ? TerminalAdvanceEm : PlexAdvanceEm;
                float spacingOnText = pin.Fresh ? 0f : look.Spacing;
                int style = StyleOf(pin.Bold);
                bool measured = false;
                var last = default(PlayerMenuFitRule.FitKey);
                PlayerMenuFit fit = PlayerMenuFit.Keep;
                float stock = 0f, lands = 0f;
                var renders = new List<TabRender>();
                for (int render = 0; render < 4; render++)
                {
                    float menuWidth = LineWidth(n, advance, LargeLabelSize, spacingOnText, pin.Bold);
                    float size = LabelSize(pin.Tabs, menuWidth);
                    advance = PlexAdvanceEm;
                    var now = new PlayerMenuFitRule.FitKey(Technician, label, labelHeight, false, size, look.Spacing, style);
                    bool refit = PlayerMenuFitRule.MustRefit(measured, last, now);
                    if (refit)
                    {
                        stock = size;
                        fit = PlayerMenuFitRule.Fit(role, TreeTextClips, label, LineWidth(n, PlexAdvanceEm, stock, look.Spacing, pin.Bold),
                            LineWidth(n, PlexAdvanceEm, stock, 0f, pin.Bold), stock, floor, VisorPlayerMenuLook.FitOverflow);
                        spacingOnText = VisorPlayerMenuLook.SpacingUnderFit(look, fit);
                        lands = fit == PlayerMenuFit.AutoSize
                            ? AutoSizeLands(stock, floor, LineWidth(n, PlexAdvanceEm, stock, spacingOnText, pin.Bold), label, labelHeight)
                            : stock;
                        measured = true;
                        last = new PlayerMenuFitRule.FitKey(Technician, label, labelHeight, fit == PlayerMenuFit.AutoSize, stock, look.Spacing, style);
                    }

                    renders.Add(new TabRender(menuWidth, size, refit, fit, lands, LineWidth(n, PlexAdvanceEm, lands, spacingOnText, pin.Bold)));
                }

                TabRender steady = renders[renders.Count - 1];
                bool settled = steady.Same(renders[renders.Count - 2]);
                float tabClear = (tab - steady.Width) / 2f, labelClear = (label - steady.Width) / 2f;
                string what = $"{pin.Tabs} tabs (tab {tab}, label {label}), {(pin.Bold ? "bold" : "regular")}, {(pin.Fresh ? "built" : "pooled")}";
                Console.WriteLine($"IPM-F2: {what}: first {renders[0]}; steady {steady}; {tabClear:0.##} clear of the tab edge, {labelClear:0.##} of the label rect");
                assert(settled && steady.Fit == pin.Fit && Math.Abs(steady.Lands - pin.Lands) < 0.001f && Math.Abs(steady.Width - pin.Width) < 0.01f,
                    $"IPM-F2: {what} settles at {steady} (settled {settled}; pinned {pin.Fit}, {pin.Lands}, {pin.Width}).");
                assert(steady.Lands >= floor && tabClear > 0f && (labelClear >= -0.01f || steady.Lands == floor),
                    $"IPM-F2: {what} must land at {floor} or above inside its tab, and inside its label rect unless at the floor: lands {steady.Lands:0.###}, "
                    + $"{tabClear:0.##} clear of the tab edge, {labelClear:0.##} of the label rect.");
            }
        }

        // ------------------------------------------------------------------------------------------------- IPM-F6

        // IPM-F6: a width change re-flows the class tab bar: Y4NGZUpgrades widens each tab k times (Gui/SkillTreeTabFit.cs TabWidth(n, k)).
        // The guard's key holds the label's box (VisorPlayerMenuAttachment.Text.cs Key over the text's rect), so the pass after the
        // re-flow measures the label again and fits the wider box even at an unchanged size (24 here; a size the menu changes is in the
        // key too): in the five-tab bar at the width rule's width the pooled label lands at its full size where at 1500 it auto-sizes.
        private static void AReflowedBoxFitsAgain(Action<bool, string> assert)
        {
            const string name = PlayerMenuParts.Label, parent = "TreeTab_Technician";
            PlayerMenuText role = VisorPlayerMenuLook.TextRole(name, parent);
            VisorMenuTextLook look = VisorPlayerMenuLook.Text(role, name, parent, default);
            float k = ImmersivePlayerMenuRows.Wide / VisorPlayerMenuWidth.StockWidth;
            float labelHeight = TabHeight - TabLabelTop, stockLabel = TabWidth(5) - 2f * TabLabelInset, wideLabel = k * TabWidth(5) - 2f * TabLabelInset;
            int n = Technician.Length, style = StyleOf(false);

            float Lands(float label, out PlayerMenuFit fit)
            {
                fit = PlayerMenuFitRule.Fit(role, TreeTextClips, label, LineWidth(n, PlexAdvanceEm, SmallLabelSize, look.Spacing, false),
                    LineWidth(n, PlexAdvanceEm, SmallLabelSize, 0f, false), SmallLabelSize, look.FitFloor, VisorPlayerMenuLook.FitOverflow);
                return fit == PlayerMenuFit.AutoSize
                    ? AutoSizeLands(SmallLabelSize, look.FitFloor, LineWidth(n, PlexAdvanceEm, SmallLabelSize, VisorPlayerMenuLook.SpacingUnderFit(look, fit), false),
                        label, labelHeight)
                    : SmallLabelSize;
            }

            float before = Lands(stockLabel, out PlayerMenuFit fitBefore);
            float after = Lands(wideLabel, out PlayerMenuFit fitAfter);
            bool auto = fitBefore == PlayerMenuFit.AutoSize;
            bool refit = PlayerMenuFitRule.MustRefit(true, new PlayerMenuFitRule.FitKey(Technician, stockLabel, labelHeight, auto, SmallLabelSize, look.Spacing, style),
                new PlayerMenuFitRule.FitKey(Technician, wideLabel, labelHeight, auto, SmallLabelSize, look.Spacing, style));
            assert(refit && auto && fitAfter != PlayerMenuFit.AutoSize && after == SmallLabelSize && after > before,
                $"IPM-F6: TECHNICIAN in the five-tab bar must be measured again when the re-flow widens its label from {stockLabel:0.##} to {wideLabel:0.##} "
                + $"(k {k:0.#####}; measured again {refit}) and fit the new box: {fitBefore}, lands {before:0.###} before; {fitAfter}, lands {after:0.###} after.");
        }

        // ------------------------------------------------------------------------------------------------- IPM-F3

        // The menu re-renders a label in place (same string, same rect) and writes its size, auto-size flag, spacing or style again,
        // which undoes the guard's shrink: the guard measures again. An unchanged label, and TMP's own auto-size writes, do not.
        private static void ARewriteOfTheSameLabelFitsAgain(Action<bool, string> assert)
        {
            float label = TabWidth(4) - 2f * TabLabelInset, height = TabHeight - TabLabelTop;
            int bold = StyleOf(true), regular = StyleOf(false);
            // Active TECHNICIAN in the 4-tab bar after the guard auto-sized it: TMP measures at fontSizeMax, the stock 26.
            var shrunk = new PlayerMenuFitRule.FitKey(Technician, label, height, true, LargeLabelSize, 9f, bold);
            // The same label, its auto-size off at the stock size.
            var kept = new PlayerMenuFitRule.FitKey(Technician, label, height, false, LargeLabelSize, 9f, regular);
            // A name line the guard auto-sized, at the menu's squeeze (hundredths of an em of 20).
            var name = new PlayerMenuFitRule.FitKey("OVERACHIEVER", 122f, NameLineHeight, true, NameLineSize, -2.5f, UpperCase);

            var cases = new (string What, bool Measured, PlayerMenuFitRule.FitKey Last, PlayerMenuFitRule.FitKey Now, bool Refit)[]
            {
                ("never measured", false, default, shrunk, true),
                ("unchanged", true, shrunk, shrunk, false),
                ("re-render: auto-size off, 26", true, shrunk, new PlayerMenuFitRule.FitKey(Technician, label, height, false, LargeLabelSize, 9f, bold), true),
                ("re-render: 26 to 24", true, kept, new PlayerMenuFitRule.FitKey(Technician, label, height, false, SmallLabelSize, 9f, regular), true),
                ("re-render: regular to bold", true, kept, new PlayerMenuFitRule.FitKey(Technician, label, height, false, LargeLabelSize, 9f, bold), true),
                ("re-render: squeeze from TMP's 18", true, name, new PlayerMenuFitRule.FitKey("OVERACHIEVER", 122f, NameLineHeight, true, NameLineSize, -2.5f * 20f / 18f, UpperCase), true),
                ("rect within 0.005", true, kept, new PlayerMenuFitRule.FitKey(Technician, label + 0.005f, height - 0.005f, false, LargeLabelSize, 9f, regular), false),
                ("new string", true, kept, new PlayerMenuFitRule.FitKey("FOREMAN", label, height, false, LargeLabelSize, 9f, regular), true),
                ("new rect", true, kept, new PlayerMenuFitRule.FitKey(Technician, TabWidth(5) - 2f * TabLabelInset, height, false, LargeLabelSize, 9f, regular), true),
            };

            foreach (var c in cases)
            {
                bool refit = PlayerMenuFitRule.MustRefit(c.Measured, c.Last, c.Now);
                Console.WriteLine($"IPM-F3: {c.What}: size {c.Last.Size}->{c.Now.Size}, auto {c.Last.AutoSizing}->{c.Now.AutoSizing}, "
                    + $"spacing {c.Last.Spacing:0.###}->{c.Now.Spacing:0.###}, style {c.Last.Style}->{c.Now.Style}: refit {refit}");
                assert(refit == c.Refit, $"IPM-F3: {c.What} must {(c.Refit ? "" : "not ")}measure the label again (got {refit}).");
            }

            // What the measurement after the re-render decides: the active 4-tab TECHNICIAN auto-sizes again, so the shrink stays.
            PlayerMenuFit fit = PlayerMenuFitRule.Fit(PlayerMenuText.Label, TreeTextClips, label,
                LineWidth(Technician.Length, PlexAdvanceEm, LargeLabelSize, 9f, true), LineWidth(Technician.Length, PlexAdvanceEm, LargeLabelSize, 0f, true),
                LargeLabelSize, VisorPlayerMenuLook.FitFloorSize, VisorPlayerMenuLook.FitOverflow);
            Console.WriteLine($"IPM-F3: after the re-render the guard decides {fit} at 26 in {label}");
            assert(fit == PlayerMenuFit.AutoSize, $"IPM-F3: the re-rendered active 4-tab TECHNICIAN must auto-size again (got {fit}).");
        }

        // ------------------------------------------------------------------------------------------------- IPM-F4

        // A text whose overflow mode cuts it (Ellipsis) gets the width and line-box rules; one that overflows gets the width rule
        // alone in Immersive and nothing in a theme that does not fit overflowing texts; sentences get neither. LevelCost: measured
        // in the rect the menu laid out for its own font it is short of the theme's line box; once the layout sizes the slot to its
        // preferred height it fits, which is why the short slot is reported only after the layout.
        private static void OnlyAClippingTextGetsTheLineBoxRule(Action<bool, string> assert)
        {
            var cases = new (string What, PlayerMenuText Role, bool Clips, bool FitOverflow, bool Measured, bool LineBox)[]
            {
                ("Ellipsis LevelCost", PlayerMenuText.Label, LevelCostClips, VisorPlayerMenuLook.FitOverflow, true, true),
                ("Overflow name line", PlayerMenuText.Label, TreeTextClips, VisorPlayerMenuLook.FitOverflow, true, false),
                ("Overflow, overflow not fitted", PlayerMenuText.Label, TreeTextClips, false, false, false),
                ("Ellipsis sentence", PlayerMenuText.Paragraph, true, VisorPlayerMenuLook.FitOverflow, false, false),
                ("Overflow sentence", PlayerMenuText.Paragraph, false, VisorPlayerMenuLook.FitOverflow, false, false),
            };

            foreach (var c in cases)
            {
                bool measured = PlayerMenuFitRule.Measures(c.Role, c.Clips, c.FitOverflow, out bool lineBox);
                Console.WriteLine($"IPM-F4: {c.What}: measured {measured}, line box {lineBox}");
                assert(measured == c.Measured && lineBox == c.LineBox,
                    $"IPM-F4: {c.What} must be measured {c.Measured} with the line-box rule {c.LineBox} (got {measured}, {lineBox}).");
            }

            const string cost = "LevelCost", row = "LevelRow_1";
            PlayerMenuText costRole = VisorPlayerMenuLook.TextRole(cost, row);
            float costFloor = VisorPlayerMenuLook.FitFloor(cost, row), box = PlexLineBoxEm * LevelCostSize;
            PlayerMenuFit stale = PlayerMenuFitRule.FitLineBox(costRole, LevelCostClips, LevelCostMinHeight, box, LevelCostSize, costFloor);
            PlayerMenuFit settled = PlayerMenuFitRule.FitLineBox(costRole, LevelCostClips, box, box, LevelCostSize, costFloor);
            PlayerMenuFit nameLine = PlayerMenuFitRule.FitLineBox(PlayerMenuText.Label, TreeTextClips, NameLineHeight, box, NameLineSize, VisorPlayerMenuLook.NodeNameFitFloorSize);
            Console.WriteLine($"IPM-F4: LevelCost ({costRole}, floor {costFloor}) line box {box:0.##}: in a {LevelCostMinHeight} slot {stale} (short), "
                + $"laid out to {box:0.##} {settled}; Overflow name line box {box:0.##} in {NameLineHeight}: {nameLine}");
            assert(stale == PlayerMenuFit.DropSpacing && settled == PlayerMenuFit.Keep && nameLine == PlayerMenuFit.Keep,
                $"IPM-F4: LevelCost must be short ({stale}) in a {LevelCostMinHeight} slot and fit ({settled}) laid out to its {box:0.##} line box; "
                + $"an Overflow name line never gets the line-box rule ({nameLine}).");
        }
    }
}
