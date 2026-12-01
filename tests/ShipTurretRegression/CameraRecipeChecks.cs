using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // Row D4-R2: the turret camera's culling mask. Row S9-R1: the feed's volume layers. Row W15C-R1: the feed's volumetrics opt-in.
    internal static class CameraRecipeChecks
    {
        // The vanilla gameplay camera's mask, and the UI (5), HelmetVisor (7) and ScanNode (22) layers no feed renders.
        private const int PlayerCameraMask = 0x233B17FF;
        private const int Excluded = (1 << 5) | (1 << 7) | (1 << 22);
        private const int ExpectedBase = PlayerCameraMask & ~Excluded;

        internal static void TurretCullingMaskAddsCctvNamedLayers()
        {
            ExpectMask(ExpectedBase, new Dictionary<string, int>(),
                "with no named layer resolved, the mask must be the player camera's 0x233B17FF without UI, HelmetVisor and ScanNode");

            ExpectMask(ExpectedBase | (1 << 11) | (1 << 13) | (1 << 14) | (1 << 15) | (1 << 18),
                new Dictionary<string, int> { ["Enemies"] = 11, ["Enemy"] = 13, ["PhysicsProp"] = 14, ["Props"] = 15, ["MapHazards"] = 18 },
                "each of CCTV's named layers (Enemies, Enemy, PhysicsProp, Props, MapHazards) must be OR-ed in");

            ExpectMask(ExpectedBase | (1 << 23) | (1 << 31),
                new Dictionary<string, int> { ["Enemies"] = -1, ["Enemy"] = 32, ["PhysicsProp"] = 23, ["Props"] = 99, ["MapHazards"] = 31 },
                "an unresolved name (-1) or a layer past 31 must add nothing; layers 23 and 31 must be added");

            ExpectMask(ExpectedBase,
                new Dictionary<string, int> { ["Enemies"] = 5, ["Enemy"] = 7, ["PhysicsProp"] = 22, ["Props"] = -1, ["MapHazards"] = -1 },
                "a named layer resolving to UI (5), HelmetVisor (7) or ScanNode (22) must stay excluded");
        }

        // #1760 S9: the feed blends the gameplay camera's volume layers; without HDRP data on it, Default only.
        internal static void FeedVolumesFollowTheGameplayCamera()
        {
            Check.Equal(0x00000101, TurretCameraRecipe.FeedVolumeLayerMask(true, 0x00000101),
                "with HDRP data on the gameplay camera, the feed must blend exactly its volume layers");
            Check.Equal(0, TurretCameraRecipe.FeedVolumeLayerMask(true, 0),
                "a gameplay camera that blends no volume layer must leave the feed blending none");
            Check.Equal(1, TurretCameraRecipe.FeedVolumeLayerMask(false, -1),
                "without HDRP data on the gameplay camera, the feed must blend Default only, not HDRP's every-layer fallback");
        }

        // The turret feed opts into HDRP volumetrics (Foggy's local fog, the moon fog's volumetric part).
        internal static void TurretFeedOptsIntoVolumetrics()
        {
            Check.That(TurretCameraRecipe.Volumetrics,
                "TurretCameraRecipe.Volumetrics must be true: the turret feed renders volumetric fog on the console");
        }

        private static void ExpectMask(int expected, Dictionary<string, int> layers, string message)
        {
            int mask = TurretCameraRecipe.CullingMask(name => layers.TryGetValue(name, out int layer) ? layer : -1);
            Check.Equal("0x" + expected.ToString("X8"), "0x" + mask.ToString("X8"), message);
        }
    }
}
