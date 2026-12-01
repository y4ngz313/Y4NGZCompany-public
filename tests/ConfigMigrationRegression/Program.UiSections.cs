using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZUI;
using static Checks;

namespace Y4NGZCompany
{
    // #1523 (S3), R2: [06 - UI Theme] splits into [Theme] and [Elements] (Player HUD Show Planet Information is its one
    // survivor, renamed Show Planet Information; the other Player HUD keys are dropped), and three retired keys go.
    // [07 - UI Coverage] is no longer renamed (R2 S15: only unpublished Y4NGZUI builds held it) and stays as it is. These
    // rows run UiConfigSectionMigration for real, behind the two migrations that precede it in UiPlugin.Awake, and read
    // the result back the way a bind does.
    internal static partial class Program
    {
        private readonly struct UiSaved
        {
            internal UiSaved(string section, string key, object defaultValue, string saved)
            {
                Section = section;
                Key = key;
                Default = defaultValue;
                Saved = saved;
            }

            internal string Section { get; }
            internal string Key { get; }
            internal object Default { get; }
            internal string Saved { get; }
        }

        // Every entry the two binders (UiTheme, PlayerHudSettings) put in the new sections: its section, key and default,
        // with a saved value that differs from the default. The test project cannot link the binders (they need the game's
        // assemblies), so these rows bind the same definitions through the stub ConfigFile.
        private static readonly UiSaved[] UiSavedEntries =
        {
            new UiSaved("Theme", "HUD Theme", "Vanilla", "Hairline"),
            new UiSaved("Theme", "Color Theme", "Vanilla", "Green"),
            new UiSaved("Elements", "Show Planet Information", true, "false"),
        };

        // The 21 Player HUD keys the old [06 - UI Theme] block held. Only Show Planet Information survives, as
        // [Elements] Show Planet Information; the other 20 are retired and dropped.
        private static readonly UiSaved[] UiLegacyPlayerHudEntries =
        {
            new UiSaved("06 - UI Theme", "Player HUD Enabled", true, "false"),
            new UiSaved("06 - UI Theme", "Player HUD Scale", 1f, "1.25"),
            new UiSaved("06 - UI Theme", "Player HUD Opacity", 1f, "0.6"),
            new UiSaved("06 - UI Theme", "Player HUD Low-State Warnings", true, "false"),
            new UiSaved("06 - UI Theme", "Player HUD Auto Hide Health", true, "false"),
            new UiSaved("06 - UI Theme", "Player HUD Health Hide Delay", 4f, "9"),
            new UiSaved("06 - UI Theme", "Player HUD Stamina Detail", "PercentageOnly", "Full"),
            new UiSaved("06 - UI Theme", "Player HUD Weight Unit", "Auto", "Kilograms"),
            new UiSaved("06 - UI Theme", "Player HUD Fade Empty Weight", true, "false"),
            new UiSaved("06 - UI Theme", "Player HUD Show Held Battery", true, "false"),
            new UiSaved("06 - UI Theme", "Player HUD Pocket Flashlight Mode", "Disabled", "Separate"),
            new UiSaved("06 - UI Theme", "Player HUD Display Battery Time", true, "false"),
            new UiSaved("06 - UI Theme", "Player HUD Show Planet Information", true, "false"),
            new UiSaved("06 - UI Theme", "Player HUD Offset X", 0f, "12.5"),
            new UiSaved("06 - UI Theme", "Player HUD Offset Y", 0f, "-30"),
            new UiSaved("06 - UI Theme", "Player HUD Health Warning Percent", 30f, "40"),
            new UiSaved("06 - UI Theme", "Player HUD Health Danger Percent", 15f, "20"),
            new UiSaved("06 - UI Theme", "Player HUD Stamina Warning Percent", 30f, "45"),
            new UiSaved("06 - UI Theme", "Player HUD Stamina Danger Percent", 10f, "5"),
            new UiSaved("06 - UI Theme", "Player HUD Battery Warning Percent", 20f, "35"),
            new UiSaved("06 - UI Theme", "Player HUD Battery Danger Percent", 10f, "12"),
        };

        private static string UiDefaultText(object value) =>
            value is bool flag ? (flag ? "true" : "false")
            : value is float number ? number.ToString(CultureInfo.InvariantCulture)
            : (string)value;

        private static string UiTypeName(object value) =>
            value is bool ? "Boolean" : value is float ? "Single" : "String";

        // A key as BepInEx writes it: generated comment block, key line, blank line.
        private static string UiEntryBlock(UiSaved entry) =>
            "## Comment for " + entry.Key + ".\n# Setting type: " + UiTypeName(entry.Default)
            + "\n# Default value: " + UiDefaultText(entry.Default) + "\n" + entry.Key + " = " + entry.Saved + "\n\n";

        private static string RuntimeSweepsBlock(string value) =>
            "## Retired compatibility setting. Recoloring is event-driven and this value is ignored.\n# Setting type: Boolean\n" +
            "# Default value: false\nRuntime Theme Sweeps Enabled = " + value + "\n\n";

        private static string RuntimeSweepIntervalBlock(string value) =>
            "## Retired compatibility setting. Runtime recolor sweeps are no longer performed.\n# Setting type: Single\n" +
            "# Default value: 8\n# Acceptable value range: From 2 to 30\nRuntime Theme Sweep Interval Seconds = " + value + "\n\n";

        private static string UiBlocks(string section)
        {
            string blocks = string.Empty;
            foreach (UiSaved entry in UiSavedEntries)
                if (entry.Section == section)
                    blocks += UiEntryBlock(entry);
            return blocks;
        }

        // The retired Player HUD keys as the old [06 - UI Theme] block carried them.
        private static string LegacyPlayerHudBlocks()
        {
            string blocks = string.Empty;
            foreach (UiSaved entry in UiLegacyPlayerHudEntries)
                blocks += UiEntryBlock(entry);
            return blocks;
        }

        // The old [07 - UI Coverage] section, which R2 no longer migrates: it must come through byte-identical.
        private const string OldCoverageSection =
            "[07 - UI Coverage]\n\n## Chat.\n# Setting type: String\n# Default value: Auto\nChat Coverage = On\n\n" +
            "## Compass.\n# Setting type: String\n# Default value: Auto\nCompass Coverage = Off\n\n";

        // A Y4NGZUI cfg from before this slice, every saved value off its default, the three retired keys present, a
        // [07 - UI Coverage], a [Visibility] and an [Idle Fade] section the migration must not touch.
        private static string OldUiConfig() =>
            "[06 - UI Theme]\n\n" +
            UiBlocks("Theme") +
            RecoloringBlock("true") + RuntimeSweepsBlock("true") + RuntimeSweepIntervalBlock("12") +
            LegacyPlayerHudBlocks() +
            OldCoverageSection +
            "[Visibility]\n\n" + RetiredTerminalBlock("true") +
            "[Idle Fade]\n\n## Fade HUD elements after a quiet spell.\n# Setting type: Boolean\n# Default value: false\n" +
            "Enabled = false\n\n## Seconds without HUD activity before idle elements fade.\n# Setting type: Single\n" +
            "# Default value: 4\nDelay Seconds = 4\n";

        private static Dictionary<(string, string), string> EntriesOf(string text)
        {
            var entries = new Dictionary<(string, string), string>();
            string section = null;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = line.Substring(1, line.Length - 2);
                    continue;
                }

                int equals = line.IndexOf('=');
                Assert(section != null && equals > 0, $"Unparseable config line '{line}'.");
                entries[(section, line.Substring(0, equals).Trim())] = line.Substring(equals + 1).Trim();
            }
            return entries;
        }

        // UiPlugin.Awake's order, as text: the theme migration, the station migration, the section rename, then the retired
        // keys. Null when the last two change nothing.
        private static string RunUiChain(string ui, string cctv, out string summary)
        {
            string text = HudThemeConfigMigration.Rewrite(ui, out _) ?? ui;
            text = StationHudConfigMigration.Rewrite(text, cctv, out _) ?? text;
            string renamed = UiConfigSectionMigration.Rewrite(text, out summary);
            return HudRetiredKeyMigration.Rewrite(renamed ?? text, out _) ?? renamed;
        }

        private static void TestUiSectionFullChainCarriesEveryValue(string root)
        {
            const string row = "[1523-S3-CHAIN] old cfg through all four migrations in Awake order";
            string old = OldUiConfig();
            string cctv = CctvStationFile(RetiredCctvFocusBlock("false"));
            string result = RunUiChain(old, cctv, out string summary);
            Assert(result != null && !string.IsNullOrEmpty(summary), row + ": the old cfg must be rewritten.");

            Dictionary<(string, string), string> entries = EntriesOf(result);
            foreach (UiSaved entry in UiSavedEntries)
            {
                Assert(entries.TryGetValue((entry.Section, entry.Key), out string value) && value == entry.Saved,
                    row + $": [{entry.Section}] {entry.Key} must carry {entry.Saved}, read " + (value ?? "nothing") + ".");
                Assert(CountOccurrences(result, "\n" + entry.Key + " =") == 1,
                    row + $": {entry.Key} must appear exactly once.");
            }

            // The Color Theme = Green survives because the recoloring bool the first migration read was true.
            Assert(entries[("Theme", "Color Theme")] == "Green", row + ": a saved Green with recoloring on must survive.");
            foreach (string gone in new[]
            {
                "Vanilla UI Recoloring Enabled", "Runtime Theme Sweeps Enabled", "Runtime Theme Sweep Interval Seconds",
                "Legacy backing value", "Retired compatibility setting", "[06 - UI Theme]", "[Player HUD]",
            })
                AssertDoesNotContain(result, gone);
            foreach (UiSaved entry in UiSavedEntries)
                AssertContains(ConfigSectionText(result, "[" + entry.Section + "]"),
                    "## Comment for " + (entry.Section == "Elements" ? "Player HUD " : string.Empty) + entry.Key + ".\n");

            // Every Player HUD key but the planet information toggle is dropped with its comment block.
            foreach (UiSaved legacy in UiLegacyPlayerHudEntries)
                if (legacy.Key != "Player HUD Show Planet Information")
                {
                    AssertDoesNotContain(result, legacy.Key);
                    Assert(!entries.ContainsKey(("Elements", legacy.Key)), row + ": " + legacy.Key + " must not be carried.");
                }

            Assert(entries[("Hide HUD", "At Stations")] == "false",
                row + ": LethalCCTV's saved Hide HUD On CCTV Focus = false must land as [Hide HUD] At Stations = false.");
            foreach (string untouched in new[] { "[Idle Fade]", "[Visibility]", "[07 - UI Coverage]" })
            {
                string before = ConfigSectionText(old, untouched);
                Assert(before.Length > 0 && before == ConfigSectionText(result, untouched),
                    row + ": " + untouched + " must stay byte-identical (the Visibility and Coverage rules are deleted).");
            }

            // The new sections stand where the old one did, in file order.
            int theme = result.IndexOf("[Theme]", StringComparison.Ordinal);
            int elements = result.IndexOf("[Elements]", StringComparison.Ordinal);
            int coverage = result.IndexOf("[07 - UI Coverage]", StringComparison.Ordinal);
            int visibility = result.IndexOf("[Visibility]", StringComparison.Ordinal);
            Assert(theme == 0 && theme < elements && elements < coverage && coverage < visibility,
                row + ": [Theme] and [Elements] must take the old section's place.");

            // The same chain over real files, each migration's own MigrateSafely.
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, HudThemeCfgName);
            File.WriteAllText(path, old);
            File.WriteAllText(Path.Combine(root, StationHudConfigMigration.CctvConfigFileName), cctv);
            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            bool wroteTheme = HudThemeConfigMigration.MigrateSafely(config, log);
            bool wroteStation = StationHudConfigMigration.MigrateSafely(config, log);
            bool wroteSections = UiConfigSectionMigration.MigrateSafely(config, log);
            bool wroteRetired = HudRetiredKeyMigration.MigrateSafely(config, log);
            Assert(!wroteTheme && wroteStation && wroteSections && !wroteRetired,
                row + ": only the station and section migrations have work for this cfg.");
            Assert(File.ReadAllText(path) == result && log.Warnings.Count == 0 && log.Errors.Count == 0,
                row + ": the files must end as the text chain rewrote them, with no warning.");
        }

        private static void TestUiSectionOrangeWithRecolorOffBecomesVanillaTheme()
        {
            const string row = "[1523-S3-ORANGE] a saved preset the first migration folds to Vanilla lands in [Theme]";
            foreach ((string preset, string recolor) in new[] { ("Orange", "false"), ("Orange", "true"), ("Green", "false"), ("Blue", "false") })
            {
                string old = "[06 - UI Theme]\n\n" + ColorThemeBlock(preset) + RecoloringBlock(recolor) +
                    "[Hide HUD]\n\n" + StationsBlock("false");
                string result = RunUiChain(old, null, out _);
                Assert(result != null, row + $" ({preset}, recoloring {recolor}): the cfg must be rewritten.");
                Dictionary<(string, string), string> entries = EntriesOf(result);
                Assert(entries.TryGetValue(("Theme", "Color Theme"), out string value) && value == "Vanilla",
                    row + $" ({preset}, recoloring {recolor}): Color Theme must read Vanilla, read " + (value ?? "nothing") + ".");
                Assert(!entries.ContainsKey(("06 - UI Theme", "Color Theme")), row + ": the old section must be gone.");
                AssertDoesNotContain(result, "Vanilla UI Recoloring Enabled");
                Assert(entries[("Hide HUD", "At Stations")] == "false", row + ": [Hide HUD] must stay.");
            }
        }

        private static void TestUiSectionDestinationValueWins()
        {
            const string row = "[1523-S3-DESTWINS] a key the new section already holds keeps its value; the rest is appended";
            string general = "[General]\n\nEnabled = true\n\n";
            string old = general +
                "[Theme]\n\n## Color preset.\nColor Theme = Blue\n\n" +
                "[Elements]\n\n## Planet information.\nShow Planet Information = true\n\n" +
                "[06 - UI Theme]\n\nHUD Theme = Hairline\nColor Theme = Green\n## Opacity of the whole player HUD panel.\nPlayer HUD Opacity = 0.5\n" +
                "## Planet information.\nPlayer HUD Show Planet Information = false\n\n" +
                "[07 - UI Coverage]\n\nChat Coverage = Off\n## Compass.\nCompass Coverage = On\n";

            string result = UiConfigSectionMigration.Rewrite(old, out _);
            Assert(result != null, row + ": the old section must be removed.");
            Dictionary<(string, string), string> entries = EntriesOf(result);
            Assert(entries[("Theme", "Color Theme")] == "Blue" && entries[("Theme", "HUD Theme")] == "Hairline",
                row + ": [Theme] keeps its Blue and gains the HUD Theme it lacked.");
            Assert(entries[("Elements", "Show Planet Information")] == "true" && !entries.ContainsKey(("Elements", "Player HUD Opacity")),
                row + ": [Elements] keeps its Show Planet Information and the retired Opacity is not carried.");
            foreach (string key in new[] { "Color Theme", "Show Planet Information" })
                Assert(CountOccurrences(result, key + " =") == 1, row + ": " + key + " must appear once.");
            AssertDoesNotContain(result, "Player HUD");
            AssertDoesNotContain(result, "[06 - UI Theme]");
            Assert(entries[("07 - UI Coverage", "Chat Coverage")] == "Off" && ConfigSectionText(result, "[07 - UI Coverage]") == ConfigSectionText(old, "[07 - UI Coverage]"),
                row + ": [07 - UI Coverage] is no longer migrated and must stay byte-identical.");
            Assert(ConfigSectionText(result, "[General]") == ConfigSectionText(old, "[General]"), row + ": [General] must stay byte-identical.");
            Assert(UiConfigSectionMigration.Rewrite(result, out _) == null, row + ": a second run must write nothing.");

            // Nothing left to carry: the old section just goes.
            string covered = "[Theme]\n\nColor Theme = Blue\n\n[06 - UI Theme]\n\nColor Theme = Green\n";
            Assert(UiConfigSectionMigration.Rewrite(covered, out _) == "[Theme]\n\nColor Theme = Blue\n",
                row + ": an old section whose keys the destination holds must be removed alone.");
        }

        // #1882: Signal and Mint only ever exist as [Theme] values. No migration knows them and none may rewrite them:
        // a saved Signal or Mint must reach the binder (which reads it as that preset) exactly as saved.
        private static void TestUiSectionSignalAndMintPassTheChainUntouched()
        {
            const string row = "[1882-R4-PRESETS] a saved Signal or Mint in [Theme] passes the migration chain untouched";
            foreach (string preset in new[] { "Signal", "Mint" })
            {
                string saved = "[Theme]\n\nHUD Theme = Vanilla\n\nColor Theme = " + preset + "\n\n" +
                    "[Visibility]\n\n" + ShipTransitBlock("false");
                Assert(RunUiChain(saved, null, out string summary) == null && summary == null,
                    row + $" ({preset}): a cfg already in the new sections must not be rewritten.");

                // An old section left beside it: the destination value wins, as for any key [Theme] already holds.
                string mixed = saved + "[06 - UI Theme]\n\n" + ColorThemeBlock("Green") + RecoloringBlock("true");
                string result = RunUiChain(mixed, null, out _);
                Assert(result != null && EntriesOf(result)[("Theme", "Color Theme")] == preset
                    && CountOccurrences(result, "Color Theme =") == 1,
                    row + $" ({preset}): beside an old [06 - UI Theme] the saved {preset} must win and appear once.");
            }
        }

        private static void TestUiSectionLastDuplicateWinsAndCommentsTravel()
        {
            const string row = "[1523-S3-ENTRIES] an entry moves with its comment block, the last duplicate wins, retired keys leave silently";
            string old =
                "[06 - UI Theme]\n\n## HUD theme.\nHUD Theme = Hairline\n\n## Retired.\nVanilla UI Recoloring Enabled = true\n\n" +
                "## Scale.\nPlayer HUD Scale = 1.25\n\n## Planet information.\nPlayer HUD Show Planet Information = false\n\n" +
                "[Visibility]\n\nX = 1\n";
            string expected =
                "[Theme]\n\n## HUD theme.\nHUD Theme = Hairline\n\n[Elements]\n\n## Planet information.\nShow Planet Information = false\n\n" +
                "[Visibility]\n\nX = 1\n";
            Assert(UiConfigSectionMigration.Rewrite(old, out string summary) == expected && summary != null,
                row + ": comment blocks must travel with their keys and the retired key must go with its block.");

            Assert(UiConfigSectionMigration.Rewrite("[06 - UI Theme]\n\nColor Theme = Green\nColor Theme = Blue\n", out _)
                == "[Theme]\n\nColor Theme = Blue\n",
                row + ": the last duplicate must win and appear once.");
            Assert(UiConfigSectionMigration.Rewrite("[07 - UI Coverage]\n\nChat Coverage = On\n", out _) == null,
                row + ": [07 - UI Coverage] is no longer renamed.");

            // A file whose only old content is retired keys still loses the header and gains no empty section.
            Assert(UiConfigSectionMigration.Rewrite("[General]\n\nEnabled = true\n\n[06 - UI Theme]\n\n" + RuntimeSweepsBlock("false"), out _)
                == "[General]\n\nEnabled = true\n",
                row + ": a section of retired keys alone must vanish without writing an empty [Theme].");
        }

        private static void TestUiSectionPlayerHudKeepsOnlyPlanetInformation()
        {
            const string row = "[1882-R2c-PLANET] Player HUD Show Planet Information moves to [Elements]; every other Player HUD key is dropped";
            string old =
                "[06 - UI Theme]\n\n## Scale.\nPlayer HUD Scale = 1.25\n\n## Planet information.\nPlayer HUD Show Planet Information = false\n\n" +
                "## Opacity.\nPlayer HUD Opacity = 0.6\n\n[Visibility]\n\nX = 1\n";
            string result = UiConfigSectionMigration.Rewrite(old, out string summary);
            Assert(result == "[Elements]\n\n## Planet information.\nShow Planet Information = false\n\n[Visibility]\n\nX = 1\n",
                row + ": the toggle must land renamed in [Elements] with its comment block, the other two keys must go, and no "
                + "[Player HUD] header may be written.");
            AssertDoesNotContain(result, "Player HUD");
            Assert(summary != null && summary.Contains("Moved 1 saved UI settings") && summary.Contains("dropped 2 retired"),
                row + ": the summary must count one moved entry and the two dropped Player HUD keys as retired: " + summary);
            Assert(UiConfigSectionMigration.Rewrite(result, out _) == null, row + ": a second run must write nothing.");

            // Player HUD keys alone, none of them the toggle: the header goes and no empty [Elements] is written.
            Assert(UiConfigSectionMigration.Rewrite("[General]\n\nA = 1\n\n[06 - UI Theme]\n\n## Scale.\nPlayer HUD Scale = 1.25\n", out _)
                == "[General]\n\nA = 1\n",
                row + ": a block of retired Player HUD keys alone must vanish without writing [Elements] or [Player HUD].");
        }

        private static void TestUiSectionRewriteIsIdempotentAndKeepsCrlf()
        {
            const string row = "[1523-S3-IDEMPOTENT] a second run writes nothing, line endings survive";
            string old = OldUiConfig();
            string cctv = CctvStationFile(RetiredCctvFocusBlock("false"));
            string once = RunUiChain(old, cctv, out _);
            Assert(HudThemeConfigMigration.Rewrite(once, out _) == null,
                row + ": the first migration must change nothing once [06 - UI Theme] is gone.");
            Assert(StationHudConfigMigration.Rewrite(once, cctv, out _) == null, row + ": the station migration must be done.");
            Assert(UiConfigSectionMigration.Rewrite(once, out string summary) == null && summary == null,
                row + ": a second run must return null and no summary.");

            string crlf = RunUiChain(old.Replace("\n", "\r\n"), cctv.Replace("\n", "\r\n"), out _);
            Assert(crlf != null && crlf.Replace("\r\n", string.Empty).IndexOf('\n') < 0 && crlf == once.Replace("\n", "\r\n"),
                row + ": a CRLF cfg must stay CRLF throughout and read as the LF result does.");

            // An entry appended to an existing section, and a file whose last section was an old one.
            Assert(UiConfigSectionMigration.Rewrite("[General]\n\nA = 1\n\n[Theme]\n\nHUD Theme = Vanilla\n\n[06 - UI Theme]\n\nColor Theme = Blue", out _)
                == "[General]\n\nA = 1\n\n[Theme]\n\nHUD Theme = Vanilla\n\nColor Theme = Blue\n",
                row + ": an entry appended to an existing section follows its last entry after a blank line.");
            string tail = UiConfigSectionMigration.Rewrite("[Theme]\nHUD Theme = Vanilla\n[06 - UI Theme]\nColor Theme = Blue\n", out _);
            Assert(tail.EndsWith("\n", StringComparison.Ordinal) && EntriesOf(tail)[("Theme", "Color Theme")] == "Blue",
                row + ": a file that ended in a newline must still end in one when its last section was an old one.");
        }

        private static void TestUiSectionMissingOrEmptyConfigWritesNothing(string root)
        {
            const string row = "[1523-S3-MISSING] a missing, empty or unrelated cfg is left alone";
            Assert(UiConfigSectionMigration.Rewrite(null, out string nullSummary) == null && nullSummary == null, row + ": null text.");
            Assert(UiConfigSectionMigration.Rewrite(string.Empty, out _) == null, row + ": empty text.");
            Assert(UiConfigSectionMigration.Rewrite(HudThemeFile(ColorThemeBlock("Blue")).Replace("06 - UI Theme", "Other"), out _) == null,
                row + ": a cfg with neither old section.");

            Directory.CreateDirectory(root);
            string missing = Path.Combine(root, "never-created.cfg");
            var config = new ConfigFile { ConfigFilePath = missing };
            Assert(!UiConfigSectionMigration.MigrateSafely(config, new ManualLogSource()) && !File.Exists(missing) && config.ReloadCount == 0,
                row + ": a missing file must not be created or reloaded.");
            Assert(!UiConfigSectionMigration.MigrateSafely(null, new ManualLogSource())
                && !UiConfigSectionMigration.MigrateSafely(new ConfigFile(), new ManualLogSource()),
                row + ": no config and no path are both a no-op.");

            string empty = Path.Combine(root, "empty.cfg");
            File.WriteAllText(empty, string.Empty);
            var emptyConfig = new ConfigFile { ConfigFilePath = empty };
            Assert(!UiConfigSectionMigration.MigrateSafely(emptyConfig, new ManualLogSource())
                && new FileInfo(empty).Length == 0 && emptyConfig.ReloadCount == 0,
                row + ": an empty file stays empty and unreloaded.");
        }

        private static void TestUiSectionMigrateSafelyReloadsOnceAndNeverThrows(string root)
        {
            const string row = "[1523-S3-SAFELY] MigrateSafely reloads once, never throws";
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, HudThemeCfgName);
            File.WriteAllText(path, OldUiConfig());
            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            Assert(UiConfigSectionMigration.MigrateSafely(config, log) && config.ReloadCount == 1 && log.Infos.Count == 1
                && log.Warnings.Count == 0, row + ": one write, one reload, one info line.");
            string hash = Sha256(path);
            Assert(!UiConfigSectionMigration.MigrateSafely(config, log) && hash == Sha256(path) && config.ReloadCount == 1,
                row + ": a second run must not write or reload.");

            string failing = Path.Combine(root, "reload-fails.cfg");
            File.WriteAllText(failing, OldUiConfig());
            var failingConfig = new ConfigFile { ConfigFilePath = failing, ThrowOnReload = true };
            var failingLog = new ManualLogSource();
            UiConfigSectionMigration.MigrateSafely(failingConfig, failingLog);
            Assert(failingLog.Warnings.Count == 1 && failingLog.Errors.Count == 0 && EntriesOf(File.ReadAllText(failing)).ContainsKey(("Theme", "HUD Theme")),
                row + ": a failed reload is one warning, not an exception.");
        }

        // Binds one definition through the stub and returns what it read and what it defaults to, as text.
        private static (string Value, string Default) BindUiEntry(ConfigFile config, UiSaved entry)
        {
            if (entry.Default is bool flag)
            {
                ConfigEntry<bool> bound = config.Bind(entry.Section, entry.Key, flag);
                return (UiDefaultText(bound.Value), UiDefaultText(bound.DefaultValue));
            }

            if (entry.Default is float number)
            {
                ConfigEntry<float> bound = config.Bind(entry.Section, entry.Key, number);
                return (UiDefaultText(bound.Value), UiDefaultText(bound.DefaultValue));
            }

            ConfigEntry<string> text = config.Bind(entry.Section, entry.Key, (string)entry.Default);
            return (text.Value, text.DefaultValue);
        }

        private static void TestUiSectionMigratedFileBindsEveryCarriedValue(string root)
        {
            const string row = "[1523-S3-BIND] the migrated cfg binds every entry at its saved value; a fresh cfg at its default";
            Directory.CreateDirectory(root);
            string cctv = CctvStationFile(RetiredCctvFocusBlock("false"));
            string migrated = RunUiChain(OldUiConfig(), cctv, out _);
            string migratedPath = Path.Combine(root, "migrated.cfg");
            File.WriteAllText(migratedPath, migrated);
            var migratedConfig = new ConfigFile { ConfigFilePath = migratedPath };

            // The same file before the migration: the new section names find nothing, which is the loss the rename would cost.
            string unmigratedPath = Path.Combine(root, "unmigrated.cfg");
            File.WriteAllText(unmigratedPath, OldUiConfig());
            var unmigratedConfig = new ConfigFile { ConfigFilePath = unmigratedPath };

            string freshPath = Path.Combine(root, "fresh.cfg");
            File.WriteAllText(freshPath, string.Empty);
            var freshConfig = new ConfigFile { ConfigFilePath = freshPath };

            Assert(UiSavedEntries.Length == 3, row + ": the definitions must cover 2 Theme and 1 Elements entry.");
            foreach (UiSaved entry in UiSavedEntries)
            {
                (string value, string defaultValue) = BindUiEntry(migratedConfig, entry);
                Assert(value == entry.Saved && defaultValue == UiDefaultText(entry.Default),
                    row + $": [{entry.Section}] {entry.Key} must bind the carried {entry.Saved}, bound {value}.");
                Assert(BindUiEntry(unmigratedConfig, entry).Value == UiDefaultText(entry.Default),
                    row + $": [{entry.Section}] {entry.Key} must be unreachable before the migration.");
                (string fresh, string freshDefault) = BindUiEntry(freshConfig, entry);
                Assert(fresh == freshDefault && fresh == UiDefaultText(entry.Default),
                    row + $": [{entry.Section}] {entry.Key} must bind its default on a fresh cfg.");
                Assert(entry.Saved != UiDefaultText(entry.Default), row + ": the fixture must save a non-default " + entry.Key + ".");
            }
        }

        private static void TestUiSectionSeedGuard()
        {
            const string row = "[1523-S3-SEED] the Contracted seed skips a cfg that already holds the UI theme block";
            Assert(UiConfigSectionMigration.HoldsUiThemeBlock("[06 - UI Theme]\nColor Theme = Blue\n"), row + ": the old header.");
            Assert(UiConfigSectionMigration.HoldsUiThemeBlock("[General]\n\n[Theme]\nColor Theme = Blue\n"), row + ": [Theme].");
            Assert(UiConfigSectionMigration.HoldsUiThemeBlock("[Player HUD]\r\nPlayer HUD Scale = 1\r\n"), row + ": [Player HUD], CRLF.");
            Assert(UiConfigSectionMigration.HoldsUiThemeBlock("[Coverage]\n\n[Player HUD] \n"), row + ": a header with trailing space.");
            Assert(!UiConfigSectionMigration.HoldsUiThemeBlock(null) && !UiConfigSectionMigration.HoldsUiThemeBlock(string.Empty),
                row + ": no cfg holds nothing.");
            Assert(!UiConfigSectionMigration.HoldsUiThemeBlock("[Coverage]\nChat Coverage = On\n\n[Visibility]\n\n# [Theme]\nX = [Player HUD]\n"),
                row + ": other sections, a commented header and a value that looks like one do not count.");

            // The launch after the migration: the old header is gone but the seed must still stay out.
            string migrated = UiConfigSectionMigration.Rewrite(OldUiConfig(), out _);
            Assert(!migrated.Contains("[06 - UI Theme]") && UiConfigSectionMigration.HoldsUiThemeBlock(migrated),
                row + ": a migrated cfg has no old header, so only the new sections keep the seed from running again.");
        }
    }
}
