using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine.UI;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 C4: the Hairline vitals' meter readers over fake mod types. The fakes declare Oxygen's
    /// <c>OxygenInit.Percent</c> / <c>oxygenHUD</c> and InsanityDisplay's <c>ConfigHandler.ModEnabled</c> as the mods do,
    /// so the readers' real name-only binds run (the getter delegate, the static-field getter, the entry read); the
    /// injected plugin probe and type lookup count each ask. The reader types are new in C4, so this file does not
    /// build on base 57481225.
    /// </summary>
    internal static class HudMeterReaderRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                OxygenWaitsForItsPluginInstance(assert);
                OxygenBindFailuresWarnOnce(assert);
                OxygenReadsItsMeter(assert);
                InsanityFollowsItsMeterEnabledOption(assert);
                InsanityProbeFailuresWarnOnce(assert);
                InsanityReadsTheLocalPlayersLevel(assert);
                ReadersBindOnceAndReadWithoutAllocating(assert);
            }
            finally
            {
                FakeOxygenInit.Set(0f, null);
                FakeInsanityConfigHandler.ModEnabled = null;
            }
        }

        private static void OxygenWaitsForItsPluginInstance(Action<bool, string> assert)
        {
            FakeOxygenInit.Set(0.5f, new Image());
            var oxygen = new OxygenReaderProbe(typeof(FakeOxygenInit)) { InstanceReady = false };
            bool waiting = !oxygen.Reader.Available && !oxygen.Reader.Unbound && !oxygen.Reader.TryRead(out _);
            assert(waiting && oxygen.ProbeCalls > 0 && oxygen.TypeLookups == 0 && oxygen.Warnings.Count == 0,
                "C4-OX1: before Oxygen's plugin instance exists the reader tries no bind: not available, not unbound, no value, "
                + "no type lookup, no warning.");

            oxygen.InstanceReady = true;
            bool bound = oxygen.Reader.Available && !oxygen.Reader.Unbound && oxygen.Reader.TryRead(out float fill) && fill == 0.5f;
            int probes = oxygen.ProbeCalls;
            oxygen.InstanceReady = false;
            bool fixedAfter = oxygen.Reader.Available && !oxygen.Reader.Unbound && oxygen.ProbeCalls == probes;
            assert(bound && fixedAfter && oxygen.TypeLookups == 1 && oxygen.Warnings.Count == 0,
                "C4-OX1: the first question after the instance exists binds (one type lookup); the answer then stays fixed and "
                + "the instance probe is not asked again.");

            var throwing = new OxygenReaderProbe(typeof(FakeOxygenInit)) { ProbeThrows = true };
            assert(!throwing.Reader.Available && !throwing.Reader.Unbound && throwing.TypeLookups == 0,
                "C4-OX1: a throwing instance probe counts as 'not yet': no bind, and the reader is not unbound.");
        }

        private static void OxygenBindFailuresWarnOnce(Action<bool, string> assert)
        {
            var cases = new[]
            {
                (Name: "the OxygenInit type missing", InitType: (Type)null, Missing: OxygenMeterReader.InitTypeName + " not found"),
                (Name: "Percent missing", InitType: typeof(FakeOxygenInitWithoutPercent), Missing: "OxygenInit.Percent not found"),
                (Name: "oxygenHUD missing", InitType: typeof(FakeOxygenInitWithoutHud), Missing: "OxygenInit.oxygenHUD not found"),
            };
            foreach (var c in cases)
            {
                var oxygen = new OxygenReaderProbe(c.InitType);
                bool unbound = true;
                for (int i = 0; i < 3; i++)
                    unbound &= oxygen.Reader.Unbound && !oxygen.Reader.Available && !oxygen.Reader.TryRead(out _);

                string warning = oxygen.Warnings.Count == 1 ? oxygen.Warnings[0] : string.Empty;
                assert(unbound && oxygen.TypeLookups == 1 && oxygen.Warnings.Count == 1
                    && warning.StartsWith("Oxygen 1.8.3: ", StringComparison.Ordinal) && warning.Contains(c.Missing)
                    && warning.Contains("the Hairline vitals step aside so Oxygen's own meter shows"),
                    $"C4-OX2: with {c.Name} the reader is unbound and shows no value, and across three rounds of questions it logs "
                    + $"exactly one warning naming Oxygen's version, what is missing and that the Hairline vitals step aside "
                    + $"(got {oxygen.Warnings.Count}: '{warning}').");
            }

            var unknownVersion = new OxygenReaderProbe(null, null);
            _ = unknownVersion.Reader.Unbound;
            assert(unknownVersion.Warnings.Count == 1 && unknownVersion.Warnings[0].StartsWith("Oxygen: ", StringComparison.Ordinal),
                "C4-OX2: with Oxygen's version unknown the one warning names just Oxygen.");
        }

        private static void OxygenReadsItsMeter(Action<bool, string> assert)
        {
            var oxygen = new OxygenReaderProbe(typeof(FakeOxygenInit));
            FakeOxygenInit.Set(0.4f, null);
            bool notReady = oxygen.Reader.Available && !oxygen.Reader.TryRead(out float none) && none == 0f;
            assert(notReady && oxygen.Warnings.Count == 0,
                "C4-OX3: bound, but with oxygenHUD still null (Oxygen has not built its meter), the reader is available and has "
                + "no value yet: no bar.");

            var hud = new Image();
            FakeOxygenInit.Set(0.4f, hud);
            assert(oxygen.Reader.TryRead(out float fill) && fill == 0.4f,
                $"C4-OX4: Percent 0.4 with oxygenHUD present reads a fill of 0.4 (read {fill}).");

            FakeOxygenInit.Set(0f, hud);
            assert(oxygen.Reader.TryRead(out float empty) && empty == 0f,
                "C4-OX5: Percent 0 with oxygenHUD present reads true with a fill of 0: an empty bar that shows.");

            FakeOxygenInit.Set(1.3f, hud);
            bool over = oxygen.Reader.TryRead(out float high) && high == 1f;
            FakeOxygenInit.Set(-0.2f, hud);
            bool under = oxygen.Reader.TryRead(out float low) && low == 0f;
            assert(over && under, "C4-OX4: the fill is Percent clamped to [0, 1].");
        }

        private static void InsanityFollowsItsMeterEnabledOption(Action<bool, string> assert)
        {
            ConfigEntry<bool> modEnabled = NewModEnabled(true);
            FakeInsanityConfigHandler.ModEnabled = modEnabled;

            var absent = new InsanityReaderProbe(typeof(FakeInsanityConfigHandler)) { Loaded = false };
            absent.Reader.Refresh();
            assert(!absent.Reader.Available && absent.TypeLookups == 0 && absent.Warnings.Count == 0,
                "C4-IN1: without InsanityDisplay loaded the reader is not available and binds nothing (no type lookup, no warning).");

            var insanity = new InsanityReaderProbe(typeof(FakeInsanityConfigHandler));
            bool beforeRefresh = !insanity.Reader.Available;
            insanity.Reader.Refresh();
            bool on = insanity.Reader.Available;
            modEnabled.Value = false;
            bool keptUntilRefresh = insanity.Reader.Available;
            insanity.Reader.Refresh();
            bool off = !insanity.Reader.Available;
            modEnabled.Value = true;
            insanity.Reader.Refresh();
            bool back = insanity.Reader.Available;
            assert(beforeRefresh && on && keptUntilRefresh && off && back && insanity.TypeLookups == 1 && insanity.Warnings.Count == 0,
                "C4-IN2: with InsanityDisplay loaded, Available is 'Meter enabled' (ModEnabled) as of the last Refresh: false "
                + "before the first, then on, off, on as the option changes; the entry is bound once and nothing is logged.");

            modEnabled.Value = false;
            var disabled = new InsanityReaderProbe(typeof(FakeInsanityConfigHandler));
            disabled.Reader.Refresh();
            assert(!disabled.Reader.Available && disabled.Warnings.Count == 0,
                "C4-IN2: with ModEnabled false at the first Refresh the meter is not available: no bar, no warning.");
        }

        private static void InsanityProbeFailuresWarnOnce(Action<bool, string> assert)
        {
            var cases = new[]
            {
                (Name: "the ConfigHandler type missing", Handler: (Type)null,
                    Missing: InsanityMeterReader.ConfigHandlerTypeName + " not found"),
                (Name: "the ModEnabled entry missing", Handler: typeof(FakeInsanityConfigHandlerWithoutModEnabled),
                    Missing: "ConfigHandler.ModEnabled not found"),
                (Name: "the ModEnabled entry not bound yet", Handler: typeof(FakeInsanityConfigHandlerBeforeAwake),
                    Missing: "ConfigHandler.ModEnabled is not bound"),
            };
            foreach (var c in cases)
            {
                var insanity = new InsanityReaderProbe(c.Handler);
                bool enabled = true;
                for (int i = 0; i < 3; i++)
                {
                    insanity.Reader.Refresh();
                    enabled &= insanity.Reader.Available;
                }

                string warning = insanity.Warnings.Count == 1 ? insanity.Warnings[0] : string.Empty;
                assert(enabled && insanity.TypeLookups == 1 && insanity.Warnings.Count == 1
                    && warning.StartsWith("InsanityDisplay: ", StringComparison.Ordinal) && warning.Contains(c.Missing),
                    $"C4-IN3: with {c.Name} the meter counts as enabled (the option's default) and three Refreshes log exactly one "
                    + $"warning naming what is missing (got {insanity.Warnings.Count}: '{warning}').");
            }
        }

        private static void InsanityReadsTheLocalPlayersLevel(Action<bool, string> assert)
        {
            var insanity = new InsanityReaderProbe(typeof(FakeInsanityConfigHandler));
            bool noPlayer = !insanity.Reader.TryRead(out _);
            var player = new PlayerControllerB { insanityLevel = 10f, maxInsanityLevel = 0f };
            insanity.Reader.SetPlayer(player);
            bool noMax = insanity.Reader.TryRead(out float noMaxFill) && noMaxFill == 0f;
            player.maxInsanityLevel = -5f;
            bool negativeMax = insanity.Reader.TryRead(out float negativeFill) && negativeFill == 0f;

            player.maxInsanityLevel = 50f;
            player.insanityLevel = 12.5f;
            bool quarter = insanity.Reader.TryRead(out float fill) && fill == 0.25f;
            player.insanityLevel = 0f;
            bool zero = insanity.Reader.TryRead(out float empty) && empty == 0f;
            player.insanityLevel = 80f;
            bool clamped = insanity.Reader.TryRead(out float full) && full == 1f;
            insanity.Reader.SetPlayer(null);
            bool dropped = !insanity.Reader.TryRead(out _);

            assert(noPlayer && dropped,
                "C4-IN4: with no local player (never set, or set back to null) the reader has no value: no bar.");
            assert(noMax && negativeMax,
                "C4-IN4: a max insanity of 0 or less reads 0, an empty bar, not no value.");
            assert(quarter && zero && clamped,
                "C4-IN4: the fill is insanityLevel / maxInsanityLevel clamped to [0, 1] (12.5 / 50 = 0.25, 0, 80 / 50 = 1).");
        }

        // C4-COST1, the readers' part: bind once, and nothing allocated per read.
        private static void ReadersBindOnceAndReadWithoutAllocating(Action<bool, string> assert)
        {
            FakeOxygenInit.Set(0.5f, new Image());
            FakeInsanityConfigHandler.ModEnabled = NewModEnabled(true);
            var oxygen = new OxygenReaderProbe(typeof(FakeOxygenInit));
            var insanity = new InsanityReaderProbe(typeof(FakeInsanityConfigHandler));
            var player = new PlayerControllerB { maxInsanityLevel = 50f };
            insanity.Reader.SetPlayer(player);

            float sink = 0f;
            for (int refresh = 0; refresh < 3; refresh++)
                insanity.Reader.Refresh();
            for (int i = 0; i < 1000; i++)
                sink += Read(oxygen.Reader, insanity.Reader, player, i);
            assert(oxygen.TypeLookups == 1 && insanity.TypeLookups == 1 && oxygen.Warnings.Count == 0 && insanity.Warnings.Count == 0,
                $"C4-COST1: across 3 Refreshes and 1000 reads the Oxygen type lookup runs exactly once ({oxygen.TypeLookups}) and "
                + $"so does the InsanityDisplay option bind ({insanity.TypeLookups}).");

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                sink += Read(oxygen.Reader, insanity.Reader, player, i);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0 && sink > 0f,
                $"C4-COST1: after warm-up 1000 Available + TryRead rounds of both readers, values changing, allocate nothing "
                + $"({allocated} bytes).");
        }

        // One frame of the Hairline bars' questions, through the interface they use, with both values moving.
        private static float Read(IHudMeterReader oxygen, IHudMeterReader insanity, PlayerControllerB player, int frame)
        {
            FakeOxygenInit.SetPercent((frame % 100) * 0.01f);
            player.insanityLevel = frame % 50;
            float sum = 0f;
            if (oxygen.Available && oxygen.TryRead(out float oxygenFill))
                sum += oxygenFill;
            if (insanity.Available && insanity.TryRead(out float insanityFill))
                sum += insanityFill;
            return sum;
        }

        private static ConfigEntry<bool> NewModEnabled(bool value)
        {
            var config = new ConfigFile(Path.Combine(Path.GetTempPath(), "HudMeterReaderRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            {
                SaveOnConfigSet = false,
            };
            ConfigEntry<bool> entry = config.Bind("Display Settings", "Meter enabled", true, "Add a meter which displays your current insanity level?");
            entry.Value = value;
            return entry;
        }
    }

    /// <summary>#1882 C4: an Oxygen reader over a fake OxygenInit, counting its instance probe, type lookups and warnings.</summary>
    internal sealed class OxygenReaderProbe
    {
        internal bool InstanceReady = true;
        internal bool ProbeThrows;
        internal int ProbeCalls;
        internal int TypeLookups;
        internal readonly List<string> Warnings = new List<string>();

        internal OxygenReaderProbe(Type initType, string version = "1.8.3")
        {
            Reader = new OxygenMeterReader(
                () =>
                {
                    ProbeCalls++;
                    return ProbeThrows ? throw new InvalidOperationException("chainloader unavailable") : InstanceReady;
                },
                name =>
                {
                    TypeLookups++;
                    return name == OxygenMeterReader.InitTypeName ? initType : null;
                },
                () => version,
                Warnings.Add);
        }

        internal OxygenMeterReader Reader { get; }
    }

    /// <summary>#1882 C4: an InsanityDisplay reader over a fake ConfigHandler, counting its type lookups and warnings.</summary>
    internal sealed class InsanityReaderProbe
    {
        internal bool Loaded = true;
        internal int TypeLookups;
        internal readonly List<string> Warnings = new List<string>();

        internal InsanityReaderProbe(Type configHandler)
        {
            Reader = new InsanityMeterReader(
                () => Loaded,
                name =>
                {
                    TypeLookups++;
                    return name == InsanityMeterReader.ConfigHandlerTypeName ? configHandler : null;
                },
                Warnings.Add);
        }

        internal InsanityMeterReader Reader { get; }
    }

    // Oxygen.General.OxygenInit's two members as Oxygen 1.8.3 declares them (decomp OxygenInit.cs:25,33): the public
    // static float Percent and the private static Image oxygenHUD, null until Oxygen builds its meter.
    internal static class FakeOxygenInit
    {
        private static Image oxygenHUD;
        private static float _percent;

        public static float Percent => _percent;

        internal static Image Hud => oxygenHUD;

        internal static void Set(float percent, Image hud)
        {
            _percent = percent;
            oxygenHUD = hud;
        }

        internal static void SetPercent(float percent)
        {
            _percent = percent;
        }
    }

    // An OxygenInit with oxygenHUD but no Percent.
    internal static class FakeOxygenInitWithoutPercent
    {
        private static Image oxygenHUD = new Image();

        internal static Image Hud => oxygenHUD;
    }

    // An OxygenInit with Percent but no oxygenHUD.
    internal static class FakeOxygenInitWithoutHud
    {
        public static float Percent => 0.5f;
    }

    // LC_InsanityDisplay.Plugin.ConfigHandler.ModEnabled as InsanityDisplay 1.3.3 declares it (decomp ConfigHandler.cs:46).
    internal static class FakeInsanityConfigHandler
    {
        public static ConfigEntry<bool> ModEnabled { get; internal set; }
    }

    // A ConfigHandler with other options but no ModEnabled.
    internal static class FakeInsanityConfigHandlerWithoutModEnabled
    {
        public static ConfigEntry<string> MeterColor { get; internal set; }
    }

    // A ConfigHandler before InsanityDisplay's Awake binds its options: ModEnabled is still null (ConfigHandler.cs:46).
    internal static class FakeInsanityConfigHandlerBeforeAwake
    {
        public static ConfigEntry<bool> ModEnabled => null;
    }
}
