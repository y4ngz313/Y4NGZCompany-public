using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using GameNetcodeStuff;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 C2: the stock-level features that step aside for another mod's surface under the Vanilla HUD theme too,
    /// and the two Hairline ownership rules (F13, way A), over the runtime's real registrations and Core's resolver.
    /// The C2 rows use only APIs that exist on base d920c743 (the gate classes, the registrations, PluginLoadedProbe and
    /// UiThemeState). #1882 C4: the vitals rows (C4-VA*) also install an Oxygen meter reader and the registration's
    /// yield hook, which are new in C4, so since C4 this file no longer builds on an older base.
    /// </summary>
    internal static class ThirdPartyStepAsideRows
    {
        private const string LethalHud = "LethalHUD";
        private const string Oxygen = "consequential.Oxygen";
        private const string InsanityDisplay = "InsanityDisplay.Confusified.com.GitHub";
        private const string ReservedItemSlotCore = "FlipMods.ReservedItemSlotCore";

        internal static void Run(Action<bool, string> assert)
        {
            BindClockSettings();
            ConfigFile formatConfig = ClockFormatSettings.Format.ConfigFile;
            ConfigFile visibilityConfig = ClockVisibilitySettings.Outside.ConfigFile;
            bool saveFormat = formatConfig.SaveOnConfigSet;
            bool saveVisibility = visibilityConfig.SaveOnConfigSet;
            ClockFormat format = ClockFormatSettings.Format.Value;
            ClockOutsideMode outside = ClockVisibilitySettings.Outside.Value;
            bool inside = ClockVisibilitySettings.InsideFacility.Value;
            formatConfig.SaveOnConfigSet = false;
            visibilityConfig.SaveOnConfigSet = false;
            TestThemePackages.InstallCustomThemes();
            try
            {
                ClockFormatSettings.Format.Value = ClockFormat.TwentyFourHour;
                ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Always;
                ClockVisibilitySettings.InsideFacility.Value = true;
                NoModKeepsEveryGateOn(assert);
                ScanModsStopTheScanTintUnderVanilla(assert);
                ClockModsStopTheClockFormatAndVisibilityUnderVanilla(assert);
                LethalHudLeavesNotificationsToHairline(assert);
                HairlineDrawsTheMeterModsInItsVitals(assert);
            }
            finally
            {
                ClockFormatSettings.Format.Value = format;
                ClockVisibilitySettings.Outside.Value = outside;
                ClockVisibilitySettings.InsideFacility.Value = inside;
                formatConfig.SaveOnConfigSet = saveFormat;
                visibilityConfig.SaveOnConfigSet = saveVisibility;
                UiThemeState.ResetForTests();
                HudSurfaceOwnership.ResetForTests();
            }
        }

        // Control: with none of these mods loaded every gate keeps its base answer in both themes.
        private static void NoModKeepsEveryGateOn(Action<bool, string> assert)
        {
            var outsidePlayer = new PlayerControllerB { isInsideFactory = false };
            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                Begin(new HashSet<string>(), theme, false);
                assert(StockScanTintGate.MayTint
                    && ClockFormatSettings.Effective == ClockFormat.TwentyFourHour
                    && ClockVisibilitySettings.Resolve(false, outsidePlayer),
                    $"C2-SA0: under {theme} with no HUD mod loaded the scan tint, the 24-hour clock and Outside Always stay on.");
            }

            assert(StatusTextCoverageGate.NotificationQueueActive && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals),
                "C2-SA0: under Hairline with no HUD mod loaded Y4NGZUI keeps Notifications and Vitals.");
        }

        private static void ScanModsStopTheScanTintUnderVanilla(Action<bool, string> assert)
        {
            foreach (string scanMod in new[] { ScanKnownOwnerRegistration.ScanTweaksGuid, ScanKnownOwnerRegistration.BetterItemScanGuid })
            {
                Begin(new HashSet<string> { scanMod }, HudTheme.Vanilla, false);
                assert(HudSurfaceOwnership.OwnerOf(HudSurface.Scan) == HudSurfaceOwner.Stock && !StockScanTintGate.MayTint,
                    $"C2-SA1: under Vanilla the stock scan stays the stock HUD's, but the colour preset must not tint {scanMod}'s scan.");
                Begin(new HashSet<string> { scanMod }, HudTheme.Hairline, false);
                assert(!StockScanTintGate.MayTint,
                    $"C2-SA1: under Hairline {scanMod}'s scan stays untinted as before.");
            }
        }

        private static void ClockModsStopTheClockFormatAndVisibilityUnderVanilla(Action<bool, string> assert)
        {
            var outsidePlayer = new PlayerControllerB { isInsideFactory = false };
            var insidePlayer = new PlayerControllerB { isInsideFactory = true };
            var owners = new[]
            {
                (Name: "LCBetterClock", Loaded: ClockOwnership.BetterClockGuid, GiOption: false),
                (Name: "LethalHUD", Loaded: LethalHud, GiOption: false),
                (Name: "GeneralImprovements with its clock option on", Loaded: ClockOwnership.GeneralImprovementsGuid, GiOption: true),
            };
            foreach (var owner in owners)
            {
                Begin(new HashSet<string> { owner.Loaded }, HudTheme.Vanilla, owner.GiOption);
                assert(HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock
                    && ClockFormatSettings.Effective == ClockFormat.TwelveHour,
                    $"C2-SA2: under Vanilla the 24-hour Clock Format must leave {owner.Name}'s clock text alone.");
                assert(!ClockVisibilitySettings.Resolve(false, outsidePlayer) && !ClockVisibilitySettings.Resolve(false, insidePlayer)
                    && ClockVisibilitySettings.Resolve(true, outsidePlayer),
                    $"C2-SA3: under Vanilla Outside Always and Inside Facility must not force {owner.Name}'s clock on.");
            }

            // GeneralImprovements without its clock option does not draw the clock, so both settings stay on.
            Begin(new HashSet<string> { ClockOwnership.GeneralImprovementsGuid }, HudTheme.Vanilla, false);
            assert(ClockFormatSettings.Effective == ClockFormat.TwentyFourHour && ClockVisibilitySettings.Resolve(false, outsidePlayer),
                "C2-SA2: GeneralImprovements with its clock options off must leave the Clock Format and visibility on.");
        }

        // #1882 F13: LethalHUD draws no tips, notices or status effects, so Hairline keeps Notifications beside it.
        private static void LethalHudLeavesNotificationsToHairline(Action<bool, string> assert)
        {
            Begin(new HashSet<string> { LethalHud }, HudTheme.Hairline, false);
            assert(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Notifications) && StatusTextCoverageGate.NotificationQueueActive
                && HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty(LethalHud)
                && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.ThirdParty(LethalHud),
                "C2-F13: under Hairline LethalHUD keeps Chat and Clock, and Hairline keeps the tips and notices.");

            Begin(new HashSet<string> { ReservedItemSlotCore }, HudTheme.Hairline, false);
            assert(StatusTextCoverageGate.HandsFullNoticeActive,
                "C2-F13: with the hotbar yielded and LethalHUD absent, the stock HANDS FULL route stays ours.");
        }

        // #1882 C4: Hairline draws Oxygen's and InsanityDisplay's meters as bars in its own vitals, so it keeps the vitals
        // beside them. Only an Oxygen reader that cannot bind hands the vitals to Oxygen (C2's safety net, now a fallback).
        private static void HairlineDrawsTheMeterModsInItsVitals(Action<bool, string> assert)
        {
            OxygenMeterReader shared = OxygenMeterReader.Shared;
            try
            {
                OneOxygenFallbackRuleAndNoInsanityDisplayRule(assert);
                HairlineKeepsTheVitalsWhileTheOxygenReaderBinds(assert);
                AnUnboundOxygenReaderHandsTheVitalsToOxygen(assert);
                EladsHudAndLethalHudStillWinTheVitals(assert);
                TheOxygenConditionFailsClosed(assert);
            }
            finally
            {
                OxygenMeterReader.Shared = shared;
            }
        }

        private static void OneOxygenFallbackRuleAndNoInsanityDisplayRule(Action<bool, string> assert)
        {
            var vitals = new List<string>();
            bool oxygenConditioned = false;
            foreach (HudKnownOwnerRegistration.YieldRule rule in HudKnownOwnerRegistration.Rules)
            {
                if (rule.Surface != HudSurface.Vitals)
                    continue;
                vitals.Add(rule.Owner);
                oxygenConditioned |= rule.Owner == Oxygen && rule.OnlyWhen != null;
            }

            assert(string.Join(", ", vitals) == HudKnownOwnerRegistration.EladsHudGuid + ", " + LethalHud + ", " + Oxygen
                && oxygenConditioned,
                $"C4-VA0: the Vitals rules are EladsHUD, LethalHUD, then one conditioned Oxygen rule, and none for InsanityDisplay "
                + $"(got {string.Join(", ", vitals)}).");
        }

        private static void HairlineKeepsTheVitalsWhileTheOxygenReaderBinds(Action<bool, string> assert)
        {
            int oxygenRule = OxygenVitalsRuleIndex();
            foreach (string[] mods in MeterModSets)
            {
                string name = string.Join(" + ", mods);
                var oxygen = new OxygenReaderProbe(typeof(FakeOxygenInit));
                OxygenMeterReader.Shared = oxygen.Reader;
                var yielded = new List<int>();
                Begin(new HashSet<string>(mods), HudTheme.Hairline, false, yielded.Add);
                assert(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals)
                    && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock,
                    $"C4-VA1: under Hairline with {name} loaded and the Oxygen reader bound, Hairline keeps the vitals and draws "
                    + "the meter itself.");
                assert(!yielded.Contains(oxygenRule) && oxygen.Warnings.Count == 0,
                    $"C4-VA3: with {name} loaded and the Oxygen reader bound, the Oxygen Vitals rule never yields, so the runtime "
                    + "logs no 'UI coverage 'Vitals' yields to' line for it, and nothing warns.");

                Begin(new HashSet<string>(mods), HudTheme.Vanilla, false, yielded.Add);
                assert(HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock
                    && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock,
                    $"C4-VA5: under Vanilla with {name} loaded the vitals stay the stock HUD's, and no third party owns them.");
            }

            // InsanityDisplay gets no rule, and Oxygen's fallback needs Oxygen loaded: an unbound reader changes neither.
            var unbound = new OxygenReaderProbe(null);
            OxygenMeterReader.Shared = unbound.Reader;
            Begin(new HashSet<string> { InsanityDisplay }, HudTheme.Hairline, false);
            bool insanityOnly = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals);
            Begin(new HashSet<string>(), HudTheme.Hairline, false);
            assert(insanityOnly && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals),
                "C4-VA1: under Hairline with only InsanityDisplay, or with neither Oxygen nor InsanityDisplay loaded, Hairline draws "
                + "the vitals whatever the Oxygen reader's state.");
        }

        private static void AnUnboundOxygenReaderHandsTheVitalsToOxygen(Action<bool, string> assert)
        {
            int oxygenRule = OxygenVitalsRuleIndex();
            foreach (string[] mods in MeterModSets)
            {
                if (Array.IndexOf(mods, Oxygen) < 0)
                    continue;

                string name = string.Join(" + ", mods);
                var oxygen = new OxygenReaderProbe(null);
                OxygenMeterReader.Shared = oxygen.Reader;
                var yielded = new List<int>();
                Begin(new HashSet<string>(mods), HudTheme.Hairline, false, yielded.Add);
                HudSurfaceOwnership.Resolve();
                assert(HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.ThirdParty(Oxygen)
                    && yielded.Contains(oxygenRule),
                    $"C4-VA2: under Hairline with {name} loaded and the Oxygen reader unbound, Oxygen owns the vitals so its own "
                    + "meter shows, and the yield is announced.");

                Begin(new HashSet<string>(mods), HudTheme.Vanilla, false);
                assert(HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock
                    && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Vitals) == HudSurfaceOwner.ThirdParty(Oxygen),
                    $"C4-VA5: under Vanilla with {name} loaded and the Oxygen reader unbound, the vitals stay the stock HUD's and "
                    + "the fallback still names Oxygen as their third party, as C2 did.");
                assert(oxygen.Warnings.Count == 1,
                    $"C4-VA2: across three resolves in both themes the unbound Oxygen reader warns exactly once "
                    + $"(got {oxygen.Warnings.Count}).");
            }
        }

        private static void EladsHudAndLethalHudStillWinTheVitals(Action<bool, string> assert)
        {
            foreach (string winner in new[] { HudKnownOwnerRegistration.EladsHudGuid, LethalHud })
            {
                foreach (bool bound in new[] { true, false })
                {
                    OxygenMeterReader.Shared = new OxygenReaderProbe(bound ? typeof(FakeOxygenInit) : null).Reader;
                    Begin(new HashSet<string> { winner, Oxygen, InsanityDisplay }, HudTheme.Hairline, false);
                    assert(HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.ThirdParty(winner),
                        $"C4-VA4: under Hairline with {winner}, Oxygen and InsanityDisplay loaded (Oxygen reader "
                        + $"{(bound ? "bound" : "unbound")}), {winner} still owns the vitals.");
                }
            }
        }

        private static void TheOxygenConditionFailsClosed(Action<bool, string> assert)
        {
            var throwing = new HudKnownOwnerRegistration.YieldRule(
                HudSurface.Vitals, Oxygen, null, () => throw new InvalidOperationException("reader unavailable"));
            var unconditioned = new HudKnownOwnerRegistration.YieldRule(HudSurface.Vitals, Oxygen, null);
            assert(!HudKnownOwnerRegistration.OnlyWhenHolds(throwing) && HudKnownOwnerRegistration.OnlyWhenHolds(unconditioned),
                "C4-VA6: a throwing rule condition counts as not loaded, and a rule without one is decided by its owner alone.");

            OxygenMeterReader.Shared = null;
            Begin(new HashSet<string> { Oxygen }, HudTheme.Hairline, false);
            assert(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals),
                "C4-VA6: with no Oxygen reader installed the Oxygen fallback never holds, so Hairline keeps the vitals.");
        }

        private static readonly string[][] MeterModSets =
        {
            new[] { Oxygen },
            new[] { InsanityDisplay },
            new[] { Oxygen, InsanityDisplay },
        };

        private static int OxygenVitalsRuleIndex()
        {
            for (int i = 0; i < HudKnownOwnerRegistration.Rules.Length; i++)
            {
                if (HudKnownOwnerRegistration.Rules[i].Surface == HudSurface.Vitals && HudKnownOwnerRegistration.Rules[i].Owner == Oxygen)
                    return i;
            }
            return -1;
        }

        private static void Begin(HashSet<string> loaded, HudTheme theme, bool generalImprovementsClockOption, Action<int> yielded = null)
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudSurfaceOwnership.PluginLoadedProbe = loaded.Contains;
            HudKnownOwnerRegistration.RegisterKnownOwners(index => loaded.Contains(HudKnownOwnerRegistration.Rules[index].Owner), yielded);
            ClockOwnership.RegisterKnownOwners(() => ClockOwnership.GeneralImprovementsActive(
                loaded.Contains(ClockOwnership.GeneralImprovementsGuid), generalImprovementsClockOption, false));
            ScanKnownOwnerRegistration.RegisterKnownOwners();
            UiThemeState.PublishHudTheme(theme);
            HudSurfaceOwnership.Resolve();
        }

        private static void BindClockSettings()
        {
            if (ClockFormatSettings.Format != null && ClockVisibilitySettings.Outside != null)
                return;

            var config = new ConfigFile(Path.Combine(Path.GetTempPath(), "ThirdPartyStepAsideRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            {
                SaveOnConfigSet = false,
            };
            ClockFormatSettings.BindConfig(config);
            ClockVisibilitySettings.BindConfig(config);
        }
    }
}
