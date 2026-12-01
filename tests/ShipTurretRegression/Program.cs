using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1560 S7/S7e: the turret's host rules, mount lifecycle and repository/packaging contracts; #1760 W14-D: the two
    // wall guns, their wire and the client mirror. Each row prints "PASS [id] name" or "FAIL [id] name: message"; the
    // exit code is nonzero when any row fails.
    internal static class Program
    {
        private static int Main()
        {
            var rows = new List<(string Id, string Name, Action Body)>
            {
                ("1560-S7-R1", "ClaimAcceptedForAliveInReachSender", AuthorityChecks.ClaimAccepted),
                ("1560-S7-R2", "SecondClaimantRefusedOccupied", AuthorityChecks.SecondClaimantOccupied),
                ("1560-S7-R3", "DeadClaimantRefusedOperatorDead", AuthorityChecks.DeadClaimantRefused),
                ("1560-S7-R4", "ClaimReachBoundary", AuthorityChecks.ClaimReachBoundary),
                ("1560-S7-R5", "NoConsoleRefusesClaimAndShot", AuthorityChecks.NoConsoleRefused),
                ("1560-S7-R6", "LevelZeroRefusesClaimAndShot", AuthorityChecks.LevelZeroRefused),
                ("1560-S7-R7", "NonOperatorShotRefusedAndInert", AuthorityChecks.NonOperatorShotRefused),
                ("1560-S7-R8", "OperatorBeyondReachRefusedOutOfReach", AuthorityChecks.OperatorBeyondReachRefused),
                ("1560-S7-R9", "DeadOperatorShotRefusedOperatorDead", AuthorityChecks.DeadOperatorShotRefused),
                ("1560-S7-R10", "ShotInOrbitRefusedInOrbit", AuthorityChecks.ShotInOrbitRefused),
                ("1560-S7-R11", "PowerOutageRefusesWithoutConsumingCooldown", AuthorityChecks.PowerOutageRefusal),
                ("1560-S7-R12", "EmergencyProtocolRefusesShot", AuthorityChecks.EmergencyProtocolRefused),
                ("1560-S7-R13", "CooldownRefusalAndBoundary", AuthorityChecks.CooldownRefusalAndBoundary),
                ("1560-S7-R14", "AcceptedShotStartsCooldown", AuthorityChecks.AcceptedShotStartsCooldown),
                ("1560-S7-R15", "RayComesFromMuzzleAtAuthoritativeAim", AuthorityChecks.RayFromAuthoritativeAim),
                ("1560-S7-R16", "AimIsOperatorOnlyClampedAndFinite", AuthorityChecks.AimRules),
                ("1560-S7-R17", "ReleaseIsOperatorOnlyForceReleaseIsHosts", AuthorityChecks.ReleaseRules),
                ("1560-S7-R18", "MuzzleUnavailableRefusesNotSpawned", AuthorityChecks.MuzzleUnavailable),
                ("1560-S7-R19", "MountLifecycleIsIdempotentPerRootAndLayout", MountChecks.Lifecycle),
                ("1560-S7-R22", "TurretBundlesPackagedWithShipSystems", RepositoryChecks.BundlesPackagedWithShipSystems),
                ("1560-S7-R26", "OperatorAutoReleaseRule", AuthorityChecks.OperatorAutoReleaseRule),
                ("1560-S7-R27", "ApiExposesPitchLimitsAndPerGunYawLimit", ApiShapeChecks.ApiExposesPitchLimitsAndPerGunYawLimit),
                ("1560-S7-R28", "RigContractIsATreeWithEveryRequiredNode", RigContractChecks.RigContract),
                ("1560-S7-R32", "PaintSchemePaletteAndLevelNotification", PaintChecks.PaintScheme),
                ("1560-S7-R33", "PaintSlotsCloneOnceAndRelease", PaintChecks.PaintSlots),
                ("1560-S7-R34", "StatusLampFollowsConsoleLeds", PaintChecks.StatusLamp),
                ("1560-S7-R38", "PaintLookPerLevel", PaintChecks.PaintLookPerLevel),
                ("1560-S7-R39", "PaintSlotsShowSteelUntilAPaintJobIsBought", PaintChecks.SteelUntilPainted),
                ("1560-U1-R30", "SmokeLifetimeIsReadable", VfxProfileChecks.SmokeLifetimeIsReadable),
                ("1560-U1-R31", "SmokeAlphaRisesThenFades", VfxProfileChecks.SmokeAlphaRisesThenFades),
                ("1560-U1-R32", "SmokeExpandsThroughItsLife", VfxProfileChecks.SmokeExpandsThroughItsLife),
                ("1560-U1-R33", "DestructionWaitsForEffects", VfxProfileChecks.DestructionWaitsForEffects),
                ("1560-U1-R34", "FlashLightIsBrief", VfxProfileChecks.FlashLightIsBrief),
                ("1560-U1-R35", "ShaderResolverPrefersHdrp", VfxProfileChecks.ShaderResolverPrefersHdrp),
                ("1560-U1-R36", "ShaderResolverUsesAvailableFallback", VfxProfileChecks.ShaderResolverUsesAvailableFallback),
                ("1560-U1-R37", "ShaderResolverHandlesMissingShaders", VfxProfileChecks.ShaderResolverHandlesMissingShaders),
                ("1760-S5-R1", "HostileTargetsAreLiveEnemiesInReach", OutlineChecks.HostileTargetsAreLiveEnemiesInReach),
                ("1760-S5-R2", "FeedVisibleLayersFollowTheTurretCameraMask", OutlineChecks.FeedVisibleLayersFollowTheTurretCameraMask),
                ("1560-U3-R2", "OutlineTargetSetSetsOncePerTarget", OutlineChecks.OutlineTargetSetSetsOncePerTarget),
                ("1560-U3-R3", "OutlineTargetSetRemovesAndClears", OutlineChecks.OutlineTargetSetRemovesAndClears),
                ("1560-D4-R2", "TurretCullingMaskAddsCctvNamedLayers", CameraRecipeChecks.TurretCullingMaskAddsCctvNamedLayers),
                ("1560-D4-R4", "ShipTurretDebugApiMatchesDebugTools", ApiShapeChecks.ShipTurretDebugApiMatchesDebugTools),
                ("W14D-R1", "BothWallGunsMountPerLayoutFromOneRefitLevel", MountChecks.BothGunsMountPerLayout),
                ("W14D-R2", "OneDeadGunOrHalfBuiltPairTearsDownBoth", MountChecks.OneDeadGunOrHalfBuiltPairTearsDownBoth),
                ("W14D-R3", "ClaimSelectsAndOnlyTheLeaseHolderSelects", AuthorityChecks.ClaimSelectsAndOnlyTheLeaseHolderSelects),
                ("W14D-R4", "AimAndShotsOnlyForTheSelectedGun", AuthorityChecks.AimAndShotsOnlyForTheSelectedGun),
                ("W14D-R5", "CooldownsAndMuzzlesArePerGun", AuthorityChecks.CooldownsAndMuzzlesArePerGun),
                ("W14D-R6", "ReleaseKeepsSelectionResetSelectsPort", AuthorityChecks.ReleaseKeepsSelectionResetSelectsPort),
                ("W14D-R7", "YawClampsPerGunWithoutWrap", AuthorityChecks.YawClampsPerGunWithoutWrap),
                ("W14D-R8", "EveryMessageRoundTripsAtItsV13Size", WireChecks.EveryMessageRoundTripsAtItsV13Size),
                ("W14D-R9", "SideByteSitsWhereTheV13TableSays", WireChecks.SideByteSitsWhereTheV13TableSays),
                ("W14D-R10", "BadSideReasonOrNonFiniteFieldIsRejected", WireChecks.BadSideReasonOrNonFiniteFieldIsRejected),
                ("W14D-R11", "LateJoinSnapshotRestoresBothGunsAndTheSelection", PeerMirrorChecks.LateJoinSnapshotRestoresBothGunsAndTheSelection),
                ("W14D-R12", "DisplayedSideKeepsTheLocalOperatorsChoice", PeerMirrorChecks.DisplayedSideKeepsTheLocalOperatorsChoice),
                ("W14D-R13", "ClientMirrorClampsEachGunToItsOwnLimits", PeerMirrorChecks.ClientMirrorClampsEachGunToItsOwnLimits),
                ("W14D-R14", "EachGunsColliderProxiesCoverBracketAndGun", ColliderChecks.EachGunsColliderProxiesCoverBracketAndGun),
                ("W14D-R15", "WiderPortPitchFloorHoldsOnHostClientAndConsole", PitchFloorChecks.WiderPortPitchFloorHoldsOnHostClientAndConsole),
                ("1760-S8-R5", "ShotPolicyPrefersTouchingEnemyThenLeewayThenWorld", ShotPolicyChecks.EnemyVersusWorld),
                ("1760-S8-R7", "OverlapEnemyMustNotBeBehindTheMuzzle", ShotPolicyChecks.OverlapEnemyMustNotBeBehindTheMuzzle),
                ("1760-S9-R1", "FeedVolumesFollowTheGameplayCamera", CameraRecipeChecks.FeedVolumesFollowTheGameplayCamera),
                ("1760-W15A-R1", "ShellStaysFlatThenDrops", ShellChecks.ShellStaysFlatThenDrops),
                ("1760-W15A-R2", "ShellPathIsDeterministicNormalisedAndClampsNegativeTime", ShellChecks.ShellPathIsDeterministicNormalisedAndClampsNegativeTime),
                ("1760-W15A-R3", "LifetimeEndsAtTheTravelCapOrTheFuse", ShellChecks.LifetimeEndsAtTheTravelCapOrTheFuse),
                ("1760-W15A-R4", "StepTimesNeverOvershootTheLifetime", ShellChecks.StepTimesNeverOvershootTheLifetime),
                ("1760-W15A-R5", "ElapsedOnArrivalClampsToTheFlight", ShellChecks.ElapsedOnArrivalClampsToTheFlight),
                ("1760-W15A-R6", "EnemyDamageFallsLinearlyAndNeedsLineOfSight", BlastChecks.EnemyDamageFallsLinearlyAndNeedsLineOfSight),
                ("1760-W15A-R7", "VanillaExplosionHitIsSkippedOnlyInsideTheTurretsCall", BlastChecks.VanillaExplosionHitIsSkippedOnlyInsideTheTurretsCall),
                ("1760-W15A-R8", "ShellProtocolRevisionRefusesARevisionTwelvePeer", RevisionChecks.ShellProtocolRevisionRefusesARevisionTwelvePeer),
                ("1760-W15C-R1", "TurretFeedOptsIntoVolumetrics", CameraRecipeChecks.TurretFeedOptsIntoVolumetrics),
            };

            int failed = 0;
            foreach ((string id, string name, Action body) in rows)
            {
                try
                {
                    body();
                    Console.WriteLine("PASS [" + id + "] " + name);
                }
                catch (CheckFailedException ex)
                {
                    Console.WriteLine("FAIL [" + id + "] " + name + ": " + ex.Message);
                    failed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL [" + id + "] " + name + ": " + ex.GetType().Name + ": " + ex.Message);
                    failed++;
                }
            }

            if (failed > 0)
            {
                Console.WriteLine("Ship turret regression checks failed (" + failed + " of " + rows.Count + " rows).");
                return 1;
            }

            Console.WriteLine("Ship turret regression checks passed (" + rows.Count + " rows).");
            return 0;
        }
    }
}
