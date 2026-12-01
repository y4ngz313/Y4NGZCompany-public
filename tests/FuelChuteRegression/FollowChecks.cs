using System;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.Tests.FuelChuteRegression
{
    // #1904 S2 rule 1d: what a hull layout change does to the placed chute, and when the host resolves it.
    internal static class FollowChecks
    {
        private static Vector3 Default(ShipLayoutType layout) => FuelChutePlacementRules.DefaultLocal(layout);

        private static FuelChuteHullFollow Follow(Vector3 held, float yaw, ShipLayoutType from, ShipLayoutType to, bool inside)
        {
            return FuelChutePlacementRules.ResolveHullFollow(held, yaw, Default(from), Default(to), inside);
        }

        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1904-S2-R19", "a chute at the vanilla default follows the default to the Wider hull", () =>
            {
                Check.Equal(FuelChuteHullFollow.Follow,
                    Follow(Default(ShipLayoutType.Vanilla), 180f, ShipLayoutType.Vanilla, ShipLayoutType.Wider, true), "Vanilla to Wider");
            }),
            ("1904-S2-R20", "a chute at the Wider default follows back to the vanilla default when a firing loses the layout", () =>
            {
                Check.Equal(FuelChuteHullFollow.Follow,
                    Follow(Default(ShipLayoutType.Wider), 180f, ShipLayoutType.Wider, ShipLayoutType.Vanilla, true), "Wider to Vanilla");
            }),
            ("1904-S2-R21", "a chute at a default that does not move between layouts stays (Wider to 2-Story)", () =>
            {
                Check.Equal(FuelChuteHullFollow.Unchanged,
                    Follow(Default(ShipLayoutType.Wider), 180f, ShipLayoutType.Wider, ShipLayoutType.TwoStory, true), "Wider to TwoStory");
            }),
            ("1904-S2-R22", "a chute within 1 cm and half a degree of the previous default follows, the yaw wrapping at 180", () =>
            {
                Vector3 vanilla = Default(ShipLayoutType.Vanilla);
                Vector3 near = new Vector3(vanilla.x + 0.005f, vanilla.y, vanilla.z);
                Check.Equal(FuelChuteHullFollow.Follow, Follow(near, 180.3f, ShipLayoutType.Vanilla, ShipLayoutType.Wider, true), "5 mm, 0.3 degrees");
                Check.Equal(FuelChuteHullFollow.Follow, Follow(vanilla, -179.8f, ShipLayoutType.Vanilla, ShipLayoutType.Wider, true), "yaw -179.8");
            }),
            ("1904-S2-R23", "a chute 2 cm from the previous default, inside on the lower floor, is a player's placement and stays", () =>
            {
                Vector3 vanilla = Default(ShipLayoutType.Vanilla);
                Vector3 moved = new Vector3(vanilla.x + 0.02f, vanilla.y, vanilla.z);
                Check.Equal(FuelChuteHullFollow.Unchanged, Follow(moved, 180f, ShipLayoutType.Vanilla, ShipLayoutType.Wider, true), "2 cm");
            }),
            ("1904-S2-R24", "a chute at the default spot but turned is a player's placement and stays", () =>
            {
                Check.Equal(FuelChuteHullFollow.Unchanged,
                    Follow(Default(ShipLayoutType.Vanilla), 90f, ShipLayoutType.Vanilla, ShipLayoutType.Wider, true), "turned 90 degrees");
            }),
            ("1904-S2-R25", "a player's chute left outside the new hull follows to the new default", () =>
            {
                Check.Equal(FuelChuteHullFollow.Follow,
                    Follow(new Vector3(-5.5f, 0.02f, -6f), 90f, ShipLayoutType.Wider, ShipLayoutType.Vanilla, false), "outside");
            }),
            ("1904-S2-R26", "a player's chute on the upper floor follows when the new layout has none", () =>
            {
                Check.Equal(FuelChuteHullFollow.Follow,
                    Follow(new Vector3(1f, 2.6f, -5f), 90f, ShipLayoutType.TwoStory, ShipLayoutType.Vanilla, true), "upper floor");
            }),
            ("1904-S2-R27", "a player's chute inside the new hull on the lower floor stays", () =>
            {
                Check.Equal(FuelChuteHullFollow.Unchanged,
                    Follow(new Vector3(1f, 0.02f, -5f), 90f, ShipLayoutType.Vanilla, ShipLayoutType.Wider, true), "inside, lower floor");
            }),
            ("1904-S2-R28", "a layout change is resolved once it held for a second probe", () =>
            {
                ShipLayoutType seen = ShipLayoutType.Vanilla;
                Check.That(!FuelChutePlacementRules.ShouldResolveLayout(ShipLayoutType.Wider, ref seen, ShipLayoutType.Vanilla), "first probe waits");
                Check.Equal(ShipLayoutType.Wider, seen, "first probe records the layout");
                Check.That(FuelChutePlacementRules.ShouldResolveLayout(ShipLayoutType.Wider, ref seen, ShipLayoutType.Vanilla), "second probe resolves");
            }),
            ("1904-S2-R29", "the layout already resolved is not resolved again", () =>
            {
                ShipLayoutType seen = ShipLayoutType.Wider;
                Check.That(!FuelChutePlacementRules.ShouldResolveLayout(ShipLayoutType.Wider, ref seen, ShipLayoutType.Wider), "settled and resolved");
            }),
            ("1904-S2-R30", "a layout that flips back before the second probe is not resolved", () =>
            {
                ShipLayoutType seen = ShipLayoutType.Vanilla;
                Check.That(!FuelChutePlacementRules.ShouldResolveLayout(ShipLayoutType.Wider, ref seen, ShipLayoutType.Vanilla), "flip to Wider");
                Check.That(!FuelChutePlacementRules.ShouldResolveLayout(ShipLayoutType.Vanilla, ref seen, ShipLayoutType.Vanilla), "flip back");
            }),
        };
    }
}
