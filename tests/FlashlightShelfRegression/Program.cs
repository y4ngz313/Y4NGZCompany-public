using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Upgrades.FlashlightShelf;
using static Checks;

internal static class Program
{
    private static readonly (string Name, Action Run)[] Rows =
    {
        ("held-outside", HeldOutside),
        ("inside-away", InsideAway),
        ("rack-radius", RackRadius),
        ("fresh-purchase-no-refill", ShelfBehaviorRows.FreshPurchaseNoRefill),
        ("saved-load-no-refill", ShelfBehaviorRows.SavedLoadNoRefill),
        ("loaded-candidates-before-start", ShelfBehaviorRows.LoadedCandidatesBeforeStart),
        ("delayed-fall-pickup-escape", ShelfBehaviorRows.DelayedFallAndPickupEscape),
        ("deferred-saved-no-refill", ShelfBehaviorRows.DeferredSavedNoRefill),
        ("deferred-offset-refill", ShelfBehaviorRows.DeferredOffsetRefill),
        ("deferred-offset-no-refill", ShelfBehaviorRows.DeferredOffsetNoRefill),
        ("reload-rebind", ShelfBehaviorRows.ReloadRebind),
        ("saved-offset-rehost", ShelfBehaviorRows.SavedOffsetRehost),
        ("socket-first", ShelfBehaviorRows.SocketFirst),
        ("adopt-purchased", ShelfBehaviorRows.AdoptPurchased),
        ("refill-lost-and-held", ShelfBehaviorRows.RefillLostAndHeld),
        ("inside-away-item", ShelfBehaviorRows.InsideAwayItem),
        ("host-and-offer-gate", ShelfBehaviorRows.HostAndOfferGate),
        ("layout-preserves-carried", ShelfBehaviorRows.LayoutPreservesCarried),
        ("unbound-extras-survive-zero-rebuild", ShelfBehaviorRows.UnboundExtrasSurviveZeroRebuild),
        ("zero-cleans-only-rack", ShelfBehaviorRows.ZeroCleansOnlyRack),
        ("client-root-spawn-elevator-parent", ShelfBehaviorRows.ClientRootSpawnElevatorParent),
        ("client-presence-lights", ShelfBehaviorRows.ClientPresenceLights),
        ("fired-reset-keeps-a-granted-shelf", ShelfBehaviorRows.FiredResetKeepsAGrantedShelf),
        ("fired-reset-drops-an-ungranted-shelf", ShelfBehaviorRows.FiredResetDropsAnUngrantedShelf),
        ("wider-side-rack-follows-its-face", WiderSideRackFollowsItsFace)
    };

    private static int Main(string[] args)
    {
        string selected = args.Length == 2 && args[0] == "--row" ? args[1] : null;
        if (args.Length != 0 && selected == null)
            throw new ArgumentException("Use --row <name> or no arguments.");
        int count = 0;
        foreach ((string name, Action run) in Rows)
        {
            if (selected != null && selected != name)
                continue;
            try
            {
                run();
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"FAIL: {name}: {e.Message}");
                return 1;
            }
            count++;
        }
        if (count == 0)
            throw new ArgumentException($"Unknown row: {selected}");
        Console.WriteLine($"PASS: {count} flashlight shelf rows");
        return 0;
    }

    private static void HeldOutside()
    {
        Check(!FlashlightShelfRules.ShouldReplace(true, true, false),
            "held outside must not respawn");
        Check(FlashlightShelfRules.ShouldReplace(true, false, false),
            "unheld outside must be replaced");
    }

    private static void InsideAway()
    {
        Check(!FlashlightShelfRules.ShouldReplace(true, false, true),
            "existing inside item must not be replaced");
        Check(FlashlightShelfRules.ShouldReplace(false, false, false),
            "missing item must be replaced");
    }

    private static void RackRadius()
    {
        float r = FlashlightShelfRules.SocketRadius;
        Check(FlashlightShelfRules.IsRackHeld(true, r * r * 0.5f),
            "unheld item on socket must count as rack-held");
        Check(!FlashlightShelfRules.IsRackHeld(false, 0f),
            "held item on socket must survive rack cleanup");
        Check(!FlashlightShelfRules.IsRackHeld(true, r * r * 2f),
            "item away from socket must survive rack cleanup");
    }

    // #1904 S2: the rack hangs on the -Z (Left) face. A Wider hull extending it (Left-only or Both) puts the rack on
    // the Wider panel; a Right-only hull leaves the face where vanilla has it, and the rack keeps the Vanilla panel.
    private static void WiderSideRackFollowsItsFace()
    {
        Check(FlashlightShelfPose.Face == HullFace.Left, "the rack must hang on the -Z (Left) face");
        var wider = (Position: new Vector3(4.297355f, 2.35f, -10.485147f), Yaw: -61.8617f);
        var vanilla = (Position: new Vector3(3.401073f, 2.35f, -9.530928f), Yaw: 20.957f);
        foreach ((WiderShipSide side, Vector3 position, float yaw) in new[]
        {
            (WiderShipSide.Left, wider.Position, wider.Yaw),
            (WiderShipSide.Right, vanilla.Position, vanilla.Yaw),
            (WiderShipSide.Both, wider.Position, wider.Yaw),
        })
        {
            var scene = new ShelfScenario();
            scene.Layout = ShipLayoutType.Wider;
            ShipLayoutManager.CurrentWiderSide = side;
            scene.Grant();
            Transform rack = scene.Ship.transform.Find("FlashlightShelf");
            Check(rack != null, "Wider " + side + " must present the rack");
            Check(rack.localPosition == position, "Wider " + side + " rack must sit at " + position);
            Check(rack.localRotation.y == Quaternion.Euler(0f, yaw, 0f).y && rack.localRotation.w == Quaternion.Euler(0f, yaw, 0f).w,
                "Wider " + side + " rack must turn to yaw " + yaw);
        }
    }
}
