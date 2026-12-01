using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (S1): the "&gt; HUD settings" page's own order: its sections, and the rows of each, by id. The page never
    /// orders by registration, so a sibling plugin loading first or last lands its rows in the same place.
    /// <see cref="NativeSettingsLayout.GroupBySection"/> applies it: listed sections in this order, then every other
    /// section sorted by name; in a section, its listed rows in this order, then every other row grouped by id owner
    /// (the id up to its last '.') sorted by name, in registration order within one owner. A row keeps the section it
    /// registered under: a listed id registered under another section is an unlisted row there. A section name is
    /// the display name; it need not be a cfg section: Visor and damage holds rows that write [Visor FX], [Helmet],
    /// [Damage Feedback] and [Theme].
    /// </summary>
    internal static class NativeSettingsPageOrder
    {
        internal const string Theme = "Theme";
        internal const string Elements = "Elements";
        internal const string IdleFade = "Idle Fade";
        internal const string HideHud = HudSettingsSections.HideHud;
        internal const string VisorAndDamage = "Visor and damage";
        internal const string Scan = "Scan";
        /// <summary>Contracted's section; its rows are Contracted's own.</summary>
        internal const string Contracts = "Contracts";

        private static readonly string[] Sections =
            { Theme, Elements, IdleFade, HideHud, VisorAndDamage, Scan, Contracts };

        // Index-aligned with Sections.
        private static readonly string[][] Rows =
        {
            new[]
            {
                NativeSettingsRegistry.ThemeId, NativeSettingsRegistry.PresetId, "y4ngz.ui.hud-scale", "y4ngz.ui.hud-opacity",
                "y4ngz.ui.immersive-light",
            },
            new[]
            {
                "y4ngz.ui.compass", "y4ngz.ui.clock-outside", "y4ngz.ui.clock-inside-facility", "y4ngz.ui.clock-format",
                "y4ngz.ui.control-tips", "y4ngz.ui.tooltip-type", "y4ngz.ui.planet-information",
                "y4ngz.ui.weight-unit", "y4ngz.ui.pickup-scan-feedback", "y4ngz.ui.crosshair", "y4ngz.ui.reticle-style",
            },
            new[]
            {
                "y4ngz.ui.fade-hud-when-idle", "y4ngz.ui.idle-delay", "y4ngz.ui.resting-opacity", "y4ngz.ui.vitals-idle",
                "y4ngz.ui.hide-hotbar-when-idle", "y4ngz.ui.compass-idle",
                "y4ngz.ui.control-tips-idle", "y4ngz.ui.chat-idle", "y4ngz.ui.chat-idle-opacity",
            },
            new[]
            {
                "y4ngz.ui.hide-hud-at-stations", "y4ngz.ui.hide-hud-transit-and-report", "y4ngz.takeover.hide-hud",
                "y4ngz.ui.hide-hud-key",
            },
            new[]
            {
                "y4ngz.ui.show-visor", HelmetSettings.ImmersionRowId, HelmetSettings.GlassDepthRowId,
                VisorFogSettings.StrengthRowId, "y4ngz.ui.danger-feedback", "y4ngz.ui.low-health-threshold",
                "y4ngz.ui.insanity-hud-dropout",
            },
            new[] { "y4ngz.ui.scan-sweep-reveal", "y4ngz.ui.scan-show-distance", "y4ngz.ui.scan-threat-tags", "y4ngz.ui.scan-pin-on-hold" },
            new[] { "y4ngz.contracted.contract-card", "y4ngz.contracted.card-style" },
        };

        /// <summary>The section's place in the page's list (case-insensitive); -1 for a section it does not list.</summary>
        internal static int SectionRank(string section)
        {
            for (int i = 0; i < Sections.Length; i++)
            {
                if (string.Equals(Sections[i], section?.Trim(), StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        /// <summary>The row's place in its section's list (case-insensitive); -1 for an unlisted row or section.</summary>
        internal static int RowRank(string section, string id)
        {
            int rank = SectionRank(section);
            if (rank < 0 || id == null)
                return -1;
            string[] rows = Rows[rank];
            for (int i = 0; i < rows.Length; i++)
            {
                if (string.Equals(rows[i], id, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        /// <summary>The plugin that owns an id: the id up to its last '.', or the whole id when it has none.</summary>
        internal static string Owner(string id)
        {
            if (id == null)
                return string.Empty;
            int dot = id.LastIndexOf('.');
            return dot > 0 ? id.Substring(0, dot) : id;
        }

        /// <summary>Case-insensitive name order, ordinal on a tie, so the order never depends on registration.</summary>
        internal static int CompareNames(string a, string b)
        {
            int compare = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            return compare != 0 ? compare : string.CompareOrdinal(a, b);
        }
    }
}
