using BepInEx.Configuration;

namespace Y4NGZCompany.Escalations.Bundy
{
    public class BundyConfig
    {
        public ConfigEntry<int> ChainsawSpawnWeight;
        public ConfigEntry<bool> DebugLogs;
        public ConfigEntry<bool> RuntimePerformanceTiming;
        public ConfigEntry<float> RuntimePerformanceReportSeconds;
        public ConfigEntry<float> RuntimePerformanceSlowCallMilliseconds;
        // Job 1: verbosity axis + per-workstream category reopeners, both under the DebugLogs master.
        public ConfigEntry<int> LogVerbosity;
        public ConfigEntry<bool> LogPerception;
        public ConfigEntry<bool> LogMovement;
        public ConfigEntry<bool> LogCombat;
        public ConfigEntry<bool> LogAnim;
        public ConfigEntry<bool> LogAudio;
        public ConfigEntry<bool> LogSiege;
        public ConfigEntry<bool> ChainsawStaticVisualTestMode;
        public ConfigEntry<bool> ChainsawPinAccuRigHipTranslation;
        public ConfigEntry<bool> ChainsawAttackGripDiagnostics;
        public ConfigEntry<bool> ChainsawForceDisableAttackHandIK;
        public ConfigEntry<bool> ChainsawDisableGenericGripSolver;
        public ConfigEntry<bool> ChainsawMaterialDiagnostics;
        public ConfigEntry<float> ChainsawBodySkinTintR;
        public ConfigEntry<float> ChainsawBodySkinTintG;
        public ConfigEntry<float> ChainsawBodySkinTintB;
        public ConfigEntry<float> ChainsawHairTintR;
        public ConfigEntry<float> ChainsawHairTintG;
        public ConfigEntry<float> ChainsawHairTintB;
        public ConfigEntry<float> ChainsawArmElbowsOutDegrees;
        public ConfigEntry<float> ChainsawClavicleProtractLeftDegrees;
        public ConfigEntry<float> ChainsawClavicleProtractRightDegrees;
        public ConfigEntry<bool> ChainsawLockLocomotionDirection;
        public ConfigEntry<bool> ChainsawVelocityGatedIdleDemotion;
        public ConfigEntry<bool> ChainsawSquaredLocomotionClips;
        public ConfigEntry<bool> ChainsawFacingYawOffsetEnabled;
        public ConfigEntry<bool> ChainsawFacingYawOffsetAtSpine;
        public ConfigEntry<float> ChainsawFacingYawOffsetDegrees;
        public ConfigEntry<float> ChainsawFacingYawOffsetIdleDegrees;
        public ConfigEntry<float> ChainsawFacingYawOffsetSmoothingSeconds;
        public ConfigEntry<bool> ChainsawFootGroundingEnabled;
        public ConfigEntry<bool> ChainsawFootIKEnabled;
        public ConfigEntry<bool> ChainsawFootIKSlopeAlign;
        public ConfigEntry<float> ChainsawFootIKMaxLift;
        public ConfigEntry<bool> ChainsawHeadAimEnabled;
        public ConfigEntry<float> ChainsawHeadAimYawClampDegrees;
        public ConfigEntry<float> ChainsawHeadAimPitchClampDegrees;
        public ConfigEntry<float> ChainsawHeadAimSmoothingSeconds;
        public ConfigEntry<bool> ChainsawMaterialLowSpecTest;
        public ConfigEntry<bool> ChainsawMaterialNormalOffTest;
        public ConfigEntry<bool> ChainsawMaterialMatteSkinTest;
        public ConfigEntry<bool> ChainsawMaterialHeadMatchTest;
        public ConfigEntry<float> ChainsawWalkSpeed;
        public ConfigEntry<float> ChainsawRunSpeed;
        // Issue #205: the overhead sprint.
        public ConfigEntry<float> ChainsawSprintSpeed;
        public ConfigEntry<float> ChainsawSprintMinDistance;
        public ConfigEntry<float> ChainsawSprintNoContactSeconds;
        public ConfigEntry<float> ChainsawSprintChance;
        public ConfigEntry<float> ChainsawSprintRollIntervalSeconds;
        public ConfigEntry<float> ChainsawSprintCooldownSeconds;
        public ConfigEntry<float> ChainsawSprintMaxSeconds;
        public ConfigEntry<bool> ChainsawSprintAfterKnockdownTaunt;
        public ConfigEntry<bool> ChainsawSprintIntroSpeedRamp;
        public ConfigEntry<bool> ChainsawForceSprint;
        public ConfigEntry<float> ChainsawVisualYawCorrection;
        public ConfigEntry<float> ChainsawRunVisualYawCorrection;
        public ConfigEntry<float> ChainsawRunVisualRollCorrection;
        public ConfigEntry<bool> ChainsawRumbleEnabled;
        public ConfigEntry<float> ChainsawRumbleFrequencyHz;
        public ConfigEntry<float> ChainsawRumbleAmplitudeDegrees;
        public ConfigEntry<float> ChainsawRumbleRevGain;
        public ConfigEntry<float> ChainsawAttackStartRange;
        public ConfigEntry<float> ChainsawLungeSpeed;
        public ConfigEntry<float> ChainsawLungeFacingMaxSpeed;
        public ConfigEntry<float> ChainsawLungeBladeStandoff;
        public ConfigEntry<float> ChainsawLungeCommitFraction;
        public ConfigEntry<float> ChainsawLungeWindupHoldSeconds;
        public ConfigEntry<float> ChainsawChainAttackBlendSeconds;
        public ConfigEntry<float> ChainsawChainAttackEntryOffsetFraction;
        public ConfigEntry<float> ChainsawChainAttackHandoffFraction;
        public ConfigEntry<bool> CombatManeuverAttackGuard;
        public ConfigEntry<float> CombatManeuverAttackDwellSeconds;
        public ConfigEntry<float> CombatManeuverMinWindowSeconds;
        public ConfigEntry<float> CombatManeuverArcStepDegrees;
        public ConfigEntry<float> CombatManeuverArrivalHoldSeconds;
        public ConfigEntry<float> ChainsawAttackVisualExitBlendSeconds;
        public ConfigEntry<float> ChainsawAttackVisualExitSwingThreshold;
        public ConfigEntry<float> ChainsawAttackVisualExitHeavyThreshold;
        public ConfigEntry<float> RunThreshold;
        public ConfigEntry<float> StopDistance;
        public ConfigEntry<float> StrangerPingIntervalSeconds;
        public ConfigEntry<float> PingPositionNoiseMeters;
        public ConfigEntry<float> SearchWindowSeconds;
        public ConfigEntry<float> HearingRadiusMeters;
        public ConfigEntry<float> SightMemoryGraceSeconds;
        public ConfigEntry<float> StrangerSightProximityMeters;
        public ConfigEntry<float> PursuitMemorySeconds;
        public ConfigEntry<bool> HuntDwellEnabled;
        public ConfigEntry<float> NoiseContactHuntDwellSeconds;
        public ConfigEntry<bool> WorldNoiseBusEnabled;
        public ConfigEntry<float> WorldNoiseRadiusScale;
        public ConfigEntry<float> WorldNoiseLiveConfidenceThreshold;
        public ConfigEntry<float> WorldNoisePositionNoiseMeters;
        public ConfigEntry<float> WorldNoiseAttributionRadiusMeters;
        public ConfigEntry<float> WorldNoiseEventCooldownSeconds;
        public ConfigEntry<bool> CrossBoundaryPathSuppressionEnabled;
        public ConfigEntry<float> CrossingRouteCacheSeconds;
        public ConfigEntry<bool> LongRangeAsyncReachabilityEnabled;
        public ConfigEntry<bool> SmartBoundaryLinkGateEnabled;
        // Job 5a drop-down follow is core pursuit behaviour, not a feature toggle: the old
        // DropDownFollowEnabled key was retired when the gate was removed (stale entries are
        // ignored). The re-tuned policy gates follow the never-re-defaulted-always-renamed rule:
        // PathDetourRatio -> DetourRatio, MinHeightMeters -> MinDropMeters,
        // CooldownSeconds -> MinIntervalSeconds.
        public ConfigEntry<bool> DropDownFollowForceTrigger;
        public ConfigEntry<float> DropDownFollowDetourRatio;
        public ConfigEntry<float> DropDownFollowMinDetourMeters;
        public ConfigEntry<float> DropDownFollowMinDropMeters;
        public ConfigEntry<float> DropDownFollowMaxHeightMeters;
        public ConfigEntry<float> DropDownFollowMinIntervalSeconds;
        public ConfigEntry<float> DropDownFollowGravity;
        public ConfigEntry<float> DropDownFollowLaunchUpSpeed;
        public ConfigEntry<float> DropDownFollowMaxHorizontalSpeed;
        public ConfigEntry<float> DropDownFollowMaxTraversalSeconds;
        public ConfigEntry<bool> ExitLurkEnabled;
        public ConfigEntry<float> ExitLurkMaxPathMeters;
        public ConfigEntry<float> ExitLurkMaxTargetDistanceMeters;
        public ConfigEntry<float> ExitLurkAbandonDistanceFactor;
        public ConfigEntry<float> ExitLurkRaceMargin;
        public ConfigEntry<float> ExitLurkCommitSeconds;
        public ConfigEntry<float> ExitLurkCooldownSeconds;
        public ConfigEntry<int> SearchRoamPointCount;
        public ConfigEntry<float> SearchRoamRadiusMeters;
        public ConfigEntry<float> StrangerEscalationStartSeconds;
        public ConfigEntry<float> StrangerEscalationDurationSeconds;
        public ConfigEntry<float> EscalatedStrangerPingIntervalSeconds;
        public ConfigEntry<float> EscalatedPingPositionNoiseMeters;
        public ConfigEntry<bool> FarSprintEnabled;
        public ConfigEntry<float> FarSprintMinDistanceMeters;
        public ConfigEntry<bool> TeleporterRevealEnabled;
        public ConfigEntry<bool> ShipSiegeFallbackEnabled;
        public ConfigEntry<float> ShipSiegeProwlRadiusMeters;
        public ConfigEntry<float> ShipSiegePoundIntervalSeconds;
        // #288 stagger bar. StaggerKnockdownDamageThreshold / StaggerDamageAccumWindowSeconds were
        // retired with the old accumulator (schema v12) — never re-defaulted, always renamed.
        public ConfigEntry<float> StaggerBarMax;
        public ConfigEntry<float> StaggerBarDamagePerForce;
        public ConfigEntry<float> StaggerBarDamageMin;
        public ConfigEntry<float> StaggerBarDamageMax;
        public ConfigEntry<float> StaggerBarStunThresholdPercent;
        public ConfigEntry<float> StaggerBarRegenDelaySeconds;
        public ConfigEntry<float> StaggerBarRegenPerSecond;
        public ConfigEntry<float> StaggerBarStunDeviceCost;
        public ConfigEntry<float> StaggerCooldownSeconds;
        public ConfigEntry<bool> ProceduralFlinchEnabled;
        public ConfigEntry<float> ProceduralFlinchIntensityScale;
        public ConfigEntry<float> KnockdownDownPoseFraction;
        public ConfigEntry<float> KnockdownGetUpSlowdown;
        public ConfigEntry<float> KnockdownHoldFallbackSeconds;
        public ConfigEntry<float> KnockdownMaxHoldSeconds;
        public ConfigEntry<float> KnockdownImmunitySeconds;
        public ConfigEntry<float> KnockdownHoldAnimatorSpeed;
        public ConfigEntry<float> KnockdownHoldMaxCreepFraction;
        public ConfigEntry<bool> KnockdownRootPin;
        public ConfigEntry<int> SpikeTrapHitForce;
        public ConfigEntry<float> PostActionSeamWindowSeconds;
        public ConfigEntry<float> NavigationObstacleMaxVerticalGap;
        public ConfigEntry<float> SawStallRecoveryGraceSeconds;
        public ConfigEntry<float> SearchChatterActiveIntervalSeconds;
        public ConfigEntry<float> SearchChatterIdleIntervalSeconds;
        public ConfigEntry<float> StaggerKnockdownImpactSlowdown;
        public ConfigEntry<float> StaggerKnockdownSlowdownStartFraction;
        public ConfigEntry<bool> StaggerMovementLock;
        public ConfigEntry<float> BasicAttackRange;
        public ConfigEntry<float> FinisherAttackRange;
        public ConfigEntry<float> AttackCooldown;
        public ConfigEntry<float> NonTargetInterruptRange;
        public ConfigEntry<float> MultiAttackNearbyRange;
        public ConfigEntry<bool> ExperimentalChainsawRealPlayerFinishers;
        public ConfigEntry<bool> ExperimentalChainsawIdentityOverlays;
        public ConfigEntry<int> ChainsawFinisherPresentationMode;
        public ConfigEntry<bool> ChainsawFinisherVictimUsesInteractionsApi;
        public ConfigEntry<int> ChainsawFinisherChancePercent;
        public ConfigEntry<bool> ChainsawFinisherUsesBloodFX;
        public ConfigEntry<float> PressUpThrowVictimOffsetX;
        public ConfigEntry<float> PressUpThrowVictimOffsetY;
        public ConfigEntry<float> PressUpThrowVictimOffsetZ;
        public ConfigEntry<float> PressUpThrowVictimEulerY;
        public ConfigEntry<float> ChainsawFinisherVictimOffsetX;
        public ConfigEntry<float> ChainsawFinisherVictimOffsetY;
        public ConfigEntry<float> ChainsawFinisherVictimOffsetZ;
        public ConfigEntry<float> ChainsawFinisherVictimYawOffset;
        public ConfigEntry<float> ChainsawFinisherVictimProxyScale;
        public ConfigEntry<bool> ChainsawFinisherPairAlignment;
        public ConfigEntry<float> ChainsawFinisherPairSeparation;
        public ConfigEntry<float> PressUpThrowCarryAnchorOffsetX;
        public ConfigEntry<float> PressUpThrowCarryAnchorOffsetY;
        public ConfigEntry<float> PressUpThrowCarryAnchorOffsetZ;
        public ConfigEntry<bool> ChainsawSawStallCycle;
        public ConfigEntry<bool> ChainsawSwingAudioModulation;
        public ConfigEntry<float> ChainsawLoopBaseVolume;
        public ConfigEntry<bool> ChainsawNearFieldLayer;
        public ConfigEntry<float> ChainsawNearFieldMaxDistance;
        public ConfigEntry<float> ChainsawNearFieldVolume;
        public ConfigEntry<float> ChainsawContactMaxDistance;
        public ConfigEntry<bool> ChainsawContactBladeEmitter;
        public ConfigEntry<bool> ChainsawContactOverridesSpeechDuck;
        public ConfigEntry<bool> ChainsawBladeProximityModulation;
        public ConfigEntry<float> ChainsawBladeProximityNearGain;
        public ConfigEntry<bool> ChainsawLayeredEngineLoop;
        public ConfigEntry<bool> ChainsawSwingWhoosh;
        public ConfigEntry<float> ChainsawSwingWhooshVolume;
        public ConfigEntry<bool> ChainsawFinisherCuttingAudio;
        public ConfigEntry<float> ChainsawFinisherGoreVolume;
        public ConfigEntry<bool> ChainsawTauntLoopOscillation;
        public ConfigEntry<bool> BundyTauntStompFootsteps;
        public ConfigEntry<float> BundyTauntStompVolumeScale;
        public ConfigEntry<float> BundyVoiceMaxDistance;
        public ConfigEntry<float> BundyVoiceOutdoorRangeScale;
        public ConfigEntry<float> BundyVoiceOutdoorVolumeScale;
        public ConfigEntry<float> BundyVoiceOccludedCutoff;
        public ConfigEntry<bool> BundyVoiceDistanceReverb;
        public ConfigEntry<bool> BundyVoiceDistanceSpread;
        public ConfigEntry<bool> ChainsawAttackRevOneShot;
        public ConfigEntry<float> BundyVoiceVolume;
        public ConfigEntry<float> BundyVoiceAnchorHeight;
        public ConfigEntry<float> BundyFootstepVolume;
        public ConfigEntry<bool> BundyVanillaFootsteps;
        public ConfigEntry<float> BundyHeavyGaitFootstepNoiseScale;
        public ConfigEntry<float> BundyHeavyGaitFootstepRangeScale;
        public ConfigEntry<bool> BundyBloodLayer;
        public ConfigEntry<float> BundyBloodLayerVolume;
        public ConfigEntry<float> BundyBloodLayerGapSeconds;
        public ConfigEntry<bool> BundyMatchVanillaVoiceSpatial;
        public ConfigEntry<bool> BundyDistanceAirAbsorption;
        public ConfigEntry<bool> BundyAudioRangeExtension;
        public ConfigEntry<float> ChainsawLoopMaxDistance;
        public ConfigEntry<float> ChainsawLoopEscalatedMaxDistance;
        public ConfigEntry<float> BundyFootstepMaxDistance;
        public ConfigEntry<bool> BundyVanillaVoiceClipTest;

        public BundyConfig(ConfigFile cfg)
        {
            ChainsawSpawnWeight = cfg.Bind("Spawning", "ChainsawSpawnWeight", 0,
                "No longer read: the effective vanilla spawn weight is hard-clamped to 0 in code because " +
                "a vanilla-spawned Bundy has no escalation targeting. Bundy only appears via escalations.");

            DebugLogs = cfg.Bind("Debug", "DebugLogs", false,
                "Master switch for all Bundy diagnostic logging. With this off nothing below has any effect. " +
                "With it on, LogVerbosity and the Log* category flags decide what actually prints.");
            RuntimePerformanceTiming = cfg.Bind(
                "Performance Diagnostics",
                "Runtime Timing Enabled",
                false,
                "Diagnostic only. Adds allocation-free timers around Bundy's Update, DoAIInterval, and selected navigation/perception substeps, then emits one compact warning-level summary per report window.");
            RuntimePerformanceReportSeconds = cfg.Bind(
                "Performance Diagnostics",
                "Runtime Timing Report Seconds",
                10f,
                new ConfigDescription(
                    "Seconds aggregated into each Bundy runtime timing report.",
                    new AcceptableValueRange<float>(1f, 120f)));
            RuntimePerformanceSlowCallMilliseconds = cfg.Bind(
                "Performance Diagnostics",
                "Runtime Timing Slow Call Milliseconds",
                2f,
                new ConfigDescription(
                    "Calls at or above this duration increment the slow-call count in Bundy runtime timing reports.",
                    new AcceptableValueRange<float>(0.25f, 50f)));
            LogVerbosity = cfg.Bind("Debug", "LogVerbosity", 1,
                new ConfigDescription(
                    "Job 1: how much Bundy prints while DebugLogs is on. " +
                    "0 = state transitions, damage events, and patch receipts only. " +
                    "1 (default) = adds the per-attempt combat and movement diagnostics that live " +
                    "diagnosis reads through (BundyLungeDrive, BundyCombatDest, BundyAttackGate, " +
                    "BundyPerception). " +
                    "2 = adds per-tick probes (BundyAttackSeam, Head aim, MotionState, BundyFacingProbe, " +
                    "BundySinkDiag, BundyObstacleDetour, BundyBladeHitbox, BundyBasicAttackDiag). " +
                    "3 = everything, i.e. the pre-Job-1 behaviour. " +
                    "Measured against the run-5 log (2,930 Bundy lines of 22,610 total): level 2 alone is " +
                    "~2,900 of those lines, so the default of 1 cuts Bundy's output by roughly 90% while " +
                    "keeping every line the combat work is verified from.",
                    new AcceptableValueRange<int>(0, 3)));
            LogPerception = cfg.Bind("Debug", "LogPerception", false,
                "Reopen the perception workstream (sight/hearing/ping/escalation) at any LogVerbosity. " +
                "Category flags are additive: they force one workstream fully on without raising the " +
                "global level, so a single subsystem can be investigated without the other five returning.");
            LogMovement = cfg.Bind("Debug", "LogMovement", false,
                "Reopen the movement/navigation workstream (destination resolution, smart pathing, " +
                "obstacle detours, sink diagnostics) at any LogVerbosity. This is the category the " +
                "movement-authority fix (plan step 8) will own its 'why this destination' line under.");
            LogCombat = cfg.Bind("Debug", "LogCombat", false,
                "Reopen the combat workstream (attack gating, lunge drive, blade hitbox/aim, damage) at " +
                "any LogVerbosity.");
            LogAnim = cfg.Bind("Debug", "LogAnim", false,
                "Reopen the animation/rig workstream (attack seam sampler, motion state, head aim, facing " +
                "probe, anim state) at any LogVerbosity. This is the largest category by volume by a wide " +
                "margin - BundyAttackSeam and Head aim alone were 2,163 lines in run 5.");
            LogAudio = cfg.Bind("Debug", "LogAudio", false,
                "Reopen the audio workstream (cue routing, chainsaw loop state, voice/footstep emitters) " +
                "at any LogVerbosity.");
            LogSiege = cfg.Bind("Debug", "LogSiege", false,
                "Reopen the siege/ship workstream (#127 siege, teleporter reveal, hangar-door handling) " +
                "at any LogVerbosity.");
            ChainsawStaticVisualTestMode = cfg.Bind("Debug", "ChainsawStaticVisualTestMode", false,
                "Diagnostic only. Disables the Chainsaw Bundy Animator controller so the spawned AccuRig mesh stays in its rest pose while gameplay movement continues.");
            ChainsawPinAccuRigHipTranslation = cfg.Bind("Debug", "ChainsawPinAccuRigHipTranslation", true,
                "Keeps Chainsaw Bundy's AccuRig hip at its bind-position while allowing animated rotations. This prevents 100x humanoid body translation from exploding the skinned mesh.");
            ChainsawAttackGripDiagnostics = cfg.Bind("Debug", "ChainsawAttackGripDiagnostics", true,
                "When DebugLogs is enabled, logs per-attack hand/prop/IK target positions for diagnosing chainsaw grip overlap. No gameplay effect.");
            // Renamed from ChainsawDisableAttackHandIK (#277): the old key was a no-op for its
            // whole life, so existing config files persist its old default (true); binding the
            // old name would silently force attack IK off on every pre-existing install now
            // that the override is actually wired. A fresh key gets a fresh default.
            ChainsawForceDisableAttackHandIK = cfg.Bind("Debug", "ChainsawForceDisableAttackHandIK", false,
                "Forcing override: true suppresses Bundy's right-hand IK during basic chainsaw attacks while leaving locomotion look-at and authored animation intact. Attack IK is also auto-disabled whenever the spawned rig is not the canonical generic Armature rig, regardless of this setting; false therefore means 'let the rig auto-detection decide', not 'force attack IK on'. (Replaces the never-applied ChainsawDisableAttackHandIK key; stale entries under that name are ignored.)");
            ChainsawDisableGenericGripSolver = cfg.Bind("Debug", "ChainsawDisableGenericGripSolver", false,
                "Diagnostic A/B only. Fully disables the canonical generic two-bone chainsaw grip solver and the animated right-hand target anchor override so an in-game run shows the pure direct-sampled animation arms. Required once for the R28 solver-disabled comparison (2026-07-16 handoff).");
            ChainsawMaterialDiagnostics = cfg.Bind("Debug", "ChainsawMaterialDiagnostics", false,
                "When enabled, logs Bundy RigLab skin material shader/map/specular/normal properties on spawn. No gameplay effect.");
            ChainsawBodySkinTintR = cfg.Bind("Debug", "ChainsawBodySkinTintR", 0.72f,
                "Red multiplier applied to the R27/R29 body skin base color per spawned instance. Matches the bundle-baked default; dial in-game to converge the body tone on the CC5 head without a bundle rebuild.");
            ChainsawBodySkinTintG = cfg.Bind("Debug", "ChainsawBodySkinTintG", 0.81f,
                "Green multiplier applied to the R27/R29 body skin base color per spawned instance.");
            ChainsawBodySkinTintB = cfg.Bind("Debug", "ChainsawBodySkinTintB", 0.91f,
                "Blue multiplier applied to the R27/R29 body skin base color per spawned instance.");
            ChainsawArmElbowsOutDegrees = cfg.Bind("Debug", "ChainsawArmElbowsOutDegrees", 8f,
                new ConfigDescription(
                    "Cosmetic upper-arm abduction (degrees) applied after the Animator each frame during locomotion and basic attacks, rotating both elbows away from the torso. The chainsaw clips were authored for a bulkier body and read too pinched on the R29 body. 0 = authored pose; negative flips inward. Live-dialable from the Bundy debug tab.",
                    new AcceptableValueRange<float>(-30f, 30f)));
            ChainsawClavicleProtractLeftDegrees = cfg.Bind("Debug", "ChainsawClavicleProtractLeftDegrees", 0f,
                new ConfigDescription(
                    "live-tunable clavicle protraction (+ = shoulder forward), locomotion only",
                    new AcceptableValueRange<float>(-30f, 30f)));
            ChainsawClavicleProtractRightDegrees = cfg.Bind("Debug", "ChainsawClavicleProtractRightDegrees", 0f,
                new ConfigDescription(
                    "live-tunable clavicle protraction (+ = shoulder forward), locomotion only",
                    new AcceptableValueRange<float>(-30f, 30f)));
            ChainsawLockLocomotionDirection = cfg.Bind("Debug", "ChainsawLockLocomotionDirection", false,
                "Pins Chainsaw Bundy's locomotion blend to the pure-forward walk/run clip regardless of travel direction. The approved R39b controller has squared directional clips, so the default (false) uses true 8-way blending; enable for the conservative forward-only A/B fallback if maneuvers show facing wobble.");
            ChainsawVelocityGatedIdleDemotion = cfg.Bind("Debug", "ChainsawVelocityGatedIdleDemotion", true,
                "Demotes Chainsaw Bundy's Walk/Run animator state to Idle after observed planar movement stays below the locomotion deadband for 0.35 seconds. Prevents stationary directional blend trees from evaluating at the degenerate origin even when AI movement intent remains active.");
            ChainsawSquaredLocomotionClips = cfg.Bind("Debug", "ChainsawSquaredLocomotionClips", true,
                "R39b bundle contract. True means Idle/Walk/Run/Turn clips already contain the approved offline pelvis/leg squaring, so the legacy runtime facing-yaw correction is suppressed for those states. Set false only when testing a legacy canted locomotion controller.");
            ChainsawFacingYawOffsetEnabled = cfg.Bind("Debug", "ChainsawFacingYawOffsetEnabled", true,
                "Legacy correction for a canted locomotion controller. It is ignored for Idle/Walk/Run/Turn while ChainsawSquaredLocomotionClips is true; paired playables and non-locomotion clips remain authored.");
            ChainsawFacingYawOffsetAtSpine = cfg.Bind("Debug", "ChainsawFacingYawOffsetAtSpine", true,
                "Applies the facing yaw offset across the spine chain (spine_01/02/03) instead of the pelvis. The pelvis path rotates the legs with the torso, so the authored gait steps ~46 degrees off the real travel direction (crab-walk/tilted look while moving). Spine mode squares the torso to travel and leaves the bladed leg gait authored. Disable to restore the R32 pelvis behavior.");
            ChainsawFacingYawOffsetDegrees = cfg.Bind("Debug", "ChainsawFacingYawOffsetDegrees", -46f,
                new ConfigDescription(
                    "World-space pelvis yaw offset in degrees while Chainsaw Bundy is moving in a locomotion clip.",
                    new AcceptableValueRange<float>(-180f, 180f)));
            ChainsawFacingYawOffsetIdleDegrees = cfg.Bind("Debug", "ChainsawFacingYawOffsetIdleDegrees", 0f,
                new ConfigDescription(
                    "World-space pelvis yaw offset in degrees while Chainsaw Bundy is stationary in a locomotion clip.",
                    new AcceptableValueRange<float>(-180f, 180f)));
            ChainsawFacingYawOffsetSmoothingSeconds = cfg.Bind("Debug", "ChainsawFacingYawOffsetSmoothingSeconds", 0.25f,
                new ConfigDescription(
                    "Frame-rate independent damping time constant for the locomotion-facing pelvis yaw offset.",
                    new AcceptableValueRange<float>(0.01f, 2f)));
            ChainsawFootGroundingEnabled = cfg.Bind("Debug", "ChainsawFootGroundingEnabled", false,
                "R40 whole-body visual grounding. Disabled by default because the downward-only solver can " +
                "translate the entire visual root as far as -0.28 m on valid sloped/offset contacts, burying " +
                "both feet and adding vertical wobble. Re-enable only for a dedicated terrain A/B test.");
            ChainsawFootIKEnabled = cfg.Bind("Debug", "ChainsawFootIKEnabled", false,
                "R39b experimental per-foot leg IK. Disabled by default after the first field pass accepted " +
                "non-ground overlap hits and produced max-lift leg deformation. The probe is now restricted " +
                "to level geometry and rejects invalid/out-of-reach hits; re-enable only for a dedicated " +
                "terrain-conformance validation run.");
            ChainsawFootIKSlopeAlign = cfg.Bind("Debug", "ChainsawFootIKSlopeAlign", true,
                "R39b: pitches a terrain-conforming foot toward the ground slope while it is lifted. Only " +
                "active on the frames the foot IK is actually lifting, capped at 25 degrees.");
            ChainsawFootIKMaxLift = cfg.Bind("Debug", "ChainsawFootIKMaxLift", 0.45f,
                new ConfigDescription(
                    "R39b: maximum meters the per-foot IK may lift a foot to clear terrain. Larger values " +
                    "handle steeper steps but exaggerate the knee bend on extreme geometry.",
                    new AcceptableValueRange<float>(0f, 1f)));
            ChainsawHeadAimEnabled = cfg.Bind("Debug", "ChainsawHeadAimEnabled", true,
                "Enables the generic LateUpdate head aim during locomotion. Attacks, staggers, finishers, and paired playables retain authored facing.");
            ChainsawHeadAimYawClampDegrees = cfg.Bind("Debug", "ChainsawHeadAimYawClampDegrees", 60f,
                new ConfigDescription(
                    "Maximum generic head-aim target yaw in degrees to either side of the character's forward direction. Live-dialable from the Bundy debug tab.",
                    new AcceptableValueRange<float>(0f, 120f)));
            ChainsawHeadAimPitchClampDegrees = cfg.Bind("Debug", "ChainsawHeadAimPitchClampDegrees", 25f,
                new ConfigDescription(
                    "Maximum generic head-aim target pitch in degrees above or below horizontal. Live-dialable from the Bundy debug tab.",
                    new AcceptableValueRange<float>(0f, 60f)));
            ChainsawHeadAimSmoothingSeconds = cfg.Bind("Debug", "ChainsawHeadAimSmoothingSeconds", 0.2f,
                new ConfigDescription(
                    "Frame-rate independent damping time constant for generic head aim. Lower values react faster; values around 0.15-0.25 seconds are recommended.",
                    new AcceptableValueRange<float>(0.01f, 2f)));
            ChainsawHairTintR = cfg.Bind("Debug", "ChainsawHairTintR", 0.70f,
                "Red multiplier applied to the CC5 hair and scalp base color per spawned instance. The authored hair texture is copper-orange and LC's warm daylight pushes it further orange; defaults pull it toward chestnut brown. Dial in-game, no bundle rebuild needed.");
            ChainsawHairTintG = cfg.Bind("Debug", "ChainsawHairTintG", 0.85f,
                "Green multiplier applied to the CC5 hair and scalp base color per spawned instance.");
            ChainsawHairTintB = cfg.Bind("Debug", "ChainsawHairTintB", 1.00f,
                "Blue multiplier applied to the CC5 hair and scalp base color per spawned instance.");
            ChainsawMaterialLowSpecTest = cfg.Bind("Debug", "ChainsawMaterialLowSpecTest", false,
                "Diagnostic A/B only. Runtime-instance test that lowers metallic/smoothness/specular response on Bundy RigLab skin materials.");
            ChainsawMaterialNormalOffTest = cfg.Bind("Debug", "ChainsawMaterialNormalOffTest", false,
                "Diagnostic A/B only. Runtime-instance test that disables normal-map strength on Bundy RigLab skin materials.");
            ChainsawMaterialMatteSkinTest = cfg.Bind("Debug", "ChainsawMaterialMatteSkinTest", false,
                "Diagnostic A/B only. Runtime-instance test that makes Bundy RigLab skin materials matte while preserving their base textures.");
            ChainsawMaterialHeadMatchTest = cfg.Bind("Debug", "ChainsawMaterialHeadMatchTest", false,
                "Diagnostic A/B only. Copies the body skin's measured response onto the HEAD materials (smoothness 0.5->0.22, normal scale 1.0->0.45) to show how much of the neck graft seam is material settings vs albedo content.");

            ChainsawWalkSpeed = cfg.Bind("Gameplay", "ChainsawWalkSpeed", 1.7f,
                "Chainsaw Bundy walk speed. Job 4.2 raised this 0.98 -> 1.7 together with the clip " +
                "cadence reference (ChainsawWalkClipCadence, 1.4) so he strides 1.87 m per cycle " +
                "(1.29 leg lengths) at 109 steps/min instead of 1.31 m at 90. Raising this ALONE " +
                "does not lengthen his stride -- the playback multiplier divides it straight back " +
                "out, so you only get a faster step. It buys 30% foot slip by design.");
            ChainsawRunSpeed = cfg.Bind("Gameplay", "ChainsawRunSpeed", 4.25f,
                "Chainsaw Bundy run speed used in Pursuit 2. Values below 4.25 are raised at runtime.");
            ChainsawSprintSpeed = cfg.Bind("Gameplay", "ChainsawSprintSpeed", 7.65f,
                new ConfigDescription(
                    "Issue #205. Ground speed while the overhead sprint is playing. The clip set was AUTHORED " +
                    "for exactly 7.65 m/s (1.8x the 4.25 run, divided by the 1.75 animator scale to 4.37 m/s in " +
                    "armature units), and the clips are in-place: the stance foot is stationary in armature space " +
                    "and only cancels to zero world skate when the agent is moving at the authored speed. Changing " +
                    "this WILL slide his feet in proportion to the difference; re-author the gait instead.",
                    new AcceptableValueRange<float>(4.25f, 12f)));
            ChainsawSprintMinDistance = cfg.Bind("Gameplay", "ChainsawSprintMinDistance", 18f,
                new ConfigDescription(
                    "Issue #205. Minimum chase distance for the periodic no-contact sprint. Below this the run " +
                    "keeps the band, because the sprint clip is a single forward cycle with no directional blend " +
                    "tree and cannot corner. The knockdown-taunt sprint deliberately ignores this (Lawson, " +
                    "2026-08-01): knockdowns happen at shovel range, so a floor would stop the primary trigger " +
                    "from ever firing. The complete arc needs ~9.6 m of ground (intro 3.69 m + one loop window " +
                    "4.59 m + outro 1.28 m).",
                    new AcceptableValueRange<float>(0f, 60f)));
            ChainsawSprintNoContactSeconds = cfg.Bind("Gameplay", "ChainsawSprintNoContactSeconds", 25f,
                "Issue #205. How long Bundy must go without LANDING a hit on his target before the periodic " +
                "sprint becomes eligible. Swinging and missing does not count as contact — that is the " +
                "frustration the sprint answers.");
            ChainsawSprintChance = cfg.Bind("Gameplay", "ChainsawSprintChance", 0.35f,
                new ConfigDescription(
                    "Issue #205. Chance the no-contact sprint fires on each re-check, so it stays occasional " +
                    "rather than becoming a metronome. 1 = always, 0 = never (the knockdown trigger still fires).",
                    new AcceptableValueRange<float>(0f, 1f)));
            ChainsawSprintRollIntervalSeconds = cfg.Bind("Gameplay", "ChainsawSprintRollIntervalSeconds", 8f,
                "Issue #205. How often the no-contact sprint chance is rolled while eligible.");
            ChainsawSprintCooldownSeconds = cfg.Bind("Gameplay", "ChainsawSprintCooldownSeconds", 20f,
                "Issue #205. Minimum gap between sprints. Also what stops a sprint that ends out of range from " +
                "immediately re-entering itself on the next tick.");
            ChainsawSprintMaxSeconds = cfg.Bind("Gameplay", "ChainsawSprintMaxSeconds", 12f,
                "Issue #205. Hard cap on one sprint. A safety, not a design knob: basic attacks are held off " +
                "while the sprint winds down through its authored outro, so a sprint that never reached its exit " +
                "condition would otherwise starve his attacks.");
            ChainsawSprintAfterKnockdownTaunt = cfg.Bind("Gameplay", "ChainsawSprintAfterKnockdownTaunt", true,
                "Issue #205. The primary trigger: he is put on the floor, gets up, taunts, and charges. Set false " +
                "to leave only the periodic no-contact sprint.");
            ChainsawSprintIntroSpeedRamp = cfg.Bind("Gameplay", "ChainsawSprintIntroSpeedRamp", true,
                "Issue #207. Follow the sprint INTRO clip's authored acceleration ramp with the agent's speed " +
                "instead of giving the whole gait the loop's 7.65 m/s. Chainsaw_Sprint_Overhead_Intro is a linear " +
                "0 -> top ramp over 0.967 s covering 3.69 m of world travel; running it at the loop's speed is " +
                "what made him skate out of the gate with a split stance that barely cycles. Off restores the " +
                "#205 behaviour.");
            ChainsawForceSprint = cfg.Bind("Debug", "ChainsawForceSprint", false,
                "Diagnostic. Sprints whenever he is chasing and not mid-action, ignoring both triggers, the " +
                "distance gate and the cooldown. Separates 'does the gait read' from 'does the AI pick it " +
                "sensibly'. The exit condition still applies at attack range, so the full intro/loop/outro arc " +
                "is what you see. Live-dialable from the Y4NGZDebugTools Bundy tab.");
            ChainsawVisualYawCorrection = cfg.Bind("Gameplay", "ChainsawVisualYawCorrection", 0f,
                new ConfigDescription(
                    "Stage 3: rigid yaw (degrees) applied to Chainsaw Bundy's visual to square the bladed " +
                    "locomotion stance to his facing/travel direction. Applied live each frame, so it can be " +
                    "dialed in-game. Used for idle and walk. Try +/-15..60 until the feet point where he walks; 0 = source pose.",
                    new AcceptableValueRange<float>(-180f, 180f)));
            ChainsawRunVisualYawCorrection = cfg.Bind("Gameplay", "ChainsawRunVisualYawCorrection", 0f,
                new ConfigDescription(
                    "Stage 3: rigid yaw (degrees) applied to the visual only while RUNNING (the run clip can be " +
                    "bladed differently from the walk). Defaults to the walk value (30).",
                    new AcceptableValueRange<float>(-180f, 180f)));
            ChainsawRunVisualRollCorrection = cfg.Bind("Gameplay", "ChainsawRunVisualRollCorrection", 0f,
                new ConfigDescription(
                    "Stage 3: rigid roll (degrees, lean about the forward axis) applied to the visual only while " +
                    "RUNNING, to counter the run clip's sideways tilt/lean. Try +/-5..15; flip the sign if it leans " +
                    "the wrong way. NOTE: a rigid roll also tilts the feet, so if the planted foot visibly lifts, the " +
                    "lean is authored in the pose and only a Blender re-bake fully removes it.",
                    new AcceptableValueRange<float>(-45f, 45f)));
            // Cosmetic engine vibration on the saw prop (BundyChainsawRumble). Client-local, no
            // netcode, no gameplay effect. Amplitude and frequency are binds because this has to be
            // calibrated against the eye at normal viewing distance, not against a spec sheet.
            ChainsawRumbleEnabled = cfg.Bind("Gameplay", "ChainsawRumbleEnabled", true,
                "Cosmetic high-frequency vibration on Bundy's chainsaw prop while its engine loop is audible. " +
                "Client-local and purely visual. Off restores the dead-still authored prop pose exactly.");
            ChainsawRumbleFrequencyHz = cfg.Bind("Gameplay", "ChainsawRumbleFrequencyHz", 11f,
                new ConfigDescription(
                    "Vibration frequency in Hz. NOT the real ~45 Hz of a chainsaw: at any sane render rate that " +
                    "aliases into a blur or a phantom slow wobble, so this is deliberately a legible stand-in. " +
                    "8-14 is the range to tune in; go by eye at normal viewing distance.",
                    new AcceptableValueRange<float>(0.1f, 60f)));
            ChainsawRumbleAmplitudeDegrees = cfg.Bind("Gameplay", "ChainsawRumbleAmplitudeDegrees", 0.7f,
                new ConfigDescription(
                    "Peak vibration amplitude in degrees, about the blade's long axis (rotating about the bar " +
                    "reads as engine torque reaction; rotating across it reads as a wobble and looks broken). " +
                    "0.4-1.0 is the range to tune in. Above ~2 the right hand visibly slips its grip.",
                    new AcceptableValueRange<float>(0f, 15f)));
            ChainsawRumbleRevGain = cfg.Bind("Gameplay", "ChainsawRumbleRevGain", 1.6f,
                new ConfigDescription(
                    "How much a rev multiplies the amplitude, on top of the idle level. Driven off the engine " +
                    "loop's own live volume (which rests at ChainsawLoopBaseVolume and swells toward 1.0 on revs, " +
                    "swings and contact), so the vibration and the sound agree by construction. 0 = constant idle " +
                    "vibration that ignores revs.",
                    new AcceptableValueRange<float>(0f, 8f)));
            RunThreshold = cfg.Bind("Gameplay", "RunThreshold", 5.0f,
                "In Pursuit 2, Bundy runs when farther than this from the target.");
            StopDistance = cfg.Bind("Gameplay", "StopDistance", 1.75f,
                "Distance where Bundy stops pathing directly into the target.");
            StrangerPingIntervalSeconds = cfg.Bind("AI", "StrangerPingIntervalSeconds", 7f,
                new ConfigDescription(
                    "Seconds between noisy Stranger target-area pings after the search window expires.",
                    new AcceptableValueRange<float>(1f, 60f)));
            PingPositionNoiseMeters = cfg.Bind("AI", "PingPositionNoiseMeters", 12f,
                new ConfigDescription(
                    "Maximum horizontal position error, in meters, applied to each initial Stranger ping.",
                    new AcceptableValueRange<float>(0f, 50f)));
            SearchWindowSeconds = cfg.Bind("AI", "SearchWindowSeconds", 25f,
                new ConfigDescription(
                    "Seconds Bundy searches and roams around the last-known position before falling back to noisy pings.",
                    new AcceptableValueRange<float>(5f, 120f)));
            HearingRadiusMeters = cfg.Bind("AI", "HearingRadiusMeters", 14f,
                new ConfigDescription(
                    "Radius in meters where loud target-player noises, including sprint footsteps, reveal an exact last-known position.",
                    new AcceptableValueRange<float>(1f, 50f)));
            SightMemoryGraceSeconds = cfg.Bind("AI", "SightMemoryGraceSeconds", 2.5f,
                new ConfigDescription(
                    "Seconds Bundy retains live HUNT tracking after losing direct line of sight or a loud hearing contact.",
                    new AcceptableValueRange<float>(0f, 10f)));
            StrangerSightProximityMeters = cfg.Bind("AI", "StrangerSightProximityMeters", 3.5f,
                new ConfigDescription(
                    "Radius in meters inside which Bundy sees the target regardless of where he is " +
                    "facing, provided nothing solid is between them. Without it a player who walks " +
                    "around behind him while touching him is invisible. 0 restores the pre-#307 " +
                    "behaviour where only the 80-degree cone counted.",
                    new AcceptableValueRange<float>(0f, 8f)));
            PursuitMemorySeconds = cfg.Bind("AI", "PursuitMemorySeconds", 9f,
                new ConfigDescription(
                    "Seconds Bundy keeps pursuing where he believes the target has GOT to after losing " +
                    "live tracking, extrapolating along their last observed heading for up to 1.5s of " +
                    "that. This governs steering and search seeding only -- attacks and every other " +
                    "consumer of live tracking still read SightMemoryGraceSeconds alone. " +
                    "0 restores the pre-#307 behaviour of steering straight at the stale last-known.",
                    new AcceptableValueRange<float>(0f, 30f)));
            HuntDwellEnabled = cfg.Bind("AI", "HuntDwellEnabled", true,
                "Hold the HUNT state for a minimum dwell after a noise contact instead of dropping to " +
                "TRACK the moment live sight memory expires. Disable to restore the pre-D5 behaviour " +
                "where a noise contact was re-decided every SightMemoryGraceSeconds.");
            NoiseContactHuntDwellSeconds = cfg.Bind("AI", "NoiseContactHuntDwellSeconds", 8f,
                new ConfigDescription(
                    "Seconds Bundy stays committed to HUNT after hearing the target, independent of how " +
                    "long he retains live tracking. This governs gait, the running chainsaw loop and " +
                    "search-chatter suppression only -- it never extends what he actually knows.",
                    new AcceptableValueRange<float>(0f, 30f)));
            WorldNoiseBusEnabled = cfg.Bind("AI", "WorldNoiseBusEnabled", true,
                "Let world events -- breaker levers, big doors, the ship horn, turret fire, the " +
                "terminal, scan pings and walkie transmissions -- feed Bundy's perception. Disable to " +
                "restore the pre-3b behaviour where his only inputs were sight, a 14m hearing radius " +
                "and the escalation pings. The ship teleporter keeps its own TeleporterRevealEnabled gate.");
            WorldNoiseRadiusScale = cfg.Bind("AI", "WorldNoiseRadiusScale", 1f,
                new ConfigDescription(
                    "Multiplier on every world-noise audible radius. Lower it to make the map quieter " +
                    "without editing individual events. Map-wide events ignore this.",
                    new AcceptableValueRange<float>(0.1f, 5f)));
            WorldNoiseLiveConfidenceThreshold = cfg.Bind("AI", "WorldNoiseLiveConfidenceThreshold", 0.9f,
                new ConfigDescription(
                    "Confidence at or above which a world noise grants live tracking rather than only " +
                    "committing him to a HUNT. Raise it to make the bus more cautious; at 1.0 only the " +
                    "ship teleporter is ever trusted outright.",
                    new AcceptableValueRange<float>(0f, 1f)));
            WorldNoisePositionNoiseMeters = cfg.Bind("AI", "WorldNoisePositionNoiseMeters", 8f,
                new ConfigDescription(
                    "Maximum horizontal position error applied to an untrusted world noise, scaled by " +
                    "how much the event is doubted. A fully trusted event is never scattered.",
                    new AcceptableValueRange<float>(0f, 40f)));
            WorldNoiseAttributionRadiusMeters = cfg.Bind("AI", "WorldNoiseAttributionRadiusMeters", 4f,
                new ConfigDescription(
                    "Radius used to work out which player caused a world noise when the event itself " +
                    "does not say. Events that resolve to anyone other than the hunted player are ignored.",
                    new AcceptableValueRange<float>(0.5f, 20f)));
            WorldNoiseEventCooldownSeconds = cfg.Bind("AI", "WorldNoiseEventCooldownSeconds", 3f,
                new ConfigDescription(
                    "Minimum seconds between two accepted world noises of the same kind. Several vanilla " +
                    "events repeat for as long as the player keeps using the thing, so without this a " +
                    "player at the terminal would re-pin his last-known every few frames.",
                    new AcceptableValueRange<float>(0f, 30f)));
            CrossBoundaryPathSuppressionEnabled = cfg.Bind("AI", "CrossBoundaryPathSuppressionEnabled", true,
                "Skip the synchronous reachability path check at the target while Bundy and the target " +
                "are on opposite sides of the facility boundary. The two NavMeshes are disconnected " +
                "islands, so the check's answer is already known (incomplete) but costs a full graph " +
                "exhaustion per AI interval — the 2026-07-30 boundary-pursuit lag spike. The entrance " +
                "crossing route owns that situation. Disable to restore the pre-fix checks.");
            CrossingRouteCacheSeconds = cfg.Bind("AI", "CrossingRouteCacheSeconds", 5f,
                new ConfigDescription(
                    "Seconds the resolved boundary-crossing entrance route is reused before being " +
                    "re-resolved. The resolution is deterministic in (entrances, his side, target side) " +
                    "and a side change invalidates it immediately, so re-resolving every AI interval " +
                    "only re-derived an identical answer at the cost of a full entrance scan. 0 disables " +
                    "the cache.",
                    new AcceptableValueRange<float>(0f, 30f)));
            LongRangeAsyncReachabilityEnabled = cfg.Bind("AI", "LongRangeAsyncReachabilityEnabled", true,
                "Route reachability checks at targets more than ~40m away (straight-line) through the " +
                "asynchronous smart-path task instead of a synchronous CalculatePath per AI interval. " +
                "Only engages while the PathfindingLib smart-path layer is available; he briefly holds " +
                "his current path while the first async result computes.");
            SmartBoundaryLinkGateEnabled = cfg.Bind("AI", "SmartBoundaryLinkGateEnabled", true,
                "Withhold the main-entrance and fire-exit links from the smart-path layer when the " +
                "destination is on the side of the facility boundary Bundy is already on. Crossing one " +
                "puts him on the OTHER side, so it cannot be a step toward a same-side destination — " +
                "but the layer offered exactly that for a player camping outdoors, and taking it handed " +
                "him to the crossing route, which correctly walked him back out. The 2026-07-31 Rockwell " +
                "round was four minutes of that loop with the gap never closing. Internal teleports and " +
                "elevators are never withheld, and a genuine crossing still gets every link. Disable to " +
                "let him route through the facility to reach an outdoor target again.");
            // Job 5a drop-down follow is core behaviour: the old AI/DropDownFollowEnabled toggle
            // is retired, not rebound (stale entries are ignored). The three re-tuned gates bind
            // fresh keys per the schema-v12 rule (never re-defaulted, always renamed): an existing
            // config file persists the old defaults, so rebinding the old names would silently keep
            // the old, rarely-firing feel on every pre-existing install.
            DropDownFollowForceTrigger = cfg.Bind("Debug", "DropDownFollowForceTrigger", false,
                "One-shot drop-jump test request. The next eligible owner-authoritative Bundy bypasses " +
                "only the path, height-band and landing-gain policy gates, then this resets to false. " +
                "Root-authority locks, cooldown, target validity and safe landing geometry still apply.");
            DropDownFollowDetourRatio = cfg.Bind("AI", "DropDownFollowDetourRatio", 1.25f,
                new ConfigDescription(
                    "A complete walking path must be more than this multiple of the straight-line chase " +
                    "distance before a valid drop may replace it. A partial or invalid path always passes " +
                    "this gate — there is no complete walk to keep. 1.25 means anything more than a 25% " +
                    "detour lets the ledge geometry decide; raise this to make normal drop jumps rarer. " +
                    "See DropDownFollowMinDetourMeters for the absolute shortcut past this ratio. " +
                    "(Replaces DropDownFollowPathDetourRatio, old default 1.75; stale entries under that " +
                    "name are ignored.)",
                    new AcceptableValueRange<float>(1f, 5f)));
            DropDownFollowMinDetourMeters = cfg.Bind("AI", "DropDownFollowMinDetourMeters", 6f,
                new ConfigDescription(
                    "Absolute shortcut past the detour ratio: when the complete walking path is at least " +
                    "this many meters LONGER than the straight-line distance, the detour gate passes " +
                    "regardless of the ratio. On a long chase a serious detour still looks mild as a " +
                    "ratio; this many extra corridor meters is a real detour at any range. 0 disables " +
                    "the shortcut.",
                    new AcceptableValueRange<float>(0f, 50f)));
            DropDownFollowMinDropMeters = cfg.Bind("AI", "DropDownFollowMinDropMeters", 2f,
                new ConfigDescription(
                    "Shortest drop worth jumping, and the height the target must sit below him for the " +
                    "drop to be motivated at all. Below this the NavMesh usually already connects the two " +
                    "levels, so jumping it would only replace a walk he can already do with a scripted " +
                    "arc. (Replaces DropDownFollowMinHeightMeters, old default 3; stale entries under " +
                    "that name are ignored.)",
                    new AcceptableValueRange<float>(1f, 20f)));
            DropDownFollowMaxHeightMeters = cfg.Bind("AI", "DropDownFollowMaxHeightMeters", 12f,
                new ConfigDescription(
                    "Tallest configured drop he will take. The scripted arc never applies fall damage; this " +
                    "upper edge is only a traversal/design band for keeping extreme drops deliberate.",
                    new AcceptableValueRange<float>(2f, 40f)));
            DropDownFollowMinIntervalSeconds = cfg.Bind("AI", "DropDownFollowMinIntervalSeconds", 3f,
                new ConfigDescription(
                    "Minimum seconds between two drops. Without it a ledge that lands him next to another " +
                    "ledge turns into a staircase of jumps in a single pursuit; kept short so following a " +
                    "player down reads as one continuous chase. (Replaces DropDownFollowCooldownSeconds, " +
                    "old default 8; stale entries under that name are ignored.)",
                    new AcceptableValueRange<float>(0f, 120f)));
            DropDownFollowGravity = cfg.Bind("AI", "DropDownFollowGravity", 22f,
                new ConfigDescription(
                    "Downward acceleration of the scripted fall arc, in m/s^2. Higher than real gravity on " +
                    "purpose: a realistic 9.81 reads as floating for a creature this size.",
                    new AcceptableValueRange<float>(5f, 60f)));
            DropDownFollowLaunchUpSpeed = cfg.Bind("AI", "DropDownFollowLaunchUpSpeed", 1.5f,
                new ConfigDescription(
                    "Upward speed at the moment he leaves the ledge, in m/s. A small hop so the drop reads " +
                    "as a step off rather than the floor vanishing under him. 0 is a pure fall.",
                    new AcceptableValueRange<float>(0f, 8f)));
            DropDownFollowMaxHorizontalSpeed = cfg.Bind("AI", "DropDownFollowMaxHorizontalSpeed", 9f,
                new ConfigDescription(
                    "Fastest horizontal carry during the arc, in m/s. When the landing is far enough out " +
                    "that hitting it would need more than this, the fall is slowed instead so he still " +
                    "lands exactly on the sampled NavMesh point.",
                    new AcceptableValueRange<float>(1f, 30f)));
            DropDownFollowMaxTraversalSeconds = cfg.Bind("AI", "DropDownFollowMaxTraversalSeconds", 3.5f,
                new ConfigDescription(
                    "Hard ceiling on the airborne window. The watchdog that guarantees he is never left " +
                    "falling: on expiry he is placed at the landing sample and released to normal pursuit.",
                    new AcceptableValueRange<float>(0.5f, 15f)));
            ExitLurkEnabled = cfg.Bind("AI", "ExitLurkEnabled", true,
                "During PING, let Bundy walk to a facility entrance or fire exit that cuts the target's " +
                "route out instead of always walking at his noisy guess of their position. Disable to " +
                "restore the pre-3c behaviour where every ping destination was the guess itself.");
            ExitLurkMaxPathMeters = cfg.Bind("AI", "ExitLurkMaxPathMeters", 60f,
                new ConfigDescription(
                    "Longest NavMesh path Bundy will walk to take up a lurk. Beyond this the exit is not " +
                    "worth abandoning the ping sweep for, and crossing the map to stand at a door is the " +
                    "single worst way this feature can fail.",
                    new AcceptableValueRange<float>(5f, 300f)));
            ExitLurkMaxTargetDistanceMeters = cfg.Bind("AI", "ExitLurkMaxTargetDistanceMeters", 40f,
                new ConfigDescription(
                    "How far the target may be from an exit and still have it count as cutting their " +
                    "route. The race gate is a ratio, so on its own an absurdly distant exit passes it " +
                    "trivially by being distant from everyone; this is the absolute backstop. #497: was " +
                    "120m, which admitted exits the target had no relationship with at all -- at that " +
                    "range the lurk is not cutting a route, it is picking a door at random and standing " +
                    "at it. 40m is roughly 'the exit is in the part of the map they are in'.",
                    new AcceptableValueRange<float>(10f, 500f)));
            ExitLurkAbandonDistanceFactor = cfg.Bind("AI", "ExitLurkAbandonDistanceFactor", 1.5f,
                new ConfigDescription(
                    "A committed lurk is abandoned when a later ping puts the target further from the " +
                    "lurked exit than ExitLurkMaxTargetDistanceMeters times this factor. The commitment " +
                    "exists so pings cannot retarget him mid-walk, but it must not outlive its own " +
                    "premise: once the target is well past the door he is waiting at, holding is just a " +
                    "slower version of walking away. 1.0 breaks the moment the exit would no longer be " +
                    "admitted at all; raise it to make commitments stickier.",
                    new AcceptableValueRange<float>(1f, 5f)));
            ExitLurkRaceMargin = cfg.Bind("AI", "ExitLurkRaceMargin", 1.35f,
                new ConfigDescription(
                    "How much further than the target Bundy may be from an exit and still lurk there. " +
                    "1.0 means he only lurks when strictly closer. Above roughly 1.5 he starts committing " +
                    "to races he cannot win, which reads as walking away from the player.",
                    new AcceptableValueRange<float>(0.5f, 3f)));
            ExitLurkCommitSeconds = cfg.Bind("AI", "ExitLurkCommitSeconds", 20f,
                new ConfigDescription(
                    "Seconds a chosen lurk survives before pings are allowed to redirect him again. " +
                    "Without this the next ping retargets him mid-walk and he never arrives anywhere.",
                    new AcceptableValueRange<float>(0f, 120f)));
            ExitLurkCooldownSeconds = cfg.Bind("AI", "ExitLurkCooldownSeconds", 45f,
                new ConfigDescription(
                    "Minimum seconds between the end of one lurk and the start of the next. This is what " +
                    "keeps him a stalker rather than a door camper: between lurks he still sweeps.",
                    new AcceptableValueRange<float>(0f, 300f)));
            SearchRoamPointCount = cfg.Bind("AI", "SearchRoamPointCount", 3,
                new ConfigDescription(
                    "Number of NavMesh points Bundy checks around each last-known search center.",
                    new AcceptableValueRange<int>(2, 4)));
            SearchRoamRadiusMeters = cfg.Bind("AI", "SearchRoamRadiusMeters", 10f,
                new ConfigDescription(
                    "Maximum radius in meters for Stranger SEARCH roam points around the last-known position.",
                    new AcceptableValueRange<float>(2f, 30f)));
            StrangerEscalationStartSeconds = cfg.Bind("AI", "StrangerEscalationStartSeconds", 120f,
                new ConfigDescription(
                    "Seconds after Stranger arrival before ping interval and accuracy begin escalating.",
                    new AcceptableValueRange<float>(0f, 1200f)));
            StrangerEscalationDurationSeconds = cfg.Bind("AI", "StrangerEscalationDurationSeconds", 300f,
                new ConfigDescription(
                    "Seconds for the Stranger ping escalation curve to reach its final interval and accuracy.",
                    new AcceptableValueRange<float>(1f, 1800f)));
            EscalatedStrangerPingIntervalSeconds = cfg.Bind("AI", "EscalatedStrangerPingIntervalSeconds", 3.5f,
                new ConfigDescription(
                    "Ping interval in seconds at full Stranger escalation.",
                    new AcceptableValueRange<float>(1f, 60f)));
            EscalatedPingPositionNoiseMeters = cfg.Bind("AI", "EscalatedPingPositionNoiseMeters", 4f,
                new ConfigDescription(
                    "Maximum horizontal ping error in meters at full Stranger escalation.",
                    new AcceptableValueRange<float>(0f, 50f)));
            FarSprintEnabled = cfg.Bind("AI", "FarSprintEnabled", true,
                "Let Bundy sprint outside HUNT when he is far from every living player AND in nobody's line of sight. "
                    + "Keeps the walk-as-a-tell design intact up close while stopping multi-minute cross-map commutes.");
            FarSprintMinDistanceMeters = cfg.Bind("AI", "FarSprintMinDistanceMeters", 60f,
                new ConfigDescription(
                    "Minimum distance in meters from EVERY living player before the unobserved far-sprint may engage.",
                    new AcceptableValueRange<float>(20f, 300f)));
            PostActionSeamWindowSeconds = cfg.Bind("AI", "PostActionSeamWindowSeconds", 0.5f,
                new ConfigDescription(
                    "C1.3: how many seconds after an action exit a movement-watchdog recovery still counts " +
                    "as the action-exit seam (logged as the BUG SIGNAL). Recoveries outside the window are " +
                    "filed as 'agent parked by unknown path' info lines instead.",
                    new AcceptableValueRange<float>(0.1f, 3f)));
            NavigationObstacleMaxVerticalGap = cfg.Bind("AI", "NavigationObstacleMaxVerticalGap", 3f,
                new ConfigDescription(
                    "C1.4: beyond this navmesh-to-navmesh height difference the destination is on another " +
                    "floor and the local obstacle probe stands down (straight-line probes toward another " +
                    "storey manufactured the two-floor destination oscillation). 3m clears ramps, stair " +
                    "landings and door thresholds while excluding real storey gaps.",
                    new AcceptableValueRange<float>(1f, 10f)));
            TeleporterRevealEnabled = cfg.Bind("AI", "TeleporterRevealEnabled", true,
                "Treat a ship teleporter activation on the hunted player as a map-wide noise event that pins Bundy's "
                    + "last-known position to the ship. Without it the teleporter is a silent hard counter.");
            ShipSiegeFallbackEnabled = cfg.Bind("AI", "ShipSiegeFallbackEnabled", true,
                "Job 3a: when the hunted player shelters in the ship behind closed hangar doors and the battery "
                    + "sabotage siege cannot start (no ShipSystems, no battery target), prowl and pound at the "
                    + "closest point Bundy can reach instead of standing motionless. The unsieged case used to be a "
                    + "silent freeze - StopMovement plus an idle pose - which reads as a broken enemy rather than a "
                    + "blocked one. Set false to restore that hold for A/B without a rebuild.");
            ShipSiegeProwlRadiusMeters = cfg.Bind("AI", "ShipSiegeProwlRadiusMeters", 3.5f,
                new ConfigDescription(
                    "Job 3a: radius in meters Bundy orbits the blocked approach point at while sieging a closed "
                        + "ship. Small enough that he reads as working the door rather than patrolling the whole "
                        + "landing pad; large enough that the circle is visible from inside.",
                    new AcceptableValueRange<float>(1.5f, 12f)));
            ShipSiegePoundIntervalSeconds = cfg.Bind("AI", "ShipSiegePoundIntervalSeconds", 3.5f,
                new ConfigDescription(
                    "Job 3a: seconds of prowling between door pounds. Each pound is a real swing clip plus the "
                        + "wall-impact cue, so this is what the sheltered player actually hears through the hull. "
                        + "Measured from the end of the previous swing, not its start.",
                    new AcceptableValueRange<float>(0.5f, 20f)));
            BasicAttackRange = cfg.Bind("Combat", "BasicAttackRange", 2.25f,
                "Basic melee attack range.");
            // ---- #288 stagger bar -------------------------------------------------------------
            // Bundy carries an internal 100-point poise bar, simulated identically on every client
            // (vanilla replicates HitEnemy to all of them with the same force). Every hit drains it
            // and produces a procedural flinch; crossing the stun threshold adds the small stagger;
            // emptying it is the ONLY thing that knocks him down.
            StaggerBarMax = cfg.Bind("Combat", "StaggerBarMax", 100f,
                new ConfigDescription(
                    "#288: size of Bundy's internal stagger (poise) bar. Every point of it has to be shot off " +
                    "before he can be knocked down, and it refills between fights.",
                    new AcceptableValueRange<float>(10f, 1000f)));
            StaggerBarDamagePerForce = cfg.Bind("Combat", "StaggerBarDamagePerForce", 5f,
                new ConfigDescription(
                    "#288: stagger-bar points drained per point of hit force, before the min/max clamp. " +
                    "At the default 5, a shovel (force 1) costs 5 and a point-blank shotgun (force 5) costs 25.",
                    new AcceptableValueRange<float>(0.1f, 100f)));
            StaggerBarDamageMin = cfg.Bind("Combat", "StaggerBarDamageMin", 4f,
                new ConfigDescription(
                    "#288: floor on a single hit's stagger-bar drain, so chip damage still makes progress.",
                    new AcceptableValueRange<float>(0f, 100f)));
            StaggerBarDamageMax = cfg.Bind("Combat", "StaggerBarDamageMax", 25f,
                new ConfigDescription(
                    "#288: ceiling on a single hit's stagger-bar drain. This is what keeps one very heavy " +
                    "source (the ship turret fires at force 10) from emptying the bar in a couple of shots.",
                    new AcceptableValueRange<float>(1f, 1000f)));
            StaggerBarStunThresholdPercent = cfg.Bind("Combat", "StaggerBarStunThresholdPercent", 50f,
                new ConfigDescription(
                    "#288: at or below this percentage of StaggerBarMax, a hit ALSO plays a small stagger " +
                    "(tier 2) on top of the procedural flinch. Above it, hits only flinch.",
                    new AcceptableValueRange<float>(0f, 100f)));
            StaggerBarRegenDelaySeconds = cfg.Bind("Combat", "StaggerBarRegenDelaySeconds", 4f,
                new ConfigDescription(
                    "#288: seconds without stagger-bar damage before the bar starts refilling.",
                    new AcceptableValueRange<float>(0f, 60f)));
            StaggerBarRegenPerSecond = cfg.Bind("Combat", "StaggerBarRegenPerSecond", 5f,
                new ConfigDescription(
                    "#288: stagger-bar points refilled per second once the regen delay has elapsed.",
                    new AcceptableValueRange<float>(0f, 100f)));
            StaggerBarStunDeviceCost = cfg.Bind("Combat", "StaggerBarStunDeviceCost", 30f,
                new ConfigDescription(
                    "#288: stagger-bar drain from a stun device (stun grenade, zap gun). Stun devices always " +
                    "play the small stagger and can NEVER knock him down — if this would empty the bar it is " +
                    "clamped to 1 point instead, so the next real hit still earns the knockdown.",
                    new AcceptableValueRange<float>(0f, 1000f)));
            StaggerCooldownSeconds = cfg.Bind("Combat", "StaggerCooldownSeconds", 1.6f,
                new ConfigDescription(
                    "#288: minimum gap between small (tier 2) staggers. Promoted from a 0.9s constant and " +
                    "raised, because tier 1 now covers the per-hit reaction and a stagger every 0.9s under " +
                    "sustained fire read as a stun-lock.",
                    new AcceptableValueRange<float>(0f, 10f)));
            ProceduralFlinchEnabled = cfg.Bind("Combat", "ProceduralFlinchEnabled", true,
                "#288 tier 1: additive procedural flinch (spine/head bone offset) on EVERY registered hit. " +
                "It never interrupts an animation, an attack, or the AI — it is layered on top of whatever " +
                "is playing. OFF leaves only the tier 2/3 staggers, i.e. most hits produce no reaction.");
            ProceduralFlinchIntensityScale = cfg.Bind("Combat", "ProceduralFlinchIntensityScale", 1f,
                new ConfigDescription(
                    "#288 tier 1: global multiplier on the procedural flinch's bone offset. 0 mutes it " +
                    "without disabling the system.",
                    new AcceptableValueRange<float>(0f, 3f)));
            StaggerKnockdownImpactSlowdown = cfg.Bind("Combat", "StaggerKnockdownImpactSlowdown", 0.65f,
                new ConfigDescription(
                    "Animator speed factor applied during the tail of the knockdown stagger so the ground " +
                    "impact reads with weight. 1 = no slowdown.",
                    new AcceptableValueRange<float>(0.2f, 1f)));
            StaggerKnockdownSlowdownStartFraction = cfg.Bind("Combat", "StaggerKnockdownSlowdownStartFraction", 0.5f,
                new ConfigDescription(
                    "Normalized time in the knockdown stagger clip where the impact slowdown begins.",
                    new AcceptableValueRange<float>(0f, 0.95f)));
            KnockdownDownPoseFraction = cfg.Bind("Combat", "KnockdownDownPoseFraction", 0.60f,
                new ConfigDescription(
                    "C3.3 real knockdown: normalized time in the knockdown stagger clip where Bundy is " +
                    "considered flat on the ground and the animator freezes for the down-hold.",
                    new AcceptableValueRange<float>(0.05f, 0.95f)));
            KnockdownGetUpSlowdown = cfg.Bind("Combat", "KnockdownGetUpSlowdown", 0.55f,
                new ConfigDescription(
                    "C3.3 real knockdown: animator speed factor for the slowed, labored get-up after the " +
                    "down-hold. 1 = authored speed.",
                    new AcceptableValueRange<float>(0.1f, 1f)));
            KnockdownHoldFallbackSeconds = cfg.Bind("Combat", "KnockdownHoldFallbackSeconds", 2.6f,
                new ConfigDescription(
                    "C3.3 real knockdown: seconds Bundy stays frozen on the floor when no knockdown scream " +
                    "clip is available. When the scream loads, the hold length IS the clip length and this " +
                    "value is ignored.",
                    new AcceptableValueRange<float>(0.5f, 6f)));
            KnockdownMaxHoldSeconds = cfg.Bind("Combat", "KnockdownMaxHoldSeconds", 6f,
                new ConfigDescription(
                    "C3.3 real knockdown: sanity clamp on the clip-driven down-hold length.",
                    new AcceptableValueRange<float>(1f, 15f)));
            KnockdownImmunitySeconds = cfg.Bind("Combat", "KnockdownImmunitySeconds", 30f,
                new ConfigDescription(
                    "After recovering from a knockdown Bundy cannot be knocked down again for this many " +
                    "seconds; knockdown-tier damage during the window plays a small stagger instead. " +
                    "0 disables the immunity.",
                    new AcceptableValueRange<float>(0f, 120f)));
            KnockdownHoldAnimatorSpeed = cfg.Bind("Combat", "KnockdownHoldAnimatorSpeed", 0.06f,
                new ConfigDescription(
                    "Animator speed during the down-hold (#188). Was a hard 0, which read as a freeze-frame; " +
                    "a small non-zero value keeps the ground pose crawling so he looks stunned rather than " +
                    "paused. Capped by KnockdownHoldMaxCreepFraction so a long hold cannot walk the clip into " +
                    "its own get-up. 0 restores the old freeze exactly.",
                    new AcceptableValueRange<float>(0f, 0.5f)));
            KnockdownHoldMaxCreepFraction = cfg.Bind("Combat", "KnockdownHoldMaxCreepFraction", 0.12f,
                new ConfigDescription(
                    "How far past KnockdownDownPoseFraction (in normalized clip time) the slow down-hold crawl " +
                    "is allowed to advance before it hard-freezes. Keeps him on the floor for the whole hold " +
                    "however long the scream runs.",
                    new AcceptableValueRange<float>(0.01f, 0.35f)));
            KnockdownRootPin = cfg.Bind("Combat", "KnockdownRootPin", true,
                "#188: pin Bundy's root and NavMeshAgent to the spot he fell for the whole knockdown, so a " +
                "player cannot push a downed body around and he stands up exactly where he went down. OFF " +
                "restores the old agent-stop-only hold, which let the root drift and leave the NavMesh — the " +
                "recovery warp from that is what teleported him ~15m on get-up.");
            SpikeTrapHitForce = cfg.Bind("Combat", "SpikeTrapHitForce", 5,
                new ConfigDescription(
                    "#318: hit force a spike roof trap slam deals to Bundy. Vanilla instakills any enemy the " +
                    "spikes catch; Bundy has no death representation, so the slam is converted into a normal " +
                    "registered hit plus a forced knockdown. This is the force fed to that hit, so it also " +
                    "decides the stagger-bar drain. 0 makes the slam a pure knockdown with no bar cost.",
                    new AcceptableValueRange<int>(0, 20)));
            StaggerMovementLock = cfg.Bind("Combat", "StaggerMovementLock", true,
                "Holds Bundy in place (agent stopped, velocity zeroed, no turning) for the duration of " +
                "stagger animations instead of letting him keep drifting forward.");
            ChainsawAttackStartRange = cfg.Bind("Combat", "ChainsawAttackStartRange", 5.0f,
                "Stage 2: distance at which Chainsaw Bundy STARTS a basic attack and lunges toward the player. " +
                "The lunge closes the gap; physical contact still decides the hit.");
            ChainsawLungeSpeed = cfg.Bind("Combat", "ChainsawLungeSpeed", 11.0f,
                "Stage 2: forward speed (m/s) of Chainsaw Bundy's basic-attack lunge. Much faster than his run " +
                "so he covers a lot of ground during the swing. Tune up/down for difficulty.");
            ChainsawLungeFacingMaxSpeed = cfg.Bind("Combat", "ChainsawLungeFacingMaxSpeed", 0f,
                new ConfigDescription(
                    "R39 A2: max turn rate (deg/s) applied on the lunge-commit frame. 0 = legacy behaviour " +
                    "(same-frame snap to the committed attack direction, up to ~150 degrees). Try 540 to match " +
                    "the manual action turn speed so the entry snap reads as a fast turn instead of a teleport.",
                    new AcceptableValueRange<float>(0f, 2160f)));
            ChainsawLungeBladeStandoff = cfg.Bind("Combat", "ChainsawLungeBladeStandoff", 0f,
                new ConfigDescription(
                    "Job 2a: distance (m) from the player the basic-attack lunge aims to stop at, derived from " +
                    "BLADE reach rather than body clearance. 0 = use the built-in derivation " +
                    "(contact forward offset + half the contact radius = 1.5m), which leaves the player half a " +
                    "radius inside the 1.8m contact sphere. Raise if he still ends up inside the player; lower if " +
                    "he stops short of blade contact. Independent of AttackLungeStopDistance, which also drives " +
                    "the walk/run gait threshold and the lunge-path clearance cast.",
                    new AcceptableValueRange<float>(0f, 4f)));
            ChainsawLungeCommitFraction = cfg.Bind("Combat", "ChainsawLungeCommitFraction", 0.85f,
                new ConfigDescription(
                    "Job 2a: fraction of the swing's impact delay at which the lunge stops re-aiming at the live " +
                    "player and freezes, and the fraction its arrival is timed to. 1.0 = tracks until the contact " +
                    "frame (hardest to dodge); lower values open a wider dodge window but risk him arriving early " +
                    "and standing still mid-swing. The shipped 0.85 replaces a hard-coded 0.5 arrival that had him " +
                    "finishing his motion ~0.6s before the blade landed.",
                    new AcceptableValueRange<float>(0.25f, 1f)));
            ChainsawLungeWindupHoldSeconds = cfg.Bind("Combat", "ChainsawLungeWindupHoldSeconds", 0.30f,
                new ConfigDescription(
                    "Job 2b: seconds at the start of a basic attack where Bundy plants and winds up before " +
                    "the lunge is allowed to drive. The swing already carries a 1.17-1.55s lead before the " +
                    "blade lands; without a hold he surges on the first frame, so the lead is real but " +
                    "invisible and the swing reads as instant. The hold spends part of that lead as a " +
                    "visible wind-up, and the timed close absorbs it automatically because time-to-contact " +
                    "is measured from the action start. Aim tracking stays live through the hold, so this " +
                    "does not make the lunge easier to dodge by standing still - only by moving. " +
                    "0 = no hold (pre-2b behaviour). Keep it well under " +
                    "impactDelay * ChainsawLungeCommitFraction (~0.99s) or he will never close.",
                    new AcceptableValueRange<float>(0f, 0.8f)));
            ChainsawChainAttackBlendSeconds = cfg.Bind("Combat", "ChainsawChainAttackBlendSeconds", 0.30f,
                new ConfigDescription(
                    "#281: blend length (seconds) used when one chain-attack swing hands off to the next. " +
                    "The rep is crossfaded from the live pose instead of re-entering the swing state from " +
                    "frame 0, which is what made him snap back to the neutral guard pose every rep. Longer " +
                    "reads smoother but softens the direction change; shorter is snappier and closer to the " +
                    "old 0.1s AnyState transition.",
                    new AcceptableValueRange<float>(0.05f, 0.8f)));
            ChainsawChainAttackEntryOffsetFraction = cfg.Bind("Combat", "ChainsawChainAttackEntryOffsetFraction", 0.15f,
                new ConfigDescription(
                    "#281: how far into the next swing clip a chain rep is entered, as a fraction of that " +
                    "clip (0.15 of the 2.333s single swing = ~0.35s). Skipping the neutral wind-in is what " +
                    "makes the alternating swings read as one figure-8. The rep's damage window is shifted " +
                    "earlier by the same amount so it still tracks the visible blade arc. 0 = enter at the " +
                    "start of the clip.",
                    new AcceptableValueRange<float>(0f, 0.5f)));
            ChainsawChainAttackHandoffFraction = cfg.Bind("Combat", "ChainsawChainAttackHandoffFraction", 0.70f,
                new ConfigDescription(
                    "#281: playhead fraction of the current swing clip at which the next chain rep takes " +
                    "over (0.70 of 2.333s = ~1.63s, safely past the 1.17s contact). Lower makes the chain " +
                    "faster and more overlapped but can cut the follow-through before the swing has resolved " +
                    "hit-or-miss; higher lets each swing finish and slows the chain down. The range is bounded " +
                    "on both sides by things that break the chain outright: below ~0.60 the next rep supersedes " +
                    "the current one before its active window closes (chains that deal no damage), and at ~0.94 " +
                    "and up the opener's recover fallback fires before the first handoff, so the chain silently " +
                    "degrades to a single swing.",
                    new AcceptableValueRange<float>(0.6f, 0.9f)));
            CombatManeuverAttackGuard = cfg.Bind("Combat", "CombatManeuverAttackGuard", true,
                "R2 interim: stop combat maneuvers and the attack lunge from writing the agent in the same " +
                "beat, which is the 'walks backward or sideways very quickly right before attacking' " +
                "report. Two guards. (1) Lateral maneuvers (CircleLeft/CircleRight/Backstep) are " +
                "only selectable while an attack is genuinely unavailable - on cooldown, out of range, or " +
                "lunge path blocked. That is what ApplyCombatManeuver's own comment has always claimed " +
                "('While he CAN'T attack (cooldown) ... circle the player'), but the selection never " +
                "consulted the cooldown. (2) CombatManeuverAttackDwellSeconds after a lateral maneuver, " +
                "attacks are held, covering the case where the cooldown expires mid-circle. " +
                "This is explicitly a band-aid: the real fix is the movement-authority pass (plan step 8), " +
                "where one destination resolution replaces the competing writers. Set false to A/B it back " +
                "off without a rebuild.");
            CombatManeuverAttackDwellSeconds = cfg.Bind("Combat", "CombatManeuverAttackDwellSeconds", 0.45f,
                new ConfigDescription(
                    "R2 interim: seconds after a lateral combat maneuver (circle/backstep) stops driving " +
                    "before a basic attack may begin. Long enough for the directional blend tree to settle " +
                    "so the swing reads as an approach rather than a dart. Raise if attacks still look " +
                    "like they grow out of a sidestep; lower if he feels sluggish to commit. " +
                    "Ignored when CombatManeuverAttackGuard is false.",
                    new AcceptableValueRange<float>(0f, 2f)));
            CombatManeuverMinWindowSeconds = cfg.Bind("Combat", "CombatManeuverMinWindowSeconds", 0.55f,
                new ConfigDescription(
                    "Job B2: shortest attack-cooldown window in which the deterministic maneuver machine " +
                    "will start a maneuver at all. The window it measures is the remaining cooldown minus " +
                    "CombatManeuverAttackDwellSeconds, so a maneuver plus its settle always finishes before " +
                    "the swing becomes available. Anything shorter chases directly instead of starting a " +
                    "circle or backstep the clock would cut in half. Raise if maneuvers still overlap the " +
                    "swing; lower for a busier close range.",
                    new AcceptableValueRange<float>(0.1f, 2f)));
            CombatManeuverArcStepDegrees = cfg.Bind("Combat", "CombatManeuverArcStepDegrees", 65f,
                new ConfigDescription(
                    "Job B3: maximum angular lead (degrees around the player) of a circle maneuver's arc " +
                    "waypoint, re-issued every AI tick. Circles are motion now, not a parked point beside " +
                    "the player: the waypoint rides ahead of him on the orbit. The lead is also floored so " +
                    "the waypoint always sits beyond StopDistance - otherwise he 'arrives' every tick and " +
                    "the MotionState flips Walk->Idle->Walk. Lower for a tighter, slower orbit; raise for a " +
                    "wider sweep. Values large enough to jump the destination across the orbit will also " +
                    "start tripping the 2 m [BundyMoveAuth] change log.",
                    new AcceptableValueRange<float>(10f, 120f)));
            CombatManeuverArrivalHoldSeconds = cfg.Bind("Combat", "CombatManeuverArrivalHoldSeconds", 0.35f,
                new ConfigDescription(
                    "Job B3: how long a reached maneuver destination keeps its locomotion intent alive " +
                    "instead of demoting MotionState to Idle. Mid-combat arrival at a maneuver point is not " +
                    "a pursuit stop, and treating it as one produced the Walk->Idle->Walk flicker that read " +
                    "as darting. The observed-velocity gate " +
                    "(ChainsawVelocityGatedIdleDemotion) still demotes him once he has genuinely been " +
                    "standing still, so this only covers the seam. 0 restores the immediate demotion.",
                    new AcceptableValueRange<float>(0f, 1.5f)));
            ChainsawAttackVisualExitBlendSeconds = cfg.Bind("Debug", "ChainsawAttackVisualExitBlendSeconds", 0.04f,
                new ConfigDescription(
                    "R39 A1: CrossFade duration (s) of the DLL-side early attack exit (rig-lab mode only). The " +
                    "shipped 0.04 is 2-3 frames; raise toward 0.25-0.35 to test whether the end-of-attack pivot " +
                    "snap is the exit blend discarding in-clip body rotation (H1).",
                    new AcceptableValueRange<float>(0.01f, 1f)));
            ChainsawAttackVisualExitSwingThreshold = cfg.Bind("Debug", "ChainsawAttackVisualExitSwingThreshold", 0.82f,
                new ConfigDescription(
                    "R39 A1: normalized time where Left/RightSwing take the DLL-side early exit (rig-lab mode only). " +
                    "Must stay below the controller's authored 0.85 exit to have any effect.",
                    new AcceptableValueRange<float>(0.5f, 0.99f)));
            ChainsawAttackVisualExitHeavyThreshold = cfg.Bind("Debug", "ChainsawAttackVisualExitHeavyThreshold", 0.83f,
                new ConfigDescription(
                    "R39 A1: normalized time where FullSpinSwing/DoubleSwing take the DLL-side early exit " +
                    "(rig-lab mode only). Must stay below the authored 0.85 exit to have any effect.",
                    new AcceptableValueRange<float>(0.5f, 0.99f)));
            FinisherAttackRange = cfg.Bind("Combat", "FinisherAttackRange", 2.75f,
                "Finisher reach. Intentionally slightly longer than basic attacks.");
            AttackCooldown = cfg.Bind("Combat", "AttackCooldown", 2.0f,
                "Seconds after an attack or finisher before another attack can start.");
            NonTargetInterruptRange = cfg.Bind("Gameplay", "NonTargetInterruptRange", 8.0f,
                "Distance at which direct line of sight can temporarily divert Bundy to a non-target player. The assigned primary target never changes.");
            MultiAttackNearbyRange = cfg.Bind("Combat", "MultiAttackNearbyRange", 3.25f,
                "Chainsaw Bundy uses multi-target swings when more than one living player is within this range.");
            ExperimentalChainsawRealPlayerFinishers = cfg.Bind("Experimental", "ExperimentalChainsawRealPlayerFinishers", true,
                "Attempts to show the victim's real player appearance during Chainsaw Bundy finishers by hiding the authored placeholder mesh and reusing the existing player proxy/retarget path. Falls back to the authored placeholder if setup fails.");
            ExperimentalChainsawIdentityOverlays = cfg.Bind("Experimental", "ExperimentalChainsawIdentityOverlays", true,
                "Keeps the authored Chainsaw victim body as the pose driver, but applies player-identifying appearance elements where safe. Current proof applies the player's suit material and clones the active head-mask visual when present.");
            ChainsawFinisherPresentationMode = cfg.Bind("Experimental", "ChainsawFinisherPresentationMode", 0,
                "Chainsaw finisher victim presentation mode. 0 = cloned-player real body, 1 = authored placeholder body, 2 = authored body with identity overlays.");
            ChainsawFinisherVictimUsesInteractionsApi = cfg.Bind("Experimental", "ChainsawFinisherVictimUsesInteractionsApi", true,
                "When enabled, Chainsaw Bundy victim finishers animate the real victim body through Y4NGZInteractions' LCInteractionAnimationAPI. If the Interactions API or the victim animation pack is unavailable, Bundy automatically falls back to the legacy proxy path selected by ChainsawFinisherPresentationMode.");
            ChainsawFinisherChancePercent = cfg.Bind("Combat", "ChainsawFinisherChancePercent", 75,
                "Live setting. Percent chance (0-100) that a qualifying kill opportunity becomes a " +
                "chainsaw finisher instead of a plain basic-attack kill.");
            ChainsawFinisherUsesBloodFX = cfg.Bind("Combat", "ChainsawFinisherUsesBloodFX", true,
                "Routes the chainsaw finisher's during-cut gore through the mod's Blood FX system " +
                "(HDRP decals and authored particle prefabs) as a sustained chute pouring out of the " +
                "wound. Turn off to use the legacy runtime-built particle spray instead. Ignored when " +
                "Blood FX itself is disabled or its asset bundle is missing; the legacy spray runs then too.");
            PressUpThrowVictimOffsetX = cfg.Bind("PairedAnimations", "PressUpThrowVictimOffsetX", 0f,
                "Local right/left offset for the PressUpThrow victim lock, relative to Bundy's root.");
            PressUpThrowVictimOffsetY = cfg.Bind("PairedAnimations", "PressUpThrowVictimOffsetY", 0f,
                "Local up/down offset for the PressUpThrow victim lock, relative to Bundy's root.");
            PressUpThrowVictimOffsetZ = cfg.Bind("PairedAnimations", "PressUpThrowVictimOffsetZ", 0f,
                "Local forward/back offset for the PressUpThrow victim lock, relative to Bundy's root.");
            PressUpThrowVictimEulerY = cfg.Bind("PairedAnimations", "PressUpThrowVictimEulerY", 0f,
                "Extra local yaw for the PressUpThrow victim lock.");
            ChainsawFinisherVictimOffsetX = cfg.Bind("PairedAnimations", "ChainsawFinisherVictimOffsetX", 0f,
                "Local right/left offset for the Chainsaw finisher victim proxy, relative to Bundy's root.");
            ChainsawFinisherVictimOffsetY = cfg.Bind("PairedAnimations", "ChainsawFinisherVictimOffsetY", 0f,
                "Local up/down offset for the Chainsaw finisher victim proxy, relative to Bundy's root.");
            ChainsawFinisherVictimOffsetZ = cfg.Bind("PairedAnimations", "ChainsawFinisherVictimOffsetZ", 1.15f,
                "Local forward/back offset for the Chainsaw finisher victim proxy, relative to Bundy's root.");
            ChainsawFinisherVictimYawOffset = cfg.Bind("PairedAnimations", "ChainsawFinisherVictimYawOffset", 180f,
                "Extra local yaw for the Chainsaw finisher victim proxy. 180 makes the victim face Bundy.");
            ChainsawFinisherVictimProxyScale = cfg.Bind("PairedAnimations", "ChainsawFinisherVictimProxyScale", 1.75f,
                "Uniform visual scale for the authored Chainsaw victim proxy.");
            ChainsawFinisherPairAlignment = cfg.Bind("PairedAnimations", "ChainsawFinisherPairAlignment", true,
                "#321: hold the two bodies at ChainsawFinisherPairSeparation for the WHOLE finisher instead of " +
                "only at the entry frame. Both roots are pinned once at begin, but the clips translate each " +
                "actor's pelvis inside its own root - so a Bundy clip that steps into the victim walks his mesh " +
                "straight through them with nothing to stop it. This closes the loop on the measured pelvis-to-" +
                "pelvis distance each frame and moves the VICTIM pin (Bundy owns the navmesh/ground, so he stays " +
                "hard-locked). The distance it holds is the one the ENTRY pose established - entry was already " +
                "correct in the field logs - floored at ChainsawFinisherPairSeparation. OFF restores the " +
                "fixed-pin behaviour.");
            ChainsawFinisherPairSeparation = cfg.Bind("PairedAnimations", "ChainsawFinisherPairSeparation", 1.25f,
                new ConfigDescription(
                    "MINIMUM planar pelvis-to-pelvis distance in meters held for the length of a chainsaw " +
                    "finisher. Normally inert: the hold target is measured from the entry pose itself, and this " +
                    "only raises it when that pose is already tighter than a body's width. Raise it if the pair " +
                    "still reads as too close; lower it toward the ChainsawFinisherVictimOffsetZ entry offset " +
                    "(1.15) if they read as too far apart. Only used when ChainsawFinisherPairAlignment is on.",
                    new AcceptableValueRange<float>(0.6f, 2.5f)));
            PressUpThrowCarryAnchorOffsetX = cfg.Bind("PairedAnimations", "PressUpThrowCarryAnchorOffsetX", 0f,
                "Local right/left offset from Bundy's hand midpoint to the carried victim body contact point.");
            PressUpThrowCarryAnchorOffsetY = cfg.Bind("PairedAnimations", "PressUpThrowCarryAnchorOffsetY", 0.46f,
                "Local up/down clearance from Bundy's hand midpoint to the carried victim body contact point.");
            PressUpThrowCarryAnchorOffsetZ = cfg.Bind("PairedAnimations", "PressUpThrowCarryAnchorOffsetZ", 0.56f,
                "Local forward/back offset from Bundy's hand midpoint to keep the carried victim out of Bundy's head and chest.");
            ChainsawSawStallCycle = cfg.Bind("Audio", "ChainsawSawStallCycle", true,
                "Wall hit on a missed basic attack stalls the saw: loop switches RUNNING->IDLE at the contact moment, attacks are blocked, then Bundy pull-starts the saw to resume. Replaces the old brief animator micro-stagger. Disable for A/B against the legacy behavior.");
            SawStallRecoveryGraceSeconds = cfg.Bind("Audio", "SawStallRecoveryGraceSeconds", 1.5f,
                new ConfigDescription(
                    "C1.1: extra seconds after the stall dwell that the pull-start watchdog waits before " +
                    "recovering a stalled saw outside the hunt loop. The grace gives the hunt loop first " +
                    "crack so in-combat pull-starts keep their timing; a stall can never outlive " +
                    "dwell + grace without a pull-start attempt or a logged hold.",
                    new AcceptableValueRange<float>(0f, 10f)));
            SearchChatterActiveIntervalSeconds = cfg.Bind("Audio", "SearchChatterActiveIntervalSeconds", 13.5f,
                new ConfigDescription(
                    "C3.6: base seconds between search/rant barks while Bundy is actively working a lead " +
                    "(SEARCH/TRACK with target knowledge fresher than ~45s). +/-30% jitter is applied per " +
                    "bark. Replaces the old hardcoded 20s interval.",
                    new AcceptableValueRange<float>(5f, 60f)));
            SearchChatterIdleIntervalSeconds = cfg.Bind("Audio", "SearchChatterIdleIntervalSeconds", 27.5f,
                new ConfigDescription(
                    "C3.6: base seconds between search/rant barks on cold patrol (PING, or stale target " +
                    "knowledge). +/-30% jitter is applied per bark.",
                    new AcceptableValueRange<float>(8f, 120f)));
            ChainsawSwingAudioModulation = cfg.Bind("Audio", "ChainsawSwingAudioModulation", true,
                "Client-side pitch/volume modulation of the chainsaw loop driven by the saw prop's world speed, so swings/turns/locomotion audibly rev the loop (pitch up to +12%, volume up to +15%).");
            ChainsawLoopBaseVolume = cfg.Bind("Audio", "ChainsawLoopBaseVolume", 0.65f,
                new ConfigDescription(
                    "Base playback volume for the chainsaw engine loop (0-1). C2.1 (2026-07-30): the old base of 1.0 " +
                    "left zero headroom, so the speed boost and attack swell were clamped away and had NEVER been " +
                    "audible - the loop played at a flat constant volume. 0.65 puts the resting loop lower and lets " +
                    "swings/contact swell up to ~1.0. Deliberately a NEW config key (not the old hardcoded constant) " +
                    "so persisted cfg files cannot pin the broken 1.0.",
                    new AcceptableValueRange<float>(0.3f, 1f)));
            ChainsawNearFieldLayer = cfg.Bind("Audio", "ChainsawNearFieldLayer", true,
                "C2.3 near-field presence layer: a second short-range emitter for the engine loop, parented at the " +
                "blade tip, with a steep falloff so being at arm's length from the saw is dramatically louder than " +
                "being one room away. Restores the close-range contrast the Job 4 range extension flattened " +
                "(0.5m vs 3m fell from +3.6dB to +1.6dB on the single stretched curve). Disable for A/B.");
            ChainsawNearFieldMaxDistance = cfg.Bind("Audio", "ChainsawNearFieldMaxDistance", 7f,
                new ConfigDescription(
                    "Audible range in meters of the near-field chainsaw layer. Small on purpose: this layer is the " +
                    "in-your-face terror band; the long-range carry source handles everything past it.",
                    new AcceptableValueRange<float>(4f, 12f)));
            ChainsawNearFieldVolume = cfg.Bind("Audio", "ChainsawNearFieldVolume", 0.6f,
                new ConfigDescription(
                    "Volume of the near-field chainsaw layer relative to the loop base volume (0-1). Layered ON TOP " +
                    "of the carry source inside its range, so point-blank total loudness is roughly base + this.",
                    new AcceptableValueRange<float>(0f, 1f)));
            ChainsawContactBladeEmitter = cfg.Bind("Audio", "ChainsawContactBladeEmitter", true,
                "#187: play the contact one-shots (player hit, basic-attack and finisher damage) from a " +
                "dedicated emitter at the blade instead of the long-carry saw source. The carry source's " +
                "Job 4 curve is deliberately flat close in - 0.91 at 1m against 0.40 at 10m, only ~7 dB - " +
                "so a saw in your face sounded the same as a saw one room away. The blade emitter's steep " +
                "curve makes that gap ~15 dB. OFF restores the single-source behaviour.");
            ChainsawContactMaxDistance = cfg.Bind("Audio", "ChainsawContactMaxDistance", 30f,
                new ConfigDescription(
                    "Audible range in meters of the blade contact emitter. Shorter than the saw's carry range " +
                    "on purpose: a blade landing on a player is a local event, and the long-range 'he is " +
                    "coming' presence is the engine loop's job, not the hit transient's.",
                    new AcceptableValueRange<float>(12f, 60f)));
            ChainsawContactOverridesSpeechDuck = cfg.Bind("Audio", "ChainsawContactOverridesSpeechDuck", true,
                "#187: let the attack/contact swell release the speech duck on the engine loop. The attack " +
                "vocal starts 0.45s into the windup and the blade lands at 1.17-1.55s, so the duck (35%) was " +
                "always live at the exact contact frame and multiplied away the C2.2 swell that exists to " +
                "make contact the loudest moment. OFF restores the unconditional duck.");
            ChainsawBladeProximityModulation = cfg.Bind("Audio", "ChainsawBladeProximityModulation", true,
                "Drive the engine loop's swing swell from how close the BLADE actually is to you, instead of " +
                "from a flat time window opened at windup. The #187 swell was a step function: the saw jumped " +
                "the instant the animation started - when the blade is still behind him - and then held that " +
                "level through the whole arc, so the swing read as loud rather than as approaching. With this " +
                "on, the swell rides blade-to-listener distance, so the peak lands at the frame the blade " +
                "passes your face. OFF restores the flat window.");
            ChainsawBladeProximityNearGain = cfg.Bind("Audio", "ChainsawBladeProximityNearGain", 0.45f,
                new ConfigDescription(
                    "Extra gain applied to the near-field saw layer at point-blank blade distance, on top of its " +
                    "own falloff curve. This is what makes the last metre of a swing audibly different from the " +
                    "metre before it. 0 disables the boost while leaving the swell shaping alone.",
                    new AcceptableValueRange<float>(0f, 1.5f)));
            ChainsawLayeredEngineLoop = cfg.Bind("Audio", "ChainsawLayeredEngineLoop", true,
                "#294: build the running saw from three layered loops (engine chug / chain rattle / high-RPM " +
                "scream) crossfaded by a throttle value, instead of pitch-warping the single running-loop clip. " +
                "Pitch-shifting one clip changes speed, not character - a real saw gets ANGRIER as it revs, " +
                "which only a mix change can express. Requires all three saw_layer_* clips; a partial set (or " +
                "OFF) falls back to the single-clip loop exactly as before.");
            ChainsawSwingWhoosh = cfg.Bind("Audio", "ChainsawSwingWhoosh", true,
                "#296: fire an engine-free air/chain swipe per swing from the blade emitter, timed so the " +
                "clip's measured peak lands near the blade's furthest extension. Detected client-locally " +
                "from blade emitter speed inside the swing window, so each listener's whoosh matches the " +
                "arc they can see. Supplementary by design - it sits under the loop and contact layers.");
            ChainsawSwingWhooshVolume = cfg.Bind("Audio", "ChainsawSwingWhooshVolume", 0.7f,
                new ConfigDescription(
                    "Base volume of the swing whoosh, before the blade-proximity scale (a swing at your face " +
                    "cracks, a distant one is a breath of air). This is a garnish on the swing, not the meal.",
                    new AcceptableValueRange<float>(0f, 1f)));
            ChainsawFinisherCuttingAudio = cfg.Bind("Audio", "ChainsawFinisherCuttingAudio", true,
                "#297: while a finisher's blade is in the victim, the engine BOGS - pitch drops, the layer " +
                "mix loses its top end (a laboring motor), and an engine-free grinding-resistance texture " +
                "plays from the blade - deepening on each cut and screaming free between them. OFF leaves " +
                "the finisher with only its impact one-shots, as before.\n" +
                "#323 extends the same flag rather than adding a sibling, because it is the same event: the " +
                "phased gore soundtrack (blade-in impact -> a sustained bed sized to the variant's own cut " +
                "window -> a pull-out timed by the take's measured peak) and the low-pass MUFFLE on the " +
                "engine loop while the blade is buried. Turning one of these on without the other gives you " +
                "half a cut either way. OFF restores the single kill-frame impact one-shot.");
            ChainsawFinisherGoreVolume = cfg.Bind("Audio", "ChainsawFinisherGoreVolume", 1.8f,
                new ConfigDescription(
                    "#323: playback gain for the three gore phases (blade-in impact, duration bed, pull-out), " +
                    "on top of the base chainsaw volume. Above 1 by default because the source takes are " +
                    "gain-matched to -27 LUFS (bed -28) - roughly 8-10 dB under a normal game one-shot - and the " +
                    "first field report was that they were barely audible. The phases play from their own emitter " +
                    "at the VICTIM's chest, so this scales the wound, not the engine.",
                    new AcceptableValueRange<float>(0.25f, 4f)));
            ChainsawTauntLoopOscillation = cfg.Bind("Audio", "ChainsawTauntLoopOscillation", true,
                "Blip the chainsaw throttle during the taunt. The loop's pitch/volume modulation is driven by the " +
                "saw prop's world SPEED, and the taunt is performed standing still - so the one animation meant to " +
                "read as showing off was also the one where the saw flatlined. This adds a slow idle oscillation " +
                "plus a rev spike on each stomp, both derived locally from the animator so every client hears the " +
                "revs land on the stomps they can see.");
            BundyTauntStompFootsteps = cfg.Bind("Audio", "BundyTauntStompFootsteps", true,
                "Play footsteps on the taunt's stomps. The synthetic footstep driver only covers WalkForward and " +
                "RunForward (the authored event times were captured from those two clips), so the taunt stomped " +
                "silently. These are detected from the actual foot bones landing rather than from hardcoded clip " +
                "fractions, so they stay in sync with the animation itself.");
            BundyTauntStompVolumeScale = cfg.Bind("Audio", "BundyTauntStompVolumeScale", 1.35f,
                new ConfigDescription(
                    "Volume multiplier for taunt stomps relative to an ordinary footstep. Stomps also skip the 0.82 " +
                    "non-running attenuation and are pitched down, so the audible result is heavier than the " +
                    "multiplier alone suggests. AudioSource volume is hard-clamped to 1, so past ~1.4 this stops " +
                    "buying level and only the pitch drop remains.",
                    new AcceptableValueRange<float>(1f, 2f)));
            ChainsawAttackRevOneShot = cfg.Bind("Audio", "ChainsawAttackRevOneShot", true,
                "Fire the chainsaw rev one-shot at the start of every basic attack, over the running loop. " +
                "ON by default since 2026-07-30: the cue asset is now a short (~0.5-0.9s) MONO trim, so the old " +
                "objection (10s stereo pull-start clip overlapping itself on the 2s attack cooldown and breaking " +
                "3D spatialization) no longer applies. The ChainsawSwingAudioModulation swell still covers the " +
                "swing body; this adds the transient bark at the top of it.");
            BundyVoiceVolume = cfg.Bind("Audio", "BundyVoiceVolume", 0.75f,
                "Playback volume for all Bundy voicelines (0-1). Vocals are mastered hot (-16 dB mean); 1.0 read as too loud / speaker-like in-game.");
            BundyVoiceAnchorHeight = cfg.Bind("Audio", "BundyVoiceAnchorHeight", 1.7f,
                new ConfigDescription(
                    "Root-relative height in meters above Bundy's root for the voice emitter. The 1.7m default puts speech near player-head/sternum height; the old head-bone anchor was about 3.3m high, which Lethal Company's non-HRTF stereo spatialization cannot render convincingly.",
                    new AcceptableValueRange<float>(0.5f, 3.6f)));
            BundyFootstepVolume = cfg.Bind("Audio", "BundyFootstepVolume", 0.9f,
                "Playback volume for Bundy footsteps (0-1). Files were also boosted +4.5 dB on 2026-07-22 after reading too quiet in-game.");
            BundyVanillaFootsteps = cfg.Bind("Audio", "BundyVanillaFootsteps", true,
                "Use the game's own surface-matched player footstep sounds (wood/metal/dirt/etc., pitched low for Bundy's size) instead of the custom boots pool. Matches what every player already sounds like, so steps read as native. Since #209 this is the FALLBACK: surfaces Bundy has his own authored pool for (concrete, grass, metal) play that pool first, and this decides what the remaining surfaces do.");
            BundyHeavyGaitFootstepNoiseScale = cfg.Bind("Audio", "BundyHeavyGaitFootstepNoiseScale", 1.75f,
                new ConfigDescription(
                    "Issue #213. How much further a sprinting or taunting Bundy's footsteps propagate as AI/MECHANIC noise - what other enemies and the radar react to, via RoundManager.PlayAudibleNoise. This is NOT what you hear: raising it makes the rest of the map notice him and changes nothing audible. Set to 1 to leave enemy reactions exactly as they were and keep only the audible half (BundyHeavyGaitFootstepRangeScale).",
                    new AcceptableValueRange<float>(1f, 4f)));
            BundyHeavyGaitFootstepRangeScale = cfg.Bind("Audio", "BundyHeavyGaitFootstepRangeScale", 1.5f,
                new ConfigDescription(
                    "Issue #213, the audible half: multiplies the footstep emitter's maxDistance while he sprints or taunts, so those gaits are heard from further away. Range rather than volume because AudioSource.volume is hard-clamped to 1 and BundyFootstepVolume already sits at 0.9; the rolloff is a custom curve evaluated over d/maxDistance, so widening the range lifts the whole shape rather than just moving the silence line.",
                    new AcceptableValueRange<float>(1f, 3f)));
            BundyBloodLayer = cfg.Bind("Audio", "BundyBloodLayer", true,
                "Issue #210. Layer a blood take under each landed player hit, starting just after that impact clip's own measured peak so the pair reads as impact-then-bleeding rather than one thicker hit. OFF plays the impact alone.");
            BundyBloodLayerVolume = cfg.Bind("Audio", "BundyBloodLayerVolume", 0.45f,
                new ConfigDescription(
                    "Issue #210. The blood layer's volume as a fraction of the impact's. Lawson, 2026-08-01: 'Make sure the blood sounds aren't too loud.' Kept in code rather than baked into the files so the impact and the blood stay independently dialable.",
                    new AcceptableValueRange<float>(0f, 1f)));
            BundyBloodLayerGapSeconds = cfg.Bind("Audio", "BundyBloodLayerGapSeconds", 0.06f,
                new ConfigDescription(
                    "Issue #210. How long after the impact's peak the blood becomes audible. The peak itself is measured per clip at load (it ranges from 0.038 s to 0.301 s across the pool) and each blood take's own onset is subtracted, so this is purely the gap that makes it read as a consequence. 0 layers it exactly on the peak.",
                    new AcceptableValueRange<float>(0f, 0.5f)));
            BundyMatchVanillaVoiceSpatial = cfg.Bind("Audio", "BundyMatchVanillaVoiceSpatial", false,
                "Clone a live vanilla enemy voice's spatial settings onto Bundy's voice source. OFF by default since 2026-07-22 round 5: vanilla monster voice curves are tuned for roars that CARRY (flat early falloff) - cloning one onto spoken dialogue made lines sound point-blank from 5-10m away. Bundy's own steep spoken-voice curve is the default.");
            BundyDistanceAirAbsorption = cfg.Bind("Audio", "BundyDistanceAirAbsorption", true,
                "Physically-modeled distance cue: high frequencies roll off faster than lows as you get further from Bundy (drives LC's own OccludeAudio low-pass per frame, occlusion included). This spectral change - not volume - is what makes a sound read as '10m away' instead of 'quiet and next to your ear'.");
            BundyAudioRangeExtension = cfg.Bind("Audio", "BundyAudioRangeExtension", true,
                "Job 4 far-field presence: extends the saw loop and footsteps well past the old 20-30m ranges so 'he's coming' reads from across the facility instead of one corridor. The air-absorption low-pass keeps the far tail muffled rather than loud, so this does not reintroduce the floating-audio problem. OFF restores the pre-Job-4 ranges and curves exactly.");
            ChainsawLoopMaxDistance = cfg.Bind("Audio", "ChainsawLoopMaxDistance", 60f,
                new ConfigDescription(
                    "Base audible range in meters for the chainsaw engine loop and saw SFX (pre-Job-4 value was 30). The rolloff curve holds ~8-10% volume across the 25-45m band so the far field is presence, not silence.",
                    new AcceptableValueRange<float>(30f, 120f)));
            ChainsawLoopEscalatedMaxDistance = cfg.Bind("Audio", "ChainsawLoopEscalatedMaxDistance", 85f,
                new ConfigDescription(
                    "Audible range in meters for the saw at full Stranger escalation. Scales from ChainsawLoopMaxDistance with escalation progress - the escalation clock's first audio expression. Clamped to at least the base range.",
                    new AcceptableValueRange<float>(30f, 150f)));
            BundyVoiceMaxDistance = cfg.Bind("Audio", "BundyVoiceMaxDistance", 40f,
                new ConfigDescription(
                    "Audible range in meters for Bundy's voice when BundyAudioRangeExtension is on (pre-C3.5 value " +
                    "was 20, the outlier against a 60-85m saw). Uses a held-tail curve like the saw's: near-field " +
                    "speech loudness is unchanged, but a low tail carries across the mid band so he is hearable " +
                    "talking through walls instead of going silent one room away. With the range extension OFF the " +
                    "voice reverts to the exact pre-C3.5 20m curve and occlusion.",
                    new AcceptableValueRange<float>(20f, 60f)));
            BundyVoiceOutdoorRangeScale = cfg.Bind("Audio", "BundyVoiceOutdoorRangeScale", 1.4f,
                new ConfigDescription(
                    "#186: multiplier applied to the voice's audible range while the local player is " +
                    "OUTSIDE the facility. Lethal Company's OccludeAudio only enables its reverb send " +
                    "while the listener is inside, so outdoors Bundy's voice is completely dry against a " +
                    "loud wind bed - the reason he was inaudible on the surface unless you stood on him. " +
                    "The rolloff curve is normalized over maxDistance, so widening the range lifts the " +
                    "whole mid band without touching the near field. Compensating here rather than with " +
                    "volume is forced by Unity: AudioSource.volume is hard-clamped to 1. 1.0 disables.",
                    new AcceptableValueRange<float>(1f, 2.5f)));
            BundyVoiceOccludedCutoff = cfg.Bind("Audio", "BundyVoiceOccludedCutoff", 2600f,
                new ConfigDescription(
                    "#186: low-pass ceiling in Hz for Bundy's voice when a wall is between him and the " +
                    "listener (was the shared 4000). Vanilla's reverb send is not distance-attenuated, so " +
                    "an occluded line could read LOUDER than a closer unobstructed one; muffling occluded " +
                    "speech harder is what keeps 'through a wall' always sounding further than 'in the " +
                    "open'. Raise toward 4000 to undo.",
                    new AcceptableValueRange<float>(1200f, 4000f)));
            BundyVoiceOutdoorVolumeScale = cfg.Bind("Audio", "BundyVoiceOutdoorVolumeScale", 1.3f,
                new ConfigDescription(
                    "Emission-level multiplier for voicelines started while the local player is OUTSIDE. #186 " +
                    "compensated for the missing outdoor reverb send with range alone because AudioSource.volume " +
                    "is clamped to 1 - but BundyVoiceVolume sits at 0.75, so there was 2.5 dB of unused headroom " +
                    "the range fix never took. This takes it. Applied at play time, so it is the level he speaks " +
                    "at, not a level that changes under a line already in the air. 1.0 disables.",
                    new AcceptableValueRange<float>(1f, 2f)));
            BundyVoiceDistanceReverb = cfg.Bind("Audio", "BundyVoiceDistanceReverb", true,
                "Vary the voice's reverb send with distance and environment. Lethal Company gives every source a " +
                "FIXED reverb level and switches it off entirely outdoors, so a voice 2m away and a voice 25m " +
                "down a corridor arrive with identical room character - which is most of why distant lines read " +
                "as a soundboard rather than as a man further away. Wet/dry ratio is the strongest distance cue " +
                "there is: near is nearly dry, far is mostly room. Outdoors the filter is re-enabled with a short " +
                "bright slap (ground bounce) rather than a hall. OFF restores vanilla's behaviour exactly.");
            BundyVoiceDistanceSpread = cfg.Bind("Audio", "BundyVoiceDistanceSpread", true,
                "Widen the voice's stereo spread with distance. A mono point source at 25m panned as tightly as " +
                "one at 2m is the other half of the soundboard tell - real distant speech arrives smeared by the " +
                "room (or by the ground, outdoors). Kept narrower outdoors than indoors, and never wide enough to " +
                "lose the bearing you need to run away from him. OFF pins the spread at the fixed 25.");
            BundyFootstepMaxDistance = cfg.Bind("Audio", "BundyFootstepMaxDistance", 35f,
                new ConfigDescription(
                    "Audible range in meters for Bundy's footsteps (pre-Job-4 value was 20). At 20m an unobserved far-sprint was silent to essentially everyone; 35m is what makes the far-sprint feature perceptible at all.",
                    new AcceptableValueRange<float>(20f, 60f)));
            BundyVanillaVoiceClipTest = cfg.Bind("Debug", "BundyVanillaVoiceClipTest", false,
                "A/B isolator: plays a vanilla enemy voice clip through Bundy's exact voice pipeline instead of his own lines. If it sounds native, the recordings are the problem; if it still floats, it's the code/settings.");
        }
    }
}
