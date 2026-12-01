using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 (R4): the role inks the stock HUD takes under the Vanilla HUD theme, run through the real
    /// <see cref="StockRoleInk"/> mappings over the real palettes. The stock colors are the vanilla clips'
    /// keys (WeightTextGrow, PanelLines and PanelEnlarge, BatteryLowIndicator, the three ScanObject clips).
    /// The vertex hooks that call these are engine-side; their in-game result is human verification. R4-ROLE9
    /// and R4-ROLE10 drive the recolor's own bookkeeping: the role inks' attach decision and its stock snapshots.
    /// </summary>
    internal static class StockRoleInkRows
    {
        private const float Tolerance = 0.001f;

        private static readonly HudColorPreset[] TintingPresets =
        {
            HudColorPreset.Green,
            HudColorPreset.Blue,
            HudColorPreset.Signal,
            HudColorPreset.Mint,
        };

        internal static void Run(Action<bool, string> assert)
        {
            VanillaTintsNothing(assert);
            NamedElementsTakeTheirRole(assert);
            WeightRampsAccentWarningDanger(assert);
            HotbarFramesAreDimSecondaryDanger(assert);
            BatteryIconIsSecondaryWarningAndKeepsThePulse(assert);
            ScanClassesTakeTheirRoles(assert);
            RedIsNotAThemeFamily(assert);
            WalksJudgeTheStockColorUnderTheirOwnTint(assert);
            InksSkipWhatAnotherOwnerDraws(assert);
            SnapshotsKeepTheStockAcrossPresetSwitches(assert);
            EachPresetResolvesItsOwnTable(assert);
        }

        private static void VanillaTintsNothing(Action<bool, string> assert)
        {
            assert(!StockRoleInk.TryPalette(HudColorPreset.Default, out _),
                "R4-ROLE1: colour preset Vanilla must give the stock HUD no role palette, so every hook leaves vanilla's colors.");
        }

        private static void NamedElementsTakeTheirRole(Action<bool, string> assert)
        {
            var table = new[]
            {
                (Element: StockRoleInk.Element.SprintMeter, Role: StockRoleInk.Role.Accent),
                (Element: StockRoleInk.Element.Self, Role: StockRoleInk.Role.Ink),
                (Element: StockRoleInk.Element.SelfRed, Role: StockRoleInk.Role.Danger),
                (Element: StockRoleInk.Element.CriticalInjuryText, Role: StockRoleInk.Role.Danger),
                (Element: StockRoleInk.Element.StatusEffectText, Role: StockRoleInk.Role.Warning),
                (Element: StockRoleInk.Element.BatteryMeter, Role: StockRoleInk.Role.Secondary),
                (Element: StockRoleInk.Element.ClockNumber, Role: StockRoleInk.Role.Accent),
                (Element: StockRoleInk.Element.ClockIcon, Role: StockRoleInk.Role.Secondary),
                (Element: StockRoleInk.Element.ControlTipLine, Role: StockRoleInk.Role.Ink),
                (Element: StockRoleInk.Element.PushToTalkIcon, Role: StockRoleInk.Role.Secondary),
            };

            assert(table.Length == Enum.GetValues(typeof(StockRoleInk.Element)).Length,
                "R4-ROLE2: every named stock element must have a row in the role table.");

            foreach (HudColorPreset preset in TintingPresets)
            {
                UiPalette palette = UiPalette.For(UiThemeState.ThemeForPreset(preset));
                foreach (var row in table)
                {
                    Color slot = SlotOf(row.Role, palette);
                    assert(StockRoleInk.RoleOf(row.Element) == row.Role
                        && StockRoleInk.NamedInk(row.Element, palette) == slot,
                        $"R4-ROLE2: under {preset}, {row.Element} must be drawn in {row.Role} {Show(slot)} "
                        + $"(got {StockRoleInk.RoleOf(row.Element)} {Show(StockRoleInk.NamedInk(row.Element, palette))}).");
                }
            }
        }

        private static void WeightRampsAccentWarningDanger(Action<bool, string> assert)
        {
            // WeightTextGrow's font color keys: 0 lb, the clip's midpoint (65 lb) and 130 lb; a quarter for
            // the ramp's first half.
            Color empty = new Color(0.897f, 0.347f, 0.0026f, 1f);
            Color half = Lerp(empty, new Color(0.340f, 0f, 0.017f, 1f), 0.5f);
            Color quarter = Lerp(empty, new Color(0.340f, 0f, 0.017f, 1f), 0.25f);
            Color full = new Color(0.340f, 0f, 0.017f, 0.42f);

            foreach (HudColorPreset preset in TintingPresets)
            {
                UiPalette p = UiPalette.For(UiThemeState.ThemeForPreset(preset));
                Check(assert, StockRoleInk.Weight(empty, p), Rgb(p.Accent, 1f),
                    $"R4-ROLE3: under {preset} the 0 lb weight text must be the Accent");
                Check(assert, StockRoleInk.Weight(quarter, p), Rgb(Lerp(p.Accent, p.Warning, 0.5f), 1f),
                    $"R4-ROLE3: under {preset} the ramp's first half must run Accent to Warning");
                Check(assert, StockRoleInk.Weight(half, p), Rgb(p.Warning, 1f),
                    $"R4-ROLE3: under {preset} the 65 lb weight text must be the Warning");
                Check(assert, StockRoleInk.Weight(full, p), Rgb(p.Danger, 0.42f),
                    $"R4-ROLE3: under {preset} the 130 lb weight text must be the Danger with its own alpha");
            }
        }

        private static void HotbarFramesAreDimSecondaryDanger(Action<bool, string> assert)
        {
            // PanelLines (unselected) and PanelEnlarge (selected); the frame alpha 0.651 is never animated.
            Color unselected = new Color(0.1966f, 0.1502f, 0.7075f, 0.651f);
            Color selected = new Color(0.272f, 0.203f, 1f, 0.651f);

            foreach (HudColorPreset preset in TintingPresets)
            {
                UiPalette p = UiPalette.For(UiThemeState.ThemeForPreset(preset));
                Check(assert, StockRoleInk.HotbarFrame(unselected, p, false), Rgb(p.Dim, 0.651f),
                    $"R4-ROLE4: under {preset} an unselected slot frame must be the Dim with the stock alpha");
                Check(assert, StockRoleInk.HotbarFrame(selected, p, false), Rgb(p.Secondary, 0.651f),
                    $"R4-ROLE4: under {preset} the selected slot frame must be the Secondary with the stock alpha");
                Check(assert, StockRoleInk.HotbarFrame(selected, p, true), Rgb(p.Danger, 0.651f),
                    $"R4-ROLE4: under {preset} the protected slot frame must be the Danger with the stock alpha");
            }
        }

        private static void BatteryIconIsSecondaryWarningAndKeepsThePulse(Action<bool, string> assert)
        {
            assert(!StockRoleInk.BatteryLow(0f) && StockRoleInk.BatteryLow(0.19f)
                && !StockRoleInk.BatteryLow(0.2f) && !StockRoleInk.BatteryLow(1f),
                "R4-ROLE5: the battery icon is low exactly while vanilla blinks it (0 < fill < 0.2).");

            Color stock = new Color(1f, 1f, 0f, 1f);
            Color pulseDark = new Color(0.4245f, 0.4245f, 0f, 1f);
            foreach (HudColorPreset preset in TintingPresets)
            {
                UiPalette p = UiPalette.For(UiThemeState.ThemeForPreset(preset));
                Check(assert, StockRoleInk.BatteryIcon(stock, p, false), Rgb(p.Secondary, 1f),
                    $"R4-ROLE5: under {preset} the battery icon must be the Secondary");
                Check(assert, StockRoleInk.BatteryIcon(stock, p, true), Rgb(p.Warning, 1f),
                    $"R4-ROLE5: under {preset} a low battery icon must be the Warning at the pulse's peak");
                Check(assert, StockRoleInk.BatteryIcon(pulseDark, p, true), Rgb(Scale(p.Warning, 0.4245f), 1f),
                    $"R4-ROLE5: under {preset} a low battery icon must keep the pulse's dark half");
            }
        }

        private static void ScanClassesTakeTheirRoles(Action<bool, string> assert)
        {
            // ObjectScannerUIGreen (scrap), ObjectScannerUIRed (enemy) and ObjectScannerUIAppear (other).
            Color scrapRing = new Color(0.2196f, 0.6706f, 0f, 0.235f);
            Color scrapBox = new Color(0.1453f, 0.502f, 0f, 1f);
            Color scrapText = new Color(0.345f, 1f, 0f, 1f);
            Color enemyRing = new Color(1f, 0.0404f, 0f, 1f);
            Color enemyBox = new Color(0.7547f, 0.0224f, 0f, 1f);
            Color enemyText = new Color(0f, 0f, 0f, 1f);
            Color otherRing = new Color(0.043f, 0f, 0.698f, 1f);
            Color otherText = new Color(0f, 0.697f, 1f, 1f);

            assert(StockRoleInk.ScanClassOf(scrapRing) == StockRoleInk.ScanClass.Scrap
                && StockRoleInk.ScanClassOf(scrapBox) == StockRoleInk.ScanClass.Scrap
                && StockRoleInk.ScanClassOf(scrapText) == StockRoleInk.ScanClass.Scrap
                && StockRoleInk.ScanClassOf(enemyRing) == StockRoleInk.ScanClass.Enemy
                && StockRoleInk.ScanClassOf(enemyBox) == StockRoleInk.ScanClass.Enemy
                && StockRoleInk.ScanClassOf(enemyText) == StockRoleInk.ScanClass.None
                && StockRoleInk.ScanClassOf(otherRing) == StockRoleInk.ScanClass.Other
                && StockRoleInk.ScanClassOf(otherText) == StockRoleInk.ScanClass.Other
                && StockRoleInk.ScanClassOf(Color.white) == StockRoleInk.ScanClass.None,
                "R4-ROLE6: each scan clip's ring, box and text colors must read as that clip's class; black and white none.");

            foreach (HudColorPreset preset in TintingPresets)
            {
                UiPalette p = UiPalette.For(UiThemeState.ThemeForPreset(preset));
                Check(assert, StockRoleInk.Scan(scrapRing, StockRoleInk.ScanPart.Ring, p), Rgb(p.Accent, 0.235f),
                    $"R4-ROLE6: under {preset} a scrap ring must be the Accent with the stock alpha");
                Check(assert, StockRoleInk.Scan(scrapBox, StockRoleInk.ScanPart.Box, p), Rgb(Scale(p.Accent, 0.5f), 1f),
                    $"R4-ROLE6: under {preset} a scrap box must be the Accent darkened by half");
                Check(assert, StockRoleInk.Scan(scrapText, StockRoleInk.ScanPart.Text, p),
                    Rgb(Lerp(p.Accent, Color.white, 0.75f), 1f),
                    $"R4-ROLE6: under {preset} a scrap text must be the Accent lifted toward white");
                Check(assert, StockRoleInk.Scan(enemyRing, StockRoleInk.ScanPart.Ring, p), Rgb(p.Danger, 1f),
                    $"R4-ROLE6: under {preset} an enemy ring must be the Danger");
                Check(assert, StockRoleInk.Scan(enemyBox, StockRoleInk.ScanPart.Box, p), Rgb(Scale(p.Danger, 0.88f), 1f),
                    $"R4-ROLE6: under {preset} an enemy box must be the Danger darkened slightly");
                Check(assert, StockRoleInk.Scan(enemyText, StockRoleInk.ScanPart.Text, p), enemyText,
                    $"R4-ROLE6: under {preset} an enemy text must keep its stock black");
                Check(assert, StockRoleInk.Scan(otherRing, StockRoleInk.ScanPart.Ring, p), Rgb(p.Secondary, 1f),
                    $"R4-ROLE6: under {preset} an other node's ring must be the Secondary");
                Check(assert, StockRoleInk.Scan(otherRing, StockRoleInk.ScanPart.Box, p), Rgb(Scale(p.Secondary, 0.5f), 1f),
                    $"R4-ROLE6: under {preset} an other node's box must be the Secondary darkened by half");
                Check(assert, StockRoleInk.Scan(otherText, StockRoleInk.ScanPart.Text, p),
                    Rgb(Lerp(p.Secondary, Color.white, 0.75f), 1f),
                    $"R4-ROLE6: under {preset} an other node's text must be the Secondary lifted toward white");
                Check(assert, StockRoleInk.Scan(Color.white, StockRoleInk.ScanPart.Ring, p), Color.white,
                    $"R4-ROLE6: under {preset} a scan color with no class must stay stock");
            }
        }

        private static void RedIsNotAThemeFamily(Action<bool, string> assert)
        {
            assert(!StockRoleInk.IsThemeFamily(new Color(1f, 0f, 0f, 1f))
                && !StockRoleInk.IsThemeFamily(new Color(0.7547f, 0.0224f, 0f, 1f)),
                "R4-ROLE7: a red stock graphic is a Danger meaning; the palette-family walks must never repaint it Accent.");
            assert(StockRoleInk.IsThemeFamily(new Color(1f, 0x76 / 255f, 0f, 1f))
                && StockRoleInk.IsThemeFamily(new Color(1f, 0x50 / 255f, 0f, 1f))
                && StockRoleInk.IsThemeFamily(new Color(0.1966f, 0.1502f, 0.7075f, 0.651f))
                && StockRoleInk.IsThemeFamily(new Color(0.2196f, 0.6706f, 0f, 1f)),
                "R4-ROLE7: the stock orange, blue and green inks must stay theme family.");
        }

        // A switch between two tinting presets re-runs the walks over graphics still showing the previous
        // preset's tint. Signal's off-white Accent matches no family and its neutral Panel fails the panel
        // test, so judging the live color would leave Signal's inks on screen under the next preset.
        private static void WalksJudgeTheStockColorUnderTheirOwnTint(Action<bool, string> assert)
        {
            UiPalette signal = UiPalette.For(UiColorTheme.Signal);
            Color stockOrange = new Color(1f, 0x76 / 255f, 0f, 1f);
            Color stockPanel = new Color(0x45 / 255f, 0x10 / 255f, 0f, 0.9f);
            Color signalAccent = Rgb(signal.Accent, 1f);
            Color signalPanel = signal.Panel;

            assert(!StockRoleInk.IsThemeFamily(signalAccent) && !StockRoleInk.IsPanelInk(signalPanel)
                && StockRoleInk.IsPanelInk(stockPanel),
                "R4-ROLE8: the fixture must hold: Signal's Accent is no family and its Panel no panel ink; vanilla's panel is.");

            foreach (HudColorPreset preset in TintingPresets)
            {
                Color accent = Rgb(UiPalette.For(UiThemeState.ThemeForPreset(preset)).Accent, 1f);
                assert(StockRoleInk.IsThemeFamily(StockRoleInk.WalkColor(true, stockOrange, accent, accent)),
                    $"R4-ROLE8: a graphic captured as stock orange and still showing the {preset} Accent the recolor "
                    + "wrote must still be judged theme family.");
            }

            Color judgedPanel = StockRoleInk.WalkColor(true, stockPanel, signalPanel, signalPanel);
            assert(StockRoleInk.IsPanelInk(judgedPanel) && judgedPanel.a == signalPanel.a,
                "R4-ROLE8: a graphic captured as a stock panel and still showing Signal's Panel must still be judged a "
                + $"panel, with its live alpha (judged {Show(judgedPanel)}).");

            Color never = StockRoleInk.WalkColor(false, stockOrange, default, signalAccent);
            assert(never == signalAccent && !StockRoleInk.IsThemeFamily(never),
                "R4-ROLE8: a graphic the recolor never captured must be judged by its live color.");

            Color red = new Color(1f, 0f, 0f, 1f);
            assert(StockRoleInk.WalkColor(true, stockOrange, signalAccent, red) == red,
                "R4-ROLE8: a captured graphic another writer has recolored since must be judged by its live color.");
        }

        // The attach decision VanillaUiThemePolish.EnsureMeshInk and EnsureTextInk ask before they lay or take off
        // a role ink, with the stock hand-back's scope from the real StockHudHandback.
        private static void InksSkipWhatAnotherOwnerDraws(Action<bool, string> assert)
        {
            foreach (HudColorPreset preset in TintingPresets)
            {
                bool recoloring = StockTintPolicy.Tints(preset);
                assert(StockRoleInk.AttachStep(recoloring, true, false) == StockRoleInk.InkStep.Attach,
                    $"R4-ROLE9: under {preset} a stock element no other owner draws must take its role ink, also one "
                    + "whose ink colour preset Vanilla took off.");
                assert(StockRoleInk.AttachStep(recoloring, true, true) == StockRoleInk.InkStep.Release,
                    $"R4-ROLE9: under {preset} an element another mod or a theme renderer draws must never take the role "
                    + "ink, and one it carried must give it back.");
            }

            bool vanilla = StockTintPolicy.Tints(HudColorPreset.Default);
            assert(StockRoleInk.AttachStep(vanilla, true, false) == StockRoleInk.InkStep.Leave
                && StockRoleInk.AttachStep(vanilla, true, true) == StockRoleInk.InkStep.Leave,
                "R4-ROLE9: under colour preset Vanilla no pass may lay a role ink.");

            object handedBack = new object();
            object stillOwned = new object();
            var inside = new StockRoleInk.InkStep[4];
            Action<object[]> previous = StockHudHandback.PresetTint;
            StockHudHandback.PresetTint = scope =>
            {
                bool recoloring = StockTintPolicy.Tints(HudColorPreset.Green);
                inside[0] = StockRoleInk.AttachStep(recoloring, StockHudHandback.MayTint(handedBack), false);
                inside[1] = StockRoleInk.AttachStep(recoloring, StockHudHandback.MayTint(handedBack), true);
                inside[2] = StockRoleInk.AttachStep(recoloring, StockHudHandback.MayTint(stillOwned), false);
                inside[3] = StockRoleInk.AttachStep(recoloring, StockHudHandback.MayTint(stillOwned), true);
            };
            try
            {
                StockHudHandback.HandBack(new[] { handedBack }, () => { });
            }
            finally
            {
                StockHudHandback.PresetTint = previous;
            }

            assert(inside[0] == StockRoleInk.InkStep.Attach && inside[1] == StockRoleInk.InkStep.Release,
                "R4-ROLE9: inside a stock hand-back the element handed back must take its role ink, or give it back "
                + $"while another owner draws it (got {inside[0]}, {inside[1]}).");
            assert(inside[2] == StockRoleInk.InkStep.Leave && inside[3] == StockRoleInk.InkStep.Leave,
                "R4-ROLE9: inside a stock hand-back an element it does not hand back must keep its role ink as it is "
                + $"(got {inside[2]}, {inside[3]}).");
        }

        // Named elements' stock colors across preset A, preset B and Vanilla, through the snapshot store the
        // recolor keeps (VanillaUiThemePolish.OriginalGraphicColors). The CRITICAL INJURY caption comes up after
        // A's tint, so B tints it first.
        private static void SnapshotsKeepTheStockAcrossPresetSwitches(Action<bool, string> assert)
        {
            var snapshots = new StockRoleInk.StockSnapshots<StockElement>();
            var sprint = new StockElement(1, StockRoleInk.Element.SprintMeter, new Color(1f, 0x76 / 255f, 0f, 0.8f));
            var self = new StockElement(2, StockRoleInk.Element.Self, new Color(1f, 1f, 1f, 1f));
            var caption = new StockElement(3, StockRoleInk.Element.CriticalInjuryText, new Color(1f, 0f, 0f, 1f));
            StockElement[] all = { sprint, self, caption };

            TintPass(snapshots, HudColorPreset.Green, sprint, self);
            TintPass(snapshots, HudColorPreset.Signal, sprint, self, caption);

            UiPalette signal = UiPalette.For(UiThemeState.ThemeForPreset(HudColorPreset.Signal));
            foreach (StockElement element in all)
            {
                Check(assert, element.Color, Rgb(StockRoleInk.NamedInk(element.Role, signal), element.Stock.a),
                    $"R4-ROLE10: after Green then Signal, {element.Role} must show Signal's role ink at its own alpha");
                bool held = snapshots.TryGet(element.Id, element, out StockRoleInk.StockSnapshots<StockElement>.Snapshot snapshot);
                assert(held && Exact(snapshot.Stock, element.Stock),
                    $"R4-ROLE10: after Green then Signal, {element.Role}'s snapshot must hold its stock color "
                    + $"{Show(element.Stock)}, not a preset's tint (got {(held ? Show(snapshot.Stock) : "none")}).");
            }

            Color judged = snapshots.WalkColor(sprint.Id, sprint, sprint.Color);
            assert(Exact(judged, sprint.Stock),
                "R4-ROLE10: while the sprint meter shows Signal's tint the walks must judge it by its stock color "
                + $"(judged {Show(judged)}).");
            Color rewritten = new Color(0.2f, 0.2f, 0.9f, 0.8f);
            sprint.Color = rewritten;
            judged = snapshots.WalkColor(sprint.Id, sprint, sprint.Color);
            assert(Exact(judged, rewritten),
                $"R4-ROLE10: once another writer recolors the sprint meter the walks must judge its live color (judged {Show(judged)}).");

            RestorePass(snapshots);
            foreach (StockElement element in all)
            {
                assert(Exact(element.Color, element.Stock) && !snapshots.TryGet(element.Id, element, out _),
                    $"R4-ROLE10: colour preset Vanilla must put {element.Role}'s stock color {Show(element.Stock)} back "
                    + $"and then hold no snapshot of it (shows {Show(element.Color)}).");
            }

            TintPass(snapshots, HudColorPreset.Mint, all);
            foreach (StockElement element in all)
            {
                bool held = snapshots.TryGet(element.Id, element, out StockRoleInk.StockSnapshots<StockElement>.Snapshot snapshot);
                assert(held && Exact(snapshot.Stock, element.Stock),
                    $"R4-ROLE10: a tinting preset after Vanilla must capture {element.Role}'s stock color afresh "
                    + $"(got {(held ? Show(snapshot.Stock) : "none")}).");
            }

            var reused = new StockElement(sprint.Id, StockRoleInk.Element.SprintMeter, new Color(0.2f, 0.4f, 0.6f, 1f));
            TintPass(snapshots, HudColorPreset.Mint, reused);
            bool fresh = snapshots.TryGet(reused.Id, reused, out StockRoleInk.StockSnapshots<StockElement>.Snapshot own);
            assert(fresh && Exact(own.Stock, reused.Stock) && !snapshots.TryGet(sprint.Id, sprint, out _),
                "R4-ROLE10: an element carrying an instance id another one carried must capture its own stock color, "
                + $"not the earlier element's (got {(fresh ? Show(own.Stock) : "none")}).");
        }

        // Each tinting preset resolves its own Core table, slot for slot. The expected side is the Core static
        // field; the tables must also differ in Accent, or two identical tables would make the comparison vacuous.
        private static void EachPresetResolvesItsOwnTable(Action<bool, string> assert)
        {
            var expected = new[]
            {
                (Preset: HudColorPreset.Green, Index: 1),
                (Preset: HudColorPreset.Blue, Index: 2),
                (Preset: HudColorPreset.Signal, Index: 3),
                (Preset: HudColorPreset.Mint, Index: 4),
            };
            UiPalette[] all = { UiPalette.Vanilla, UiPalette.Green, UiPalette.Blue, UiPalette.Signal, UiPalette.Mint };

            foreach (var row in expected)
            {
                UiPalette table = all[row.Index];
                bool resolved = StockRoleInk.TryPalette(row.Preset, out UiPalette got);
                string mismatch = resolved ? FirstMismatchingSlot(got, table) : null;
                assert(resolved && mismatch == null,
                    $"R4-ROLE11: colour preset {row.Preset} must resolve Core's {row.Preset} table, not another preset's "
                    + $"(resolved {resolved}, first mismatching slot {mismatch ?? "none"}).");

                for (int i = 0; i < all.Length; i++)
                {
                    if (i == row.Index)
                        continue;
                    assert(!Exact(all[i].Accent, table.Accent),
                        $"R4-ROLE11: Core's {row.Preset} table must differ from every other table in its Accent, "
                        + $"or the row cannot tell a fallback from the real table (shares {Show(table.Accent)} with table {i}).");
                }
            }
        }

        private static string FirstMismatchingSlot(UiPalette got, UiPalette want)
        {
            if (!Exact(got.Accent, want.Accent)) return "Accent";
            if (!Exact(got.Dim, want.Dim)) return "Dim";
            if (!Exact(got.Faint, want.Faint)) return "Faint";
            if (!Exact(got.Panel, want.Panel)) return "Panel";
            if (!Exact(got.Backplate, want.Backplate)) return "Backplate";
            if (!Exact(got.Border, want.Border)) return "Border";
            if (!Exact(got.White, want.White)) return "White";
            if (!Exact(got.Muted, want.Muted)) return "Muted";
            if (!Exact(got.Warning, want.Warning)) return "Warning";
            if (!Exact(got.Danger, want.Danger)) return "Danger";
            if (!Exact(got.Secondary, want.Secondary)) return "Secondary";
            if (!Exact(got.Ink, want.Ink)) return "Ink";
            return null;
        }

        // VanillaUiThemePolish.ApplyRole, then ApplyGraphic: the snapshot store's tint, written only when it changes
        // the color, then the exact color the element shows recorded.
        private static void TintPass(
            StockRoleInk.StockSnapshots<StockElement> snapshots, HudColorPreset preset, params StockElement[] elements)
        {
            UiPalette palette = UiPalette.For(UiThemeState.ThemeForPreset(preset));
            foreach (StockElement element in elements)
            {
                Color tinted = snapshots.Tint(element.Id, element, element.Color,
                    StockRoleInk.NamedInk(element.Role, palette), out StockRoleInk.StockSnapshots<StockElement>.Snapshot snapshot);
                if (element.Color != tinted)
                    element.Color = tinted;
                snapshot.Written = element.Color;
            }
        }

        // VanillaUiThemePolish.RestoreAllCapturedColors for elements no theme or round-end page holds: each
        // snapshot's stock color written back, then every snapshot dropped.
        private static void RestorePass(StockRoleInk.StockSnapshots<StockElement> snapshots)
        {
            foreach (StockRoleInk.StockSnapshots<StockElement>.Snapshot snapshot in snapshots.All)
                snapshot.Target.Color = snapshot.Stock;
            snapshots.Clear();
        }

        private static bool Exact(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private static Color SlotOf(StockRoleInk.Role role, UiPalette palette)
        {
            switch (role)
            {
                case StockRoleInk.Role.Accent: return palette.Accent;
                case StockRoleInk.Role.Secondary: return palette.Secondary;
                case StockRoleInk.Role.Ink: return palette.Ink;
                case StockRoleInk.Role.Warning: return palette.Warning;
                default: return palette.Danger;
            }
        }

        private static void Check(Action<bool, string> assert, Color actual, Color expected, string message)
        {
            bool near = Math.Abs(actual.r - expected.r) <= Tolerance
                && Math.Abs(actual.g - expected.g) <= Tolerance
                && Math.Abs(actual.b - expected.b) <= Tolerance
                && Math.Abs(actual.a - expected.a) <= Tolerance;
            assert(near, $"{message} (expected {Show(expected)}, got {Show(actual)}).");
        }

        private static Color Rgb(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        private static Color Scale(Color color, float factor) =>
            new Color(color.r * factor, color.g * factor, color.b * factor, color.a);

        private static Color Lerp(Color from, Color to, float t) => new Color(
            from.r + (to.r - from.r) * t,
            from.g + (to.g - from.g) * t,
            from.b + (to.b - from.b) * t,
            from.a + (to.a - from.a) * t);

        private static string Show(Color color) => $"({color.r:0.000}, {color.g:0.000}, {color.b:0.000}, {color.a:0.000})";

        /// <summary>A named stock element: its instance id, its role, its stock color and the color it shows.</summary>
        private sealed class StockElement
        {
            internal readonly int Id;
            internal readonly StockRoleInk.Element Role;
            internal readonly Color Stock;
            internal Color Color;

            internal StockElement(int id, StockRoleInk.Element role, Color stock)
            {
                Id = id;
                Role = role;
                Stock = stock;
                Color = stock;
            }
        }
    }
}
