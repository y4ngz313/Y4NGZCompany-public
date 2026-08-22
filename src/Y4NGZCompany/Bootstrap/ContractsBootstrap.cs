using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Y4NGZCompany.Facility.Interior.Placement.Authored;

using Y4NGZCompany.Contracts.ContainmentBreach;
using Y4NGZCompany.Contracts.Defuse;
using Y4NGZCompany.Contracts.Payload;
using Y4NGZCompany.Contracts.PestControl;
using Y4NGZCompany.Contracts.WasteDisposal;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Contracts.Whistleblower;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCompany.Facility.Interior.Placement;
namespace Y4NGZCompany.Bootstrap
{
    internal static class ContractsBootstrap
    {
        public const string PLUGIN_GUID = Y4NGZCompany.Plugin.Guid;
        public const string PLUGIN_NAME = "Y4NGZCompany Contracts";
        public const string PLUGIN_VERSION = "1.0.5";

        internal static ManualLogSource Log;
        internal static ConfigEntry<string> ContractMoonWeights;
        internal static ConfigEntry<string> ContractConstellationWeights;
        internal static ConfigEntry<string> ContractRewardPenaltyPercentByTier;
        internal static ConfigEntry<int> StashExtraAmmoRolls;
        internal static ConfigEntry<string> StashAmmoItems;
        internal static ConfigEntry<bool> QuotaOverhaulEnabled;
        internal static ConfigEntry<int> QuotaStartingQuota;
        internal static ConfigEntry<bool> QuotaPlayerMultiplierEnabled;
        internal static ConfigEntry<float> QuotaPlayerMultiplierPerPlayer;
        internal static ConfigEntry<int> QuotaPlayerMultiplierThreshold;
        internal static ConfigEntry<int> QuotaPlayerMultiplierCap;
        internal static ConfigEntry<int> QuotaBaseIncreasePercent;
        internal static ConfigEntry<bool> QuotaDeathPenaltyEnabled;
        internal static ConfigEntry<bool> QuotaDeathPenaltyDynamic;
        internal static ConfigEntry<float> QuotaDeathPenaltyPercentPerPlayer;
        internal static ConfigEntry<float> QuotaDeathPenaltyDynamicCap;
        internal static ConfigEntry<float> QuotaDeathPenaltyThreshold;
        internal static ConfigEntry<float> QuotaDeathPenaltyRecoveryBonus;
        internal static ConfigEntry<string> QuotaHazardPayPercentByWeather;
        internal static BlackoutBalanceConfig BlackoutBalance;
        internal static SurveyBalanceConfig SurveyBalance;
        internal static ShadowRaidBalanceConfig ShadowRaidBalance;
        internal static PayloadBalanceConfig PayloadBalance;
        internal static WasteDisposalBalanceConfig WasteDisposalBalance;
        internal static ContainmentBalanceConfig ContainmentBalance;
        internal static WhistleblowerBalanceConfig WhistleblowerBalance;
        internal static ConfigEntry<bool> BlacksiteRetrievalEnabled;
        internal static ConfigEntry<float> EscalationNoneChance;
        internal static ConfigEntry<bool> StrangerEscalationEnabled;
        internal static ConfigEntry<float> StrangerEscalationChance;
        internal static ConfigEntry<bool> StrangerEscalationForce;
        internal static ConfigEntry<float> StrangerEscalationMinDelaySeconds;
        internal static ConfigEntry<float> StrangerEscalationMaxDelaySeconds;
        internal static ConfigEntry<float> BlacksiteRetrievalChance;
        internal static ConfigEntry<bool> BlacksiteRetrievalForce;
        internal static ConfigEntry<float> BlacksiteRetrievalMinDelaySeconds;
        internal static ConfigEntry<float> BlacksiteRetrievalMaxDelaySeconds;
        internal static ConfigEntry<int> BlacksiteRetrievalSoldierCount;
        internal static ConfigEntry<int> BlacksiteRetrievalCrateCount;
        internal static ConfigEntry<bool> CultEscalationEnabled;
        internal static ConfigEntry<float> CultEscalationChance;
        internal static ConfigEntry<bool> CultEscalationForce;
        internal static ConfigEntry<float> CultEscalationMinDelaySeconds;
        internal static ConfigEntry<float> CultEscalationMaxDelaySeconds;
        internal static ConfigEntry<int> CultEscalationRedCount;
        internal static ConfigEntry<int> CultEscalationBlackCount;
        internal static ConfigEntry<int> CultEscalationWhiteCount;
        internal static ConfigEntry<float> CultEscalationPhaseDurationSeconds;
        internal static ConfigEntry<float> CultEscalationCloseDetectionRadius;
        internal static ConfigEntry<float> CultEscalationSoundDetectionRadius;
        internal static ConfigEntry<float> CultEscalationStareSeconds;
        internal static ConfigEntry<int> CultistHealth;
        internal static ConfigEntry<float> CultistAggroMoveSpeed;
        internal static ConfigEntry<float> CultistAttackRange;
        internal static ConfigEntry<int> CultistAttackDamage;
        internal static ConfigEntry<float> CultistAttackCooldownSeconds;
        internal static ConfigEntry<float> CultSeraphimScale;
        internal static ConfigEntry<float> CultSeraphimHoverHeight;
        internal static ConfigEntry<float> CultSeraphimRiseDurationSeconds;
        internal static ConfigEntry<float> CultSeraphimBeamRange;
        internal static ConfigEntry<float> CultSeraphimAttackRange;
        internal static ConfigEntry<float> CultSeraphimBeamHoldSeconds;
        internal static ConfigEntry<float> CultSeraphimAttackCooldownSeconds;
        internal static ConfigEntry<float> CultSeraphimPeriodicVoiceSeconds;
        internal static ConfigEntry<bool> CultSeraphimCullCultistsOnSpawn;
        internal static ConfigEntry<bool> InteriorInjectionDebugEnabled;
        internal static ConfigEntry<string> InteriorInjectionDebugPrefabName;
        internal static ConfigEntry<bool> CctvSecurityEnabled;
        internal static ConfigEntry<float> CctvSecurityActiveCameraRatio;
        internal static ConfigEntry<float> CctvSecurityActiveCameraRatioRiskC;
        internal static ConfigEntry<float> CctvSecurityActiveCameraRatioRiskB;
        internal static ConfigEntry<float> CctvSecurityActiveCameraRatioRiskA;
        internal static ConfigEntry<float> CctvSecurityActiveCameraRatioRiskS;
        internal static ConfigEntry<int> CctvSecurityActiveCameraMin;
        internal static ConfigEntry<int> CctvSecurityActiveCameraMax;
        internal static ConfigEntry<float> CctvSecurityRotationSeconds;
        internal static ConfigEntry<float> CctvSecurityDetectionSeconds;
        internal static ConfigEntry<bool> CctvSecuritySpottingAlertEnabled;
        internal static ConfigEntry<float> CctvSecuritySpottingAlertIntensity;
        internal static ConfigEntry<float> CctvSecurityAlarmDurationSeconds;
        internal static ConfigEntry<bool> CctvSecurityProtocolEventsEnabled;
        internal static ConfigEntry<float> CctvSecurityProtocolBlackoutSeconds;
        internal static ConfigEntry<float> CctvSecurityAlarmBlackoutSeconds;
        internal static ConfigEntry<float> CctvSecurityLockdownDrillCooldownSeconds;
        internal static ConfigEntry<bool> CctvSecurityBreakableCamerasEnabled;
        internal static ConfigEntry<float> CctvSecurityCameraHealth;
        internal static ConfigEntry<float> CctvSecurityAlarmLightIntensity;
        internal static ConfigEntry<float> CctvSecurityAlarmAudioVolume;
        internal static ConfigEntry<bool> InteriorPlacementDetailedRejectLogging;
        internal static ConfigEntry<float> DungeonSizeSoftCap;
        internal static ConfigEntry<bool> BlackoutLightAuditVerboseLogging;
        internal static ConfigEntry<bool> PestLeverFirstPersonDiagnostics;
        internal static ConfigEntry<bool> ShadowRaidDebugEnabled;
        internal static ConfigEntry<bool> ShadowRaidForceAllMoonsContract;
        internal static ConfigEntry<string> ShadowRaidDrillPrefabName;
        internal static ConfigEntry<float> ShadowRaidDrillAttachDistance;
        internal static ConfigEntry<string> ShadowRaidContainerPrefabName;
        internal static ConfigEntry<string> ShadowRaidRewardPrefabName;
        internal static DefuseBalanceConfig DefuseBalance;
        internal static ContractSelectionConfig ContractSelection;
        private static Harmony _harmony;

        internal static void Initialize(ConfigFile Config, ManualLogSource Logger, Harmony harmony)
        {
            Log = Logger;
            // Shared facility code moved to Y4NGZCore; keep its output on this
            // plugin's log source so existing log lines read unchanged.
            Y4NGZCore.CoreDiagnostics.Log = Logger;

            ContractMoonWeights = Config.Bind(
                "02 - Contract Selection - Scoped Weights",
                "MoonContractWeights",
                string.Empty,
                "Per-moon contract weight overrides. Format: MoonName:Contract=Weight,Contract=Weight;OtherMoon:Contract=Weight.");

            ContractConstellationWeights = Config.Bind(
                "02 - Contract Selection - Scoped Weights",
                "ConstellationContractWeights",
                string.Empty,
                "Per-constellation contract weight overrides when constellation data is available. Format: ConstellationName:Contract=Weight,Contract=Weight.");

            ContractSelection = new ContractSelectionConfig(Config);

            StashExtraAmmoRolls = Config.Bind(
                "StashLoot",
                "Extra Ammo Rolls",
                2,
                "Number of weighted ammo loot rolls after the Company Stash Gold bar spawns. Set to 0 to disable.");

            StashAmmoItems = Config.Bind(
                "StashLoot",
                "Ammo Items",
                // Refreshed 2026-08-06 (Y4NGZUpgrades release prep). The previous default still named
                // ".357 Rounds" and "Crossbow Bolt", two display names Y4NGZUpgrades retired in #148
                // and #150 — both rolls resolved to nothing. This set is the live Upgrades item names,
                // plus the three renamed firearms as rarer stash finds. Names are resolved by
                // Item.itemName at round time; a missing item is logged and skipped, so the stash
                // still works with Y4NGZUpgrades absent.
                "Shotgun Shells|30|1;Small Caliber Rounds|30|1;Heavy Caliber Rounds|30|1;Fuel Tank|15|1;Pistol|10|1;Bolt-Action Rifle|8|1;Assault Rifle|6|1",
                "Weighted Company Stash ammo loot. Format: name|weight|count; entries are separated by semicolons.");

            ContractRewardPenaltyPercentByTier = Config.Bind(
                "03 - Contract Rewards",
                "RewardPenaltyPercentByTier",
                ContractConfigRules.DefaultRewardPenaltyPercentByTier,
                "Quota reward on success and penalty on failure by moon risk tier. Waste Disposal success instead credits the exact burned scrap value. Format: D=15,C=15,B=20,A=25,S=30.");

            QuotaOverhaulEnabled = Config.Bind(
                "04 - Quota Overhaul",
                "Enabled",
                true,
                "When true, LGUContractHUD manages base quota scaling, crew-loss quota penalties, and report-row quota modifiers.");

            QuotaStartingQuota = Config.Bind(
                "04 - Quota Overhaul",
                "StartingQuota",
                200,
                new ConfigDescription(
                    "Base quota before first-quota player scaling.",
                    new AcceptableValueRange<int>(1, 1000000)));

            QuotaPlayerMultiplierEnabled = Config.Bind(
                "04 - Quota Overhaul",
                "PlayerMultiplierEnabled",
                true,
                "When true, the first quota scales by player count. This is only applied to the very first quota.");

            QuotaPlayerMultiplierPerPlayer = Config.Bind(
                "04 - Quota Overhaul",
                "PlayerMultiplierPerPlayer",
                0.25f,
                new ConfigDescription(
                    "Quota multiplier added for each counted player above the threshold on the first quota.",
                    new AcceptableValueRange<float>(0f, 10f)));

            QuotaPlayerMultiplierThreshold = Config.Bind(
                "04 - Quota Overhaul",
                "PlayerMultiplierThreshold",
                1,
                new ConfigDescription(
                    "Players up to and including this count do not increase the first quota.",
                    new AcceptableValueRange<int>(0, 32)));

            QuotaPlayerMultiplierCap = Config.Bind(
                "04 - Quota Overhaul",
                "PlayerMultiplierCap",
                8,
                new ConfigDescription(
                    "Maximum player count used by first-quota scaling.",
                    new AcceptableValueRange<int>(1, 64)));

            QuotaBaseIncreasePercent = Config.Bind(
                "04 - Quota Overhaul",
                "QuotaBaseIncreasePercent",
                25,
                new ConfigDescription(
                    "Percent increase applied to the stored base quota whenever a quota is completed.",
                    new AcceptableValueRange<int>(0, 1000)));

            QuotaDeathPenaltyEnabled = Config.Bind(
                "04 - Quota Overhaul",
                "DeathPenaltyEnabled",
                true,
                "When true, crew losses can increase the quota in addition to vanilla credit fines.");

            QuotaDeathPenaltyDynamic = Config.Bind(
                "04 - Quota Overhaul",
                "DeathPenaltyDynamic",
                true,
                "When true, crew-loss quota penalties scale from player count and the configured dynamic cap.");

            QuotaDeathPenaltyPercentPerPlayer = Config.Bind(
                "04 - Quota Overhaul",
                "DeathPenaltyPercentPerPlayer",
                0.12f,
                new ConfigDescription(
                    "Static crew-loss quota penalty per dead player when dynamic death penalties are disabled.",
                    new AcceptableValueRange<float>(0f, 1f)));

            QuotaDeathPenaltyDynamicCap = Config.Bind(
                "04 - Quota Overhaul",
                "DeathPenaltyDynamicCap",
                0.5f,
                new ConfigDescription(
                    "Maximum dynamic quota penalty fraction for a full crew wipe.",
                    new AcceptableValueRange<float>(0f, 1f)));

            QuotaDeathPenaltyThreshold = Config.Bind(
                "04 - Quota Overhaul",
                "DeathPenaltyThreshold",
                0.25f,
                new ConfigDescription(
                    "Crew-loss quota penalty fractions below this value are ignored.",
                    new AcceptableValueRange<float>(0f, 1f)));

            QuotaDeathPenaltyRecoveryBonus = Config.Bind(
                "04 - Quota Overhaul",
                "DeathPenaltyRecoveryBonus",
                0.5f,
                new ConfigDescription(
                    "Fraction of one player's crew-loss quota penalty removed for each recovered body.",
                    new AcceptableValueRange<float>(0f, 1f)));

            QuotaHazardPayPercentByWeather = Config.Bind(
                "04 - Quota Overhaul",
                "QuotaHazardPayPercentByWeather",
                QuotaOverhaulRules.DefaultHazardPayPercentByWeather,
                "Successful contract quota reduction by weather. Format: Eclipse=10,Stormy=5.");

            BlackoutBalance = new BlackoutBalanceConfig(Config);
            SurveyBalance = new SurveyBalanceConfig(Config);
            ShadowRaidBalance = new ShadowRaidBalanceConfig(Config);
            PayloadBalance = new PayloadBalanceConfig(Config);
            WasteDisposalBalance = new WasteDisposalBalanceConfig(Config);

            ContainmentBalance = new ContainmentBalanceConfig(Config);
            WhistleblowerBalance = new WhistleblowerBalanceConfig(Config);

            BlacksiteRetrievalEnabled = Config.Bind(
                "92 - Escalations - Blacksite Retrieval",
                "Enabled",
                true,
                "If true, Blacksite Retrieval can occur during Payload, Shadow Raid, or Defuse on valid moons.");

            EscalationNoneChance = Config.Bind(
                "90 - Escalations - Shared",
                "NoneChance",
                0.55f,
                new ConfigDescription(
                    "Runtime escalation selection weight for no generated escalation on this moon landing.",
                    new AcceptableValueRange<float>(0f, 1f)));

            StrangerEscalationEnabled = Config.Bind(
                "91 - Escalations - Stranger",
                "Enabled",
                true,
                "If true, The Stranger can be selected as the one runtime escalation on valid moons.");

            StrangerEscalationChance = Config.Bind(
                "91 - Escalations - Stranger",
                "Chance",
                0.15f,
                new ConfigDescription(
                    "Runtime selection weight for The Stranger when ForceEveryRound is false.",
                    new AcceptableValueRange<float>(0f, 1f)));

            StrangerEscalationForce = Config.Bind(
                "91 - Escalations - Stranger",
                "ForceEveryRound",
                false,
                "Debug/testing toggle. When true, The Stranger is selected on every valid moon.");

            StrangerEscalationMinDelaySeconds = Config.Bind(
                "91 - Escalations - Stranger",
                "MinDelaySeconds",
                120f,
                new ConfigDescription(
                    "Minimum seconds after landing before The Stranger can start.",
                    new AcceptableValueRange<float>(10f, 900f)));

            StrangerEscalationMaxDelaySeconds = Config.Bind(
                "91 - Escalations - Stranger",
                "MaxDelaySeconds",
                180f,
                new ConfigDescription(
                    "Maximum seconds after landing before The Stranger can start.",
                    new AcceptableValueRange<float>(10f, 1200f)));

            BlacksiteRetrievalChance = Config.Bind(
                "92 - Escalations - Blacksite Retrieval",
                "Chance",
                0.15f,
                new ConfigDescription(
                    "Runtime selection weight for Blacksite Retrieval during an eligible contract when ForceEveryRound is false.",
                    new AcceptableValueRange<float>(0f, 1f)));

            BlacksiteRetrievalForce = Config.Bind(
                "92 - Escalations - Blacksite Retrieval",
                "ForceEveryRound",
                false,
                "Debug/testing toggle. Bypasses chance and delay, but never the Payload/Shadow Raid/Defuse contract gate.");

            BlacksiteRetrievalMinDelaySeconds = Config.Bind(
                "92 - Escalations - Blacksite Retrieval",
                "MinDelaySeconds",
                150f,
                new ConfigDescription(
                    "Minimum seconds after landing before Blacksite Retrieval can start.",
                    new AcceptableValueRange<float>(10f, 900f)));

            BlacksiteRetrievalMaxDelaySeconds = Config.Bind(
                "92 - Escalations - Blacksite Retrieval",
                "MaxDelaySeconds",
                360f,
                new ConfigDescription(
                    "Maximum seconds after landing before Blacksite Retrieval can start.",
                    new AcceptableValueRange<float>(10f, 1200f)));

            BlacksiteRetrievalSoldierCount = Config.Bind(
                "92 - Escalations - Blacksite Retrieval",
                "SoldierCount",
                6,
                new ConfigDescription(
                    "Number of military hostiles spawned by Blacksite Retrieval.",
                    new AcceptableValueRange<int>(1, 10)));

            BlacksiteRetrievalCrateCount = Config.Bind(
                "92 - Escalations - Blacksite Retrieval",
                "CrateCount",
                4,
                new ConfigDescription(
                    "Deprecated migration setting. Blacksite Retrieval no longer spawns helicopter loot crates.",
                    new AcceptableValueRange<int>(1, 8)));

            CultEscalationEnabled = Config.Bind(
                "93 - Escalations - Congregation",
                "Enabled",
                true,
                "If true, The Congregation cult escalation can occur on valid moons.");

            CultEscalationChance = Config.Bind(
                "93 - Escalations - Congregation",
                "Chance",
                0.15f,
                new ConfigDescription(
                    "Runtime selection weight for The Congregation when ForceEveryRound is false.",
                    new AcceptableValueRange<float>(0f, 1f)));

            CultEscalationForce = Config.Bind(
                "93 - Escalations - Congregation",
                "ForceEveryRound",
                false,
                "Debug/testing toggle. When true, The Congregation starts shortly after landing on every valid moon.");

            CultEscalationMinDelaySeconds = Config.Bind(
                "93 - Escalations - Congregation",
                "MinDelaySeconds",
                150f,
                new ConfigDescription(
                    "Minimum seconds after landing before The Congregation can start.",
                    new AcceptableValueRange<float>(10f, 900f)));

            CultEscalationMaxDelaySeconds = Config.Bind(
                "93 - Escalations - Congregation",
                "MaxDelaySeconds",
                360f,
                new ConfigDescription(
                    "Maximum seconds after landing before The Congregation can start.",
                    new AcceptableValueRange<float>(10f, 1200f)));

            CultEscalationRedCount = Config.Bind(
                "93 - Escalations - Congregation",
                "RedCultists",
                2,
                new ConfigDescription(
                    "Number of red cultists spawned by The Congregation.",
                    new AcceptableValueRange<int>(0, 8)));

            CultEscalationBlackCount = Config.Bind(
                "93 - Escalations - Congregation",
                "BlackCultists",
                3,
                new ConfigDescription(
                    "Number of black cultists spawned by The Congregation.",
                    new AcceptableValueRange<int>(0, 8)));

            CultEscalationWhiteCount = Config.Bind(
                "93 - Escalations - Congregation",
                "WhiteCultists",
                1,
                new ConfigDescription(
                    "Number of white ritual cultists spawned by The Congregation.",
                    new AcceptableValueRange<int>(0, 3)));

            CultEscalationPhaseDurationSeconds = Config.Bind(
                "93 - Escalations - Congregation",
                "PhaseDurationSeconds",
                45f,
                new ConfigDescription(
                    "Seconds each ritual phase lasts before the placeholder demon phase.",
                    new AcceptableValueRange<float>(10f, 180f)));

            CultEscalationCloseDetectionRadius = Config.Bind(
                "93 - Escalations - Congregation",
                "CloseDetectionRadius",
                5.5f,
                new ConfigDescription(
                    "Players entering this radius around any ritual cultist are detected even if quiet.",
                    new AcceptableValueRange<float>(1f, 30f)));

            CultEscalationSoundDetectionRadius = Config.Bind(
                "93 - Escalations - Congregation",
                "SoundDetectionRadius",
                18f,
                new ConfigDescription(
                    "Players making noise inside this radius around any ritual cultist are detected.",
                    new AcceptableValueRange<float>(2f, 60f)));

            CultEscalationStareSeconds = Config.Bind(
                "93 - Escalations - Congregation",
                "StareSeconds",
                2f,
                new ConfigDescription(
                    "Seconds all cultists snap to idle and stare after detecting a player.",
                    new AcceptableValueRange<float>(0.25f, 8f)));

            CultistHealth = Config.Bind(
                "93 - Escalations - Congregation",
                "CultistHealth",
                3,
                new ConfigDescription(
                    "Hit points for ritual cultists.",
                    new AcceptableValueRange<int>(1, 12)));

            CultistAggroMoveSpeed = Config.Bind(
                "93 - Escalations - Congregation",
                "AggroMoveSpeed",
                2.15f,
                new ConfigDescription(
                    "Movement speed for red and black cultists after detection. Runtime movement is clamped to stay matched to the current walk animation.",
                    new AcceptableValueRange<float>(1f, 3f)));

            CultistAttackRange = Config.Bind(
                "93 - Escalations - Congregation",
                "AttackRange",
                1.65f,
                new ConfigDescription(
                    "Distance at which aggroed cultists can stab a player.",
                    new AcceptableValueRange<float>(0.75f, 4f)));

            CultistAttackDamage = Config.Bind(
                "93 - Escalations - Congregation",
                "AttackDamage",
                35,
                new ConfigDescription(
                    "Damage dealt by a cultist stab.",
                    new AcceptableValueRange<int>(5, 100)));

            CultistAttackCooldownSeconds = Config.Bind(
                "93 - Escalations - Congregation",
                "AttackCooldownSeconds",
                1.35f,
                new ConfigDescription(
                    "Seconds between cultist stab attempts.",
                    new AcceptableValueRange<float>(0.4f, 5f)));

            CultSeraphimScale = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "Scale",
                3f,
                new ConfigDescription(
                    "Base scale setting for the summoned Ophanim fullmesh enemy; runtime expands this for sky-boss visibility.",
                    new AcceptableValueRange<float>(1f, 8f)));

            CultSeraphimHoverHeight = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "HoverHeight",
                20f,
                new ConfigDescription(
                    "Base meters above ground where the summoned Ophanim hovers after rising; runtime adds a small lift for sky-boss visibility.",
                    new AcceptableValueRange<float>(6f, 60f)));

            CultSeraphimRiseDurationSeconds = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "RiseDurationSeconds",
                4.5f,
                new ConfigDescription(
                    "Seconds the Ophanim takes to rise out of the ground.",
                    new AcceptableValueRange<float>(1f, 12f)));

            CultSeraphimBeamRange = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "BeamRange",
                170f,
                new ConfigDescription(
                    "Maximum distance where the Ophanim can acquire and chase a target.",
                    new AcceptableValueRange<float>(20f, 300f)));

            CultSeraphimAttackRange = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "AttackRange",
                42f,
                new ConfigDescription(
                    "Maximum horizontal distance where the Ophanim can begin and complete a beam attack; it chases targets before this.",
                    new AcceptableValueRange<float>(8f, 120f)));

            CultSeraphimBeamHoldSeconds = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "BeamHoldSeconds",
                3f,
                new ConfigDescription(
                    "Seconds the beam execution holds a target before the blast kill.",
                    new AcceptableValueRange<float>(1f, 8f)));

            CultSeraphimAttackCooldownSeconds = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "AttackCooldownSeconds",
                7.5f,
                new ConfigDescription(
                    "Seconds between Ophanim beam attacks.",
                    new AcceptableValueRange<float>(2f, 30f)));

            CultSeraphimPeriodicVoiceSeconds = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "PeriodicVoiceSeconds",
                20f,
                new ConfigDescription(
                    "Approximate seconds between non-global random Ophanim voice lines.",
                    new AcceptableValueRange<float>(6f, 60f)));

            CultSeraphimCullCultistsOnSpawn = Config.Bind(
                "94 - Escalations - Congregation Seraphim",
                "CullCultistsOnSpawn",
                true,
                "When true, the summoned Ophanim executes remaining cultists one by one with its lift-and-blast attack.");

            InteriorInjectionDebugEnabled = Config.Bind(
                "99 - Diagnostics",
                "DebugSpawnBundledPrefab",
                false,
                "Debug/testing toggle. When true, the server selects one deep procedural room and spawns a bundled prefab after landing. Contract-owned prefabs are blocked unless their contract is active.");

            InteriorInjectionDebugPrefabName = Config.Bind(
                "99 - Diagnostics",
                "DebugPrefabName",
                "WhistleblowerRuntimeVisual",
                "Bundled prefab name used by the Phase 1 interior injection debug spawn.");

            CctvSecurityEnabled = Config.Bind(
                "96 - CCTV Security - Shared",
                "Enabled",
                true,
                "When true, the interior mainframe controls rotating CCTV security cameras, wall alarms, and protocol events.");

            CctvSecurityActiveCameraRatio = Config.Bind(
                "96 - CCTV Security - Shared",
                "ActiveCameraRatio",
                0.20f,
                new ConfigDescription(
                    "Fallback fraction of unbroken eligible cameras that are security-active when the moon has no recognized C/B/A/S risk tier.",
                    new AcceptableValueRange<float>(0.05f, 1f)));

            CctvSecurityActiveCameraRatioRiskC = Config.Bind(
                "96 - CCTV Security - Shared",
                "ActiveCameraRatioRiskC",
                0.15f,
                new ConfigDescription(
                    "Fraction of unbroken eligible cameras active on C-risk moons.",
                    new AcceptableValueRange<float>(0f, 1f)));

            CctvSecurityActiveCameraRatioRiskB = Config.Bind(
                "96 - CCTV Security - Shared",
                "ActiveCameraRatioRiskB",
                0.25f,
                new ConfigDescription(
                    "Fraction of unbroken eligible cameras active on B-risk moons.",
                    new AcceptableValueRange<float>(0f, 1f)));

            CctvSecurityActiveCameraRatioRiskA = Config.Bind(
                "96 - CCTV Security - Shared",
                "ActiveCameraRatioRiskA",
                0.25f,
                new ConfigDescription(
                    "Fraction of unbroken eligible cameras active on A-risk moons.",
                    new AcceptableValueRange<float>(0f, 1f)));

            CctvSecurityActiveCameraRatioRiskS = Config.Bind(
                "96 - CCTV Security - Shared",
                "ActiveCameraRatioRiskS",
                0.35f,
                new ConfigDescription(
                    "Fraction of unbroken eligible cameras active on S-risk moons.",
                    new AcceptableValueRange<float>(0f, 1f)));

            CctvSecurityActiveCameraMin = Config.Bind(
                "96 - CCTV Security - Shared",
                "ActiveCameraMin",
                1,
                new ConfigDescription(
                    "Minimum number of security-active cameras when any eligible camera exists.",
                    new AcceptableValueRange<int>(0, 12)));

            CctvSecurityActiveCameraMax = Config.Bind(
                "96 - CCTV Security - Shared",
                "ActiveCameraMax",
                4,
                new ConfigDescription(
                    "Fallback maximum number of security-active cameras when the moon has no recognized C/B/A/S risk tier.",
                    new AcceptableValueRange<int>(1, 24)));

            CctvSecurityRotationSeconds = Config.Bind(
                "96 - CCTV Security - Shared",
                "RotationSeconds",
                90f,
                new ConfigDescription(
                    "Seconds between rotating the normal security-active camera set.",
                    new AcceptableValueRange<float>(5f, 300f)));

            CctvSecurityDetectionSeconds = Config.Bind(
                "96 - CCTV Security - Shared",
                "DetectionSeconds",
                1.5f,
                new ConfigDescription(
                    "Continuous seconds a player must stay visible to a security-active camera before alarm triggers.",
                    new AcceptableValueRange<float>(0.25f, 5f)));

            CctvSecuritySpottingAlertEnabled = Config.Bind(
                "96 - CCTV Security - Shared",
                "SpottingAlertEnabled",
                true,
                "When true, a screen-edge arc points toward each security camera currently detecting you. Per-client visual.");

            CctvSecuritySpottingAlertIntensity = Config.Bind(
                "96 - CCTV Security - Shared",
                "SpottingAlertIntensity",
                1f,
                new ConfigDescription(
                    "Opacity multiplier for the spotting alert arcs; 0 hides them. Requires SpottingAlertEnabled. Per-client visual.",
                    new AcceptableValueRange<float>(0f, 2f)));

            CctvSecurityAlarmDurationSeconds = Config.Bind(
                "96 - CCTV Security - Shared",
                "AlarmDurationSeconds",
                15f,
                new ConfigDescription(
                    "Seconds a camera-triggered alarm remains active after the most recent detection.",
                    new AcceptableValueRange<float>(3f, 120f)));

            // #575: defaults off, mirroring LethalCCTV's CctvModuleConfig bind.
            CctvSecurityProtocolEventsEnabled = Config.Bind(
                "98 - CCTV Security - Protocols",
                "Enabled",
                false,
                "When true, the unhacked mainframe schedules fire alarm tests, camera calibration sweeps, and lockdown drills.");

            CctvSecurityProtocolBlackoutSeconds = Config.Bind(
                "98 - CCTV Security - Protocols",
                "ProtocolBlackoutSeconds",
                2.5f,
                new ConfigDescription(
                    "Seconds interior lights shut off at the start of each protocol event while wall alarms stay red.",
                    new AcceptableValueRange<float>(0f, 8f)));

            CctvSecurityAlarmBlackoutSeconds = Config.Bind(
                "97 - CCTV Security - Alarms",
                "AlarmBlackoutSeconds",
                5f,
                new ConfigDescription(
                    "Seconds interior lights shut off when a CCTV security alarm first triggers while wall alarms stay red.",
                    new AcceptableValueRange<float>(0f, 8f)));

            CctvSecurityLockdownDrillCooldownSeconds = Config.Bind(
                "98 - CCTV Security - Protocols",
                "LockdownDrillCooldownSeconds",
                300f,
                new ConfigDescription(
                    "Minimum seconds between lockdown drill protocol attempts.",
                    new AcceptableValueRange<float>(60f, 1200f)));

            CctvSecurityBreakableCamerasEnabled = Config.Bind(
                "96 - CCTV Security - Shared",
                "BreakableCamerasEnabled",
                true,
                "When true, physical CCTV cameras can be broken by player damage.");

            // #575: raised 3 -> 6, mirroring LethalCCTV's CctvModuleConfig bind.
            CctvSecurityCameraHealth = Config.Bind(
                "96 - CCTV Security - Shared",
                "CameraHealth",
                6f,
                new ConfigDescription(
                    "Damage threshold before a physical CCTV camera breaks. A shovel swing "
                    + "deals 1, so the default is six swings; a close shotgun blast deals 3.",
                    new AcceptableValueRange<float>(1f, 10f)));

            CctvSecurityAlarmLightIntensity = Config.Bind(
                "97 - CCTV Security - Alarms",
                "AlarmLightIntensity",
                8f,
                new ConfigDescription(
                    "Red light intensity for wall alarm fixtures.",
                    new AcceptableValueRange<float>(0f, 40f)));

            CctvSecurityAlarmAudioVolume = Config.Bind(
                "97 - CCTV Security - Alarms",
                "AlarmAudioVolume",
                0.85f,
                new ConfigDescription(
                    "Volume multiplier for wall alarm audio sources.",
                    new AcceptableValueRange<float>(0f, 1f)));

            InteriorPlacementDetailedRejectLogging = Config.Bind(
                "95 - Interior Support",
                "DetailedPlacementRejectLogging",
                false,
                "When true, logs every rejected interior placement candidate. Leave false during normal play; failed plans still log compact reject summaries.");

            // The placement layer lives in Y4NGZCore now and has no config of its
            // own, so hand it this toggle rather than have it reach back here.
            Y4NGZCore.CoreDiagnostics.DetailedPlacementRejectLoggingProvider =
                () => InteriorPlacementDetailedRejectLogging?.Value == true;

            // 99, not 95: section "95 - Interior Support" is owned by LethalCCTV's config file
            // (docs/CONFIGURATION_SURFACE.md), and this key is bound by Contracted alone.
            DungeonSizeSoftCap = Config.Bind(
                "99 - Diagnostics",
                "DungeonSizeSoftCap",
                0f,
                new ConfigDescription(
                    "Mitigation for slower clients hard-hanging inside DunGen on oversized interiors "
                    + "(y4ngz313/Y4NGZCompany#446: a 125-tile Alcatras Bunker at DungeonSize 2.4 wedged both clients "
                    + "mid-generation while the host waited forever on floor-generation acks). "
                    + "0 disables the cap and leaves the scalar exactly as the game and LethalLevelLoader set it - "
                    + "that value is NOT chosen by this mod. When set above 0, the effective DungeonSize "
                    + "(DunGen's LengthMultiplier) is clamped to this value immediately before generation starts, "
                    + "on whichever peer is generating, and the clamp is logged loudly. "
                    + "Around 1.8 is a reasonable starting ceiling; lower it further only if clients still stall.",
                    new AcceptableValueRange<float>(0f, 5f)));

            BlackoutLightAuditVerboseLogging = Config.Bind(
                "99 - Diagnostics",
                "BlackoutLightAuditVerboseLogging",
                false,
                "When true, the Blackout Audit light sweep logs one line per suspect light. Leave false during normal play; the sweep always logs a one-line summary with the counts and the top suspects.");

            PestLeverFirstPersonDiagnostics = Config.Bind(
                "99 - Diagnostics",
                "PestLeverFirstPersonDiagnostics",
                false,
                "Enables bounded first-person layer, renderer, and arms-root tracing for each Pest Control lever throw. Leave false during normal play; enable when troubleshooting the lever animation.");

            ShadowRaidDebugEnabled = Config.Bind(
                "99 - Diagnostics",
                "ShadowRaidDebugLogging",
                false,
                "Enables rate-limited Shadow Raid and Blacksite Retrieval UAT diagnostics. Use ForceAllMoonsContract to test Shadow Raid runtime on every valid moon.");

            ShadowRaidForceAllMoonsContract = Config.Bind(
                "99 - Diagnostics",
                "ShadowRaidForceAllMoons",
                false,
                "Debug/testing toggle. When true, every contract-valid moon is assigned the Shadow Raid contract instead of rolling from the normal pool.");

            ShadowRaidDrillPrefabName = Config.Bind(
                "50 - Shadow Raid - Shared",
                "DrillPrefabName",
                "BreachDrill",
                "Bundled prefab name for the Shadow Raid drill delivered by dropship.");

            ShadowRaidDrillAttachDistance = Config.Bind(
                "50 - Shadow Raid - Shared",
                "DrillAttachDistance",
                1.4f,
                new ConfigDescription(
                    "Maximum distance from a Shadow Raid container at which a dropped drill will auto-attach.",
                    new AcceptableValueRange<float>(0.5f, 8f)));

            ShadowRaidContainerPrefabName = Config.Bind(
                "50 - Shadow Raid - Shared",
                "ContainerPrefabName",
                "Shipping Container 20 Foot",
                "Fallback bundled prefab name for the Shadow Raid shipping container visual. Size buttons use the 10/20/40-foot variants when available.");

            ShadowRaidRewardPrefabName = Config.Bind(
                "50 - Shadow Raid - Shared",
                "RewardPrefabName",
                "BlacksiteCargoCrate",
                "Preferred bundled prefab name for the Shadow Raid room reward/cache prop. Falls back to BlacksiteCargoCrate if missing.");

            DefuseBalance = new DefuseBalanceConfig(Config);

            ContractAssetLoader.Load();
            AuthoredInteriorPlacementStore.Load();
            // #545: LethalCCTV owns the real mainframe/vault preview factory and assigns this
            // hook at its own bootstrap. Without LethalCCTV nothing ever claims it, the debug
            // GUI receives null for those kinds, and the capture UI aborts the edit session —
            // so claim the slot with proportioned primitive ghosts only while it is still
            // empty. Either load order stays correct: a factory LethalCCTV registered first is
            // kept, and one it registers later overwrites this fallback with the real prefabs.
            if (InteriorFixtureHooks.FixturePreviewFactory == null)
                InteriorFixtureHooks.FixturePreviewFactory = AuthoredInteriorPlacementDebugApi.CreateFixtureFallbackPreview;
            AuthoredPlacementCoverageReport.WriteReport("plugin startup");
            BreachDrillItemRegistry.Register();
            BreachHardDriveItemRegistry.Register();
            WhistleblowerEnemyRegistry.Register();
            PestControlTrapRegistry.Register();
            WasteDisposalIncineratorRegistry.Register();
            BreachContainerController.PrepareNetworkPrefab();
            DefuseContract.PrepareNetworkPrefab();

            _harmony = harmony ?? new Harmony(PLUGIN_GUID);
            _harmony.PatchAll(typeof(StartOfRoundPatches));
            _harmony.PatchAll(typeof(MoonContractStartOfRoundPatches));
            _harmony.PatchAll(typeof(MoonContractShipMonitorPatches));
            _harmony.PatchAll(typeof(BlackoutDungeonFlowPatch));
            _harmony.PatchAll(typeof(BreachAuthoredTileInjectionCleanupPatch));
            // #446: generation heartbeat on every peer, host-side ack watchdog, DungeonSize soft cap.
            _harmony.PatchAll(typeof(DungeonGenerationWatchdogGeneratePatch));
            _harmony.PatchAll(typeof(DungeonGenerationWatchdogRuntimePatch));
            _harmony.PatchAll(typeof(DungeonGenerationWatchdogLifecyclePatches));
            _harmony.PatchAll(typeof(DungeonGenerationWatchdogDisconnectPatch));
            _harmony.PatchAll(typeof(BlackoutBreakerSpawnMapObjectPatch));
            _harmony.PatchAll(typeof(BlackoutRefreshLightsPatch));
            _harmony.PatchAll(typeof(BlackoutBreakerSwitchPatch));
            _harmony.PatchAll(typeof(VanillaDarkStartDiagnosticPatch));
            _harmony.PatchAll(typeof(MoonContractTerminalTextPatch));
            _harmony.PatchAll(typeof(MoonContractEscalationDepartureSweepPatch));
            _harmony.PatchAll(typeof(MoonContractEndOfRoundPatch));
            _harmony.PatchAll(typeof(QuotaOverhaulResetShipPatch));
            _harmony.PatchAll(typeof(QuotaOverhaulPlayerCountPatch));
            _harmony.PatchAll(typeof(QuotaOverhaulSetNewProfitQuotaPatch));
            _harmony.PatchAll(typeof(QuotaOverhaulSyncNewProfitQuotaPatch));
            _harmony.PatchAll(typeof(MoonContractPrePerformanceReportPatch));
            _harmony.PatchAll(typeof(MoonContractDaysLeftDelayPatch));
            _harmony.PatchAll(typeof(MoonContractPlayerLevelDelayPatch));
            MoonContractUpgradesXpUiDelayPatch.Apply(_harmony);
            _harmony.PatchAll(typeof(MoonContractPenaltyAnimationPatch));
            _harmony.PatchAll(typeof(MoonContractMergedPenaltyPatch));
            _harmony.PatchAll(typeof(MoonContractShipNotificationPatch));
            _harmony.PatchAll(typeof(SurveyDropshipOpenPatch));
            _harmony.PatchAll(typeof(ContainmentExitBlockPatch));
            // Y4NGZ terminal renders contract labels directly through MoonContractApi.
            _harmony.PatchAll(typeof(WhistleblowerEnemySpawnPatch));
            _harmony.PatchAll(typeof(WhistleblowerEnemySpawnGuardPatch));
            PatchWhistleblowerIndexSpawnGuard();
            _harmony.PatchAll(typeof(MoonContractRuntimePatch));
            _harmony.PatchAll(typeof(BlacksiteRadMechAttackEventPatches));
            _harmony.PatchAll(typeof(BlacksiteNutcrackerAttackEventPatch));
            _harmony.PatchAll(typeof(MoonContractScrapGrabStatsPatch));
            _harmony.PatchAll(typeof(MoonContractEnemyHitStatsPatch));
            _harmony.PatchAll(typeof(MoonContractEnemyKillStatsPatch));
            // Payload push patches used to be applied on the Payload activation frame, where the
            // PlayerControllerB.Update transpiler dominated a 266 ms hitch (y4ngz313/Y4NGZCompany#299).
            // Both patch bodies early-out unless the local player is actively pushing a payload cart,
            // so applying them at plugin init is behaviour-neutral and moves the cost to load time.
            PayloadPushPatches.EnsureApplied();
            ContainmentBreachDirector.EnsureInstance();
            Log.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} loaded.");
        }

        private static void PatchWhistleblowerIndexSpawnGuard()
        {
            var legacySpawnMethod = AccessTools.Method(
                typeof(RoundManager),
                "SpawnEnemyGameObject",
                new[] { typeof(UnityEngine.Vector3), typeof(float), typeof(int) });

            if (legacySpawnMethod == null)
            {
                Log?.LogInfo("[MoonContracts] RoundManager.SpawnEnemyGameObject(Vector3,float,int) not present; skipping legacy Whistleblower index spawn guard.");
                return;
            }

            _harmony.PatchAll(typeof(WhistleblowerEnemyIndexSpawnGuardPatch));
        }
    }
}


