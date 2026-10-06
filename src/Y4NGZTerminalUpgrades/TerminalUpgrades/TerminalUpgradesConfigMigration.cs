using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCore.Configuration;

namespace Y4NGZCompany.TerminalUpgrades
{
    /// <summary>
    /// Imports the terminal, shop, ship-upgrade and monitor-row settings this plugin took
    /// over in the #666 split. The canonical pre-#666 home was
    /// <c>com.y4ngz.company.shipsystems.cfg</c> (whose own migration no longer claims these
    /// sections); the older monolith and per-feature legacy files are read behind it with
    /// the same section mapping that file used before the split.
    /// </summary>
    internal static class TerminalUpgradesConfigMigration
    {
        internal const string DestinationFileName = "com.y4ngz.company.terminalupgrades.cfg";

        private static readonly string[] FixedSections =
        {
            "74 - Terminal - Shared",
            "74 - Terminal - Notifications",
            "75 - Shop - Shared",
            "75 - Shop - Display",
            "76 - Shop - Categories",
            "77 - Terminal Upgrades - Shared",
            "77 - Ship Upgrades - Prices",
            "77 - Ship Upgrades - Requisition",
            "78 - Ship Systems - Monitor Row"
        };

        internal static void MigrateConfigSafely(ConfigFile config, ManualLogSource log)
        {
            SplitConfigImporter.ImportOnceSafely(
                config,
                log,
                "Y4NGZTerminalUpgrades",
                DestinationFileName,
                new SplitConfigImportSource(
                    "com.y4ngz.company.shipsystems.cfg",
                    MapLegacy,
                    IsPotentiallyOwnedLegacySection),
                new SplitConfigImportSource(
                    "com.y4ngz.company.cfg",
                    MapLegacy,
                    IsPotentiallyOwnedLegacySection),
                new SplitConfigImportSource(
                    "com.y4ngz.lgushipsystems.cfg",
                    MapLegacy,
                    IsPotentiallyOwnedLegacySection),
                new SplitConfigImportSource(
                    "com.y4ngz.lgushop.cfg",
                    MapLegacy,
                    IsPotentiallyOwnedLegacySection),
                new SplitConfigImportSource(
                    "com.y4ngz.lguterminal.cfg",
                    MapLegacy,
                    IsPotentiallyOwnedLegacySection));
        }

        private static SplitConfigTarget MapCanonical(string section, string key)
        {
            return IsOwnedSection(section)
                ? new SplitConfigTarget(section, key)
                : null;
        }

        private static SplitConfigTarget MapLegacy(string section, string key)
        {
            SplitConfigTarget canonical = MapCanonical(section, key);
            if (canonical != null)
                return canonical;

            switch (section)
            {
                case "Main":
                    return Target("75 - Shop - Shared", key);
                case "Display":
                    return Target("75 - Shop - Display", key);
                case "Categories":
                    return Target("76 - Shop - Categories", key);
                case "Notifications":
                    return Target("74 - Terminal - Notifications", key);
                case "Requisition":
                    return Target("77 - Ship Upgrades - Requisition", key);
                case "Terminal":
                    if (string.Equals(key, "Ship Upgrades Keyword", StringComparison.Ordinal))
                        return null;
                    return Target(
                        key == "Menu Title" || key == "Visible Rows"
                            ? "74 - Terminal - Shared"
                            : "77 - Ship Upgrades - Prices",
                        key);
            }

            const string categoryPrefix = "Category.";
            if (section.StartsWith(categoryPrefix, StringComparison.Ordinal)
                && section.Length > categoryPrefix.Length)
            {
                return Target(
                    "76 - Shop - Category " + section.Substring(categoryPrefix.Length),
                    key);
            }

            return null;
        }

        private static bool IsOwnedSection(string section)
        {
            foreach (string fixedSection in FixedSections)
            {
                if (string.Equals(section, fixedSection, StringComparison.Ordinal))
                    return true;
            }

            const string categoryPrefix = "76 - Shop - Category ";
            return section != null
                && section.StartsWith(categoryPrefix, StringComparison.Ordinal)
                && section.Length > categoryPrefix.Length;
        }

        private static bool IsPotentiallyOwnedLegacySection(string section)
        {
            if (IsOwnedSection(section))
                return true;

            switch (section)
            {
                case "Main":
                case "Display":
                case "Categories":
                case "Notifications":
                case "Requisition":
                case "Terminal":
                    return true;
            }

            return section != null && section.StartsWith("Category.", StringComparison.Ordinal);
        }

        private static SplitConfigTarget Target(string section, string key)
        {
            return new SplitConfigTarget(section, key);
        }
    }
}
