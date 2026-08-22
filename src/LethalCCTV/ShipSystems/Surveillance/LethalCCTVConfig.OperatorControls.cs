using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using CSync.Extensions;
using CSync.Lib;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Surveillance
{
    public partial class LethalCCTVConfig
    {
        private const string RadarSection = "90 - CCTV - Radar";
        private const string LegacyRadarSection = "CCTV Radar";

        private void BindOperatorControls(ConfigFile cfg)
        {
            // === Phase 1.8 — Room-Aware Placement ===
            // Replaces Phase 1's corner-based "one camera per non-excluded tile"
            // model with "one camera per room tile, skip corridors." See
            // TileExclusionFilter.IsCorridor for the predicate and
            // DungeonCameraSpawner's Gate A report for the per-tile verdict log.
            // #542 — these shipped under an unnumbered "CCTV Radar" heading, which
            // sorted them away from every other 8x - CCTV block in the file. The
            // section takes the numbered house style (90: 88 belongs to the retired
            // Station Props import and 89 to Diagnostics); both key names are
            // unchanged, and MigrateLegacyRadarSection below lifts an existing
            // file's old values into the renamed section. The old heading only ever
            // existed in THIS plugin's file, so CctvModuleConfig.LegacySections
            // (which imports from the pre-split shared cfg) cannot cover it.
            UseVanillaRadarFeed = cfg.Bind(
                RadarSection,
                "Use Vanilla Radar Feed",
                true,
                "When true, the CCTV focus radar inset uses a cloned vanilla MapCamera/ManualCameraRenderer feed centered on the active CCTV camera instead of the legacy CPU-drawn DunGen tile schematic. If the vanilla feed cannot be constructed, the old schematic is used as a fallback. Per-client; local entry, not synced.");

            ShowRadarItemBlips = cfg.Bind(
                RadarSection,
                "Show Item Blips",
                true,
                "When true, loose scrap inside the facility on the radar's active floor is drawn as its own blip class. A heavily looted interior can put forty blips on the map at once, so turn this off to de-clutter without losing the camera, player, monster and objective markers. Per-client; local entry, not synced.");

            RadarBlipScale = cfg.Bind(
                RadarSection,
                "Radar Blip Scale",
                1.0f,
                new ConfigDescription(
                    "Multiplies the on-screen size of every radar marker — cameras, crew, monsters, objectives and item blips alike. 1.0 is the authored size. The per-class size hierarchy is a set of fixed ratios underneath this, so raising or lowering it can never make one class read as another. Per-client; local entry, not synced.",
                    new AcceptableValueRange<float>(0.5f, 2.5f)));

            MigrateLegacyRadarSection(cfg);

            ShowOperatorControlsOverlay = cfg.Bind(
                "87 - CCTV - Operator Controls",
                "Show Operator Controls Overlay",
                false,
                "Retired in favour of the CCTV controls sticky note that spawns in the ship (#579); false is the default and the shipped experience. True brings the old top-left tooltip panel back as a fallback for anyone who has lost or stowed the note. This value governs the panel in every mode. The H keybind that flips it mid-session is live only while Enable Operator Debug Tools is on and is inert otherwise; the F1/F2 debug edit menus draw into this same panel, so with debug tools on and this off, H is what brings them back on screen. If the sticky note fails to register at startup the panel is forced on regardless of this setting, so a controls reference is never unavailable. Per-client; local entry, not synced.");

            EnableOperatorDebugTools = cfg.Bind(
                "87 - CCTV - Operator Controls",
                "Enable Operator Debug Tools",
                false,
                "When true, the operator station's developer hotkeys are live: F1 station edit menu, F2 camera placement edit and its F4/F5/F6/Delete actions, F8 first-person arms toggle, and the Alt arms-offset nudge. False (the default) makes all of them inert and hides their panels. Gameplay controls (mouse aim, arrows, SPACE radar, wheel zoom, LMB ping, RMB target, V walkie, E/ESC exit) are unaffected either way. Per-client; local entry, not synced.");

            UseInteractionsApiOperatorSession = cfg.Bind(
                "87 - CCTV - Operator Controls",
                "Use Interactions API Operator Session",
                true,
                "When true, CCTV operator enter/hold/exit animation runs through the Y4NGZInteractions live-body API. If the API or pack is unavailable, CCTV logs the reason and uses the existing legacy path. Per-client; local entry, not synced.");

            // The whole operator-presentation calibration family — live arms,
            // visor retention, operator root, the Api shoulder/camera anchors,
            // shoulder-cap plugs, elbow poles, hand rest frames and the
            // debug-nudge hand offsets — was promoted from config to constants
            // in Y4NGZPlayerAnimationBridge for 1.0 (#575). These are
            // calibration, not preference: every one already sat at its code
            // default, and a stale fresh-install value regenerating out of tune
            // is a visual regression, not a player choice.

            LocalAuthoredOperatorAnimationsEnabled = cfg.Bind(
                "87 - CCTV - Operator Controls",
                "Enable Local Authored Operator Animations",
                false,
                "Legacy-path opt-in used only when the Interactions API operator session is disabled or unavailable. When false, the legacy local first-person controller is suppressed while remote third-person sync remains available.");
        }

        /// <summary>
        /// #542 follow-up: lifts values a player dialled in under the old unnumbered
        /// [CCTV Radar] heading into the renamed section. After the rename, the old
        /// block's entries survive in BepInEx's orphan store (never re-bound), so
        /// without this a player who set "Use Vanilla Radar Feed = false" would have
        /// it silently reset to true and a dead block left behind in the file. The
        /// orphan store is internal, so this is reflection, best-effort, and loud on
        /// failure - a config that cannot migrate must not stop the plugin.
        /// </summary>
        private void MigrateLegacyRadarSection(ConfigFile cfg)
        {
            try
            {
                PropertyInfo orphansProperty = typeof(ConfigFile).GetProperty(
                    "OrphanedEntries",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var orphans = orphansProperty?.GetValue(cfg) as Dictionary<ConfigDefinition, string>;
                if (orphans == null || orphans.Count == 0)
                    return;

                int migrated = 0;
                migrated += MigrateOrphanedRadarBool(orphans, "Use Vanilla Radar Feed", UseVanillaRadarFeed);
                migrated += MigrateOrphanedRadarBool(orphans, "Show Item Blips", ShowRadarItemBlips);
                if (migrated > 0)
                {
                    // Also persists the orphan removals, so the stale [CCTV Radar]
                    // block disappears from the file instead of lingering.
                    cfg.Save();
                    SurveillanceBootstrap.Log?.LogInfo(
                        $"[LethalCCTV] Migrated {migrated} radar setting(s) from the legacy " +
                        $"[{LegacyRadarSection}] section to [{RadarSection}].");
                }
            }
            catch (Exception ex)
            {
                SurveillanceBootstrap.Log?.LogWarning(
                    $"[LethalCCTV] Could not migrate the legacy [{LegacyRadarSection}] section to " +
                    $"[{RadarSection}] ({ex.GetType().Name}: {ex.Message}). Any customized values under " +
                    $"[{LegacyRadarSection}] must be re-set under [{RadarSection}].");
            }
        }

        private static int MigrateOrphanedRadarBool(
            Dictionary<ConfigDefinition, string> orphans,
            string key,
            ConfigEntry<bool> entry)
        {
            var definition = new ConfigDefinition(LegacyRadarSection, key);
            if (entry == null || !orphans.TryGetValue(definition, out string raw))
                return 0;

            orphans.Remove(definition);
            if (bool.TryParse(raw?.Trim(), out bool value) && entry.Value != value)
                entry.Value = value;
            return 1;
        }

        private void BindFocusMouselook(ConfigFile cfg)
        {
            // === Phase X — Focus Mouselook ===
            PitchClampDeg = cfg.Bind(
                "87 - CCTV - Operator Controls",
                "Pitch Clamp Degrees",
                75.0f,
                "Maximum absolute pitch (up or down) from spawn baseline applied to the active pane while focused. 75° hits the edge of comfortable viewing without flipping over the pole. Per-client; not synced.");

            YawClampDeg = cfg.Bind(
                "87 - CCTV - Operator Controls",
                "Yaw Clamp Degrees",
                90.0f,
                "Maximum absolute yaw from spawn baseline applied to the active pane. Every spawned camera is a mounted interior camera, so this arc is always enforced. Per-client; not synced.");

            MouselookSensitivityMul = cfg.Bind(
                "87 - CCTV - Operator Controls",
                "Mouselook Sensitivity Multiplier",
                1.0f,
                "Multiplier applied to vanilla look sensitivity for the focused CCTV pan. 1.0 matches the player look; lower for finer aim, higher for snappier sweeps. Per-client; not synced.");
        }
    }
}
