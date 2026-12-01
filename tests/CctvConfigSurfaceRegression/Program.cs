using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core;
using static Checks;

internal static class Program
{
    private static readonly string[] CurrentSections =
    {
        "General", "Camera Placement", "Security Systems", "Company Stashes",
        "Mainframe", "Radar", "Ship Monitor", "Diagnostics",
    };


    private sealed class OracleRow
    {
        internal OracleRow(string oldSection, string oldKey, string newSection, string newKey, string type, string defaultValue)
        {
            OldSection = oldSection;
            OldKey = oldKey;
            NewSection = newSection;
            NewKey = newKey;
            Type = type;
            Default = defaultValue;
        }

        internal string OldSection { get; }
        internal string OldKey { get; }
        internal string NewSection { get; }
        internal string NewKey { get; }
        internal string Type { get; }
        internal string Default { get; }
    }

    // Test oracle for config v3: every bound LethalCCTV entry, its pre-v3 (v2) name, its
    // eight-section name, its type and its bound default. Kept separate from the
    // migration's own rename table on purpose.
    private static readonly OracleRow[] Oracle =
    {
        new OracleRow("General", "Ship Starts With CCTV Terminal", "General", "Ship Starts With CCTV Terminal", "bool", "true"),
        new OracleRow("Ship Terminal", "CCTV Terminal Price", "General", "CCTV Terminal Price", "int", "200"),
        new OracleRow("Camera Placement", "Exclude Entrance Tiles", "Camera Placement", "Exclude Main Entrance Rooms", "bool", "false"),
        new OracleRow("Camera Placement", "Exclude Fire Exit Tiles", "Camera Placement", "Exclude Fire Exit Rooms", "bool", "false"),
        new OracleRow("Camera Placement", "Exclude Mineshaft Tunnels", "Camera Placement", "Exclude Mineshaft Tunnels", "bool", "true"),
        new OracleRow("Camera Placement", "Exclude Tiny Tiles", "Camera Placement", "Exclude Tiny Rooms", "bool", "true"),
        new OracleRow("Camera Placement", "Tiny Tile Max Floor Area", "Camera Placement", "Tiny Room Max Floor Area", "float", "25"),
        new OracleRow("Camera Placement", "Tile Name Exclusion Patterns", "Camera Placement", "Excluded Room Names", "string", ""),
        new OracleRow("Camera Placement", "Exclude Corridors", "Camera Placement", "Exclude Corridors", "bool", "true"),
        new OracleRow("Camera Placement", "Corridor Max Connected Doorways", "Camera Placement", "Corridor Max Connected Doorways", "int", "2"),
        new OracleRow("Camera Placement", "Min Horizontal Dimension", "Camera Placement", "Min Horizontal Dimension", "float", "8.5"),
        new OracleRow("Camera Placement", "Min Floor Area", "Camera Placement", "Min Floor Area", "float", "80"),
        new OracleRow("Camera Placement", "Junction Min Degree", "Camera Placement", "Junction Min Connected Doorways", "int", "3"),
        new OracleRow("Camera Placement", "Linear Chain Coverage", "Camera Placement", "Coverage Without Junctions", "string", "DegreeOneEndpoints"),
        new OracleRow("Camera Placement", "Leaf Camera Min Area", "Camera Placement", "Extra Room Camera Min Area", "float", "80"),
        new OracleRow("Camera Placement", "One Camera Per Tile", "Camera Placement", "One Camera Per Room", "bool", "true"),
        new OracleRow("Camera Counts", "Minimum Cameras", "Camera Placement", "Minimum Cameras", "int", "12"),
        new OracleRow("Camera Counts", "Maximum Cameras", "Camera Placement", "Maximum Cameras", "int", "24"),
        new OracleRow("Camera Counts", "Camera Budget Priority", "Camera Placement", "Camera Budget Priority", "string", "MainPathThenDegreeThenArea"),
        new OracleRow("Physical Cameras", "Physical Camera Visuals Enabled", "Camera Placement", "Physical Camera Visuals Enabled", "bool", "true"),
        new OracleRow("Physical Cameras", "Physical Camera Visual Scale", "Camera Placement", "Physical Camera Visual Scale", "float", "1.0"),
        new OracleRow("Security Systems", "All Cameras Passive", "Security Systems", "All Cameras Passive", "bool", "false"),
        new OracleRow("CCTV Security", "Enabled", "Security Systems", "Security Enabled", "bool", "true"),
        new OracleRow("CCTV Security", "EnabledRiskD", "Security Systems", "Security Enabled - Risk D", "bool", "true"),
        new OracleRow("CCTV Security", "EnabledRiskC", "Security Systems", "Security Enabled - Risk C", "bool", "true"),
        new OracleRow("CCTV Security", "EnabledRiskB", "Security Systems", "Security Enabled - Risk B", "bool", "true"),
        new OracleRow("CCTV Security", "EnabledRiskA", "Security Systems", "Security Enabled - Risk A", "bool", "true"),
        new OracleRow("CCTV Security", "EnabledRiskS", "Security Systems", "Security Enabled - Risk S", "bool", "true"),
        new OracleRow("CCTV Security", "ActiveCameraRatio", "Security Systems", "Active Camera Share - Unknown Risk", "float", "0.20"),
        new OracleRow("CCTV Security", "ActiveCameraRatioRiskD", "Security Systems", "Active Camera Share - Risk D", "float", "0.10"),
        new OracleRow("CCTV Security", "ActiveCameraRatioRiskC", "Security Systems", "Active Camera Share - Risk C", "float", "0.15"),
        new OracleRow("CCTV Security", "ActiveCameraRatioRiskB", "Security Systems", "Active Camera Share - Risk B", "float", "0.25"),
        new OracleRow("CCTV Security", "ActiveCameraRatioRiskA", "Security Systems", "Active Camera Share - Risk A", "float", "0.25"),
        new OracleRow("CCTV Security", "ActiveCameraRatioRiskS", "Security Systems", "Active Camera Share - Risk S", "float", "0.35"),
        new OracleRow("CCTV Security", "ActiveCameraMin", "Security Systems", "Minimum Active Cameras", "int", "1"),
        new OracleRow("CCTV Security", "ActiveCameraMax", "Security Systems", "Maximum Active Cameras - Unknown Risk", "int", "4"),
        new OracleRow("CCTV Security", "RotationSeconds", "Security Systems", "Active Camera Rotation Seconds", "float", "90"),
        new OracleRow("CCTV Security", "DetectionSeconds", "Security Systems", "Detection Seconds - Unknown Risk", "float", "1.5"),
        new OracleRow("CCTV Security", "DetectionSecondsRiskD", "Security Systems", "Detection Seconds - Risk D", "float", "1.5"),
        new OracleRow("CCTV Security", "DetectionSecondsRiskC", "Security Systems", "Detection Seconds - Risk C", "float", "1.5"),
        new OracleRow("CCTV Security", "DetectionSecondsRiskB", "Security Systems", "Detection Seconds - Risk B", "float", "1.5"),
        new OracleRow("CCTV Security", "DetectionSecondsRiskA", "Security Systems", "Detection Seconds - Risk A", "float", "1.5"),
        new OracleRow("CCTV Security", "DetectionSecondsRiskS", "Security Systems", "Detection Seconds - Risk S", "float", "1.5"),
        new OracleRow("CCTV Security", "SpottingAlertEnabled", "Security Systems", "Spotting Alert Enabled", "bool", "true"),
        new OracleRow("CCTV Security", "SpottingAlertIntensity", "Security Systems", "Spotting Alert Intensity", "float", "1.0"),
        new OracleRow("CCTV Security", "AlarmDurationSeconds", "Security Systems", "Alarm Duration Seconds", "float", "15"),
        new OracleRow("CCTV Security", "Breakable Cameras", "Security Systems", "Breakable Cameras", "bool", "true"),
        new OracleRow("CCTV Security", "Camera Health", "Security Systems", "Camera Health", "float", "6"),
        new OracleRow("Wall Alarms", "AlarmBlackoutSeconds", "Security Systems", "Alarm Blackout Seconds", "float", "5"),
        new OracleRow("Wall Alarms", "Spawn Wall Alarm Fixtures", "Security Systems", "Spawn Wall Alarm Fixtures", "bool", "true"),
        new OracleRow("Wall Alarms", "AlarmLightIntensity", "Security Systems", "Wall Alarm Light Intensity", "float", "8"),
        new OracleRow("Wall Alarms", "AlarmAudioVolume", "Security Systems", "Wall Alarm Volume", "float", "0.85"),
        new OracleRow("Wall Alarms", "AlarmCooldownSeconds", "Security Systems", "Alarm Cooldown Seconds", "float", "60"),
        new OracleRow("Wall Alarms", "AwarenessPingEnabled", "Security Systems", "Alarm Noise Enabled", "bool", "true"),
        new OracleRow("Wall Alarms", "AwarenessPingRange", "Security Systems", "Alarm Noise Range", "float", "45"),
        new OracleRow("Wall Alarms", "AwarenessPingLoudness", "Security Systems", "Alarm Noise Loudness", "float", "0.9"),
        new OracleRow("Wall Alarms", "AwarenessSecondPingEnabled", "Security Systems", "Alarm Second Noise Enabled", "bool", "false"),
        new OracleRow("Wall Alarms", "AwarenessSecondPingDelaySeconds", "Security Systems", "Alarm Second Noise Delay Seconds", "float", "4"),
        new OracleRow("Wall Alarms", "Close Lockdown Gates During Alarms", "Security Systems", "Close Lockdown Gates During Alarms", "bool", "true"),
        new OracleRow("Physical Cameras", "Security Sweep Enabled", "Security Systems", "Security Sweep Enabled", "bool", "true"),
        new OracleRow("Physical Cameras", "Security Sweep Yaw Degrees", "Security Systems", "Security Sweep Degrees", "float", "44"),
        new OracleRow("Physical Cameras", "Security Sweep Seconds", "Security Systems", "Security Sweep Seconds", "float", "14"),
        new OracleRow("Physical Cameras", "Security Track Degrees Per Second", "Security Systems", "Security Track Degrees Per Second", "float", "38"),
        new OracleRow("Physical Cameras", "Security Detection Indicator Intensity", "Security Systems", "Security Detection Indicator Intensity", "float", "1.0"),
        new OracleRow("Physical Cameras", "Security Idle Cone Intensity", "Security Systems", "Security Idle Cone Intensity", "float", "1.0"),
        new OracleRow("Physical Cameras", "Security Lens Dot Glow", "Security Systems", "Security Lens Dot Glow", "float", "1.0"),
        new OracleRow("Company Stashes", "Enabled", "Company Stashes", "Enabled", "bool", "true"),
        new OracleRow("Company Stashes", "Loot Rolls", "Company Stashes", "Loot Rolls", "int", "2"),
        new OracleRow("Company Stashes", "Loot Pool", "Company Stashes", "Loot Pool", "string", "Gold bar|25|1;Bronze Token|15|1;Silver Token|10|1;Gold Token|5|1;Pistol|7|1;Revolver|6|1;Crowbar|6|1;Machete|5|1;Fire Axe|4|1;Heavy Shotgun|4|1;Assault Rifle|3|1;Bolt-Action Rifle|3|1;Flamethrower|2|1;Extinguisher|2|1;Chainsaw|1|1;RPG-7|1|1;Portal Gun|1|1"),
        new OracleRow("Company Stashes", "Minimum Stashes - Risk D", "Company Stashes", "Minimum Stashes - Risk D", "int", "1"),
        new OracleRow("Company Stashes", "Maximum Stashes - Risk D", "Company Stashes", "Maximum Stashes - Risk D", "int", "4"),
        new OracleRow("Company Stashes", "Minimum Stashes - Risk C", "Company Stashes", "Minimum Stashes - Risk C", "int", "1"),
        new OracleRow("Company Stashes", "Maximum Stashes - Risk C", "Company Stashes", "Maximum Stashes - Risk C", "int", "4"),
        new OracleRow("Company Stashes", "Minimum Stashes - Risk B", "Company Stashes", "Minimum Stashes - Risk B", "int", "1"),
        new OracleRow("Company Stashes", "Maximum Stashes - Risk B", "Company Stashes", "Maximum Stashes - Risk B", "int", "4"),
        new OracleRow("Company Stashes", "Minimum Stashes - Risk A", "Company Stashes", "Minimum Stashes - Risk A", "int", "1"),
        new OracleRow("Company Stashes", "Maximum Stashes - Risk A", "Company Stashes", "Maximum Stashes - Risk A", "int", "4"),
        new OracleRow("Company Stashes", "Minimum Stashes - Risk S", "Company Stashes", "Minimum Stashes - Risk S", "int", "1"),
        new OracleRow("Company Stashes", "Maximum Stashes - Risk S", "Company Stashes", "Maximum Stashes - Risk S", "int", "4"),
        new OracleRow("Company Stashes", "Minimum Stashes - Unknown Risk", "Company Stashes", "Minimum Stashes - Unknown Risk", "int", "1"),
        new OracleRow("Company Stashes", "Maximum Stashes - Unknown Risk", "Company Stashes", "Maximum Stashes - Unknown Risk", "int", "4"),
        new OracleRow("Mainframe", "Enabled", "Mainframe", "Enabled", "bool", "true"),
        new OracleRow("Radar", "Use Vanilla Radar Feed", "Radar", "Use Vanilla Radar Feed", "bool", "true"),
        new OracleRow("Radar", "Show Item Blips", "Radar", "Show Item Blips", "bool", "true"),
        new OracleRow("Radar", "Radar Blip Scale", "Radar", "Radar Blip Scale", "float", "1.0"),
        new OracleRow("Ship Monitor", "GeneralImprovements Feed Screen Index", "Ship Monitor", "General Improvements Feed Screen", "int", "-1"),
        new OracleRow("Ship Monitor", "GeneralImprovements Radar Screen Index", "Ship Monitor", "General Improvements Radar Screen", "int", "-1"),
        new OracleRow("Ship Monitor", "Vanilla Monitor Render Gate", "Ship Monitor", "Vanilla Monitor Render Gate", "bool", "true"),
        new OracleRow("Performance", "Render Hz Per Monitor", "Ship Monitor", "Render Hz Per Monitor", "int", "24"),
        new OracleRow("Performance", "Bodycam Render Hz", "Ship Monitor", "Bodycam Render Hz", "int", "15"),
        new OracleRow("Performance", "Dynamic Active Renderer Enabled", "Ship Monitor", "Slow Unfocused Panes", "bool", "true"),
        new OracleRow("Performance", "Inactive Pane Render Hz", "Ship Monitor", "Unfocused Pane Render Hz", "int", "3"),
        new OracleRow("Performance", "Unmanned Idle Render Hz", "Ship Monitor", "Unmanned Idle Render Hz", "int", "3"),
        new OracleRow("Performance", "Render RT Width", "Ship Monitor", "Feed Resolution Width", "int", "768"),
        new OracleRow("Performance", "Far Clip Plane", "Ship Monitor", "View Distance", "float", "120"),
        new OracleRow("Performance", "Field Of View", "Ship Monitor", "Field Of View", "float", "75"),
        new OracleRow("Performance", "CCTV Shadow Maps Enabled", "Ship Monitor", "CCTV Shadows Enabled", "bool", "true"),
        new OracleRow("Performance", "CCTV Ambient Occlusion Enabled", "Ship Monitor", "CCTV Ambient Occlusion Enabled", "bool", "true"),
        new OracleRow("Display and Lighting", "Night Vision Enabled", "Ship Monitor", "Night Vision Enabled", "bool", "true"),
        new OracleRow("Display and Lighting", "Night Vision Gain", "Ship Monitor", "Night Vision Gain", "float", "4.0"),
        new OracleRow("Display and Lighting", "Night Vision Auto Gain", "Ship Monitor", "Night Vision Auto Gain", "bool", "true"),
        new OracleRow("Display and Lighting", "Automatic Low Light", "Ship Monitor", "Automatic Low Light", "bool", "true"),
        new OracleRow("Display and Lighting", "Night Vision Flip Y", "Ship Monitor", "Flip Feed Vertically", "bool", "true"),
        new OracleRow("Display and Lighting", "Feed Color Retention", "Ship Monitor", "Feed Color Retention", "float", "0.08"),
        new OracleRow("Display and Lighting", "Feed Scanline Strength", "Ship Monitor", "Feed Scanline Strength", "float", "0.018"),
        new OracleRow("Display and Lighting", "Feed Noise Strength", "Ship Monitor", "Feed Noise Strength", "float", "0.006"),
        new OracleRow("Display and Lighting", "Feed Vignette Strength", "Ship Monitor", "Feed Vignette Strength", "float", "0"),
        new OracleRow("Display and Lighting", "Feed Chromatic Aberration", "Ship Monitor", "Feed Chromatic Aberration", "float", "0"),
        new OracleRow("Display and Lighting", "Feed Roll Bar Strength", "Ship Monitor", "Feed Roll Bar Strength", "float", "0"),
        new OracleRow("Display and Lighting", "Feed Roll Bar Speed", "Ship Monitor", "Feed Roll Bar Speed", "float", "0.12"),
        new OracleRow("Display and Lighting", "Feed Curvature Strength", "Ship Monitor", "Feed Curvature Strength", "float", "0"),
        new OracleRow("Display and Lighting", "Feed Interlace Strength", "Ship Monitor", "Feed Interlace Strength", "float", "0"),
        new OracleRow("Display and Lighting", "Feed Dropout Strength", "Ship Monitor", "Feed Dropout Strength", "float", "0"),
        new OracleRow("Display and Lighting", "CCTV Fill Light Enabled", "Ship Monitor", "CCTV Fill Light Enabled", "bool", "true"),
        new OracleRow("Display and Lighting", "CCTV Render Fill Light Enabled", "Ship Monitor", "CCTV Render Fill Light Enabled", "bool", "false"),
        new OracleRow("Display and Lighting", "CCTV Fill Light Intensity", "Ship Monitor", "CCTV Fill Light Intensity", "float", "367"),
        new OracleRow("Display and Lighting", "CCTV Fill Light Range", "Ship Monitor", "CCTV Fill Light Range", "float", "14"),
        new OracleRow("Tracking Boxes", "Show Main Entrance Tracking Box", "Ship Monitor", "Show Main Entrance Tracking Box", "bool", "true"),
        new OracleRow("Tracking Boxes", "Show Fire Exit Tracking Boxes", "Ship Monitor", "Show Fire Exit Tracking Boxes", "bool", "true"),
        new OracleRow("Tracking Boxes", "Show Apparatus Tracking Box", "Ship Monitor", "Show Apparatus Tracking Box", "bool", "true"),
        new OracleRow("Operator Controls", "Show Operator Controls Overlay", "Ship Monitor", "Show Operator Controls Overlay", "bool", "false"),
        new OracleRow("Operator Controls", "Mouselook Sensitivity Multiplier", "Ship Monitor", "Mouselook Sensitivity Multiplier", "float", "1.0"),
        new OracleRow("Operator Permissions", "Allow Radar View", "Ship Monitor", "Allow Radar View", "bool", "true"),
        new OracleRow("Operator Permissions", "Allow Camera Pings", "Ship Monitor", "Allow Camera Pings", "bool", "true"),
        new OracleRow("Operator Permissions", "Allow Walkie Talkie", "Ship Monitor", "Allow Walkie Talkie", "bool", "true"),
        new OracleRow("Operator Permissions", "Allow Target Scanning", "Ship Monitor", "Allow Target Scanning", "bool", "true"),
        new OracleRow("Diagnostics", "Recon Logging Enabled", "Diagnostics", "Recon Logging Enabled", "bool", "false"),
        new OracleRow("Diagnostics", "Placement Debug Logging Enabled", "Diagnostics", "Placement Debug Logging Enabled", "bool", "false"),
        new OracleRow("Diagnostics", "Performance Timing Logging", "Diagnostics", "Performance Timing Logging", "bool", "false"),
        new OracleRow("Display and Lighting", "Low Light Revision", "Diagnostics", "Low Light Revision", "int", "1"),
        new OracleRow("Display and Lighting", "Machine Vision Revision", "Diagnostics", "Machine Vision Revision", "int", "1"),
        new OracleRow("Performance", "Feed Quality Revision", "Diagnostics", "Feed Quality Revision", "int", "1"),
    };

    // Old shipped presentation values (pre-v3 names) that the one-time revision passes
    // rewrite when their marker is missing. Sentinels must stay clear of them.
    private static readonly Dictionary<string, float> RevisionOldValues = new Dictionary<string, float>(StringComparer.Ordinal)
    {
        ["Display and Lighting/Feed Curvature Strength"] = 0.12f,
        ["Display and Lighting/Feed Vignette Strength"] = 0.12f,
        ["Display and Lighting/Feed Chromatic Aberration"] = 0.25f,
        ["Display and Lighting/Feed Roll Bar Strength"] = 0.10f,
        ["Display and Lighting/Feed Interlace Strength"] = 0.06f,
        ["Display and Lighting/Feed Dropout Strength"] = 0.04f,
        ["Display and Lighting/Feed Scanline Strength"] = 0.055f,
        ["Display and Lighting/Feed Noise Strength"] = 0.018f,
        ["Display and Lighting/Night Vision Gain"] = 2f,
        ["Display and Lighting/Feed Color Retention"] = 0.35f,
        ["Performance/Far Clip Plane"] = 40f,
        ["Performance/Render RT Width"] = 512f,
    };

    private const string V3Revisions =
        "[Diagnostics]\nMachine Vision Revision = 1\nLow Light Revision = 1\nFeed Quality Revision = 1\n\n";

    private static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "LethalCCTV-ConfigSurface-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "com.y4ngz.lethalcctv.cfg");
            string input =
                "[80 - CCTV - Ship Terminal]\nCCTV Terminal Price = 500\n\n" +
                "[81 - CCTV - Camera Selection]\nCamera Budget Cap = 18\nCamera Budget Priority = LargestAreaFirst\nOne Camera Per Tile = false\n\n" +
                "[87 - CCTV - Operator Controls]\nShow Operator Controls Overlay = true\nUse Interactions API Operator Session = false\nPitch Clamp Degrees = 20\nYaw Clamp Degrees = 30\n\n" +
                "[Operator Controls]\nEnable Local Authored Operator Animations = true\n\n" +
                "[CCTV Radar]\nUse Vanilla Radar Feed = false\nShow Item Blips = false\nRadar Blip Scale = 1.4\n\n" +
                "[StashLoot]\nExtra Ammo Rolls = 1\nAmmo Items = Flashlight|5|1\n\n" +
                "[Company Stashes]\nLoot Rolls = 3\n\n" +
                "[97 - CCTV Security - Alarms]\nAlarmLightIntensity = 4\n\n" +
                "[CCTV Security]\nBreakableCamerasEnabled = false\nCameraHealth = 8\n\n" +
                "[82 - CCTV - Camera Placement]\nRetired Calibration = 99\n\n" +
                "[88 - CCTV - Exposure]\nCCTV Fixed Exposure EV = 3\n\n" +
                "[Unrelated]\nKeep Me = yes\n" +
                "[Performance]\nRender RT Width = 512\nCCTV Shadow Maps Enabled = false\nFar Clip Plane = 40\n" +
                "[Display and Lighting]\nFeed Curvature Strength = 0.12\nFeed Vignette Strength = 0.31\nFeed Noise Strength = 0.018\nNight Vision Gain = 2\nFeed Color Retention = 0.35\n";
            File.WriteAllText(path, input);

            var config = new ConfigFile(path);
            var log = new ManualLogSource();
            CctvConfigSurfaceMigration.Migrate(config, log);

            string migrated = File.ReadAllText(path);
            AssertValue(migrated, "Ship Monitor", "Feed Curvature Strength", "0");
            AssertValue(migrated, "Ship Monitor", "Feed Vignette Strength", "0.31");
            AssertValue(migrated, "Ship Monitor", "Feed Noise Strength", "0.006");
            AssertValue(migrated, "Diagnostics", "Machine Vision Revision", "1");
            AssertValue(migrated, "Diagnostics", "Low Light Revision", "1");
            AssertValue(migrated, "Ship Monitor", "Night Vision Gain", "4");
            AssertValue(migrated, "Ship Monitor", "Feed Color Retention", "0.08");
            AssertValue(migrated, "Ship Monitor", "View Distance", "120");
            Assert(File.Exists(path + ".pre-low-light.bak"), "Low-light backup missing.");
            AssertValue(migrated, "Ship Monitor", "Feed Resolution Width", "768");
            AssertValue(migrated, "Ship Monitor", "CCTV Shadows Enabled", "true");
            AssertValue(migrated, "Diagnostics", "Feed Quality Revision", "1");
            Assert(File.Exists(path + ".pre-feed-quality.bak"), "Quality preset backup was not written.");
            Assert(File.Exists(path + ".pre-machine-vision.bak"), "Presentation backup was not written.");
            AssertValue(migrated, "General", "CCTV Terminal Price", "500");
            AssertValue(migrated, "Camera Placement", "Maximum Cameras", "18");
            AssertValue(migrated, "Camera Placement", "Camera Budget Priority", "LargestAreaFirst");
            AssertValue(migrated, "Camera Placement", "One Camera Per Room", "false");
            AssertValue(migrated, "Ship Monitor", "Show Operator Controls Overlay", "true");
            AssertValue(migrated, "Radar", "Use Vanilla Radar Feed", "false");
            AssertValue(migrated, "Radar", "Show Item Blips", "false");
            AssertValue(migrated, "Radar", "Radar Blip Scale", "1.4");
            AssertValue(migrated, "Company Stashes", "Loot Rolls", "3");
            AssertValue(migrated, "Company Stashes", "Loot Pool", "Flashlight|5|1");
            AssertValue(migrated, "Security Systems", "Wall Alarm Light Intensity", "4");
            AssertValue(migrated, "Security Systems", "Breakable Cameras", "false");
            AssertValue(migrated, "Security Systems", "Camera Health", "8");
            AssertValue(migrated, "Unrelated", "Keep Me", "yes");
            foreach (string header in ParseConfig(migrated).Headers)
                Assert(header == "Unrelated" || Array.IndexOf(CurrentSections, header) >= 0, "Unexpected section: " + header);
            AssertDoesNotContain(migrated, "80 - CCTV");
            AssertDoesNotContain(migrated, "81 - CCTV");
            AssertDoesNotContain(migrated, "87 - CCTV");
            AssertDoesNotContain(migrated, "CCTV Radar");
            AssertDoesNotContain(migrated, "StashLoot");
            AssertDoesNotContain(migrated, "Extra Ammo Rolls");
            AssertDoesNotContain(migrated, "Ammo Items");
            AssertDoesNotContain(migrated, "BreakableCamerasEnabled");
            AssertDoesNotContain(migrated, "CameraHealth");
            AssertDoesNotContain(migrated, "Use Interactions API Operator Session");
            AssertDoesNotContain(migrated, "Enable Local Authored Operator Animations");
            AssertDoesNotContain(migrated, "Pitch Clamp Degrees");
            AssertDoesNotContain(migrated, "Yaw Clamp Degrees");
            AssertDoesNotContain(migrated, "Retired Calibration");
            AssertDoesNotContain(migrated, "CCTV Fixed Exposure EV");
            AssertDoesNotContain(migrated, "One Camera Per Tile");
            AssertDoesNotContain(migrated, "Render RT Width");
            AssertDoesNotContain(migrated, "Far Clip Plane");
            Assert(File.Exists(path + ".pre-config-v2.bak"), "Migration backup was not written.");
            Assert(File.ReadAllText(path + ".pre-config-v3.bak") == input, "v3 backup did not preserve the original file.");
            Assert(config.ReloadCount == 1, "Migration should reload once.");
            Assert(log.Warnings.Count == 0, "Migration emitted a warning.");
            Assert(log.Infos.Count(line => line.Contains("Config v3 migration moved", StringComparison.Ordinal)) == 1,
                "Migration should log the v3 move count once.");

            string beforeRepeat = Sha256(path);
            var repeatConfig = new ConfigFile(path);
            CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
            Assert(beforeRepeat == Sha256(path), "Repeat migration rewrote a current config.");
            Assert(repeatConfig.ReloadCount == 0, "Repeat migration should not reload.");

            foreach (string[] customPair in new[] {
                new[] { "256", "false" },
                new[] { "1024", "true" },
                new[] { "512", "true" } })
            {
                string customPath = Path.Combine(root, "custom.cfg");
                File.WriteAllText(customPath, "[Display and Lighting]\nMachine Vision Revision = 1\n[Performance]\n" +
                    "Render RT Width = " + customPair[0] + "\nCCTV Shadow Maps Enabled = " + customPair[1] + "\n");
                CctvConfigSurfaceMigration.Migrate(new ConfigFile(customPath), new ManualLogSource());
                string customOutput = File.ReadAllText(customPath);
                AssertValue(customOutput, "Ship Monitor", "Feed Resolution Width", customPair[0]);
                AssertValue(customOutput, "Ship Monitor", "CCTV Shadows Enabled", customPair[1]);
            }
            string customLight = Path.Combine(root, "custom-light.cfg");
            File.WriteAllText(customLight, "[Display and Lighting]\nNight Vision Gain = 3\nFeed Color Retention = 0.6\n[Performance]\nFar Clip Plane = 90\n");
            CctvConfigSurfaceMigration.Migrate(new ConfigFile(customLight), new ManualLogSource());
            string customResult = File.ReadAllText(customLight);
            AssertValue(customResult, "Ship Monitor", "Night Vision Gain", "3");
            AssertValue(customResult, "Ship Monitor", "Feed Color Retention", "0.6");
            AssertValue(customResult, "Ship Monitor", "View Distance", "90");

            // Once marked, even a deliberate return to the old pair must survive the move to v3 names.
            string deliberate = Path.Combine(root, "deliberate.cfg");
            File.WriteAllText(deliberate, "[Display and Lighting]\nMachine Vision Revision = 1\nLow Light Revision = 1\n[Performance]\nFeed Quality Revision = 1\nRender RT Width = 512\nCCTV Shadow Maps Enabled = false\n");
            CctvConfigSurfaceMigration.Migrate(new ConfigFile(deliberate), new ManualLogSource());
            string deliberateOutput = File.ReadAllText(deliberate);
            AssertValue(deliberateOutput, "Ship Monitor", "Feed Resolution Width", "512");
            AssertValue(deliberateOutput, "Ship Monitor", "CCTV Shadows Enabled", "false");
            AssertValue(deliberateOutput, "Diagnostics", "Feed Quality Revision", "1");
            Assert(!File.Exists(deliberate + ".pre-feed-quality.bak"), "A marked low-quality setting got a quality backup.");
            Assert(!File.Exists(deliberate + ".pre-machine-vision.bak"), "A marked file got a presentation backup.");
            Assert(!File.Exists(deliberate + ".pre-low-light.bak"), "A marked file got a low-light backup.");
            Assert(!File.Exists(deliberate + ".pre-config-v2.bak"), "A v2-current file got a v2 backup.");
            Assert(File.Exists(deliberate + ".pre-config-v3.bak"), "A v2-current file missed its v3 backup.");

            CheckOracleFullSet(root);
            CheckV1ChainToV3(root);
            CheckV3MarkersKeepValues(root);
            CheckV3NamePrecedence(root);
            CheckV3RetiredOrphan(root);
            CheckCameraCycleSecondsRetired(root);
            CheckOperatorDebugToolsRetired(root);
            CheckOperatorArmsTraceRetired(root);
            CheckPlacementProbeRetired(root);
            CheckLockdownDrillRetired(root);
            CheckFixtureEnableMigration(root);
            CheckStashLootPoolDefaultMigration(root);
            CheckStashLootAvailability();

            Console.WriteLine("LethalCCTV config surface regression tests passed.");
            return 0;
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    private static void CheckOracleFullSet(string root)
    {
        var oldPairs = new HashSet<string>(StringComparer.Ordinal);
        var newPairs = new HashSet<string>(StringComparer.Ordinal);
        foreach (OracleRow row in Oracle)
        {
            Assert(oldPairs.Add(row.OldSection + "/" + row.OldKey), "Duplicate old name: " + row.OldSection + "/" + row.OldKey);
            Assert(newPairs.Add(row.NewSection + "/" + row.NewKey), "Duplicate new name: " + row.NewSection + "/" + row.NewKey);
        }
        // A moved v2 name that is also some setting's v3 name would migrate again on every launch.
        int movedRows = 0;
        foreach (OracleRow row in Oracle)
        {
            if (row.OldSection == row.NewSection && row.OldKey == row.NewKey)
                continue;
            movedRows++;
            Assert(!newPairs.Contains(row.OldSection + "/" + row.OldKey), "Old name collides with a v3 name: " + row.OldSection + "/" + row.OldKey);
        }

        // Generated fixture: every pre-v3 name holds a distinct non-default sentinel.
        // The three revision markers are only checked for presence by the migration (no
        // value is ever compared), so default + offset still reads as "already applied".
        var sentinels = new string[Oracle.Length];
        for (int i = 0; i < Oracle.Length; i++)
        {
            OracleRow row = Oracle[i];
            sentinels[i] = Sentinel(row, i);
            Assert(sentinels[i] != row.Default, "Sentinel equals default for " + row.NewKey);
            if (RevisionOldValues.TryGetValue(row.OldSection + "/" + row.OldKey, out float oldShipped))
            {
                float sentinelValue = float.Parse(sentinels[i], NumberStyles.Float, CultureInfo.InvariantCulture);
                Assert(Math.Abs(sentinelValue - oldShipped) >= 0.001f, "Sentinel collides with an old shipped value for " + row.OldKey);
            }
        }

        var fixture = new StringBuilder();
        foreach (IGrouping<string, int> section in Enumerable.Range(0, Oracle.Length).GroupBy(i => Oracle[i].OldSection))
        {
            fixture.Append('[').Append(section.Key).Append("]\n\n");
            foreach (int i in section)
                fixture.Append(Oracle[i].OldKey).Append(" = ").Append(sentinels[i]).Append('\n');
            fixture.Append('\n');
        }
        string fixtureText = fixture.ToString();

        string path = Path.Combine(root, "oracle-full.cfg");
        File.WriteAllText(path, fixtureText);
        var config = new ConfigFile(path);
        var log = new ManualLogSource();
        CctvConfigSurfaceMigration.Migrate(config, log);
        string output = File.ReadAllText(path);
        ParsedConfig parsed = ParseConfig(output);

        Assert(parsed.Headers.Count == CurrentSections.Length, "Expected eight section headings, got " + parsed.Headers.Count + ".");
        Assert(new HashSet<string>(parsed.Headers).SetEquals(CurrentSections), "Section set differs: " + string.Join(", ", parsed.Headers));
        Assert(parsed.Entries.Count == Oracle.Length, "Expected " + Oracle.Length + " entries, got " + parsed.Entries.Count + ".");
        var outputPairs = new HashSet<string>(parsed.Entries.Select(entry => entry.Section + "/" + entry.Key), StringComparer.Ordinal);
        Assert(outputPairs.Count == Oracle.Length, "Output repeats a setting.");
        Assert(outputPairs.SetEquals(newPairs), "Output names differ from the v3 names: " +
            string.Join(", ", outputPairs.Except(newPairs)) + " | missing " + string.Join(", ", newPairs.Except(outputPairs)));
        for (int i = 0; i < Oracle.Length; i++)
            AssertValue(output, Oracle[i].NewSection, Oracle[i].NewKey, sentinels[i]);

        Assert(File.Exists(path + ".pre-config-v3.bak"), "Full-set v3 backup missing.");
        Assert(File.ReadAllText(path + ".pre-config-v3.bak") == fixtureText, "Full-set v3 backup differs from the fixture.");
        Assert(!File.Exists(path + ".pre-config-v2.bak"), "A v2-current file got a v2 backup.");
        Assert(!File.Exists(path + ".pre-machine-vision.bak"), "Marked file got a presentation backup.");
        Assert(!File.Exists(path + ".pre-feed-quality.bak"), "Marked file got a quality backup.");
        Assert(!File.Exists(path + ".pre-low-light.bak"), "Marked file got a low-light backup.");
        Assert(config.ReloadCount == 1, "Full-set migration should reload once.");
        Assert(log.Warnings.Count == 0, "Full-set migration emitted a warning.");
        Assert(log.Infos.Count == 1 && log.Infos[0].Contains("Config v3 migration moved " + movedRows + " and retired 0 setting(s)", StringComparison.Ordinal),
            "Full-set migration should log one v3 line with " + movedRows + " moves.");

        string beforeRepeat = Sha256(path);
        var repeatConfig = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
        Assert(Sha256(path) == beforeRepeat, "Second full-set migration changed the file.");
        Assert(repeatConfig.ReloadCount == 0, "Second full-set migration reloaded.");

        Console.WriteLine("Full set: " + string.Join(", ", parsed.Headers) + " | " + parsed.Entries.Count +
            " settings, " + movedRows + " moved by v3.");
    }

    private static string Sentinel(OracleRow row, int index)
    {
        switch (row.Type)
        {
            case "bool":
                return bool.Parse(row.Default) ? "false" : "true";
            case "int":
                return (int.Parse(row.Default, CultureInfo.InvariantCulture) + index + 1).ToString(CultureInfo.InvariantCulture);
            case "float":
                // Offsets are multiples of 0.25 (exact in binary); decimal keeps the sum's text exact.
                decimal value = decimal.Parse(row.Default, CultureInfo.InvariantCulture) + (index + 1) * 0.25m;
                return value.ToString("0.############", CultureInfo.InvariantCulture);
            case "string":
                return "c1-sentinel-" + (index + 1).ToString(CultureInfo.InvariantCulture);
            default:
                throw new InvalidOperationException("Unknown oracle type " + row.Type);
        }
    }

    private static void CheckV1ChainToV3(string root)
    {
        string path = Path.Combine(root, "v1-chain.cfg");
        string input =
            "[80 - CCTV - Ship Terminal]\nCCTV Terminal Price = 450\n\n" +
            "[81 - CCTV - Camera Selection]\nCamera Budget Cap = 21\nOne Camera Per Tile = false\nExclude Entrance Tiles = true\n\n" +
            "[StashLoot]\nExtra Ammo Rolls = 5\nAmmo Items = Shovel|9|1\n\n" +
            "[CCTV Security]\nBreakableCamerasEnabled = false\nCameraHealth = 9\n\n" +
            "[96 - CCTV Security - Shared]\nActiveCameraRatio = 0.3\n\n" +
            "[97 - CCTV Security - Alarms]\nAwarenessPingRange = 30\n\n" +
            "[87 - CCTV - Operator Controls]\nShow Operator Controls Overlay = true\n\n" +
            "[CCTV Radar]\nRadar Blip Scale = 1.6\n\n" +
            "[84 - CCTV - Rendering]\nRender RT Width = 512\nCCTV Shadow Maps Enabled = false\n\n" +
            "[85 - CCTV - Display and Lighting]\nFeed Noise Strength = 0.018\nNight Vision Flip Y = false\n\n" +
            "[86 - CCTV - Physical Cameras]\nSecurity Sweep Yaw Degrees = 30\n\n" +
            "[89 - CCTV - Diagnostics]\nRecon Logging Enabled = true\n";
        File.WriteAllText(path, input);
        var config = new ConfigFile(path);
        var log = new ManualLogSource();
        CctvConfigSurfaceMigration.Migrate(config, log);
        string output = File.ReadAllText(path);

        AssertValue(output, "General", "CCTV Terminal Price", "450");
        AssertValue(output, "Camera Placement", "Maximum Cameras", "21");
        AssertValue(output, "Camera Placement", "One Camera Per Room", "false");
        AssertValue(output, "Camera Placement", "Exclude Main Entrance Rooms", "true");
        AssertValue(output, "Company Stashes", "Loot Rolls", "5");
        AssertValue(output, "Company Stashes", "Loot Pool", "Shovel|9|1");
        AssertValue(output, "Security Systems", "Breakable Cameras", "false");
        AssertValue(output, "Security Systems", "Camera Health", "9");
        AssertValue(output, "Security Systems", "Active Camera Share - Unknown Risk", "0.3");
        AssertValue(output, "Security Systems", "Alarm Noise Range", "30");
        AssertValue(output, "Ship Monitor", "Show Operator Controls Overlay", "true");
        AssertValue(output, "Radar", "Radar Blip Scale", "1.6");
        AssertValue(output, "Ship Monitor", "Feed Resolution Width", "768");
        AssertValue(output, "Ship Monitor", "CCTV Shadows Enabled", "true");
        AssertValue(output, "Ship Monitor", "Feed Noise Strength", "0.006");
        AssertValue(output, "Ship Monitor", "Flip Feed Vertically", "false");
        AssertValue(output, "Security Systems", "Security Sweep Degrees", "30");
        AssertValue(output, "Diagnostics", "Recon Logging Enabled", "true");
        AssertValue(output, "Diagnostics", "Machine Vision Revision", "1");
        AssertValue(output, "Diagnostics", "Low Light Revision", "1");
        AssertValue(output, "Diagnostics", "Feed Quality Revision", "1");
        foreach (string header in ParseConfig(output).Headers)
            Assert(Array.IndexOf(CurrentSections, header) >= 0, "v1 chain left section " + header);

        Assert(config.ReloadCount == 1, "v1 chain should reload once.");
        Assert(log.Warnings.Count == 0, "v1 chain emitted a warning.");
        foreach (string suffix in new[] { ".pre-config-v2.bak", ".pre-config-v3.bak", ".pre-machine-vision.bak", ".pre-feed-quality.bak", ".pre-low-light.bak" })
            Assert(File.Exists(path + suffix) && File.ReadAllText(path + suffix) == input, "v1 chain backup " + suffix + " does not hold the original.");

        string beforeRepeat = Sha256(path);
        var repeatConfig = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
        Assert(Sha256(path) == beforeRepeat, "Second v1 chain migration changed the file.");
        Assert(repeatConfig.ReloadCount == 0, "Second v1 chain migration reloaded.");
    }

    private static void CheckV3MarkersKeepValues(string root)
    {
        // Markers under Diagnostics count as applied: old shipped values under v3 names are a
        // deliberate choice by now and must not be rewritten.
        string path = Path.Combine(root, "v3-marked.cfg");
        string input = V3Revisions +
            "[Ship Monitor]\nFeed Curvature Strength = 0.12\nFeed Vignette Strength = 0.12\nFeed Chromatic Aberration = 0.25\n" +
            "Feed Roll Bar Strength = 0.1\nFeed Interlace Strength = 0.06\nFeed Dropout Strength = 0.04\nFeed Scanline Strength = 0.055\n" +
            "Feed Noise Strength = 0.018\nNight Vision Gain = 2\nFeed Color Retention = 0.35\nView Distance = 40\n" +
            "Feed Resolution Width = 512\nCCTV Shadows Enabled = false\n";
        File.WriteAllText(path, input);
        var config = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(config, new ManualLogSource());
        Assert(File.ReadAllText(path) == input, "A marked v3 file was rewritten.");
        Assert(config.ReloadCount == 0, "A marked v3 file reloaded.");
        Assert(!Directory.GetFiles(root, "*.bak").Any(file => Path.GetFileName(file).StartsWith("v3-marked.cfg.", StringComparison.Ordinal)),
            "A marked v3 file got a backup.");
    }

    private static void CheckV3RetiredOrphan(string root)
    {
        // Only the one orphan Y4NGZCompany key is dropped; its neighbours and other unknown
        // sections are preserved exactly.
        string path = Path.Combine(root, "orphan.cfg");
        string input = V3Revisions +
            "[Interior Support]\nDetailedPlacementRejectLogging = false\nSome Other Key = keep|this; value\n\n" +
            "[Someone Else]\nTheir Key = 7.25\nAnother = Mixed Case Text\n";
        File.WriteAllText(path, input);
        var config = new ConfigFile(path);
        var log = new ManualLogSource();
        CctvConfigSurfaceMigration.Migrate(config, log);
        string output = File.ReadAllText(path);
        ParsedConfig parsed = ParseConfig(output);
        Assert(ReadValue(output, "Interior Support", "DetailedPlacementRejectLogging") == null, "Orphan key survived.");
        Assert(parsed.Entries.Count(entry => entry.Section == "Interior Support") == 1, "Interior Support lost or kept extra keys.");
        AssertValue(output, "Interior Support", "Some Other Key", "keep|this; value");
        Assert(parsed.Entries.Count(entry => entry.Section == "Someone Else") == 2, "Unrelated section changed shape.");
        AssertValue(output, "Someone Else", "Their Key", "7.25");
        AssertValue(output, "Someone Else", "Another", "Mixed Case Text");
        Assert(File.Exists(path + ".pre-config-v3.bak") && File.ReadAllText(path + ".pre-config-v3.bak") == input,
            "Orphan retirement backup does not hold the original.");
        Assert(!File.Exists(path + ".pre-config-v2.bak"), "Orphan retirement wrote a v2 backup.");
        Assert(config.ReloadCount == 1, "Orphan retirement should reload once.");
        Assert(log.Infos.Count == 1 && log.Infos[0].Contains("moved 0 and retired 1 setting(s)", StringComparison.Ordinal),
            "Orphan retirement should log one retired setting.");
        string beforeRepeat = Sha256(path);
        var repeatConfig = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
        Assert(Sha256(path) == beforeRepeat, "Second orphan migration changed the file.");
        Assert(repeatConfig.ReloadCount == 0, "Second orphan migration reloaded.");

        string alonePath = Path.Combine(root, "orphan-alone.cfg");
        string aloneInput = V3Revisions + "[Interior Support]\nDetailedPlacementRejectLogging = true\n";
        File.WriteAllText(alonePath, aloneInput);
        var aloneConfig = new ConfigFile(alonePath);
        CctvConfigSurfaceMigration.Migrate(aloneConfig, new ManualLogSource());
        string aloneOutput = File.ReadAllText(alonePath);
        AssertDoesNotContain(aloneOutput, "[Interior Support]");
        AssertDoesNotContain(aloneOutput, "DetailedPlacementRejectLogging");
        AssertValue(aloneOutput, "Diagnostics", "Feed Quality Revision", "1");
        Assert(aloneConfig.ReloadCount == 1, "Lone orphan retirement should reload once.");
        Assert(File.ReadAllText(alonePath + ".pre-config-v3.bak") == aloneInput, "Lone orphan backup does not hold the original.");
    }

    // Camera Cycle Seconds goes on every run, under its v2 name Cycle Seconds as under its v3 name;
    // every other key keeps its value and v2 names still move. A file without the key is left alone.
    private static void CheckCameraCycleSecondsRetired(string root)
    {
        CheckRetiredKeyRemoved(root, "cycle-seconds-v2", "Cycle Seconds",
            "[Display and Lighting]\nMachine Vision Revision = 1\nLow Light Revision = 1\n\n" +
            "[Performance]\nFeed Quality Revision = 1\nRender Hz Per Monitor = 30\n\n" +
            "[Ship Monitor]\nCycle Seconds = 12\nGeneralImprovements Feed Screen Index = 2\n" +
            "GeneralImprovements Radar Screen Index = 3\nVanilla Monitor Render Gate = false\n\n" +
            "[Someone Else]\nTheir Key = 7.25\n",
            "moved 6 and retired 1 setting(s)", v2Backup: false,
            ("Diagnostics", "Machine Vision Revision", "1"), ("Diagnostics", "Low Light Revision", "1"),
            ("Diagnostics", "Feed Quality Revision", "1"), ("Ship Monitor", "Render Hz Per Monitor", "30"),
            ("Ship Monitor", "General Improvements Feed Screen", "2"), ("Ship Monitor", "General Improvements Radar Screen", "3"),
            ("Ship Monitor", "Vanilla Monitor Render Gate", "false"), ("Someone Else", "Their Key", "7.25"));

        string v3Input = V3Revisions +
            "[Ship Monitor]\nCamera Cycle Seconds = 12\nGeneral Improvements Feed Screen = 2\nVanilla Monitor Render Gate = false\n\n" +
            "[Someone Else]\nTheir Key = 7.25\n";
        CheckRetiredKeyRemoved(root, "cycle-seconds-v3", "Cycle Seconds", v3Input, "moved 0 and retired 1 setting(s)", v2Backup: false,
            ParseConfig(v3Input).Entries.Where(entry => entry.Key != "Camera Cycle Seconds").ToArray());

        CheckWithoutRetiredKeyUntouched(root, "cycle-seconds-absent",
            v3Input.Replace("Camera Cycle Seconds = 12\n", string.Empty, StringComparison.Ordinal));
    }

    // Enable Operator Debug Tools goes on every run under each published section: 87 - CCTV - Operator Controls
    // (1.0.x), Operator Controls (1.1.0, 1.2.0) and Ship Monitor (1.3.x). Every other key keeps its value and older
    // names still move; an existing v3 backup is kept; a file without the key is left alone.
    private static void CheckOperatorDebugToolsRetired(string root)
    {
        const string key = "Enable Operator Debug Tools";
        string Input(string section) => V3Revisions + "[" + section + "]\nShow Operator Controls Overlay = true\n" + key +
            " = true\nMouselook Sensitivity Multiplier = 1.5\n\n[Someone Else]\nTheir Key = 7.25\n";
        (string Section, string Key, string Value)[] expected =
            ParseConfig(Input("Ship Monitor")).Entries.Where(entry => entry.Key != key).ToArray();

        CheckRetiredKeyRemoved(root, "debug-tools-v1", key, Input("87 - CCTV - Operator Controls"),
            "moved 2 and retired 1 setting(s)", v2Backup: true, expected);
        CheckRetiredKeyRemoved(root, "debug-tools-v2", key, Input("Operator Controls"),
            "moved 2 and retired 1 setting(s)", v2Backup: false, expected);
        CheckRetiredKeyRemoved(root, "debug-tools-v3", key, Input("Ship Monitor"),
            "moved 0 and retired 1 setting(s)", v2Backup: false, expected);

        string backedUp = Path.Combine(root, "debug-tools-backed-up.cfg");
        File.WriteAllText(backedUp, Input("Ship Monitor"));
        File.WriteAllText(backedUp + ".pre-config-v3.bak", "older backup");
        CctvConfigSurfaceMigration.Migrate(new ConfigFile(backedUp), new ManualLogSource());
        AssertDoesNotContain(File.ReadAllText(backedUp), key);
        Assert(File.ReadAllText(backedUp + ".pre-config-v3.bak") == "older backup", "An existing v3 backup was replaced.");

        CheckWithoutRetiredKeyUntouched(root, "debug-tools-absent",
            Input("Ship Monitor").Replace(key + " = true\n", string.Empty, StringComparison.Ordinal));
    }

    // Operator Arms Trace Logging goes on every run from [Diagnostics], its only published section. Every other
    // key keeps its value; a file without the key is left alone.
    private static void CheckOperatorArmsTraceRetired(string root)
    {
        const string key = "Operator Arms Trace Logging";
        string input = "[Diagnostics]\nMachine Vision Revision = 1\nLow Light Revision = 1\nFeed Quality Revision = 1\n" + key +
            " = true\nPerformance Timing Logging = false\n\n[Someone Else]\nTheir Key = 7.25\n";
        CheckRetiredKeyRemoved(root, "arms-trace", key, input, "moved 0 and retired 1 setting(s)", v2Backup: false,
            ParseConfig(input).Entries.Where(entry => entry.Key != key).ToArray());

        CheckWithoutRetiredKeyUntouched(root, "arms-trace-absent",
            input.Replace(key + " = true\n", string.Empty, StringComparison.Ordinal));
    }

    // Enable Placement Probe goes on every run under each published section: 89 - CCTV - Diagnostics (1.0.x) and its
    // v2 name Diagnostics. Every other key keeps its value and the v1 section still moves; a file without the key is
    // left alone.
    private static void CheckPlacementProbeRetired(string root)
    {
        const string key = "Enable Placement Probe";
        const string keys = "Placement Debug Logging Enabled = true\n" + key + " = true\nRecon Logging Enabled = false\n\n" +
            "[Someone Else]\nTheir Key = 7.25\n";
        string v1Input = V3Revisions + "[89 - CCTV - Diagnostics]\n" + keys;
        string v2Input = V3Revisions.TrimEnd('\n') + "\n" + keys;
        (string Section, string Key, string Value)[] expected =
            ParseConfig(v2Input).Entries.Where(entry => entry.Key != key).ToArray();

        CheckRetiredKeyRemoved(root, "placement-probe-v1", key, v1Input, "moved 0 and retired 1 setting(s)", v2Backup: true,
            expected);
        CheckRetiredKeyRemoved(root, "placement-probe-v2", key, v2Input, "moved 0 and retired 1 setting(s)", v2Backup: false,
            expected);

        CheckWithoutRetiredKeyUntouched(root, "placement-probe-absent",
            v2Input.Replace(key + " = true\n", string.Empty, StringComparison.Ordinal));
    }

    // The scheduled lockdown drill's three settings go on every run under each published name: Enabled,
    // ProtocolBlackoutSeconds and LockdownDrillCooldownSeconds under 98 - CCTV Security - Protocols (1.0.x) and
    // Security Protocols (1.1.0, 1.2.0), and Security Protocols Enabled, Protocol Blackout Seconds and Lockdown Drill
    // Cooldown Seconds under Mainframe (1.3.x), each with the comment block that version wrote. Every other key keeps
    // its value and older names still move, Alarm Blackout Seconds and the Mainframe master switch among them; an
    // existing v3 backup is kept; a file without the three settings is left alone.
    private static void CheckLockdownDrillRetired(string root)
    {
        const string retired = "Protocol";
        static string Entry(string description, string type, string defaultValue, string range, string key, string value) =>
            "\n## " + description + "\n# Setting type: " + type + "\n# Default value: " + defaultValue + "\n" +
            (range == null ? string.Empty : "# Acceptable value range: From " + range + "\n") + key + " = " + value + "\n";
        string V2Input(string alarms, string protocols) => V3Revisions +
            "[" + alarms + "]\n" +
            Entry("Seconds interior lights shut off when a CCTV security alarm first triggers while wall alarms stay red.",
                "Single", "5", "0 to 8", "AlarmBlackoutSeconds", "6") + "\n" +
            "[" + protocols + "]\n" +
            Entry("When true, the unhacked mainframe schedules fire alarm tests, camera calibration sweeps, and lockdown drills.",
                "Boolean", "false", null, "Enabled", "true") +
            Entry("Seconds interior lights shut off at the start of each protocol event while wall alarms stay red.",
                "Single", "2.5", "0 to 8", "ProtocolBlackoutSeconds", "4") +
            Entry("Minimum seconds between lockdown drill protocol attempts.",
                "Single", "300", "60 to 1200", "LockdownDrillCooldownSeconds", "120") + "\n" +
            "[Someone Else]\nTheir Key = 7.25\n";
        string V3Input(bool withDrill) => V3Revisions +
            "[Mainframe]\n" +
            Entry("Places the security mainframe in the facility, which players can hack to shut security down. On by default; " +
                "when off there is no mainframe, cameras and alarms still work, and the only way to stop a camera is to break it. " +
                "Host decides.", "Boolean", "true", null, "Enabled", "false") +
            (!withDrill ? string.Empty :
                Entry("Lets the security mainframe run surprise lockdown drills: an announcement, then the lights go out and gates " +
                    "close over the main entrance and fire exits for 10 seconds. Off by default. Your own setting.",
                    "Boolean", "false", null, "Security Protocols Enabled", "true") +
                Entry("The shortest time the facility lights go out when a lockdown drill starts. Drills already keep the lights " +
                    "off for their full 10 seconds, so at the default of 2.5 this changes nothing you can see. Your own setting.",
                    "Single", "2.5", "0 to 8", "Protocol Blackout Seconds", "4") +
                Entry("Base wait between lockdown drills; each wait is a random 2.5 to 4.5 times this. At the default of 300 a " +
                    "drill comes roughly every 12 to 22 minutes, while Security Protocols Enabled is on. Your own setting.",
                    "Single", "300", "60 to 1200", "Lockdown Drill Cooldown Seconds", "120")) + "\n" +
            "[Security Systems]\n" +
            Entry("When an alarm goes off the facility lights stay out for the whole alarm, and for at least this many seconds. " +
                "At the default of 5 even a very short alarm keeps the lights off for 5 seconds. Your own setting.",
                "Single", "5", "0 to 8", "Alarm Blackout Seconds", "6") + "\n" +
            "[Someone Else]\nTheir Key = 7.25\n";
        (string Section, string Key, string Value)[] expected = ParseConfig(V3Input(withDrill: false)).Entries.ToArray();
        (string Section, string Key, string Value)[] expectedBefore13 =
            expected.Where(entry => entry.Section != "Mainframe").ToArray();

        CheckRetiredKeyRemoved(root, "lockdown-drill-v1", retired, V2Input("97 - CCTV Security - Alarms", "98 - CCTV Security - Protocols"),
            "moved 1 and retired 3 setting(s)", v2Backup: true, expectedBefore13);
        CheckRetiredKeyRemoved(root, "lockdown-drill-v2", retired, V2Input("Wall Alarms", "Security Protocols"),
            "moved 1 and retired 3 setting(s)", v2Backup: false, expectedBefore13);
        CheckRetiredKeyRemoved(root, "lockdown-drill-v3", retired, V3Input(withDrill: true),
            "moved 0 and retired 3 setting(s)", v2Backup: false, expected);

        string backedUp = Path.Combine(root, "lockdown-drill-backed-up.cfg");
        File.WriteAllText(backedUp, V3Input(withDrill: true));
        File.WriteAllText(backedUp + ".pre-config-v3.bak", "older backup");
        CctvConfigSurfaceMigration.Migrate(new ConfigFile(backedUp), new ManualLogSource());
        AssertDoesNotContain(File.ReadAllText(backedUp), retired);
        Assert(File.ReadAllText(backedUp + ".pre-config-v3.bak") == "older backup", "An existing v3 backup was replaced.");

        CheckWithoutRetiredKeyUntouched(root, "lockdown-drill-absent", V3Input(withDrill: false));
    }

    // A file without the retired key is not rewritten, reloaded, logged or backed up.
    private static void CheckWithoutRetiredKeyUntouched(string root, string name, string input)
    {
        string directory = Path.Combine(root, name);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name + ".cfg");
        File.WriteAllText(path, input);
        string hash = Sha256(path);
        var config = new ConfigFile(path);
        var log = new ManualLogSource();
        CctvConfigSurfaceMigration.Migrate(config, log);
        Assert(Sha256(path) == hash && config.ReloadCount == 0 && log.Infos.Count == 0 && log.Warnings.Count == 0,
            name + ": a file without the retired key was rewritten, reloaded or logged.");
        Assert(Directory.GetFiles(directory).Length == 1, name + ": a file without the retired key got a backup.");
    }

    // One fixture in its own folder: the migration loads it (no skip warning, one reload of the rewritten
    // file), removes the retired key and leaves exactly the expected entries, and writes the v3 backup once.
    // A v1 section name also writes the v2 backup and its own log line.
    private static void CheckRetiredKeyRemoved(
        string root, string name, string retiredKey, string input, string logged, bool v2Backup,
        params (string Section, string Key, string Value)[] expected)
    {
        string directory = Path.Combine(root, name);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name + ".cfg");
        File.WriteAllText(path, input);
        var config = new ConfigFile(path);
        var log = new ManualLogSource();
        CctvConfigSurfaceMigration.Migrate(config, log);
        string output = File.ReadAllText(path);

        AssertDoesNotContain(output, retiredKey);
        List<(string Section, string Key, string Value)> actual = ParseConfig(output).Entries;
        Assert(actual.Count == expected.Length && expected.All(actual.Contains),
            name + ": removing " + retiredKey + " changed another key: " + string.Join(", ", actual));
        Assert(log.Warnings.Count == 0 && config.ReloadCount == 1, name + ": the migrated file should reload once with no warning.");
        Assert(log.Infos.Count == (v2Backup ? 2 : 1) && log.Infos.Count(line => line.Contains(logged, StringComparison.Ordinal)) == 1,
            name + ": expected one v3 line with '" + logged + "'.");
        Assert(File.ReadAllText(path + ".pre-config-v3.bak") == input, name + ": the v3 backup does not hold the original.");
        Assert(!v2Backup || File.ReadAllText(path + ".pre-config-v2.bak") == input, name + ": the v2 backup does not hold the original.");

        string beforeRepeat = Sha256(path);
        var repeatConfig = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
        Assert(Sha256(path) == beforeRepeat && repeatConfig.ReloadCount == 0, name + ": a second run changed or reloaded the file.");
        Assert(File.ReadAllText(path + ".pre-config-v3.bak") == input && Directory.GetFiles(directory).Length == (v2Backup ? 3 : 2),
            name + ": the v3 backup must be written once, beside no backup but the expected ones.");
    }

    private static void CheckV3NamePrecedence(string root)
    {
        const string v3Names = "[Ship Monitor]\nFeed Resolution Width = 1024\n[Camera Placement]\nMaximum Cameras = 30\n";
        const string v2Names = "[Performance]\nRender RT Width = 640\n[Camera Counts]\nMaximum Cameras = 20\n";
        const string v1Names = "[81 - CCTV - Camera Selection]\nCamera Budget Cap = 18\n";
        CheckPrecedenceCase(root, "v3-first", V3Revisions + v3Names + v2Names + v1Names, "1024", "30");
        CheckPrecedenceCase(root, "v3-last", V3Revisions + v1Names + v2Names + v3Names, "1024", "30");
        // Without a v3 value, the v2 rule still decides between two moved names.
        CheckPrecedenceCase(root, "v2-beats-v1", V3Revisions + v2Names + v1Names, "640", "20");
        CheckPrecedenceCase(root, "v2-beats-v1-reversed", V3Revisions + v1Names + v2Names, "640", "20");
    }

    private static void CheckPrecedenceCase(string root, string name, string input, string width, string maximum)
    {
        string path = Path.Combine(root, name + ".cfg");
        File.WriteAllText(path, input);
        var config = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(config, new ManualLogSource());
        string output = File.ReadAllText(path);
        ParsedConfig parsed = ParseConfig(output);
        AssertValue(output, "Ship Monitor", "Feed Resolution Width", width);
        AssertValue(output, "Camera Placement", "Maximum Cameras", maximum);
        Assert(parsed.Entries.Count(entry => entry.Key == "Feed Resolution Width" || entry.Key == "Render RT Width") == 1, name + ": width duplicated.");
        Assert(parsed.Entries.Count(entry => entry.Key == "Maximum Cameras" || entry.Key == "Camera Budget Cap") == 1, name + ": camera cap duplicated.");
        Assert(config.ReloadCount == 1, name + ": unexpected reload count.");

        string beforeRepeat = Sha256(path);
        var repeatConfig = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
        Assert(Sha256(path) == beforeRepeat, name + ": second migration changed file.");
        Assert(repeatConfig.ReloadCount == 0, name + ": second migration reloaded.");
    }

    private static void CheckFixtureEnableMigration(string root)
    {
        CheckFixtureCase(root, "disabled", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = FALSE\nKeep Me = yes\n",
            "false", "false", "false", null, true, "yes");
        CheckFixtureCase(root, "numbered-section", V3Revisions +
            "[95 - Interior Support]\nAutoSpawnFixtures = false\n",
            "false", "false", "false", null, true);
        CheckFixtureCase(root, "enabled", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = true\n" +
            "[Security Systems]\nAll Cameras Passive = true\n",
            null, null, null, "true", true);
        CheckFixtureCase(root, "missing", V3Revisions + "[Unrelated]\nKeep Me = yes\n",
            null, null, null, null, false, "yes");
        CheckFixtureCase(root, "targets-before-legacy", V3Revisions +
            "[Mainframe]\nEnabled = true\n" +
            "[Company Stashes]\nEnabled = true\n" +
            "[Wall Alarms]\nSpawn Wall Alarm Fixtures = true\n" +
            "[Security Systems]\nAll Cameras Passive = false\n" +
            "[Interior Support]\nAutoSpawnFixtures = false\n",
            "true", "true", "true", "false", true);
        CheckFixtureCase(root, "targets-after-legacy", V3Revisions +
            "[95 - Interior Support]\nAutoSpawnFixtures = false\n" +
            "[Mainframe]\nEnabled = true\n" +
            "[Company Stashes]\nEnabled = true\n" +
            "[Wall Alarms]\nSpawn Wall Alarm Fixtures = true\n" +
            "[Security Systems]\nAll Cameras Passive = true\n",
            "true", "true", "true", "true", true);
        CheckFixtureCase(root, "mixed-precedence", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = false\n" +
            "[Mainframe]\nEnabled = true\n" +
            "[Wall Alarms]\nSpawn Wall Alarm Fixtures = true\n",
            "true", "false", "true", null, true);
        CheckFixtureCase(root, "v3-target-after-legacy", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = false\n" +
            "[Security Systems]\nSpawn Wall Alarm Fixtures = true\n",
            "false", "false", "true", null, true);
        CheckFixtureCase(root, "v3-target-before-legacy", V3Revisions +
            "[Security Systems]\nSpawn Wall Alarm Fixtures = true\n" +
            "[Interior Support]\nAutoSpawnFixtures = false\n",
            "false", "false", "true", null, true);
        CheckFixtureCase(root, "canonical-true-after-numbered-false", V3Revisions +
            "[95 - Interior Support]\nAutoSpawnFixtures = false\n" +
            "[Interior Support]\nAutoSpawnFixtures = true\n",
            null, null, null, null, true);
        CheckFixtureCase(root, "canonical-true-before-numbered-false", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = true\n" +
            "[95 - Interior Support]\nAutoSpawnFixtures = false\n",
            null, null, null, null, true);
        CheckFixtureCase(root, "canonical-false-after-numbered-true", V3Revisions +
            "[95 - Interior Support]\nAutoSpawnFixtures = true\n" +
            "[Interior Support]\nAutoSpawnFixtures = false\n",
            "false", "false", "false", null, true);
        CheckFixtureCase(root, "canonical-false-before-numbered-true", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = false\n" +
            "[95 - Interior Support]\nAutoSpawnFixtures = true\n",
            "false", "false", "false", null, true);
        CheckFixtureCase(root, "repeated-canonical-last-true", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = false\nAutoSpawnFixtures = true\n",
            null, null, null, null, true);
        CheckFixtureCase(root, "repeated-canonical-last-false", V3Revisions +
            "[Interior Support]\nAutoSpawnFixtures = true\nAutoSpawnFixtures = false\n",
            "false", "false", "false", null, true);
        CheckFixtureCase(root, "repeated-numbered-last-true", V3Revisions +
            "[95 - Interior Support]\nAutoSpawnFixtures = false\nAutoSpawnFixtures = true\n",
            null, null, null, null, true);
        CheckFixtureCase(root, "repeated-numbered-last-false", V3Revisions +
            "[95 - Interior Support]\nAutoSpawnFixtures = true\nAutoSpawnFixtures = false\n",
            "false", "false", "false", null, true);
    }

    private static void CheckFixtureCase(
        string root, string name, string input, string mainframe, string stashes,
        string wallAlarms, string passive, bool shouldRewrite, string unrelated = null)
    {
        string path = Path.Combine(root, name + ".cfg");
        File.WriteAllText(path, input);
        var config = new ConfigFile(path);
        var log = new ManualLogSource();
        CctvConfigSurfaceMigration.Migrate(config, log);
        string output = File.ReadAllText(path);

        Assert(ReadValue(output, "Mainframe", "Enabled") == mainframe, name + ": mainframe enable changed.");
        Assert(ReadValue(output, "Company Stashes", "Enabled") == stashes, name + ": stash enable changed.");
        Assert(ReadValue(output, "Security Systems", "Spawn Wall Alarm Fixtures") == wallAlarms, name + ": alarm fixture enable changed.");
        Assert(ReadValue(output, "Security Systems", "All Cameras Passive") == passive, name + ": passive changed.");
        Assert(ReadValue(output, "Interior Support", "AutoSpawnFixtures") == null, name + ": retired key survived.");
        Assert(ReadValue(output, "95 - Interior Support", "AutoSpawnFixtures") == null, name + ": numbered retired key survived.");
        AssertDoesNotContain(output, "[95 - Interior Support]");
        AssertDoesNotContain(output, "[Wall Alarms]");
        if (unrelated != null)
            Assert(ReadValue(output, name == "disabled" ? "Interior Support" : "Unrelated", "Keep Me") == unrelated,
                name + ": unrelated key was lost.");

        Assert(config.ReloadCount == (shouldRewrite ? 1 : 0), name + ": unexpected reload count.");
        Assert(log.Warnings.Count == 0, name + ": migration emitted a warning.");
        string backupPath = path + ".pre-config-v2.bak";
        Assert(File.Exists(backupPath) == shouldRewrite, name + ": unexpected backup state.");
        if (shouldRewrite)
            Assert(File.ReadAllText(backupPath) == input, name + ": backup did not preserve the source.");
        else
            Assert(output == input, name + ": missing-key config was rewritten.");
        // Every wall-alarm fixture value these cases end with passed through a v2 name
        // (written in the file or seeded from the retired gate) that v3 moves.
        string v3BackupPath = path + ".pre-config-v3.bak";
        bool v3Moves = wallAlarms != null;
        Assert(File.Exists(v3BackupPath) == v3Moves, name + ": unexpected v3 backup state.");
        if (v3Moves)
            Assert(File.ReadAllText(v3BackupPath) == input, name + ": v3 backup did not preserve the source.");

        string beforeRepeat = Sha256(path);
        var repeatConfig = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
        Assert(Sha256(path) == beforeRepeat, name + ": second migration changed file.");
        Assert(repeatConfig.ReloadCount == 0, name + ": second migration reloaded.");
        if (shouldRewrite)
            Assert(File.ReadAllText(backupPath) == input, name + ": second migration replaced the backup.");
    }

    // Every Loot Pool default LethalCCTV shipped before the current one, written out independently of the
    // linked StashLootPools so a slip in the production list fails here.
    private static readonly string[] PreviousStashLootPools =
    {
        "Shotgun Shells|30|1;.357 Rounds|30|1;Fuel Tank|20|1;Crossbow Bolt|20|2",
        "Shotgun Shells|30|1;Small Caliber Rounds|30|1;Heavy Caliber Rounds|30|1;Fuel Tank|15|1;Pistol|10|1;Bolt-Action Rifle|8|1;Assault Rifle|6|1",
        "Shotgun Shells|30|1;Small Caliber Rounds|30|1;Rifle Rounds|30|1;Fuel Tank|15|1;Pistol|10|1;Bolt-Action Rifle|8|1;Assault Rifle|6|1",
    };

    private static void CheckStashLootPoolDefaultMigration(string root)
    {
        // The oracle literal is the shipped default, and the production history is the three frozen pools.
        Assert(StashLootPools.Default == Oracle.Single(row => row.NewSection == "Company Stashes" && row.NewKey == "Loot Pool").Default,
            "The oracle Loot Pool default differs from StashLootPools.Default.");
        Assert(StashLootPools.Previous.SequenceEqual(PreviousStashLootPools, StringComparer.Ordinal),
            "StashLootPools.Previous differs from the three shipped historical defaults.");

        for (int i = 0; i < PreviousStashLootPools.Length; i++)
        {
            string old = PreviousStashLootPools[i];
            CheckStashPoolCase(root, "stash-current-default-" + i,
                V3Revisions + "[Company Stashes]\nLoot Rolls = 2\nLoot Pool = " + old + "\n", null, true);
            CheckStashPoolCase(root, "stash-legacy-default-" + i,
                V3Revisions + "[StashLoot]\nAmmo Items = " + old + "\n", null, true);
            CheckStashPoolCase(root, "stash-padded-default-" + i,
                V3Revisions + "[Company Stashes]\nLoot Pool =   " + old + "  \n", null, true);
            // One entry off the shipped default is a player's pool (only the retired ammo name inside it is renamed).
            CheckStashPoolCase(root, "stash-edited-default-" + i,
                V3Revisions + "[Company Stashes]\nLoot Pool = " + old + ";Flashlight|1|1\n",
                old.Replace("Heavy Caliber Rounds", "Rifle Rounds") + ";Flashlight|1|1", old.Contains("Heavy Caliber Rounds"));
        }

        CheckStashPoolCase(root, "stash-custom", V3Revisions + "[Company Stashes]\nLoot Pool = Flashlight|5|1\n", "Flashlight|5|1", false);
        CheckStashPoolCase(root, "stash-heavy-caliber-custom",
            V3Revisions + "[Company Stashes]\nLoot Pool = Flashlight|5|1;Heavy Caliber Rounds|9|1\n", "Flashlight|5|1;Rifle Rounds|9|1", true);
        CheckStashPoolCase(root, "stash-heavy-caliber-legacy-custom",
            V3Revisions + "[StashLoot]\nAmmo Items = heavy caliber rounds|9|2\n", "Rifle Rounds|9|2", true);
        CheckStashPoolCase(root, "stash-custom-current-then-legacy-default",
            V3Revisions + "[Company Stashes]\nLoot Pool = Flashlight|5|1\n[StashLoot]\nAmmo Items = " + PreviousStashLootPools[2] + "\n",
            "Flashlight|5|1", true, stashChanged: false);
        CheckStashPoolCase(root, "stash-legacy-default-then-custom-current",
            V3Revisions + "[StashLoot]\nAmmo Items = " + PreviousStashLootPools[2] + "\n[Company Stashes]\nLoot Pool = Flashlight|5|1\n",
            "Flashlight|5|1", true, stashChanged: false);

        // Any difference from an old default but the retired ammo name makes the pool the player's:
        // inner spaces, entry order and letter case are all kept.
        string rifleDefault = PreviousStashLootPools[2];
        string spaced = rifleDefault.Replace(";Fuel Tank", "; Fuel Tank");
        CheckStashPoolCase(root, "stash-inner-space-kept", V3Revisions + "[Company Stashes]\nLoot Pool = " + spaced + "\n", spaced, false);
        string reordered = string.Join(";", Enumerable.Reverse(rifleDefault.Split(';')));
        CheckStashPoolCase(root, "stash-order-kept", V3Revisions + "[Company Stashes]\nLoot Pool = " + reordered + "\n", reordered, false);
        string lowered = rifleDefault.Replace("Rifle Rounds", "rifle rounds");
        CheckStashPoolCase(root, "stash-case-kept", V3Revisions + "[Company Stashes]\nLoot Pool = " + lowered + "\n", lowered, false);
        CheckStashPoolCase(root, "stash-custom-inner-spaces",
            V3Revisions + "[Company Stashes]\nLoot Pool = Flashlight | 5 | 1;  shovel|2|1 ;Crowbar|1|1\n",
            "Flashlight | 5 | 1;  shovel|2|1 ;Crowbar|1|1", false);
        CheckStashPoolCase(root, "stash-heavy-caliber-inner-spaces",
            V3Revisions + "[Company Stashes]\nLoot Pool = Flashlight | 5|1; Heavy Caliber Rounds |9| 1\n",
            "Flashlight | 5|1; Rifle Rounds |9| 1", true);
        // Spaces around the retired name keep the old default custom: the renamed pool is not default #3.
        string spacedHeavy = PreviousStashLootPools[1].Replace(";Heavy Caliber Rounds|", ";  Heavy Caliber Rounds |");
        CheckStashPoolCase(root, "stash-heavy-caliber-spaced-default",
            V3Revisions + "[Company Stashes]\nLoot Pool = " + spacedHeavy + "\n",
            spacedHeavy.Replace("Heavy Caliber Rounds", "Rifle Rounds"), true);

        // The retired name in a different letter case inside the old default: the renamed text is the
        // last shipped default, so the first start already drops it (the repeat run changes nothing).
        CheckStashPoolCase(root, "stash-heavy-caliber-case-variant-default",
            V3Revisions + "[Company Stashes]\nLoot Pool = " + PreviousStashLootPools[1].Replace("Heavy Caliber Rounds", "heavy caliber rounds") + "\n",
            null, true);
        CheckStashPoolCase(root, "stash-heavy-caliber-case-variant-default-legacy",
            V3Revisions + "[StashLoot]\nAmmo Items = " + PreviousStashLootPools[1].Replace("Heavy Caliber Rounds", "HEAVY CALIBER ROUNDS") + "\n",
            null, true);

        // The current default is never rewritten.
        string current = Oracle.Single(row => row.NewSection == "Company Stashes" && row.NewKey == "Loot Pool").Default;
        CheckStashPoolCase(root, "stash-new-default",
            V3Revisions + "[Company Stashes]\nLoot Pool = " + current + "\n", current, false);
    }

    // The stash's extra rolls draw only entries whose item exists in the game. The production default pool
    // goes through the same filter the controller uses, with a resolver standing in for the item list.
    private static void CheckStashLootAvailability()
    {
        List<WeightedLootEntry> none = WeightedLootPool.Parse(StashLootPools.Default);
        Assert(none.Count > 1, "The production default pool should parse to several entries.");
        var noneResolved = new List<string>();
        StashLootPools.KeepResolved(none, name => null, noneResolved);
        Assert(none.Count == 0 && noneResolved.Count == 0,
            "Every pool name missing must leave no extra loot entries; the guaranteed Gold bar spawns from a separate path that does not read the pool.");
        foreach (double roll in new[] { 0d, 0.5d, 0.999d })
            Assert(WeightedLootPool.PickIndex(none, roll) == -1,
                "With every pool name missing no extra draw may spawn (roll " + roll.ToString(CultureInfo.InvariantCulture) + "); only the guaranteed Gold bar remains.");

        List<WeightedLootEntry> vanilla = WeightedLootPool.Parse(StashLootPools.Default);
        var vanillaResolved = new List<string>();
        StashLootPools.KeepResolved(vanilla, name => name == "Gold bar" ? name : null, vanillaResolved);
        Assert(vanilla.Count == 1 && vanillaResolved.Count == 1, "Vanilla only (no Upgrades, Better Armory or Portal Gun) must keep exactly one entry.");
        Assert(vanilla[0].Name == "Gold bar" && vanilla[0].Weight == 25 && vanilla[0].Count == 1 && vanillaResolved[0] == "Gold bar",
            "The only vanilla entry must be Gold bar, rarity 25, count 1.");
        foreach (double roll in new[] { 0d, 0.5d, 0.999d })
            Assert(WeightedLootPool.PickIndex(vanilla, roll) == 0, "Every extra draw with vanilla items only must be a gold bar (roll " + roll.ToString(CultureInfo.InvariantCulture) + ").");

        List<WeightedLootEntry> partial = WeightedLootPool.Parse(StashLootPools.Default);
        var partialResolved = new List<string>();
        StashLootPools.KeepResolved(partial, name => name == "Silver Token" || name == "Pistol" ? "item:" + name : null, partialResolved);
        Assert(partial.Select(entry => entry.Name).SequenceEqual(new[] { "Silver Token", "Pistol" }, StringComparer.Ordinal),
            "Kept entries must stay in pool order: Silver Token, Pistol.");
        Assert(partialResolved.SequenceEqual(new[] { "item:Silver Token", "item:Pistol" }, StringComparer.Ordinal),
            "Resolved items must align index for index with the kept entries.");
        Assert(partial[0].Weight == 10 && partial[1].Weight == 7, "Kept entries must keep their own rarity.");
    }

    // expectedPool null means the saved pool was a shipped default and is gone, so the bind writes the current one.
    private static void CheckStashPoolCase(
        string root, string name, string input, string expectedPool, bool shouldRewrite, bool? stashChanged = null)
    {
        string path = Path.Combine(root, name + ".cfg");
        File.WriteAllText(path, input);
        var config = new ConfigFile(path);
        var log = new ManualLogSource();
        CctvConfigSurfaceMigration.Migrate(config, log);
        string output = File.ReadAllText(path);

        Assert(ReadValue(output, "Company Stashes", "Loot Pool") == expectedPool, name + ": unexpected Loot Pool.");
        AssertDoesNotContain(output, "Ammo Items");
        AssertDoesNotContain(output, "[StashLoot]");
        Assert(config.ReloadCount == (shouldRewrite ? 1 : 0), name + ": unexpected reload count.");
        Assert(log.Warnings.Count == 0, name + ": migration emitted a warning.");
        string backupPath = path + ".pre-stash-loot.bak";
        Assert(File.Exists(backupPath) == (stashChanged ?? shouldRewrite), name + ": unexpected stash backup state.");
        if (File.Exists(backupPath))
            Assert(File.ReadAllText(backupPath) == input, name + ": stash backup did not preserve the source.");
        if (!shouldRewrite)
            Assert(output == input, name + ": an unchanged pool was rewritten.");

        string beforeRepeat = Sha256(path);
        var repeatConfig = new ConfigFile(path);
        CctvConfigSurfaceMigration.Migrate(repeatConfig, new ManualLogSource());
        Assert(Sha256(path) == beforeRepeat, name + ": second migration changed the file.");
        Assert(repeatConfig.ReloadCount == 0, name + ": second migration reloaded.");
    }

    private sealed class ParsedConfig
    {
        internal readonly List<string> Headers = new List<string>();
        internal readonly List<(string Section, string Key, string Value)> Entries = new List<(string Section, string Key, string Value)>();
    }

    private static ParsedConfig ParseConfig(string text)
    {
        var parsed = new ParsedConfig();
        string currentSection = null;
        foreach (string line in text.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
            {
                currentSection = trimmed.Substring(1, trimmed.Length - 2);
                parsed.Headers.Add(currentSection);
                continue;
            }
            int separator = trimmed.IndexOf('=');
            if (currentSection != null && separator > 0 && !trimmed.StartsWith("#", StringComparison.Ordinal))
                parsed.Entries.Add((currentSection, trimmed.Substring(0, separator).Trim(), trimmed.Substring(separator + 1).Trim()));
        }
        return parsed;
    }

    private static string ReadValue(string text, string section, string key)
    {
        string currentSection = null;
        foreach (string line in text.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
            {
                currentSection = trimmed.Substring(1, trimmed.Length - 2);
                continue;
            }
            int separator = trimmed.IndexOf('=');
            if (currentSection == section && separator > 0 &&
                trimmed.Substring(0, separator).Trim() == key)
                return trimmed.Substring(separator + 1).Trim();
        }
        return null;
    }

    private static string Sha256(string path)
    {
        using SHA256 hash = SHA256.Create();
        return Convert.ToHexString(hash.ComputeHash(File.ReadAllBytes(path)));
    }

    private static void AssertValue(string text, string section, string key, string expected)
    {
        string actual = ReadValue(text, section, key);
        Assert(actual == expected, "[" + section + "] " + key + " = " + (actual ?? "<missing>") + ", expected " + expected);
    }

    private static void AssertDoesNotContain(string value, string expected) =>
        Assert(!value.Contains(expected, StringComparison.Ordinal), "Unexpected: " + expected);
}
