using System;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Fuel;

namespace Y4NGZCompany.Tests.FuelChuteRegression
{
    // #1904 S2 rule 1b: whether the host keeps the saved pose vanilla's spawn applied.
    internal static class PoseSourceChecks
    {
        // The survey save's ShipUnlockPos_Fuel Chute (world) and its ship-local height with the ship at
        // world (1.27, 0.28, -7.50).
        private static readonly Vector3 SavedWorld = new Vector3(5.438364f, 0.270138741f, -16.1300011f);
        private static readonly Vector3 SavedEuler = new Vector3(0f, 180f, 0f);
        private const float SavedLocalY = 0.270138741f - 0.28f;

        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1904-S2-R6", "a saved placement inside the hull on the lower floor is kept", () =>
            {
                Check.Equal(FuelChutePoseSource.Saved,
                    FuelChutePlacementRules.ResolvePoseSource(SavedWorld, SavedEuler, true, SavedLocalY), "survey save");
            }),
            ("1904-S2-R7", "a saved placement outside the current hull takes the layout's default", () =>
            {
                Check.Equal(FuelChutePoseSource.Default,
                    FuelChutePlacementRules.ResolvePoseSource(SavedWorld, SavedEuler, false, SavedLocalY), "outside the hull");
            }),
            ("1904-S2-R8", "a zero saved position takes the default: vanilla's spawn applied no pose", () =>
            {
                Check.Equal(FuelChutePoseSource.Default,
                    FuelChutePlacementRules.ResolvePoseSource(new Vector3(0f, 0f, 0f), SavedEuler, true, SavedLocalY), "zero position");
            }),
            ("1904-S2-R9", "a zero saved rotation takes the default: vanilla's spawn skips the pose too", () =>
            {
                Check.Equal(FuelChutePoseSource.Default,
                    FuelChutePlacementRules.ResolvePoseSource(SavedWorld, new Vector3(0f, 0f, 0f), true, SavedLocalY), "zero rotation");
            }),
            ("1904-S2-R10", "a saved placement on the 2-Story upper floor takes the default", () =>
            {
                Check.Equal(FuelChutePoseSource.Default,
                    FuelChutePlacementRules.ResolvePoseSource(SavedWorld, SavedEuler, true, 2.6f), "upper floor");
            }),
            ("1904-S2-R11", "a saved placement below the lower floor takes the default", () =>
            {
                Check.Equal(FuelChutePoseSource.Default,
                    FuelChutePlacementRules.ResolvePoseSource(SavedWorld, SavedEuler, true, -1f), "below the floor");
            }),
            ("1904-S2-R12", "a pose Unity's Vector3 == calls zero is zero, as in vanilla's spawn test", () =>
            {
                Check.Equal(FuelChutePoseSource.Default,
                    FuelChutePlacementRules.ResolvePoseSource(new Vector3(1e-6f, 0f, 0f), SavedEuler, true, SavedLocalY), "near-zero position");
                Check.Equal(FuelChutePoseSource.Default,
                    FuelChutePlacementRules.ResolvePoseSource(SavedWorld, new Vector3(0f, 1e-6f, 0f), true, SavedLocalY), "near-zero rotation");
            }),
            ("1904-S2-R13", "the lower-floor band includes both edges and nothing past them", () =>
            {
                Check.That(FuelChutePlacementRules.IsLowerFloorHeight(FuelChutePlacementRules.LowerFloorMinLocalY), "bottom edge");
                Check.That(FuelChutePlacementRules.IsLowerFloorHeight(FuelChutePlacementRules.LowerFloorMaxLocalY), "top edge");
                Check.That(!FuelChutePlacementRules.IsLowerFloorHeight(FuelChutePlacementRules.LowerFloorMinLocalY - 0.01f), "under the bottom edge");
                Check.That(!FuelChutePlacementRules.IsLowerFloorHeight(FuelChutePlacementRules.LowerFloorMaxLocalY + 0.01f), "over the top edge");
            }),
            ("1904-S2-R31", "build mode accepts exactly the placements a load keeps: inside the hull on the lower floor", () =>
            {
                Check.That(FuelChutePlacementRules.IsGroundFloorPlacement(true, SavedLocalY), "inside, lower floor");
                Check.That(!FuelChutePlacementRules.IsGroundFloorPlacement(false, SavedLocalY), "outside the hull");
                Check.That(!FuelChutePlacementRules.IsGroundFloorPlacement(true, 2.6f), "2-Story upper floor");
                Check.That(!FuelChutePlacementRules.IsGroundFloorPlacement(true, -1f), "below the floor");
            }),
        };
    }
}
