using System;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.Tests.FuelChuteRegression
{
    // #1904 S2 rule 1c: the default ship-local pose per hull layout.
    internal static class DefaultChecks
    {
        private static readonly Vector3 VanillaSpot = new Vector3(4.1669f, -0.0083f, -8.63f);
        private static readonly Vector3 HistoricalSpot = new Vector3(-2.65f, 0.025f, -4.1f);

        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1904-S2-R14", "the vanilla hull's default is the placement recovered from the host save", () =>
            {
                Check.Equal(VanillaSpot, FuelChutePlacementRules.DefaultLocal(ShipLayoutType.Vanilla), "Vanilla");
            }),
            ("1904-S2-R15", "the Wider hull's default is the historical spot", () =>
            {
                Check.Equal(HistoricalSpot, FuelChutePlacementRules.DefaultLocal(ShipLayoutType.Wider), "Wider");
            }),
            ("1904-S2-R16", "the 2-Story hull's default is the historical spot", () =>
            {
                Check.Equal(HistoricalSpot, FuelChutePlacementRules.DefaultLocal(ShipLayoutType.TwoStory), "TwoStory");
            }),
            ("1904-S2-R17", "the Wider and 2-Story hull's default is the historical spot", () =>
            {
                Check.Equal(HistoricalSpot, FuelChutePlacementRules.DefaultLocal(ShipLayoutType.WiderAndTwoStory), "WiderAndTwoStory");
            }),
            ("1904-S2-R18", "every layout's default faces yaw 180 and sits on the lower floor its own rule accepts", () =>
            {
                Check.Equal(new Vector3(0f, 180f, 0f), FuelChutePlacementRules.DefaultEuler, "default euler");
                foreach (ShipLayoutType layout in (ShipLayoutType[])Enum.GetValues(typeof(ShipLayoutType)))
                    Check.That(FuelChutePlacementRules.IsLowerFloorHeight(FuelChutePlacementRules.DefaultLocal(layout).y), layout + " default height");
            }),
            // #1904 S2 Part B: the chute's default belongs to the +Z (Right) face, the face the historical spot needs.
            ("1904-S2-R32", "a Left-only Wider hull keeps the vanilla default", () =>
            {
                Check.Equal(VanillaSpot, SideDefault(WiderShipSide.Left), "Wider Left");
            }),
            ("1904-S2-R33", "a Right-only Wider hull takes the historical spot", () =>
            {
                Check.Equal(HistoricalSpot, SideDefault(WiderShipSide.Right), "Wider Right");
            }),
            ("1904-S2-R34", "a Wider hull on both sides takes the historical spot", () =>
            {
                Check.Equal(HistoricalSpot, SideDefault(WiderShipSide.Both), "Wider Both");
            }),
        };

        // The chute's ResolveChuteLayout composition: the +Z face's fixture layout, then the layout's default.
        private static Vector3 SideDefault(WiderShipSide side)
        {
            return FuelChutePlacementRules.DefaultLocal(WiderShipSideRules.FixtureLayout(ShipLayoutType.Wider, side, HullFace.Right));
        }
    }
}
