using System;
using System.IO;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (K1): the two <c>[Scan]</c> keys and their settings rows; #1523 (K2) row K2-G1: the Threat Tags and Pin On
    /// Hold keys and their rows after K1's. Drives the real <see cref="ScanSettings"/> and the production built-in rows
    /// over a real ConfigFile (the fixture's, as <c>BindConfig</c> is process-once); how the overlay reads the keys per
    /// frame is engine-bound and not linked here.
    /// </summary>
    internal static class ScanSettingsRows
    {
        private const string SweepId = "y4ngz.ui.scan-sweep-reveal";
        private const string DistanceId = "y4ngz.ui.scan-show-distance";
        private const string ThreatId = "y4ngz.ui.scan-threat-tags";
        private const string PinId = "y4ngz.ui.scan-pin-on-hold";

        internal static void Run(Action<bool, string> assert)
        {
            TheKeysDefaultOnAndTheRowsReadAndWriteThem(assert);
            ThreatAndPinKeysDefaultOnAndTheRowsFollowK1(assert);
        }

        private static void TheKeysDefaultOnAndTheRowsReadAndWriteThem(Action<bool, string> assert)
        {
            string directory = Path.Combine(
                Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath(),
                "GlobalUiToggleRegression-scan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                ScanSettings.BindConfig(new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false));
                ConfigEntry<bool> sweep = ScanSettings.SweepReveal;
                ConfigEntry<bool> distance = ScanSettings.ShowDistance;
                assert(sweep != null && sweep.Definition.Section == "Scan" && sweep.Definition.Key == "Sweep Reveal" && (bool)sweep.DefaultValue,
                    "K1-G1: [Scan] Sweep Reveal exists and defaults to true.");
                assert(distance != null && distance.Definition.Section == "Scan" && distance.Definition.Key == "Show Distance" && (bool)distance.DefaultValue,
                    "K1-G1: [Scan] Show Distance exists and defaults to true.");

                var registry = new NativeSettingsRegistry();
                NativeHudSettingsBuiltins.Register(registry);
                int sweepAt = -1;
                int distanceAt = -1;
                // #1882 (S1): the page orders sections and rows by its own list, not by registration.
                int latestOtherSection = -1;
                for (int i = 0; i < registry.Count; i++)
                {
                    string id = registry.ControlAt(i).Id;
                    if (id == SweepId)
                        sweepAt = i;
                    else if (id == DistanceId)
                        distanceAt = i;
                    if (registry.SectionAt(i) != NativeSettingsPageOrder.Scan)
                        latestOtherSection = Math.Max(latestOtherSection, NativeSettingsPageOrder.SectionRank(registry.SectionAt(i)));
                }

                var sweepRow = sweepAt < 0 ? null : registry.ControlAt(sweepAt) as HudSettingsToggle;
                var distanceRow = distanceAt < 0 ? null : registry.ControlAt(distanceAt) as HudSettingsToggle;
                assert(sweepRow != null && sweepRow.Label == "Reveal tags in a sweep" && sweepRow.DefaultValue
                    && distanceRow != null && distanceRow.Label == "Show distance" && distanceRow.DefaultValue,
                    "K1-G1: the Scan page has Reveal tags in a sweep and Show distance toggles that default on.");
                if (sweepRow == null || distanceRow == null)
                    return;

                assert(registry.SectionAt(sweepAt) == "Scan" && registry.SectionAt(distanceAt) == "Scan",
                    "K1-G1: both rows sit in the Scan section.");
                int sweepRank = NativeSettingsPageOrder.RowRank(NativeSettingsPageOrder.Scan, SweepId);
                int distanceRank = NativeSettingsPageOrder.RowRank(NativeSettingsPageOrder.Scan, DistanceId);
                assert(sweepRank >= 0 && sweepRank < distanceRank
                        && NativeSettingsPageOrder.SectionRank(NativeSettingsPageOrder.Scan) > latestOtherSection,
                    $"K1-G1: on the page Reveal tags in a sweep comes before Show distance, and the Scan section after every other built-in section (ranks {sweepRank}, {distanceRank}).");

                bool sweepOriginal = sweep.Value;
                bool distanceOriginal = distance.Value;
                try
                {
                    sweepRow.Commit(false);
                    assert(!sweep.Value && !ScanSettings.SweepRevealEnabled && !sweepRow.Read() && distance.Value && distanceRow.Read(),
                        "K1-G1: the Reveal tags in a sweep row writes only [Scan] Sweep Reveal and the sweep reads it as off.");
                    distanceRow.Commit(false);
                    assert(!distance.Value && !ScanSettings.ShowDistanceEnabled && !distanceRow.Read(),
                        "K1-G1: the Show distance row writes [Scan] Show Distance and the tags read it as off.");
                    sweepRow.Commit(true);
                    distanceRow.Commit(true);
                    assert(sweep.Value && distance.Value && ScanSettings.SweepRevealEnabled && ScanSettings.ShowDistanceEnabled
                        && sweepRow.Read() && distanceRow.Read(),
                        "K1-G1: switching both rows back on turns the sweep and the distance on again.");
                }
                finally
                {
                    sweep.Value = sweepOriginal;
                    distance.Value = distanceOriginal;
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        // K2-G1: [Scan] Threat Tags and Pin On Hold default on, and their rows follow K1's two and read and write them.
        private static void ThreatAndPinKeysDefaultOnAndTheRowsFollowK1(Action<bool, string> assert)
        {
            string directory = Path.Combine(
                Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath(),
                "GlobalUiToggleRegression-scan-k2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                ScanSettings.BindConfig(new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false));
                ConfigEntry<bool> threat = ScanSettings.ThreatTags;
                ConfigEntry<bool> pin = ScanSettings.PinOnHold;
                assert(threat != null && threat.Definition.Section == "Scan" && threat.Definition.Key == "Threat Tags" && (bool)threat.DefaultValue,
                    "K2-G1: [Scan] Threat Tags exists and defaults to true.");
                assert(pin != null && pin.Definition.Section == "Scan" && pin.Definition.Key == "Pin On Hold" && (bool)pin.DefaultValue,
                    "K2-G1: [Scan] Pin On Hold exists and defaults to true.");
                if (threat == null || pin == null)
                    return;

                var registry = new NativeSettingsRegistry();
                NativeHudSettingsBuiltins.Register(registry);
                int sweepAt = -1;
                int distanceAt = -1;
                int threatAt = -1;
                int pinAt = -1;
                int latestOtherSection = -1;
                for (int i = 0; i < registry.Count; i++)
                {
                    string id = registry.ControlAt(i).Id;
                    if (id == SweepId)
                        sweepAt = i;
                    else if (id == DistanceId)
                        distanceAt = i;
                    else if (id == ThreatId)
                        threatAt = i;
                    else if (id == PinId)
                        pinAt = i;
                    if (registry.SectionAt(i) != NativeSettingsPageOrder.Scan)
                        latestOtherSection = Math.Max(latestOtherSection, NativeSettingsPageOrder.SectionRank(registry.SectionAt(i)));
                }

                var threatRow = threatAt < 0 ? null : registry.ControlAt(threatAt) as HudSettingsToggle;
                var pinRow = pinAt < 0 ? null : registry.ControlAt(pinAt) as HudSettingsToggle;
                assert(threatRow != null && threatRow.Label == "Mark creature tags" && threatRow.DefaultValue
                    && pinRow != null && pinRow.Label == "Hold scan to pin scrap" && pinRow.DefaultValue,
                    "K2-G1: the Scan page has Mark creature tags and Hold scan to pin scrap toggles that default on.");
                if (threatRow == null || pinRow == null)
                    return;

                assert(registry.SectionAt(threatAt) == "Scan" && registry.SectionAt(pinAt) == "Scan",
                    "K2-G1: both rows sit in the Scan section.");
                // #1882 (S1): page order, not registration order.
                int[] ranks =
                {
                    NativeSettingsPageOrder.RowRank(NativeSettingsPageOrder.Scan, SweepId),
                    NativeSettingsPageOrder.RowRank(NativeSettingsPageOrder.Scan, DistanceId),
                    NativeSettingsPageOrder.RowRank(NativeSettingsPageOrder.Scan, ThreatId),
                    NativeSettingsPageOrder.RowRank(NativeSettingsPageOrder.Scan, PinId),
                };
                assert(sweepAt >= 0 && distanceAt >= 0 && ranks[0] >= 0 && ranks[0] < ranks[1] && ranks[1] < ranks[2] && ranks[2] < ranks[3]
                        && NativeSettingsPageOrder.SectionRank(NativeSettingsPageOrder.Scan) > latestOtherSection,
                    $"K2-G1: the Scan rows read Reveal tags in a sweep, Show distance, Mark creature tags, Hold scan to pin scrap, and the Scan section follows every other built-in section on the page (ranks {string.Join(", ", ranks)}).");

                bool threatOriginal = threat.Value;
                bool pinOriginal = pin.Value;
                try
                {
                    threatRow.Commit(true);
                    pinRow.Commit(true);
                    threatRow.Commit(false);
                    assert(!threat.Value && !ScanSettings.ThreatTagsEnabled && !threatRow.Read() && pin.Value && pinRow.Read(),
                        "K2-G1: the Mark creature tags row writes only [Scan] Threat Tags and the tags read it as off.");
                    pinRow.Commit(false);
                    assert(!pin.Value && !ScanSettings.PinOnHoldEnabled && !pinRow.Read(),
                        "K2-G1: the Hold scan to pin scrap row writes [Scan] Pin On Hold and hold-to-pin reads it as off.");
                    threatRow.Commit(true);
                    pinRow.Commit(true);
                    assert(threat.Value && pin.Value && ScanSettings.ThreatTagsEnabled && ScanSettings.PinOnHoldEnabled
                        && threatRow.Read() && pinRow.Read(),
                        "K2-G1: switching both rows back on turns threat tags and hold-to-pin on again.");
                }
                finally
                {
                    threat.Value = threatOriginal;
                    pin.Value = pinOriginal;
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
