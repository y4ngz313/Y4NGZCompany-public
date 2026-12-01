using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZUI;
using static Checks;

namespace Y4NGZCompany
{
    // HudRetiredKeyMigration drops [Hide HUD] During Landing And Takeoff, which [Hide HUD] During Landing, Takeoff And
    // Report replaces at its default, and [Idle Fade] Clock, each with its generated comment block, before anything binds.
    internal static partial class Program
    {
        private static string IdleClockBlock(string value) =>
            "## When the clock fades while idle.\n# Setting type: HudIdleMode\n# Default value: Follow\n" +
            "# Acceptable values: Follow, Never, Fade, Hide, Minimal\nClock = " + value + "\n\n";

        private const string HotkeyBlock =
            "## The key that hides the HUD for screenshots.\n# Setting type: Key\n# Default value: F10\nHotkey = F5\n\n";

        private const string IdleEnabledBlock =
            "## Fade HUD elements after a quiet spell.\n# Setting type: Boolean\n# Default value: false\nEnabled = true\n\n";

        private const string IdleCompassBlock =
            "## When the compass fades while idle.\n# Setting type: HudIdleMode\n# Default value: Follow\nCompass = Fade\n\n";

        // A cfg with both retired keys saved off their defaults, a hand-added bare duplicate of the transit key, and the
        // same key names in other sections, which are not retired.
        private static string RetiredUiKeysConfig() =>
            "[Hide HUD]\n\n" + StationsBlock("false") + ShipTransitBlock("false") + HotkeyBlock +
            "During Landing And Takeoff = true\n\n" +
            "[Idle Fade]\n\n" + IdleEnabledBlock + IdleClockBlock("Hide") + IdleCompassBlock +
            "[Visibility]\n\n" + ShipTransitBlock("true") +
            "[Elements]\n\n## The clock.\nClock = On\n";

        // The same cfg with the retired entries gone and every other byte kept.
        private static string RetiredUiKeysMigrated() =>
            "[Hide HUD]\n\n" + StationsBlock("false") + HotkeyBlock +
            "[Idle Fade]\n\n" + IdleEnabledBlock + IdleCompassBlock +
            "[Visibility]\n\n" + ShipTransitBlock("true") +
            "[Elements]\n\n## The clock.\nClock = On\n";

        private static void TestRetiredUiKeysGoWithTheirCommentBlocks()
        {
            const string row = "[1954-S2-RETIRED] the retired Hide HUD transit key and Idle Fade Clock go with their comment blocks";
            string old = RetiredUiKeysConfig();
            string expected = RetiredUiKeysMigrated();
            string result = HudRetiredKeyMigration.Rewrite(old, out string summary);
            Assert(result == expected && !string.IsNullOrEmpty(summary),
                row + ": every line of both keys, the duplicate included, goes with its comment block and the blank line after "
                + "it; the same names in other sections and every other byte stay. Got:\n" + result);
            Assert(HudRetiredKeyMigration.Rewrite(result, out string again) == null && again == null,
                row + ": a second run must return null and no summary.");
            Assert(HudRetiredKeyMigration.Rewrite(old.Replace("\n", "\r\n"), out _) == expected.Replace("\n", "\r\n"),
                row + ": a CRLF cfg must stay CRLF and read as the LF result does.");
            Assert(HudRetiredKeyMigration.Rewrite(null, out _) == null && HudRetiredKeyMigration.Rewrite(string.Empty, out _) == null,
                row + ": no cfg text is a no-op.");
            Assert(RunUiChain(old, null, out _) == expected,
                row + ": UiPlugin.Awake's chain drops both keys after the section rename.");
        }

        private static void TestRetiredUiKeysMigrateSafelyAndTheMergedKeyBindsTrue(string root)
        {
            const string row = "[1954-S2-RETIRED-SAFELY] MigrateSafely reloads once, a second run writes nothing, and the merged key binds true";
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, HudThemeCfgName);
            File.WriteAllText(path, RetiredUiKeysConfig());
            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            Assert(HudRetiredKeyMigration.MigrateSafely(config, log) && config.ReloadCount == 1 && log.Infos.Count == 1
                && log.Warnings.Count == 0 && File.ReadAllText(path) == RetiredUiKeysMigrated(),
                row + ": one write, one reload, one info line, and the file as Rewrite returns it.");
            string hash = Sha256(path);
            Assert(!HudRetiredKeyMigration.MigrateSafely(config, log) && hash == Sha256(path) && config.ReloadCount == 1,
                row + ": a second run must not write or reload.");
            Assert(config.Bind("Hide HUD", "During Landing, Takeoff And Report", true).Value,
                row + ": a player whose old landing and takeoff key was saved false binds the merged key at its default, true.");

            string missing = Path.Combine(root, "never-created.cfg");
            var missingConfig = new ConfigFile { ConfigFilePath = missing };
            Assert(!HudRetiredKeyMigration.MigrateSafely(missingConfig, new ManualLogSource()) && !File.Exists(missing)
                && missingConfig.ReloadCount == 0 && !HudRetiredKeyMigration.MigrateSafely(null, new ManualLogSource()),
                row + ": a missing file is not created or reloaded, and no config is a no-op.");

            string failing = Path.Combine(root, "reload-fails.cfg");
            File.WriteAllText(failing, RetiredUiKeysConfig());
            var failingConfig = new ConfigFile { ConfigFilePath = failing, ThrowOnReload = true };
            var failingLog = new ManualLogSource();
            HudRetiredKeyMigration.MigrateSafely(failingConfig, failingLog);
            Assert(failingLog.Warnings.Count == 1 && failingLog.Errors.Count == 0,
                row + ": a failed reload is one warning, not an exception.");
        }
    }
}
