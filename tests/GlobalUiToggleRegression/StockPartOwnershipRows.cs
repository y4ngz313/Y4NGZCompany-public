using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 C2: the stock parts another mod draws (HudKnownOwnerRegistration.StockPartRules), LethalHUD's whole preset
    /// tint off, the scan marker fade and Core's ThirdPartyOwnerOf over the runtime's registrations. Loaded plugins are a
    /// GUID set behind both Core's probe and the stock-part probe. The tint pass, the pulses and the help lines run in
    /// MonoBehaviours and rows that need the engine, so these rows drive the decisions they read.
    /// </summary>
    internal static class StockPartOwnershipRows
    {
        private const string LethalHud = HudKnownOwnerRegistration.LethalHudGuid;
        private const string PlayerHudTweaks = HudKnownOwnerRegistration.PlayerHudTweaksGuid;
        private const string InsanityDisplay = HudKnownOwnerRegistration.InsanityDisplayGuid;
        private const string Oxygen = HudKnownOwnerRegistration.OxygenGuid;
        private const string NiceChat = HudKnownOwnerRegistration.NiceChatGuid;
        private const string ReservedItemSlotCore = "FlipMods.ReservedItemSlotCore";

        private static readonly HudSurface[] Surfaces = Enum.GetValues<HudSurface>();
        private static readonly StockPart[] Parts = Enum.GetValues<StockPart>();

        internal static void Run(Action<bool, string> assert)
        {
            TestThemePackages.InstallCustomThemes();
            try
            {
                ThirdPartyOwnerFollowsTheThemedOwnerAndNamesTheVanillaOne(assert);
                TintSkipsThePartsEachModDraws(assert);
                LethalHudTurnsTheWholePresetTintOffWithoutRewritingSettings(assert);
                ScanMarkerFadeStepsAside(assert);
                WeightPulseStepsAside(assert);
                LethalHudKeepsTheStockHandsFullNotice(assert);
                WithoutAProbeNothingIsForeignAndNothingLatches(assert);
            }
            finally
            {
                Reset();
            }
        }

        private static void ThirdPartyOwnerFollowsTheThemedOwnerAndNamesTheVanillaOne(Action<bool, string> assert)
        {
            var loadedSets = new[]
            {
                new string[0],
                new[] { LethalHud },
                new[] { NiceChat },
                new[] { LethalHud, NiceChat },
                new[] { ScanKnownOwnerRegistration.ScanTweaksGuid },
                new[] { ClockOwnership.BetterClockGuid },
                new[] { Oxygen, InsanityDisplay },
            };
            foreach (string[] set in loadedSets)
            {
                string name = set.Length == 0 ? "no HUD mod" : string.Join(" + ", set);
                Begin(new HashSet<string>(set), HudTheme.Hairline, false);
                foreach (HudSurface surface in Surfaces)
                {
                    HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(surface);
                    HudSurfaceOwner expected = owner.Kind == HudSurfaceOwnerKind.ThirdParty ? owner : HudSurfaceOwner.Stock;
                    assert(HudSurfaceOwnership.ThirdPartyOwnerOf(surface) == expected
                        && HudKnownOwnerRegistration.PresetTintOwnerOf(surface) == owner,
                        $"C2-TP1: under Hairline with {name}, {surface}'s third-party owner must be OwnerOf's when that is a "
                        + "third party, else Stock, and the tint owner must be OwnerOf exactly.");
                }

                Begin(new HashSet<string>(set), HudTheme.Vanilla, false);
                foreach (HudSurface surface in Surfaces)
                {
                    assert(HudSurfaceOwnership.OwnerOf(surface) == HudSurfaceOwner.Stock,
                        $"C2-TP1: under Vanilla with {name}, {surface} must stay the stock HUD's.");
                }
            }

            Begin(new HashSet<string> { LethalHud, NiceChat }, HudTheme.Vanilla, false);
            assert(HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty(LethalHud)
                && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.ControlTips) == HudSurfaceOwner.Stock
                && HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.ControlTips) == HudSurfaceOwner.Stock,
                "C2-TP1: under Vanilla the first loaded registered owner names the chat, and control tips keep the stock HUD.");

            foreach (bool generalImprovements in new[] { false, true })
            {
                Begin(new HashSet<string> { generalImprovements ? ClockOwnership.GeneralImprovementsGuid : ClockOwnership.BetterClockGuid },
                    HudTheme.Vanilla, generalImprovements);
                assert(HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.Clock).Kind == HudSurfaceOwnerKind.ThirdParty,
                    $"C2-TP2: under Vanilla the colour preset must not tint {(generalImprovements ? "GeneralImprovements' (clock option on)" : "LCBetterClock's")} clock.");
            }

            Begin(new HashSet<string> { ClockOwnership.GeneralImprovementsGuid }, HudTheme.Vanilla, false);
            assert(HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock,
                "C2-TP2: GeneralImprovements with its clock options off leaves the clock to the colour preset.");
        }

        private static void TintSkipsThePartsEachModDraws(Action<bool, string> assert)
        {
            var cases = new[]
            {
                (Mod: PlayerHudTweaks, Foreign: new[] { StockPart.Weight, StockPart.SprintMeter, StockPart.SelfRed }),
                (Mod: InsanityDisplay, Foreign: new[] { StockPart.SprintMeter, StockPart.InsanityMeter }),
                (Mod: Oxygen, Foreign: new[] { StockPart.SprintMeter, StockPart.OxygenMeter }),
                (Mod: NiceChat, Foreign: new[] { StockPart.Chat }),
            };
            foreach (var c in cases)
            {
                Begin(new HashSet<string> { c.Mod }, HudTheme.Vanilla, false);
                foreach (StockPart part in Parts)
                {
                    bool foreign = Array.IndexOf(c.Foreign, part) >= 0;
                    assert(HudKnownOwnerRegistration.IsStockPartForeign(part) == foreign
                        && HudKnownOwnerRegistration.MayPresetTint(part) == !foreign,
                        $"C2-PT1: with {c.Mod} the colour preset {(foreign ? "must not tint" : "keeps tinting")} {part}.");
                }

                assert(HudKnownOwnerRegistration.AnyStockPartForeign && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud,
                    $"C2-PT1: {c.Mod} turns only its own parts off, never the whole preset tint.");
            }

            Begin(new HashSet<string>(), HudTheme.Vanilla, false);
            bool anyForeign = false;
            foreach (StockPart part in Parts)
                anyForeign |= HudKnownOwnerRegistration.IsStockPartForeign(part) || !HudKnownOwnerRegistration.MayPresetTint(part);
            assert(!anyForeign && !HudKnownOwnerRegistration.AnyStockPartForeign
                && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud,
                "C2-PT1: with no HUD mod loaded every stock part takes the colour preset as on base.");
        }

        // Decision [a]: while LethalHUD is loaded the Vanilla theme looks as on the Vanilla preset; the saved preset and
        // HUD theme stay as the player left them.
        private static void LethalHudTurnsTheWholePresetTintOffWithoutRewritingSettings(Action<bool, string> assert)
        {
            foreach (HudColorPreset preset in Enum.GetValues<HudColorPreset>())
            {
                if (!StockTintPolicy.Tints(preset))
                    continue;

                Begin(new HashSet<string>(), HudTheme.Vanilla, false);
                UiThemeState.Publish(preset);
                bool tintsWithout = StockTintPolicy.Tints(UiThemeState.CurrentPreset)
                    && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud;

                Begin(new HashSet<string> { LethalHud }, HudTheme.Vanilla, false);
                UiThemeState.Publish(preset);
                bool tintsWith = StockTintPolicy.Tints(UiThemeState.CurrentPreset)
                    && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud;
                assert(tintsWithout && !tintsWith,
                    $"C2-PT2: under Vanilla the {preset} preset tints the stock HUD, but not while LethalHUD is loaded.");
                assert(UiThemeState.RequestedPreset == preset && UiThemeState.CurrentPreset == preset
                    && UiThemeState.RequestedHudTheme == HudTheme.Vanilla && UiThemeState.CurrentHudTheme == HudTheme.Vanilla,
                    $"C2-PT2: LethalHUD must leave the saved {preset} preset and the Vanilla HUD theme as they are.");
            }
        }

        // Decision [b]: the scan marker fade steps aside while LethalHUD is loaded; the scan itself stays stock.
        private static void ScanMarkerFadeStepsAside(Action<bool, string> assert)
        {
            Begin(new HashSet<string>(), HudTheme.Vanilla, false);
            assert(StockScanTintGate.MayTint && StockScanTintGate.MayFade,
                "C2-SF1: with no HUD mod loaded the scan markers keep the colour preset and the fade.");

            Begin(new HashSet<string> { LethalHud }, HudTheme.Vanilla, false);
            assert(StockScanTintGate.MayTint && !StockScanTintGate.MayFade,
                "C2-SF1: with LethalHUD loaded the scan marker fade must step aside while the scan stays stock.");

            foreach (string scanMod in new[] { ScanKnownOwnerRegistration.ScanTweaksGuid, ScanKnownOwnerRegistration.BetterItemScanGuid })
            {
                Begin(new HashSet<string> { scanMod }, HudTheme.Vanilla, false);
                assert(!StockScanTintGate.MayTint && !StockScanTintGate.MayFade,
                    $"C2-SF1: under Vanilla {scanMod}'s scan gets neither the colour preset nor the fade.");
            }
        }

        private static void WeightPulseStepsAside(Action<bool, string> assert)
        {
            foreach (string mod in new[] { PlayerHudTweaks, LethalHud })
            {
                Begin(new HashSet<string> { mod }, HudTheme.Vanilla, false);
                assert(HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Weight),
                    $"C2-WP1: the weight pulse must leave {mod}'s weight counter alone.");
            }

            foreach (string mod in new[] { InsanityDisplay, Oxygen, NiceChat })
            {
                Begin(new HashSet<string> { mod }, HudTheme.Vanilla, false);
                assert(!HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Weight),
                    $"C2-WP1: {mod} does not draw the weight counter, so the weight pulse stays on.");
            }
        }

        // #1882 F13: Hairline keeps Notifications beside LethalHUD; only the stock HANDS FULL route yields to it.
        private static void LethalHudKeepsTheStockHandsFullNotice(Action<bool, string> assert)
        {
            Begin(new HashSet<string> { LethalHud, ReservedItemSlotCore }, HudTheme.Hairline, false);
            assert(StatusTextCoverageGate.NotificationQueueActive && !StatusTextCoverageGate.HandsFullNoticeActive,
                "C2-F13: with LethalHUD loaded Hairline keeps the notices, and the stock HANDS FULL text stays LethalHUD's.");
        }

        private static void WithoutAProbeNothingIsForeignAndNothingLatches(Action<bool, string> assert)
        {
            Reset();
            bool unprobed = !HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Weight)
                && !HudKnownOwnerRegistration.AnyStockPartForeign && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud;
            var loaded = new HashSet<string> { LethalHud };
            HudKnownOwnerRegistration.InstallStockPartProbe(loaded.Contains);
            assert(unprobed && HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Weight)
                && HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud,
                "C2-NP1: before the presence check is installed nothing is foreign, and a read then must not latch that answer.");
            HudKnownOwnerRegistration.InstallStockPartProbe(_ => throw new InvalidOperationException("probe unavailable"));
            assert(!HudKnownOwnerRegistration.AnyStockPartForeign && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud,
                "C2-NP1: a throwing presence check counts every mod as absent.");
        }

        // Loads exactly this GUID set behind both probes and publishes the theme; sibling rows (help lines) reuse it.
        internal static void Begin(HashSet<string> loaded, HudTheme theme, bool generalImprovementsClockOption)
        {
            Reset();
            HudSurfaceOwnership.PluginLoadedProbe = loaded.Contains;
            HudKnownOwnerRegistration.RegisterKnownOwners(index => loaded.Contains(HudKnownOwnerRegistration.Rules[index].Owner));
            ClockOwnership.RegisterKnownOwners(() => ClockOwnership.GeneralImprovementsActive(
                loaded.Contains(ClockOwnership.GeneralImprovementsGuid), generalImprovementsClockOption, false));
            ScanKnownOwnerRegistration.RegisterKnownOwners();
            HudKnownOwnerRegistration.InstallStockPartProbe(loaded.Contains);
            UiThemeState.PublishHudTheme(theme);
            HudSurfaceOwnership.Resolve();
        }

        internal static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudKnownOwnerRegistration.InstallStockPartProbe(null);
        }
    }
}
