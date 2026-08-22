using BepInEx.Configuration;
using UnityEngine;

namespace Y4NGZCompany.Contracts._Shared
{
    internal sealed class BlackoutBalanceConfig
    {
        private readonly RiskConfig _c, _b, _a, _s;
        internal BlackoutBalanceConfig(ConfigFile config)
        {
            _c = new RiskConfig(config, "11 - Blackout Audit - Risk C", 1, 30);
            _b = new RiskConfig(config, "12 - Blackout Audit - Risk B", 2, 45);
            _a = new RiskConfig(config, "13 - Blackout Audit - Risk A", 3, 60);
            _s = new RiskConfig(config, "14 - Blackout Audit - Risk S", 3, 60);
        }
        internal RiskConfig ForRisk(char risk) => RiskConfig.Select(risk, _c, _b, _a, _s);
        internal sealed class RiskConfig
        {
            internal readonly ConfigEntry<int> BreakerCount;
            internal readonly ConfigEntry<int> AmbientFlickerIntervalSeconds;
            internal RiskConfig(ConfigFile config, string section, int breakers, int flickerSeconds)
            {
                BreakerCount = config.Bind(section, "BreakerCount", breakers,
                    new ConfigDescription("Breaker boxes required for this risk level.", new AcceptableValueRange<int>(1, 3)));
                AmbientFlickerIntervalSeconds = config.Bind(section, "AmbientFlickerIntervalSeconds", flickerSeconds,
                    new ConfigDescription("Seconds between ambient blackout flickers.", new AcceptableValueRange<int>(20, 180)));
            }
            internal static RiskConfig Select(char risk, RiskConfig c, RiskConfig b, RiskConfig a, RiskConfig s)
            {
                switch (char.ToUpperInvariant(risk)) { case 'S': return s; case 'A': return a; case 'B': return b; default: return c; }
            }
        }
    }

    internal sealed class SurveyBalanceConfig
    {
        private readonly ConfigEntry<int> _c, _b, _a, _s;
        internal SurveyBalanceConfig(ConfigFile config)
        {
            _c = Bind(config, "21 - Survey - Risk C", 1);
            _b = Bind(config, "22 - Survey - Risk B", 2);
            _a = Bind(config, "23 - Survey - Risk A", 3);
            _s = Bind(config, "24 - Survey - Risk S", 4);
        }
        internal int DroneCount(char risk)
        {
            switch (char.ToUpperInvariant(risk)) { case 'S': return _s.Value; case 'A': return _a.Value; case 'B': return _b.Value; default: return _c.Value; }
        }
        private static ConfigEntry<int> Bind(ConfigFile config, string section, int value) =>
            config.Bind(section, "DroneCount", value,
                new ConfigDescription("Survey drones required for this risk level.", new AcceptableValueRange<int>(1, 8)));
    }

    internal sealed class ShadowRaidBalanceConfig
    {
        private readonly RiskConfig _c, _b, _a, _s;
        internal ShadowRaidBalanceConfig(ConfigFile config)
        {
            _c = new RiskConfig(config, "51 - Shadow Raid - Risk C", 60f, 1);
            _b = new RiskConfig(config, "52 - Shadow Raid - Risk B", 90f, 2);
            _a = new RiskConfig(config, "53 - Shadow Raid - Risk A", 120f, 2);
            _s = new RiskConfig(config, "54 - Shadow Raid - Risk S", 180f, 3);
        }
        internal RiskConfig ForRisk(char risk)
        {
            switch (char.ToUpperInvariant(risk)) { case 'S': return _s; case 'A': return _a; case 'B': return _b; default: return _c; }
        }
        internal sealed class RiskConfig
        {
            internal readonly ConfigEntry<float> DrillDurationSeconds;
            internal readonly ConfigEntry<int> ContainerCount;
            internal RiskConfig(ConfigFile config, string section, float duration, int containers)
            {
                DrillDurationSeconds = config.Bind(section, "DrillDurationSeconds", duration,
                    new ConfigDescription("Seconds the breach drill runs for this risk level.", new AcceptableValueRange<float>(5f, 300f)));
                ContainerCount = config.Bind(section, "ContainerCount", containers,
                    new ConfigDescription("Authored containers selected for this risk level.", new AcceptableValueRange<int>(1, 8)));
            }
        }
    }

    internal sealed class PayloadBalanceConfig
    {
        internal readonly ConfigEntry<bool> RunawayEnabled;
        private readonly RiskConfig _c, _b, _a, _s;
        internal PayloadBalanceConfig(ConfigFile config)
        {
            RunawayEnabled = config.Bind("60 - Payload - Shared", "RunawayEnabled", true,
                "Allow an unattended cart to run downhill on steep slopes.");
            _c = new RiskConfig(config, "61 - Payload - Risk C");
            _b = new RiskConfig(config, "62 - Payload - Risk B");
            _a = new RiskConfig(config, "63 - Payload - Risk A");
            _s = new RiskConfig(config, "64 - Payload - Risk S");
        }
        internal RiskConfig ForRisk(char risk)
        {
            switch (char.ToUpperInvariant(risk)) { case 'S': return _s; case 'A': return _a; case 'B': return _b; default: return _c; }
        }
        internal sealed class RiskConfig
        {
            internal readonly ConfigEntry<int> CargoValue;
            internal readonly ConfigEntry<float> PushSpeedMultiplier;
            internal readonly ConfigEntry<float> ReverseInputMultiplier;
            internal readonly ConfigEntry<float> UphillMinimumSpeedMultiplier;
            internal RiskConfig(ConfigFile config, string section)
            {
                CargoValue = config.Bind(section, "CargoValue", 400,
                    new ConfigDescription("Scrap value awarded after successful delivery.", new AcceptableValueRange<int>(0, 5000)));
                PushSpeedMultiplier = config.Bind(section, "PushSpeedMultiplier", 0.45f,
                    new ConfigDescription("Player movement-speed multiplier while piloting.", new AcceptableValueRange<float>(0.1f, 1f)));
                ReverseInputMultiplier = config.Bind(section, "ReverseInputMultiplier", 0.6f,
                    new ConfigDescription("Additional speed multiplier while backing up.", new AcceptableValueRange<float>(0.1f, 1f)));
                UphillMinimumSpeedMultiplier = config.Bind(section, "UphillMinimumSpeedMultiplier", 0.55f,
                    new ConfigDescription("Lowest speed multiplier reached on steep climbs.", new AcceptableValueRange<float>(0.1f, 1f)));
            }
        }
    }

    internal sealed class WasteDisposalBalanceConfig
    {
        internal readonly ConfigEntry<float> FixtureWidthMeters;
        internal readonly ConfigEntry<float> FixtureHeightMeters;
        internal readonly ConfigEntry<float> FixtureDepthMeters;
        internal readonly ConfigEntry<float> FrontClearanceMeters;
        internal readonly ConfigEntry<float> MinEntranceDistanceMeters;
        internal readonly ConfigEntry<float> CaptureCenterX;
        internal readonly ConfigEntry<float> CaptureCenterY;
        internal readonly ConfigEntry<float> CaptureCenterZ;
        internal readonly ConfigEntry<float> CaptureWidthMeters;
        internal readonly ConfigEntry<float> CaptureHeightMeters;
        internal readonly ConfigEntry<float> CaptureDepthMeters;
        internal readonly ConfigEntry<float> RepairHoldSeconds;
        internal readonly ConfigEntry<float> MalfunctionIntervalMinSeconds;
        internal readonly ConfigEntry<float> MalfunctionIntervalMaxSeconds;
        internal readonly ConfigEntry<float> EnemyStrikeRangeMeters;
        internal readonly ConfigEntry<float> EnemyStrikeCooldownSeconds;
        private readonly RiskConfig _c, _b, _a, _s;

        internal WasteDisposalBalanceConfig(ConfigFile config)
        {
            const string shared = "70 - Waste Disposal - Shared";
            FixtureWidthMeters = BindMeters(config, shared, "FixtureWidthMeters", 2.4f, 1.2f, 4f,
                "Placement and collision width. The visual prefab is fitted around this semantic footprint.");
            FixtureHeightMeters = BindMeters(config, shared, "FixtureHeightMeters", 2.85f, 1.5f, 4f,
                "Placement and collision height, independent of the authored visual bounds.");
            FixtureDepthMeters = BindMeters(config, shared, "FixtureDepthMeters", 1.75f, 0.8f, 2.5f,
                "Placement and collision depth, independent of the authored visual bounds.");
            FrontClearanceMeters = BindMeters(config, shared, "FrontClearanceMeters", 1.35f, 0.75f, 3f,
                "Walkable clearance reserved in front of the incinerator.");
            MinEntranceDistanceMeters = BindMeters(config, shared, "MinEntranceDistanceMeters", 24f, 8f, 120f,
                "Preferred minimum interior path distance from the main entrance.");
            CaptureCenterX = BindMeters(config, shared, "CaptureCenterX", 0f, -2f, 2f,
                "Local X center of the server-authoritative scrap capture volume.");
            CaptureCenterY = BindMeters(config, shared, "CaptureCenterY", 1.05f, 0.2f, 3.5f,
                "Local Y center of the server-authoritative scrap capture volume.");
            CaptureCenterZ = BindMeters(config, shared, "CaptureCenterZ", 0.25f, -1.5f, 2f,
                "Local Z center of the server-authoritative scrap capture volume.");
            CaptureWidthMeters = BindMeters(config, shared, "CaptureWidthMeters", 1.55f, 0.4f, 3f,
                "Width of the scrap capture volume.");
            CaptureHeightMeters = BindMeters(config, shared, "CaptureHeightMeters", 1f, 0.35f, 2.5f,
                "Height of the scrap capture volume.");
            CaptureDepthMeters = BindMeters(config, shared, "CaptureDepthMeters", 1.1f, 0.35f, 2f,
                "Depth of the scrap capture volume.");
            RepairHoldSeconds = config.Bind(shared, "RepairHoldSeconds", 4f,
                new ConfigDescription("Seconds a player must hold interact to repair a malfunctioned burn cycle.", new AcceptableValueRange<float>(0.5f, 15f)));
            MalfunctionIntervalMinSeconds = config.Bind(shared, "MalfunctionIntervalMinSeconds", 24f,
                new ConfigDescription("Shortest server-selected running interval before a periodic malfunction.", new AcceptableValueRange<float>(5f, 180f)));
            MalfunctionIntervalMaxSeconds = config.Bind(shared, "MalfunctionIntervalMaxSeconds", 48f,
                new ConfigDescription("Longest server-selected running interval before a periodic malfunction.", new AcceptableValueRange<float>(5f, 240f)));
            EnemyStrikeRangeMeters = config.Bind(shared, "EnemyStrikeRangeMeters", 3.2f,
                new ConfigDescription("Maximum distance at which a Masked or Bundy can strike a running incinerator.", new AcceptableValueRange<float>(1f, 8f)));
            EnemyStrikeCooldownSeconds = config.Bind(shared, "EnemyStrikeCooldownSeconds", 8f,
                new ConfigDescription("Protection window after starting or repairing before another nearby enemy strike can malfunction the machine.", new AcceptableValueRange<float>(1f, 60f)));

            _c = new RiskConfig(config, "71 - Waste Disposal - Risk C", 10f);
            _b = new RiskConfig(config, "72 - Waste Disposal - Risk B", 15f);
            _a = new RiskConfig(config, "73 - Waste Disposal - Risk A", 20f);
            _s = new RiskConfig(config, "74 - Waste Disposal - Risk S", 30f);
        }

        internal Vector3 CaptureCenterLocal => new Vector3(CaptureCenterX.Value, CaptureCenterY.Value, CaptureCenterZ.Value);
        internal Vector3 CaptureSizeMeters => new Vector3(CaptureWidthMeters.Value, CaptureHeightMeters.Value, CaptureDepthMeters.Value);

        internal RiskConfig ForRisk(char risk)
        {
            switch (char.ToUpperInvariant(risk)) { case 'S': return _s; case 'A': return _a; case 'B': return _b; default: return _c; }
        }

        private static ConfigEntry<float> BindMeters(
            ConfigFile config,
            string section,
            string key,
            float value,
            float min,
            float max,
            string description)
        {
            return config.Bind(section, key, value,
                new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));
        }

        internal sealed class RiskConfig
        {
            internal readonly ConfigEntry<float> RequiredMoonScrapPercent;

            internal RiskConfig(ConfigFile config, string section, float requiredPercent)
            {
                RequiredMoonScrapPercent = config.Bind(section, "RequiredMoonScrapPercent", requiredPercent,
                    new ConfigDescription("Percentage of the generated moon scrap value that must be burned.", new AcceptableValueRange<float>(1f, 100f)));
            }
        }
    }

    internal sealed class WhistleblowerBalanceConfig
    {
        internal readonly ConfigEntry<bool> UseFallbackVisual;
        internal readonly ConfigEntry<bool> UseVanillaFriendlyModel;
        private readonly RiskConfig _c, _b, _a, _s;
        internal WhistleblowerBalanceConfig(ConfigFile config)
        {
            UseFallbackVisual = config.Bind("65 - Whistleblower - Shared", "UseFallbackPrimitiveVisual", false,
                "Hide the bundled model and use a primitive placeholder for diagnostics.");
            UseVanillaFriendlyModel = config.Bind("65 - Whistleblower - Shared", "UseVanillaFriendlyModel", false,
                "Swap the Whistleblower to a Lethal Company scavenger-based model so it reads as a vanilla asset. " +
                "Requires a lgucontracts.bundle version that contains the WhistleblowerRuntimeVisualVanilla prefab; " +
                "older bundles fall back to the default model.");
            _c = new RiskConfig(config, "66 - Whistleblower - Risk C", 20);
            _b = new RiskConfig(config, "67 - Whistleblower - Risk B", 28);
            _a = new RiskConfig(config, "68 - Whistleblower - Risk A", 36);
            _s = new RiskConfig(config, "69 - Whistleblower - Risk S", 45);
        }
        internal RiskConfig ForRisk(char risk)
        {
            switch (char.ToUpperInvariant(risk)) { case 'S': return _s; case 'A': return _a; case 'B': return _b; default: return _c; }
        }
        internal sealed class RiskConfig
        {
            internal readonly ConfigEntry<int> Health;
            internal readonly ConfigEntry<float> MinSpawnPathDistance;
            internal readonly ConfigEntry<float> MinSpawnHorizontalDistance;
            internal readonly ConfigEntry<float> MinSpawnTileDepth;
            internal readonly ConfigEntry<float> TopSpawnScorePercent;
            internal RiskConfig(ConfigFile config, string section, int health)
            {
                Health = config.Bind(section, "Health", health,
                    new ConfigDescription("Whistleblower hit points. Vanilla weapon force is applied directly.", new AcceptableValueRange<int>(1, 200)));
                MinSpawnPathDistance = config.Bind(section, "MinSpawnPathDistance", 80f,
                    new ConfigDescription("Preferred minimum NavMesh path distance from an entrance.", new AcceptableValueRange<float>(0f, 250f)));
                MinSpawnHorizontalDistance = config.Bind(section, "MinSpawnHorizontalDistance", 45f,
                    new ConfigDescription("Preferred minimum horizontal distance from an entrance.", new AcceptableValueRange<float>(0f, 250f)));
                MinSpawnTileDepth = config.Bind(section, "MinSpawnTileDepth", 0.65f,
                    new ConfigDescription("Minimum normalized dungeon depth for spawn candidates.", new AcceptableValueRange<float>(0f, 1f)));
                TopSpawnScorePercent = config.Bind(section, "TopSpawnScorePercent", 0.75f,
                    new ConfigDescription("Fraction of top-scoring candidates eligible for random selection.", new AcceptableValueRange<float>(0.1f, 1f)));
            }
        }
    }
}
