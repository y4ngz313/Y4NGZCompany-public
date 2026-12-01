using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1614 (S5): the pickup and scan feedback Y4NGZUI took over from Upgrades. Drives the production
    /// <see cref="HudFeedbackCurve"/> and <see cref="HudPulseState"/> with explicit clock values, and the real
    /// config key and settings row. The Harmony hooks, the stock objects and the unscaled clock are engine-bound
    /// and need the game.
    /// </summary>
    internal static class HudFeedbackRows
    {
        private static readonly Vector3 BaseScale = new Vector3(1f, 1f, 1f);
        private static readonly Color BaseColor = new Color(0.4f, 0.5f, 0.6f, 1f);
        private static readonly Color Accent = new Color(1f, 0.5f, 0.1f, 1f);
        private static readonly Color White = new Color(0.9f, 0.95f, 1f, 1f);

        internal static void Run(Action<bool, string> assert)
        {
            WeightPulseStartsPeaksAndSettlesOnTheBase(assert);
            WeightCooldownBlocksASecondPulseThenAllowsIt(assert);
            ScrapPulsePicksBumpAndColorByTheThreshold(assert);
            ScrapPulsesSettleAfterTheirOwnDurations(assert);
            ScrapPulseNeedsABoxToHaveBeenWritten(assert);
            ScanFadeStartsAtZeroRisesMonotonicallyAndSettlesAtOne(assert);
            ADeactivatedMarkerNeverKeepsAFadeAlpha(assert);
            TurningFeedbackOffRestoresTheBaseAndFullAlpha(assert);
            AnotherWritersValueBecomesTheBaseThePulseRestores(assert);
            ARestartedPulseKeepsItsBase(assert);
            TheKeyDefaultsOnAndTheRowReadsAndWritesIt(assert);
        }

        private static bool Exact(Vector3 a, Vector3 b) => a.x.Equals(b.x) && a.y.Equals(b.y) && a.z.Equals(b.z);

        private static bool Exact(Color a, Color b) => a.r.Equals(b.r) && a.g.Equals(b.g) && a.b.Equals(b.b) && a.a.Equals(b.a);

        private static bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;

        private static void WeightPulseStartsPeaksAndSettlesOnTheBase(Action<bool, string> assert)
        {
            var pulse = new HudPulseState();
            pulse.Begin(BaseScale, BaseColor, HudFeedbackCurve.WeightBump, HudFeedbackCurve.WeightDuration, Accent, 0f);
            assert(pulse.Active, "FB-W1: Begin starts the pulse.");

            bool running = pulse.Step(BaseScale, BaseColor, 0f, out Vector3 start, out Color startColor);
            assert(running && Exact(start, BaseScale) && Exact(startColor, BaseColor),
                "FB-W1: at t=0 the pulse writes exactly the base scale and color.");

            running = pulse.Step(start, startColor, 0.11f, out Vector3 peak, out Color peakColor);
            Color expectedPeak = HudFeedbackCurve.LerpColor(BaseColor, Accent, HudFeedbackCurve.FlashStrength);
            assert(running && Near(peak.x, 1.08f) && Near(peak.y, 1.08f) && Near(peak.z, 1.08f),
                $"FB-W1: half-way the scale peaks at base x (1 + 0.08) (got {peak.x}).");
            assert(Near(peakColor.r, expectedPeak.r) && Near(peakColor.g, expectedPeak.g) && Near(peakColor.b, expectedPeak.b),
                "FB-W1: half-way the color is 35% toward the flash color.");

            running = pulse.Step(peak, peakColor, 0.2f, out Vector3 late, out _);
            assert(running && late.x < peak.x && late.x > 1f, "FB-W1: after the peak the scale falls back toward the base.");

            running = pulse.Step(late, BaseColor, HudFeedbackCurve.WeightDuration, out Vector3 end, out Color endColor);
            assert(!running && !pulse.Active && Exact(end, BaseScale) && Exact(endColor, BaseColor),
                "FB-W1: at 0.22 s the pulse reports done and writes exactly the base scale and color.");

            running = pulse.Step(end, endColor, 1f, out Vector3 after, out _);
            assert(!running && Exact(after, end), "FB-W1: a finished pulse writes nothing further.");
        }

        private static void WeightCooldownBlocksASecondPulseThenAllowsIt(Action<bool, string> assert)
        {
            assert(HudFeedbackCurve.CooldownElapsed(0f, -999f), "FB-W2: the first pulse is never blocked.");
            assert(!HudFeedbackCurve.CooldownElapsed(0.17f, 0f) && !HudFeedbackCurve.CooldownElapsed(0f, 0f),
                "FB-W2: a second pulse inside 0.18 s of the last is blocked.");
            assert(HudFeedbackCurve.CooldownElapsed(0.18f, 0f) && HudFeedbackCurve.CooldownElapsed(1f, 0f),
                "FB-W2: a second pulse from 0.18 s on is allowed.");
        }

        private static void ScrapPulsePicksBumpAndColorByTheThreshold(Action<bool, string> assert)
        {
            assert(Near(HudFeedbackCurve.ScrapBump(79), 0.06f) && Near(HudFeedbackCurve.ScrapBump(0), 0.06f),
                "FB-S1: scrap under 80 pulses with the 0.06 bump.");
            assert(Near(HudFeedbackCurve.ScrapBump(80), 0.10f) && Near(HudFeedbackCurve.ScrapBump(250), 0.10f),
                "FB-S1: scrap worth 80 or more pulses with the 0.10 bump.");
            assert(Exact(HudFeedbackCurve.ScrapFlash(79, Accent, White), White),
                "FB-S1: scrap under 80 flashes the palette's white.");
            assert(Exact(HudFeedbackCurve.ScrapFlash(80, Accent, White), Accent)
                && Exact(HudFeedbackCurve.ScrapFlash(145, Accent, White), Accent),
                "FB-S1: scrap worth 80 or more flashes the palette's accent.");
        }

        // A stock scan node's authored CanvasGroup alpha (v81 ScanObject root).
        private const float MarkerAlpha = 0.68f;

        // DisplayNewScrapFound advances nextBoxIndex only when it writes a box, and then bottomBoxIndex is that box.
        private static void ScrapPulseNeedsABoxToHaveBeenWritten(Action<bool, string> assert)
        {
            assert(HudFeedbackCurve.ScrapBoxWritten(0, 1) && HudFeedbackCurve.ScrapBoxWritten(2, 0),
                "FB-S3: a call that advanced nextBoxIndex (including the wrap 2 -> 0) wrote a box and pulses it.");
            assert(!HudFeedbackCurve.ScrapBoxWritten(1, 1) && !HudFeedbackCurve.ScrapBoxWritten(0, 0),
                "FB-S3: an early return leaves nextBoxIndex alone, so no box was written and the previous box must not pulse.");
        }

        private static void ScrapPulsesSettleAfterTheirOwnDurations(Action<bool, string> assert)
        {
            float bump = HudFeedbackCurve.ScrapBump(120);
            var value = new HudPulseState();
            var container = new HudPulseState();
            value.Begin(BaseScale, BaseColor, bump, HudFeedbackCurve.ScrapValueDuration, Accent, 0f);
            container.Begin(BaseScale, BaseColor, bump * HudFeedbackCurve.ContainerBumpFactor,
                HudFeedbackCurve.ContainerDuration, Accent, 0f);

            value.Step(BaseScale, BaseColor, 0.13f, out Vector3 valuePeak, out _);
            container.Step(BaseScale, BaseColor, 0.12f, out Vector3 containerPeak, out _);
            assert(Near(valuePeak.x, 1.10f) && Near(containerPeak.x, 1f + 0.10f * 0.45f),
                $"FB-S2: the value text peaks at +0.10 and its container at +0.045 (got {valuePeak.x}, {containerPeak.x}).");

            bool valueRunning = value.Step(valuePeak, BaseColor, 0.25f, out Vector3 valueNearEnd, out _);
            bool containerRunning = container.Step(containerPeak, BaseColor, 0.239f, out Vector3 containerNearEnd, out _);
            assert(valueRunning && containerRunning && valueNearEnd.x > 1f && containerNearEnd.x > 1f,
                "FB-S2: both pulses are still running just before their durations.");

            valueRunning = value.Step(valueNearEnd, BaseColor, HudFeedbackCurve.ScrapValueDuration, out Vector3 valueEnd, out Color valueEndColor);
            assert(!valueRunning && Exact(valueEnd, BaseScale) && Exact(valueEndColor, BaseColor),
                "FB-S2: the value text settles exactly on its base after 0.26 s.");
            containerRunning = container.Step(containerNearEnd, BaseColor, HudFeedbackCurve.ContainerDuration, out Vector3 containerEnd, out Color containerEndColor);
            assert(!containerRunning && Exact(containerEnd, BaseScale) && Exact(containerEndColor, BaseColor),
                "FB-S2: the container settles exactly on its base after 0.24 s.");
        }

        private static void ScanFadeStartsAtZeroRisesMonotonicallyAndSettlesAtOne(Action<bool, string> assert)
        {
            assert(HudFeedbackCurve.ScanAlpha(true, 0f, MarkerAlpha) == 0f, "FB-F1: a scan marker starts at alpha 0 when it appears.");
            assert(Near(HudFeedbackCurve.ScanAlpha(true, 0.09f, MarkerAlpha), MarkerAlpha * 0.5f),
                "FB-F1: half-way through the fade the alpha is half the marker's own alpha.");

            float previous = -1f;
            bool monotonic = true;
            for (int i = 0; i <= 36; i++)
            {
                float alpha = HudFeedbackCurve.ScanAlpha(true, i * 0.005f, MarkerAlpha);
                monotonic &= alpha >= previous && alpha >= 0f && alpha <= MarkerAlpha;
                previous = alpha;
            }

            assert(monotonic, "FB-F1: the fade never falls and never passes the marker's own alpha.");
            assert(HudFeedbackCurve.ScanAlpha(true, HudFeedbackCurve.ScanFadeDuration, MarkerAlpha) == MarkerAlpha
                && HudFeedbackCurve.ScanAlpha(true, 5f, MarkerAlpha) == MarkerAlpha
                && HudFeedbackCurve.ScanAlpha(true, 5f, 1f) == 1f,
                "FB-F1: the fade settles on the marker's own alpha (0.68 here, 1 for an added group) after 0.18 s and stays there.");
        }

        // The group is zeroed when a fade starts, so a marker deactivated mid-fade (vanilla's SetActive(false) when the
        // scan ends) must get its own alpha back even if the feature is turned off before the marker returns.
        private static void ADeactivatedMarkerNeverKeepsAFadeAlpha(Action<bool, string> assert)
        {
            var fade = new ScanFadeState();
            bool write = fade.Enable(true, 10f, MarkerAlpha, out float alpha);
            assert(write && alpha == 0f && fade.Fading, "FB-F2: activating a marker with the feature on starts the fade at alpha 0.");

            write = fade.Tick(true, 10.05f, MarkerAlpha, out alpha);
            assert(write && alpha > 0f && alpha < MarkerAlpha && fade.Fading, "FB-F2: part-way the fade is below the marker's own alpha.");

            write = fade.End(MarkerAlpha, out alpha);
            assert(write && alpha == MarkerAlpha && !fade.Fading,
                "FB-F2: deactivating a marker mid-fade restores its own alpha at once and ends the fade.");

            // The feature is now off; the marker comes back on the next scan.
            write = fade.Enable(false, 20f, MarkerAlpha, out alpha);
            assert(!write && !fade.Fading, "FB-F2: re-activating with the feature off starts no fade and has nothing left to undo.");
            assert(!fade.Tick(false, 20.05f, MarkerAlpha, out _), "FB-F2: with no fade running the marker is not written.");

            // A fade still marked in flight when the marker is re-activated with the feature off is undone, not kept.
            var stale = new ScanFadeState();
            stale.Enable(true, 0f, MarkerAlpha, out _);
            write = stale.Enable(false, 5f, MarkerAlpha, out alpha);
            assert(write && alpha == MarkerAlpha && !stale.Fading,
                "FB-F2: a fade left in flight is restored to the marker's own alpha when the marker is enabled with the feature off.");

            // The feature turning off during a fade lands on the base on the next frame.
            var cut = new ScanFadeState();
            cut.Enable(true, 0f, MarkerAlpha, out _);
            write = cut.Tick(false, 0.05f, MarkerAlpha, out alpha);
            assert(write && alpha == MarkerAlpha && !cut.Fading,
                "FB-F2: turning the feature off mid-fade puts the marker on its own alpha and ends the fade.");

            // Finishing normally stops writing.
            var done = new ScanFadeState();
            done.Enable(true, 0f, MarkerAlpha, out _);
            write = done.Tick(true, HudFeedbackCurve.ScanFadeDuration, MarkerAlpha, out alpha);
            assert(write && alpha == MarkerAlpha && !done.Fading && !done.Tick(true, 1f, MarkerAlpha, out _),
                "FB-F2: a finished fade lands on the marker's own alpha and then stops writing.");
        }

        private static void TurningFeedbackOffRestoresTheBaseAndFullAlpha(Action<bool, string> assert)
        {
            assert(HudFeedbackCurve.ScanAlpha(false, 0f, MarkerAlpha) == MarkerAlpha
                && HudFeedbackCurve.ScanAlpha(false, 0.05f, MarkerAlpha) == MarkerAlpha,
                "FB-O1: with the feedback off a scan marker is held at its own alpha, never brightened or dimmed.");

            var pulse = new HudPulseState();
            pulse.Begin(BaseScale, BaseColor, 0.1f, 0.26f, Accent, 0f);
            pulse.Step(BaseScale, BaseColor, 0.13f, out Vector3 mid, out Color midColor);
            bool cancelled = pulse.Cancel(mid, midColor, out Vector3 scale, out Color color);
            assert(cancelled && !pulse.Active && Exact(scale, BaseScale) && Exact(color, BaseColor),
                "FB-O1: turning the feedback off mid-pulse restores the base scale and color at once.");
            assert(!pulse.Cancel(scale, color, out Vector3 again, out _) && Exact(again, scale),
                "FB-O1: cancelling a pulse that is not running leaves the object alone.");
        }

        private static void AnotherWritersValueBecomesTheBaseThePulseRestores(Action<bool, string> assert)
        {
            var pulse = new HudPulseState();
            pulse.Begin(BaseScale, BaseColor, 0.08f, 0.22f, Accent, 0f);
            pulse.Step(BaseScale, BaseColor, 0.05f, out Vector3 written, out Color writtenColor);

            // The preset recolor sets a new color, and something rescales the object, between two frames.
            var otherScale = new Vector3(2f, 2f, 2f);
            var otherColor = new Color(0.2f, 0.9f, 0.3f, 1f);
            pulse.Step(otherScale, otherColor, 0.11f, out Vector3 mid, out Color midColor);
            assert(Near(mid.x, 2f * 1.08f) && Near(midColor.g, otherColor.g + (Accent.g - otherColor.g) * HudFeedbackCurve.FlashStrength),
                "FB-B1: a scale and color written by another owner mid-pulse become the base the pulse works from.");

            bool running = pulse.Step(mid, midColor, 0.22f, out Vector3 end, out Color endColor);
            assert(!running && Exact(end, otherScale) && Exact(endColor, otherColor),
                "FB-B1: the pulse ends on the other owner's value, not on the value it began with.");

            var cancelled = new HudPulseState();
            cancelled.Begin(BaseScale, BaseColor, 0.08f, 0.22f, Accent, 0f);
            cancelled.Step(BaseScale, BaseColor, 0.05f, out _, out _);
            cancelled.Cancel(otherScale, otherColor, out Vector3 cancelScale, out Color cancelColor);
            assert(Exact(cancelScale, otherScale) && Exact(cancelColor, otherColor),
                "FB-B1: a cancel after another owner's write restores that owner's value.");
        }

        private static void ARestartedPulseKeepsItsBase(Action<bool, string> assert)
        {
            var pulse = new HudPulseState();
            pulse.Begin(BaseScale, BaseColor, 0.08f, 0.22f, Accent, 0f);
            pulse.Step(BaseScale, BaseColor, 0.11f, out Vector3 peak, out Color peakColor);

            // A second pickup restarts the pulse while the object still holds the first one's peak.
            pulse.Begin(peak, peakColor, 0.08f, 0.22f, Accent, 0.11f);
            bool running = pulse.Step(peak, peakColor, 1f, out Vector3 end, out Color endColor);
            assert(!running && Exact(end, BaseScale) && Exact(endColor, BaseColor),
                "FB-B2: a pulse restarted mid-pulse still ends on the original base, so repeated pickups never inflate it.");
        }

        private static void TheKeyDefaultsOnAndTheRowReadsAndWritesIt(Action<bool, string> assert)
        {
            string directory = Path.Combine(
                Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath(),
                "GlobalUiToggleRegression-feedback-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var config = new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false);
                HudFeedbackSettings.BindConfig(config);
                // The built-in Scan, Immersive light and Insanity HUD dropout rows read their entries' defaults when registered.
                ScanSettings.BindConfig(config);
                ImmersiveFrameSettings.BindConfig(config);
                HudDropoutSettings.BindConfig(config);
                ConfigEntry<bool> entry = HudFeedbackSettings.PickupAndScanFeedback;
                assert(entry != null && entry.Definition.Section == "Elements"
                    && entry.Definition.Key == "Pickup And Scan Feedback" && (bool)entry.DefaultValue,
                    "FB-C1: [Elements] Pickup And Scan Feedback exists and defaults to true.");

                var registry = new NativeSettingsRegistry();
                NativeHudSettingsBuiltins.Register(registry);
                HudSettingsToggle row = null;
                string rowSection = null;
                for (int i = 0; i < registry.Count; i++)
                {
                    if (registry.ControlAt(i).Id == "y4ngz.ui.pickup-scan-feedback")
                    {
                        row = registry.ControlAt(i) as HudSettingsToggle;
                        rowSection = registry.SectionAt(i);
                    }
                }
                assert(row != null && row.DefaultValue && row.Label == "Animate pickups and scans"
                        && rowSection == HudFeedbackSettings.ConfigSection,
                    $"FB-C1: the Elements page has an Animate pickups and scans toggle that defaults on (got '{row?.Label}' in '{rowSection}').");

                bool original = entry.Value;
                try
                {
                    row.Commit(false);
                    assert(!entry.Value && !HudFeedbackSettings.Enabled && !row.Read(),
                        "FB-C1: the row writes the key and the feedback reads it as off.");
                    row.Commit(true);
                    assert(entry.Value && HudFeedbackSettings.Enabled && row.Read(),
                        "FB-C1: switching the row back on turns the feedback on again.");
                }
                finally
                {
                    entry.Value = original;
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
