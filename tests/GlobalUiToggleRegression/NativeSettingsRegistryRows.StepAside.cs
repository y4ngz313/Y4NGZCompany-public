using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 C2: the one-line help a built-in row shows when a loaded mod (or VR) takes over what it controls. The rows
    /// read the real built-in descriptors' <c>Description</c> while the loaded-plugin set and the LCVR probe are set, as
    /// the page does when it builds a row: with none of them every text is the row's own, byte for byte.
    /// </summary>
    internal static partial class NativeSettingsRegistryRows
    {
        private const string ClockOutsideId = "y4ngz.ui.clock-outside";
        private const string ClockInsideId = "y4ngz.ui.clock-inside-facility";
        private const string ClockFormatId = "y4ngz.ui.clock-format";
        private const string ChatIdleId = "y4ngz.ui.chat-idle";
        private const string FeedbackId = "y4ngz.ui.pickup-scan-feedback";

        // The row texts as they read with no step-aside mod and no VR (what the page showed before C2).
        private static readonly KeyValuePair<string, string>[] OwnHelp =
        {
            new KeyValuePair<string, string>(NativeSettingsRegistry.ThemeId,
                "Vanilla keeps the game's HUD; Hairline is a new HUD design; Immersive puts chat, health, stamina, clock, compass, hotbar and tips on your visor."),
            new KeyValuePair<string, string>(NativeSettingsRegistry.PresetId,
                "Vanilla keeps the game's colors. Green, Blue, Signal and Mint recolor the HUD, chat and mod menus by role."),
            new KeyValuePair<string, string>(ClockOutsideId,
                "Vanilla keeps the game's clock visibility; Always also shows the clock in the ship while the day clock runs."),
            new KeyValuePair<string, string>(ClockInsideId,
                "Show the clock inside the facility while the day clock runs. On by default."),
            new KeyValuePair<string, string>(ClockFormatId,
                "12-hour keeps the game's clock text; 24-hour shows it as 07:42 with no AM or PM."),
            new KeyValuePair<string, string>(ChatIdleId,
                "Follow HUD fades with the HUD; Vanilla keeps the game's fade; Fade when idle rests at Chat idle opacity; Hide when idle hides it; Minimal: text only."),
            new KeyValuePair<string, string>(FeedbackId,
                "Briefly pulse the weight counter and the new-scrap box when you pick up scrap, and fade scan markers in."),
        };

        private static string OwnHelpOf(string id)
        {
            foreach (KeyValuePair<string, string> pair in OwnHelp)
                if (pair.Key == id)
                    return pair.Value;
            return null;
        }

        private static void ModStepAsideHelpNamesTheModOrVr(Fixture fixture, Action<bool, string> assert)
        {
            const string lcvr = LcvrSession.PluginGuid;
            string[] clockRows = { ClockOutsideId, ClockInsideId, ClockFormatId };
            try
            {
                LcvrProbeFixture.Absent();
                StockPartOwnershipRows.Begin(new HashSet<string>(), HudTheme.Vanilla, false);
                NativeSettingsRegistry registry = Builtins();
                foreach (KeyValuePair<string, string> row in OwnHelp)
                {
                    assert(Find(registry, row.Key)?.Description == row.Value,
                        $"C2-HELP0: with no step-aside mod and no VR the '{row.Key}' help must be the row's own text, unchanged.");
                }

                // VR: only the Theme row speaks.
                HelpVrSession.InVR = true;
                LcvrProbeFixture.Configure(new HashSet<string> { lcvr }.Contains, _ => typeof(HelpVrSession));
                assert(Find(registry, NativeSettingsRegistry.ThemeId).Description
                        == "Hairline and Immersive are off in VR (LethalCompanyVR); the HUD uses Vanilla. Your choice is kept.",
                    "C2-HELP-VR: in VR the Theme row says Hairline and Immersive are off in VR and the HUD uses Vanilla.");
                bool othersOwn = true;
                foreach (KeyValuePair<string, string> row in OwnHelp)
                    othersOwn &= row.Key == NativeSettingsRegistry.ThemeId || Find(registry, row.Key).Description == row.Value;
                assert(othersOwn, "C2-HELP-VR: VR changes no help line but the Theme row's.");
                HelpVrSession.InVR = false;
                LcvrProbeFixture.Configure(new HashSet<string> { lcvr }.Contains, _ => typeof(HelpVrSession));
                assert(Find(registry, NativeSettingsRegistry.ThemeId).Description == OwnHelpOf(NativeSettingsRegistry.ThemeId),
                    "C2-HELP-VR: LCVR loaded on a flat screen leaves the Theme row's own text.");
                LcvrProbeFixture.Absent();

                var cases = new List<(string Name, string[] Loaded, HudTheme Theme, bool GiClock, string Id, string Expected)>
                {
                    ("LethalHUD preset", new[] { HudKnownOwnerRegistration.LethalHudGuid }, HudTheme.Vanilla, false,
                        NativeSettingsRegistry.PresetId, "Off while LethalHUD is installed; it colors the HUD itself."),
                    ("NiceChat chat", new[] { HudKnownOwnerRegistration.NiceChatGuid }, HudTheme.Vanilla, false,
                        ChatIdleId, "Minimal is off while NiceChat runs the chat."),
                    ("NiceChat chat (Hairline)", new[] { HudKnownOwnerRegistration.NiceChatGuid }, HudTheme.Hairline, false,
                        ChatIdleId, "Minimal is off while NiceChat runs the chat."),
                    ("LethalHUD chat", new[] { HudKnownOwnerRegistration.LethalHudGuid }, HudTheme.Vanilla, false,
                        ChatIdleId, "Minimal is off while LethalHUD runs the chat."),
                    ("ScanTweaks fade", new[] { ScanKnownOwnerRegistration.ScanTweaksGuid }, HudTheme.Vanilla, false,
                        FeedbackId, "Pulse on pickup; scan fade is off while ScanTweaks is installed."),
                    ("BetterItemScan fade", new[] { ScanKnownOwnerRegistration.BetterItemScanGuid }, HudTheme.Vanilla, false,
                        FeedbackId, "Pulse on pickup; scan fade is off while BetterItemScan is installed."),
                    ("LethalHUD weight and fade", new[] { HudKnownOwnerRegistration.LethalHudGuid }, HudTheme.Vanilla, false,
                        FeedbackId, "Weight pulse and scan fade are off while LethalHUD is installed."),
                    ("PlayerHUDTweaks weight", new[] { HudKnownOwnerRegistration.PlayerHudTweaksGuid }, HudTheme.Vanilla, false,
                        FeedbackId, "Weight pulse is off while PlayerHUDTweaks is installed."),
                    ("PlayerHUDTweaks weight and ScanTweaks fade",
                        new[] { HudKnownOwnerRegistration.PlayerHudTweaksGuid, ScanKnownOwnerRegistration.ScanTweaksGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while PlayerHUDTweaks is installed; scan fade is off while ScanTweaks is installed."),
                    ("ScanTweaks and BetterItemScan fade",
                        new[] { ScanKnownOwnerRegistration.ScanTweaksGuid, ScanKnownOwnerRegistration.BetterItemScanGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Pulse on pickup; scan fade is off while BetterItemScan is installed."),
                    ("PlayerHUDTweaks weight and BetterItemScan fade",
                        new[] { HudKnownOwnerRegistration.PlayerHudTweaksGuid, ScanKnownOwnerRegistration.BetterItemScanGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while PlayerHUDTweaks is installed; scan fade is off while BetterItemScan is installed."),
                    ("PlayerHUDTweaks weight and ScanTweaks + BetterItemScan fade",
                        new[] { HudKnownOwnerRegistration.PlayerHudTweaksGuid, ScanKnownOwnerRegistration.ScanTweaksGuid,
                            ScanKnownOwnerRegistration.BetterItemScanGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while PlayerHUDTweaks is installed; scan fade is off while BetterItemScan is installed."),
                    ("LethalHUD weight and ScanTweaks fade",
                        new[] { HudKnownOwnerRegistration.LethalHudGuid, ScanKnownOwnerRegistration.ScanTweaksGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while LethalHUD is installed; scan fade is off while ScanTweaks is installed."),
                    ("LethalHUD weight and BetterItemScan fade",
                        new[] { HudKnownOwnerRegistration.LethalHudGuid, ScanKnownOwnerRegistration.BetterItemScanGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while LethalHUD is installed; scan fade is off while BetterItemScan is installed."),
                    ("LethalHUD weight and ScanTweaks + BetterItemScan fade",
                        new[] { HudKnownOwnerRegistration.LethalHudGuid, ScanKnownOwnerRegistration.ScanTweaksGuid,
                            ScanKnownOwnerRegistration.BetterItemScanGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while LethalHUD is installed; scan fade is off while BetterItemScan is installed."),
                    ("LethalHUD + PlayerHUDTweaks weight and fade",
                        new[] { HudKnownOwnerRegistration.LethalHudGuid, HudKnownOwnerRegistration.PlayerHudTweaksGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse and scan fade are off while LethalHUD is installed."),
                    ("LethalHUD + PlayerHUDTweaks weight and ScanTweaks fade",
                        new[] { HudKnownOwnerRegistration.LethalHudGuid, HudKnownOwnerRegistration.PlayerHudTweaksGuid,
                            ScanKnownOwnerRegistration.ScanTweaksGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while LethalHUD is installed; scan fade is off while ScanTweaks is installed."),
                    ("LethalHUD + PlayerHUDTweaks weight and BetterItemScan fade",
                        new[] { HudKnownOwnerRegistration.LethalHudGuid, HudKnownOwnerRegistration.PlayerHudTweaksGuid,
                            ScanKnownOwnerRegistration.BetterItemScanGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while LethalHUD is installed; scan fade is off while BetterItemScan is installed."),
                    ("LethalHUD + PlayerHUDTweaks weight and ScanTweaks + BetterItemScan fade",
                        new[] { HudKnownOwnerRegistration.LethalHudGuid, HudKnownOwnerRegistration.PlayerHudTweaksGuid,
                            ScanKnownOwnerRegistration.ScanTweaksGuid, ScanKnownOwnerRegistration.BetterItemScanGuid },
                        HudTheme.Vanilla, false, FeedbackId,
                        "Weight pulse is off while LethalHUD is installed; scan fade is off while BetterItemScan is installed."),
                };
                foreach (string row in clockRows)
                {
                    cases.Add(("LCBetterClock " + row, new[] { ClockOwnership.BetterClockGuid }, HudTheme.Vanilla, false,
                        row, "Off while LCBetterClock runs the clock."));
                    cases.Add(("LethalHUD " + row, new[] { HudKnownOwnerRegistration.LethalHudGuid }, HudTheme.Vanilla, false,
                        row, "Off while LethalHUD runs the clock."));
                    cases.Add(("GeneralImprovements clock " + row, new[] { ClockOwnership.GeneralImprovementsGuid },
                        HudTheme.Vanilla, true, row, "Off while GeneralImprovements runs the clock."));
                }

                foreach (var c in cases)
                {
                    StockPartOwnershipRows.Begin(new HashSet<string>(c.Loaded), c.Theme, c.GiClock);
                    string text = Find(registry, c.Id).Description;
                    assert(text == c.Expected && text.Length <= 150,
                        $"C2-HELP1: with {c.Name} the '{c.Id}' help must read '{c.Expected}' (got '{text}').");
                    string[] taken = HelpRowsTakenOverBy(c.Loaded[0]);
                    bool onlyTheTakenOverRowsChange = true;
                    foreach (KeyValuePair<string, string> row in OwnHelp)
                    {
                        bool changed = Find(registry, row.Key).Description != row.Value;
                        onlyTheTakenOverRowsChange &= changed == Array.IndexOf(taken, row.Key) >= 0;
                    }
                    assert(onlyTheTakenOverRowsChange,
                        $"C2-HELP1: with {c.Name} exactly the rows that mod takes over change their help.");
                }

                // A mod that draws none of these parts leaves every help line as it was.
                StockPartOwnershipRows.Begin(new HashSet<string> { HudKnownOwnerRegistration.InsanityDisplayGuid, HudKnownOwnerRegistration.OxygenGuid },
                    HudTheme.Vanilla, false);
                bool unchanged = true;
                foreach (KeyValuePair<string, string> row in OwnHelp)
                    unchanged &= Find(registry, row.Key).Description == row.Value;
                assert(unchanged, "C2-HELP2: InsanityDisplay and Oxygen take over none of these rows, so none changes its help.");

                // GeneralImprovements with its clock options off does not run the clock.
                StockPartOwnershipRows.Begin(new HashSet<string> { ClockOwnership.GeneralImprovementsGuid }, HudTheme.Vanilla, false);
                bool clocksOwn = true;
                foreach (string row in clockRows)
                    clocksOwn &= Find(registry, row).Description == OwnHelpOf(row);
                assert(clocksOwn, "C2-HELP2: GeneralImprovements with its clock options off leaves the clock rows' own help.");

                // A mod this table does not name is shown by its plugin id.
                assert(ModStepAsideHelp.DisplayName("Some.Other.Mod") == "Some.Other.Mod",
                    "C2-HELP2: a mod the table does not list is named by its plugin id.");
            }
            finally
            {
                StockPartOwnershipRows.Reset();
                HelpVrSession.InVR = false;
                LcvrProbeFixture.Absent();
            }
        }

        // The help line reads a row's description when it picks the row, so a theme or ownership change shows the
        // current text without rebuilding the page: the same descriptor answers differently after the condition flips.
        private static void HelpTextFollowsOwnershipWithoutARebuild(Fixture fixture, Action<bool, string> assert)
        {
            try
            {
                var loaded = new HashSet<string> { HudKnownOwnerRegistration.NiceChatGuid };
                StockPartOwnershipRows.Begin(loaded, HudTheme.Hairline, false);
                // Hairline with Chat Coverage On draws the chat itself, even with NiceChat loaded.
                HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Chat ? HudSurfaceMode.On : HudSurfaceMode.Auto;
                HudSurfaceOwnership.Resolve();
                NativeSettingsRegistry registry = Builtins();
                HudSettingsControl chat = Find(registry, ChatIdleId);
                string own = OwnHelpOf(ChatIdleId);
                string named = "Minimal is off while NiceChat runs the chat.";
                assert(chat.Description == own,
                    "C2-HELP-LIVE: Hairline with Chat Coverage On shows the chat row's own help while NiceChat is loaded.");

                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                assert(ReferenceEquals(chat, Find(registry, ChatIdleId)) && chat.Description == named,
                    "C2-HELP-LIVE: after the switch to Vanilla the same row, read again, names NiceChat.");
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                assert(chat.Description == own,
                    "C2-HELP-LIVE: after the switch back to Hairline the same row, read again, shows its own help.");
            }
            finally
            {
                StockPartOwnershipRows.Reset();
            }
        }

        // The help line's frame loop over the real gate: it writes when the row changes or an ownership change marks it,
        // so a row that stays hovered shows the current text after the condition flips, and nothing rewrites otherwise.
        private static void HelpLineRewritesTheSameRowAfterAnOwnershipChange(Fixture fixture, Action<bool, string> assert)
        {
            Action marker = null;
            try
            {
                StockPartOwnershipRows.Begin(new HashSet<string> { HudKnownOwnerRegistration.NiceChatGuid }, HudTheme.Hairline, false);
                HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Chat ? HudSurfaceMode.On : HudSurfaceMode.Auto;
                HudSurfaceOwnership.Resolve();
                HudSettingsControl chat = Find(Builtins(), ChatIdleId);
                HudSettingsControl clock = Find(Builtins(), ClockFormatId);

                var gate = new NativeSettingsHelpGate();
                marker = gate.MarkDirty;
                HudSurfaceOwnership.OwnershipChanged += marker;
                string shown = null;
                int writes = 0;
                // One help-line frame: the row under the pointer, null for none.
                Action<HudSettingsControl> frame = row =>
                {
                    if (!gate.ShouldWrite(row))
                        return;
                    writes++;
                    shown = row != null ? row.Description : string.Empty;
                };

                string own = OwnHelpOf(ChatIdleId);
                frame(chat);
                assert(shown == own && writes == 1, "C2-HELP-FRAME: pointing at the row writes its current help.");
                for (int i = 0; i < 5; i++)
                    frame(chat);
                assert(writes == 1, "C2-HELP-FRAME: with nothing changed, the same row is not rewritten.");

                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                frame(chat);
                assert(shown == "Minimal is off while NiceChat runs the chat." && writes == 2,
                    "C2-HELP-FRAME: the same row, still pointed at, shows the NiceChat text after the switch to Vanilla.");
                frame(chat);
                assert(writes == 2, "C2-HELP-FRAME: the update is written once, not every frame.");

                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                frame(chat);
                assert(shown == own && writes == 3,
                    "C2-HELP-FRAME: the same row shows its own help again after the switch back to Hairline.");

                frame(clock);
                frame(clock);
                assert(writes == 4, "C2-HELP-FRAME: a different row writes once.");

                // A disabled help line clears its own text, so no row and no mark writes nothing; the next row writes once.
                gate.Reset();
                frame(null);
                frame(null);
                assert(writes == 4, "C2-HELP-FRAME: after a reset, no row writes nothing.");
                frame(chat);
                frame(chat);
                assert(writes == 5 && shown == own, "C2-HELP-FRAME: after a reset the next row writes once.");
            }
            finally
            {
                if (marker != null)
                    HudSurfaceOwnership.OwnershipChanged -= marker;
                StockPartOwnershipRows.Reset();
            }
        }

        private static void AThrowingDescriptionSourceFallsBackToTheFixedText(Fixture fixture, Action<bool, string> assert)
        {
            var warnings = new List<string>();
            Y4NGZCore.Modules.ModuleDiagnostics.ResetForTests();
            Y4NGZCore.Modules.ModuleDiagnostics.WarningSink = warnings.Add;
            try
            {
                var row = new HudSettingsToggle("y4ngz.test.throwing-help", "Throwing help", "Fixed text.", true, () => true, _ => { });
                int reads = 0;
                row.DescriptionSource = () =>
                {
                    reads++;
                    throw new InvalidOperationException("source failed");
                };
                bool fixedText = true;
                for (int i = 0; i < 5; i++)
                    fixedText &= row.Description == "Fixed text.";
                assert(fixedText && reads == 5 && warnings.Count == 1,
                    "C2-HELP-THROW: a throwing description source answers the fixed text every time, with one warning for the control.");

                var registry = new NativeSettingsRegistry();
                registry.Register("Test", row);
                assert(registry.Count == 1 && registry.ControlAt(0).Description == "Fixed text.",
                    "C2-HELP-THROW: a throwing description source does not stop the row registering.");

                var other = new HudSettingsToggle("y4ngz.test.null-help", "Null help", "Own text.", true, () => true, _ => { })
                {
                    DescriptionSource = () => null
                };
                assert(other.Description == "Own text.", "C2-HELP-THROW: a source that answers null leaves the fixed text.");
            }
            finally
            {
                Y4NGZCore.Modules.ModuleDiagnostics.ResetForTests();
            }
        }

        // The rows whose help a mod's presence changes: every row it takes over, and no other.
        private static string[] HelpRowsTakenOverBy(string guid)
        {
            if (guid == HudKnownOwnerRegistration.LethalHudGuid)
                return new[] { NativeSettingsRegistry.PresetId, ChatIdleId, ClockOutsideId, ClockInsideId, ClockFormatId, FeedbackId };
            if (guid == HudKnownOwnerRegistration.NiceChatGuid)
                return new[] { ChatIdleId };
            if (guid == ClockOwnership.BetterClockGuid || guid == ClockOwnership.GeneralImprovementsGuid)
                return new[] { ClockOutsideId, ClockInsideId, ClockFormatId };
            return new[] { FeedbackId };
        }

        private static class HelpVrSession
        {
            public static bool InVR { get; set; }
        }
    }
}
