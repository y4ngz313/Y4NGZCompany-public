using System;
using System.Collections.Generic;
using TMPro;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1631 (SB1): the Vanilla theme's Tooltip type. Drives the production pose ledger
    /// (<see cref="VanillaTooltipPose{TLine,TState}"/>) with the effective type from the real Core theme and
    /// ownership resolvers. The lines are fakes holding a tilt, a rect and an enabled flag, written only through
    /// the ledger's poser; Unity transforms, the counter-rotation maths and the drawn labels need the game.
    /// #1523 (W7-E): the Minimal rows also run the real stock writer and visual-row layout over the shared fake lines.
    /// </summary>
    internal static class VanillaTooltipRows
    {
        private const string PlayerMenu = "Player Menu : [P]";

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                EveryTransitionRestoresTheAuthoredLines(assert);
                ThemeSwitchHandsTheLinesBackAroundTheThemedStep(assert);
                NewLinesAreDroppedWithoutWrites(assert);
                EveryVisibleLineUsesOnePitch(assert);
                StockRowFollowsEveryVisibleVanillaLine(assert);
            }
            finally
            {
                Reset();
            }
        }

        // TT1: the snapshot is the authored state, taken before the first write, and every way out restores it.
        private static void EveryTransitionRestoresTheAuthoredLines(Action<bool, string> assert)
        {
            Reset();
            var hud = new object();
            StockLine[] lines = AuthoredLines();
            // A line vanilla already left off must come back off.
            lines[2].Enabled = false;
            LineState[] authored = States(lines);
            var poser = new RecordingPoser();
            var pose = new VanillaTooltipPose<StockLine, LineState>(poser);

            for (int frame = 0; frame < 3; frame++)
            {
                pose.Sync(hud, lines, Effective(VanillaTooltipType.Vanilla));
                pose.Reassert();
            }
            assert(poser.Captures == 0 && Touches(lines) == 0 && poser.Builds == 0 && pose.Applied == VanillaTooltipType.Vanilla,
                "SB1-TT1: the default Vanilla type must capture, write and build nothing.");

            poser.HostReady = false;
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal));
            bool waited = pose.Applied == VanillaTooltipType.Vanilla && Touches(lines) == 0 && poser.LabelSets == 0;
            poser.HostReady = true;
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal));
            pose.Reassert();
            assert(waited && pose.Applied == VanillaTooltipType.Minimal && poser.LabelSets == 1
                && !lines[0].Enabled && !lines[1].Enabled && !lines[2].Enabled && !lines[3].Enabled,
                "SB1-TT1: Minimal must leave the lines on until its labels exist, then hide every line behind one label set.");

            // Something re-enables a line mid-engagement; the reassert takes it back, the snapshot stays authored.
            lines[1].Enabled = true;
            pose.Reassert();
            bool reasserted = !lines[1].Enabled;
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Vanilla));
            assert(reasserted && Matches(lines, authored) && poser.LabelSets == 0
                && pose.Applied == VanillaTooltipType.Vanilla,
                $"SB1-TT1: Minimal to Vanilla must restore every line's tilt, rect and enabled state exactly, the pre-disabled line included, and destroy the labels ({Describe(lines, authored)}).");

            pose.Sync(hud, lines, Effective(VanillaTooltipType.Straightened));
            bool flat = lines[0].Tilt == 0f && lines[1].Tilt == 0f && lines[3].Tilt == 0f && lines[0].Enabled;
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal));
            bool hidden = !lines[0].Enabled && lines[0].Tilt == authored[0].Tilt && poser.LabelSets == 1;
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Vanilla));
            assert(flat && hidden && Matches(lines, authored) && poser.LabelSets == 0,
                $"SB1-TT1: Straightened to Minimal must restore the tilt before hiding, and Vanilla then restore the authored lines, never a straightened one ({Describe(lines, authored)}).");

            pose.Sync(hud, lines, Effective(VanillaTooltipType.Straightened));
            pose.Release();
            pose.Reassert();
            assert(Matches(lines, authored) && poser.LabelSets == 0 && pose.Applied == VanillaTooltipType.Vanilla
                && pose.Lines == null,
                $"SB1-TT1: teardown must restore the authored lines, leave no labels and pose nothing after ({Describe(lines, authored)}).");
        }

        // TT2: Vanilla to a theme hands the lines back before the themed claim and bind; a theme to Vanilla poses
        // again only after the themed view let go, with exactly one label set.
        private static void ThemeSwitchHandsTheLinesBackAroundTheThemedStep(Action<bool, string> assert)
        {
            Reset();
            var hud = new object();
            StockLine[] lines = AuthoredLines();
            LineState[] authored = States(lines);
            var poser = new RecordingPoser();
            var pose = new VanillaTooltipPose<StockLine, LineState>(poser);
            var claim = new ThemedClaim(lines, poser);
            Action<ThemedClaim> themed = c => c.Sync(HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips));

            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal), themed, claim);
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal), themed, claim);
            assert(pose.Applied == VanillaTooltipType.Minimal && poser.LabelSets == 1 && claim.Recorded == null,
                "SB1-TT2: under Vanilla, Minimal must apply with one label set and no themed claim.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(UiThemeState.CurrentHudTheme == HudTheme.Hairline
                && HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips).Kind == HudSurfaceOwnerKind.Y4ngzUi,
                "SB1-TT2 precondition: Hairline must draw and Y4NGZUI own ControlTips.");
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal), themed, claim);
            assert(claim.Claims == 1 && claim.LabelsAtClaim == 0 && Same(claim.Recorded, authored)
                && Matches(lines, authored) && poser.LabelSets == 0 && pose.Applied == VanillaTooltipType.Vanilla,
                $"SB1-TT2: Vanilla to Hairline must restore the authored lines and destroy the labels before the themed claim records stock ({Describe(lines, authored)}).");

            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal), themed, claim);
            int builds = poser.Builds;
            poser.Log.Clear();
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal), themed, claim);
            pose.Sync(hud, lines, Effective(VanillaTooltipType.Minimal), themed, claim);
            int released = poser.Log.IndexOf("themed release");
            int built = poser.Log.IndexOf("build");
            assert(released >= 0 && built > released && claim.Recorded == null
                && pose.Applied == VanillaTooltipType.Minimal && poser.LabelSets == 1 && poser.Builds == builds + 1
                && !lines[0].Enabled,
                $"SB1-TT2: Hairline to Vanilla must re-apply Minimal after the themed claim released, with exactly one label set ({string.Join(", ", poser.Log)}).");
        }

        // TT3: a new HUDManager or lines array drops the old snapshot: no write reaches the old lines, and the old
        // labels go.
        private static void NewLinesAreDroppedWithoutWrites(Action<bool, string> assert)
        {
            Reset();
            var oldHud = new object();
            StockLine[] oldLines = AuthoredLines();
            var poser = new RecordingPoser();
            var pose = new VanillaTooltipPose<StockLine, LineState>(poser);
            pose.Sync(oldHud, oldLines, Effective(VanillaTooltipType.Minimal));
            pose.Reassert();
            int oldTouches = Touches(oldLines);

            // Scene reload: the old HUD and its lines are destroyed, a new HUD brings new lines.
            var newHud = new object();
            StockLine[] newLines = AuthoredLines();
            pose.Sync(newHud, newLines, Effective(VanillaTooltipType.Minimal));
            pose.Reassert();
            assert(Touches(oldLines) == oldTouches && poser.Destroys == 1 && poser.LabelSets == 1
                && !newLines[0].Enabled && ReferenceEquals(pose.Lines, newLines),
                "SB1-TT3: a new HUDManager must write nothing to the old lines, destroy their labels and pose only the new lines.");

            int newTouches = Touches(newLines);
            StockLine[] replaced = AuthoredLines();
            pose.Sync(newHud, replaced, Effective(VanillaTooltipType.Straightened));
            bool arrayDropped = Touches(newLines) == newTouches && poser.LabelSets == 0 && replaced[0].Tilt == 0f;
            int replacedTouches = Touches(replaced);
            pose.Sync(null, null, Effective(VanillaTooltipType.Minimal));
            pose.Reassert();
            assert(arrayDropped && Touches(replaced) == replacedTouches && poser.LabelSets == 0
                && pose.Applied == VanillaTooltipType.Vanilla && pose.Lines == null,
                "SB1-TT3: a new lines array, then no HUD at all, must write nothing to the lines left behind and leave no label.");
        }

        // #1523 (W7-E) TT4: a full rifle column appends the producer inside slot 3, but Minimal draws five rows.
        private static void EveryVisibleLineUsesOnePitch(Action<bool, string> assert)
        {
            string[] expected =
            {
                "Drop Assault Rifle : [G]", "Fire : [LMB]", "Reload : [R]", "Turn safety off : [Q]", PlayerMenu
            };
            TextMeshProUGUI[] lines = StockControlTipsRows.Lines(expected[0], expected[1], expected[2], expected[3]);
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, new[] { PlayerMenu }, 1, true);
            assert(lines[3].text == expected[3] + "\n" + PlayerMenu,
                "W7E-TT4: the real stock writer must append Player Menu to the full rifle column's fourth slot.");

            string[] slots = SlotTexts(lines);
            var layout = new MinimalTooltipLayout();
            layout.Build(slots, slots.Length);
            assert(layout.Count == 5,
                $"W7E-TT4: the full rifle column plus Player Menu must lay out five rows (0-4); got Count={layout.Count}.");
            for (int row = 0; row < Math.Min(expected.Length, layout.Count); row++)
                assert(RowText(layout, slots, row) == expected[row],
                    $"W7E-TT4: row {row} must read '{expected[row]}'; got '{RowText(layout, slots, row)}'.");

            foreach (float top in new[] { 224f, 251.5f })
            {
                for (int row = 0; row < layout.Count; row++)
                {
                    float y = MinimalTooltipLayout.RowTop(top, row);
                    float expectedY = top + row * VanillaTooltipPolicy.LineSpacing;
                    assert(y == expectedY && (row == 0
                        || y - MinimalTooltipLayout.RowTop(top, row - 1) == VanillaTooltipPolicy.LineSpacing),
                        $"W7E-TT4: row {row} at top {top} must be y={expectedY} on a 27-unit pitch; got y={y}.");
                }
            }
        }

        // #1523 (W7-E) TT5: the producer follows visible item tips, not physical slots, including an empty hand.
        private static void StockRowFollowsEveryVisibleVanillaLine(Action<bool, string> assert)
        {
            var layout = new MinimalTooltipLayout();
            foreach (int vanillaCount in new[] { 0, 1, 4, 5 })
            {
                // k=5 uses a five-entry column: the production writer handles any column length, so no joined slot is needed.
                var texts = new string[Math.Max(4, vanillaCount)];
                for (int slot = 0; slot < texts.Length; slot++)
                    texts[slot] = slot < vanillaCount ? "Item tip " + slot : string.Empty;
                TextMeshProUGUI[] lines = StockControlTipsRows.Lines(texts);
                var stock = new PromptStockTipLines(lines.Length);
                string[] desired = { PlayerMenu };
                stock.Sync(lines, desired, 1, true);
                if (vanillaCount == 0)
                    assert(lines[0].text == string.Empty && lines[1].text == PlayerMenu,
                        "W7E-TT5: the empty-hand stock writer must leave slot 0 empty and put Player Menu in slot 1.");

                string[] slots = SlotTexts(lines);
                layout.Build(slots, slots.Length);
                int menuRow = FindRow(layout, slots, PlayerMenu);
                assert(menuRow == vanillaCount && menuRow == layout.Count - 1 && layout.Count == vanillaCount + 1,
                    $"W7E-TT5: {vanillaCount} visible vanilla lines must put Player Menu last at row {vanillaCount}; "
                    + $"got row {menuRow}, Count={layout.Count}.");
                for (int row = 0; row < Math.Min(vanillaCount, layout.Count); row++)
                    assert(RowText(layout, slots, row) == texts[row],
                        $"W7E-TT5: {vanillaCount} visible vanilla lines must preserve item tip {row} in row {row}.");

                stock.Sync(lines, desired, 0, false);
                slots = SlotTexts(lines);
                layout.Build(slots, slots.Length);
                assert(layout.Count == vanillaCount && FindRow(layout, slots, PlayerMenu) == -1,
                    $"W7E-TT5: removing Player Menu must leave exactly {vanillaCount} visible item rows; "
                    + $"got Count={layout.Count}.");
            }

            TextMeshProUGUI[] gaps = StockControlTipsRows.Lines("Drop : [G]", "", "Scan : [RMB]", "");
            var gapStock = new PromptStockTipLines(gaps.Length);
            gapStock.Sync(gaps, new[] { PlayerMenu }, 1, true);
            string[] gapSlots = SlotTexts(gaps);
            layout.Build(gapSlots, gapSlots.Length);
            assert(layout.Count == 3 && RowText(layout, gapSlots, 0) == "Drop : [G]"
                && RowText(layout, gapSlots, 1) == "Scan : [RMB]" && RowText(layout, gapSlots, 2) == PlayerMenu,
                $"W7E-TT5: blank stock slots must compact to Drop row 0, Scan row 1, Player Menu row 2; "
                + $"got Count={layout.Count}, Player Menu row {FindRow(layout, gapSlots, PlayerMenu)}.");
        }

        private static string[] SlotTexts(TextMeshProUGUI[] lines)
        {
            var texts = new string[lines.Length];
            for (int slot = 0; slot < lines.Length; slot++)
                texts[slot] = lines[slot].text;
            return texts;
        }

        private static string RowText(MinimalTooltipLayout layout, string[] slots, int row) =>
            slots[layout.Slot(row)].Substring(layout.Start(row), layout.Length(row));

        private static int FindRow(MinimalTooltipLayout layout, string[] slots, string text)
        {
            for (int row = 0; row < layout.Count; row++)
            {
                if (string.Equals(RowText(layout, slots, row), text, StringComparison.Ordinal))
                    return row;
            }
            return -1;
        }

        private static VanillaTooltipType Effective(VanillaTooltipType chosen) =>
            VanillaTooltipPolicy.Effective(chosen, UiThemeState.CurrentHudTheme,
                HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips));

        private static StockLine[] AuthoredLines()
        {
            var lines = new StockLine[4];
            for (int i = 0; i < lines.Length; i++)
                lines[i] = new StockLine { Tilt = 7.5f + i, X = -20f, Y = -30f * i, Width = 300f, Height = 40f };
            return lines;
        }

        private static LineState[] States(StockLine[] lines)
        {
            var states = new LineState[lines.Length];
            for (int i = 0; i < lines.Length; i++)
                states[i] = LineState.Of(lines[i]);
            return states;
        }

        private static bool Matches(StockLine[] lines, LineState[] states) => Same(States(lines), states);

        private static bool Same(LineState[] actual, LineState[] expected)
        {
            if (actual == null || actual.Length != expected.Length)
                return false;
            for (int i = 0; i < actual.Length; i++)
            {
                if (!actual[i].Equals(expected[i]))
                    return false;
            }
            return true;
        }

        private static int Touches(StockLine[] lines)
        {
            int touches = 0;
            for (int i = 0; i < lines.Length; i++)
                touches += lines[i].Touches;
            return touches;
        }

        private static string Describe(StockLine[] lines, LineState[] authored)
        {
            var parts = new List<string>();
            for (int i = 0; i < lines.Length; i++)
                parts.Add($"{LineState.Of(lines[i])} vs {authored[i]}");
            return string.Join("; ", parts);
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }

        private sealed class StockLine
        {
            internal float Tilt;
            internal float X;
            internal float Y;
            internal float Width;
            internal float Height;
            internal bool Enabled = true;
            // Every Restore or Pose call the ledger made on this line.
            internal int Touches;
        }

        private readonly struct LineState : IEquatable<LineState>
        {
            private LineState(float tilt, float x, float y, float width, float height, bool enabled)
            {
                Tilt = tilt;
                X = x;
                Y = y;
                Width = width;
                Height = height;
                Enabled = enabled;
            }

            internal float Tilt { get; }
            internal float X { get; }
            internal float Y { get; }
            internal float Width { get; }
            internal float Height { get; }
            internal bool Enabled { get; }

            internal static LineState Of(StockLine line) =>
                new LineState(line.Tilt, line.X, line.Y, line.Width, line.Height, line.Enabled);

            public bool Equals(LineState other) =>
                Tilt == other.Tilt && X == other.X && Y == other.Y && Width == other.Width
                && Height == other.Height && Enabled == other.Enabled;

            public override bool Equals(object obj) => obj is LineState other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(Tilt, X, Y, Width, Height, Enabled);

            public override string ToString() => $"({Tilt}, {X}, {Y}, {Width}x{Height}, {(Enabled ? "on" : "off")})";
        }

        /// <summary>The live poser's contract over the fakes: Straightened zeroes the tilt, Minimal turns the line off.</summary>
        private sealed class RecordingPoser : IVanillaTooltipPoser<StockLine, LineState>
        {
            internal readonly List<string> Log = new List<string>();
            internal bool HostReady = true;
            internal int Captures;
            internal int Builds;
            internal int Destroys;
            internal int LabelSets;

            public LineState Capture(StockLine line)
            {
                Captures++;
                return LineState.Of(line);
            }

            public void Restore(StockLine line, LineState state)
            {
                line.Touches++;
                line.Tilt = state.Tilt;
                line.X = state.X;
                line.Y = state.Y;
                line.Width = state.Width;
                line.Height = state.Height;
                line.Enabled = state.Enabled;
            }

            public void Pose(StockLine line, VanillaTooltipType type)
            {
                line.Touches++;
                Log.Add("pose");
                if (type == VanillaTooltipType.Minimal)
                    line.Enabled = false;
                else
                    line.Tilt = 0f;
            }

            public bool BuildLabels(int count)
            {
                if (!HostReady)
                    return false;
                Builds++;
                LabelSets++;
                Log.Add("build");
                return true;
            }

            public void DestroyLabels()
            {
                Destroys++;
                LabelSets--;
                Log.Add("destroy");
            }
        }

        /// <summary>
        /// The themed ControlTips step as the ledger sees it: while Y4NGZUI owns ControlTips it claims the lines once
        /// and records what it takes for stock (the stock claim's snapshot); it releases when ownership goes back.
        /// </summary>
        private sealed class ThemedClaim
        {
            private readonly StockLine[] _lines;
            private readonly RecordingPoser _poser;
            internal LineState[] Recorded;
            internal int Claims;
            internal int LabelsAtClaim = -1;

            internal ThemedClaim(StockLine[] lines, RecordingPoser poser)
            {
                _lines = lines;
                _poser = poser;
            }

            internal void Sync(HudSurfaceOwner owner)
            {
                bool owned = owner.Kind == HudSurfaceOwnerKind.Y4ngzUi;
                if (owned && Recorded == null)
                {
                    Claims++;
                    LabelsAtClaim = _poser.LabelSets;
                    Recorded = States(_lines);
                    _poser.Log.Add("themed claim");
                }
                else if (!owned && Recorded != null)
                {
                    Recorded = null;
                    _poser.Log.Add("themed release");
                }
            }
        }
    }
}
