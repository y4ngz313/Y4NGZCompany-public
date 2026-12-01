using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 S7a2 R40-R48: the console furniture's registration facts, the host's spawn gate, the default
    // wall pose per layout, the operator stand, the turret registration bookkeeping and the layout follow.
    // #1560 F6 R91-R95 (F9 numbers): the screen centre sits 2.42 m above the ship floor for the default, a saved
    // pose, a build-mode mount and a layout follow, through vanilla's own PlaceShipObject.
    // #1560 F8 R97-R98: the default follows the applied layout, once it holds for a second probe.
    // #1560 F9 R99-R102: the post-placement enforcement on every peer, AutoParentToShip's frame, and the
    // layout-change re-level.
    // #1904 S2 R104-R106: the console keys its default, its follow and its re-level on its own face's fixture layout.
    internal static class FurnitureChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-S7a2-R40", "RegistrationSpec", RegistrationSpec),
            ("1560-S7a2-R41", "SpawnGate", SpawnGate),
            ("1560-S7a2-R42", "DefaultPosePerLayout", DefaultPosePerLayout),
            ("1560-S7a2-R43", "StandProjection", StandProjection),
            ("1560-S7a2-R44", "ConsoleRegistrationTracking", ConsoleRegistrationTracking),
            ("1560-S7a2-R45", "SavedPoseValidation", SavedPoseValidation),
            ("1560-S7a2-R47", "WallOffsetLandsWallSnapOnWall", WallOffsetLandsWallSnapOnWall),
            ("1560-S7a2-R48", "FollowDefaultOnLayoutChange", FollowDefaultOnLayoutChange),
            ("1560-F6-R91", "VanillaPlaceShipObjectLandsRootAtScreenHeight", VanillaPlaceShipObjectLandsRootAtScreenHeight),
            ("1560-F6-R92", "ShipFloorProbeIgnoresNonFloorHits", ShipFloorProbeIgnoresNonFloorHits),
            ("1560-F6-R93", "SavedLowPoseIsRelevelled", SavedLowPoseIsRelevelled),
            ("1560-F6-R94", "BuildModeMountsAtScreenHeight", BuildModeMountsAtScreenHeight),
            ("1560-F6-R95", "LayoutFollowKeepsScreenHeight", LayoutFollowKeepsScreenHeight),
            ("1560-F8-R97", "FollowWaitsForAppliedLayout", FollowWaitsForAppliedLayout),
            ("1560-F8-R98", "LayoutOnlyChangeReresolvesDefault", LayoutOnlyChangeReresolvesDefault),
            ("1560-F9-R99", "PostPlaceEnforcementLevelsRootToScreenHeight", PostPlaceEnforcementLevelsRootToScreenHeight),
            ("1560-F9-R100", "PositionOffsetUsesAutoParentToShipFrame", PositionOffsetUsesAutoParentToShipFrame),
            ("1560-F9-R102", "LayoutChangeRelevelsOnce", LayoutChangeRelevelsOnce),
            ("1560-F9-R103", "LegacyDefaultSaveTakesNewDefault", LegacyDefaultSaveTakesNewDefault),
            ("1904-S2-R104", "DefaultFrameFollowsConsoleFace", DefaultFrameFollowsConsoleFace),
            ("1904-S2-R105", "FollowIgnoresWiderOffConsoleFace", FollowIgnoresWiderOffConsoleFace),
            ("1904-S2-R106", "RelevelArmsOnlyForConsoleFace", RelevelArmsOnlyForConsoleFace),
            ("2145-S1-R5", "ReposeClearedSavedPoseWithTheShipSettled", ReposeClearedSavedPoseWithTheShipSettled),
            ("2145-S1-R6", "ReposeWaitsForTheShipAndTheHost", ReposeWaitsForTheShipAndTheHost),
            ("2145-S1-R7", "NoReposeWithASavedPose", NoReposeWithASavedPose),
        };

        // The vanilla ship numbers below come from the offline level3 dump (the MonitorWall hierarchy) and the F9
        // sweep of it (scratch/console_spot_sweep.py: every active renderer and solid collider under HangarShip and
        // the borrowed layout hulls, the bundle's console box grown 0.05 m and the operator's body clear).
        private static readonly Vector3 ShipModels2bLocal = new Vector3(6.282f, 0.961f, -9.261f);
        private const float ShipModels2bYaw = 90f;
        private static readonly Vector3 MonitorWallLocal = new Vector3(-3.011f, 3.523f, 3.391f);
        private const float MonitorWallLocalYaw = -80.808f;
        private const float MonitorWallScale = 1.1555f;
        // Vanilla (and TwoStory, whose ShipInside keeps the vanilla back wall): the slanted back-wall panel left of
        // the Terminal, its back plate, yaw, operator stand and the ship floor under it.
        private static readonly Vector3 VanillaDefaultPlate = new Vector3(3.475f, 2.3833f, -9.5625f);
        private const float VanillaDefaultYaw = 20.96f;
        private static readonly Vector3 VanillaDefaultStand = new Vector3(3.7835f, -0.0367f, -8.7571f);
        private const float VanillaDefaultFloorY = -0.0367f;
        // Wider (a hull extending the console's -Z face): ShipBoth's slanted wall beside the Terminal and ShipBoth's
        // floor under its stand.
        private static readonly Vector3 WiderDefaultPlate = new Vector3(4.4998f, 2.488f, -10.1129f);
        private const float WiderDefaultYaw = -61.86f;
        private const float WiderDefaultFloorY = 0.0680f;
        // The bundle's console box about the root (Housing and both grips) and the tightest clearance the sweep
        // measured around it at a default (Vanilla: 0.11 m to the Plane.001 posters; Wider 0.14 m, WiderAndTwoStory
        // 0.27 m, TwoStory 0.69 m).
        private const float ConsoleBoxHalfWidth = 0.444f;
        private const float ConsoleBoxBottom = -0.572f;
        private const float ConsoleBoxTop = 0.290f;
        private const float ConsoleBoxDepth = 0.659f;
        private const float DefaultClearance = 0.11f;

        private const float PoseTolerance = 0.02f;

        // D29: the screen centre (root) above the ship floor, the rule's number rather than the spec constant
        // (the vanilla Terminal's screen height; a Lethal Company player is 2.5 m tall with the eye at 2.36 m).
        private const float RuleScreenHeight = 2.42f;
        // F6's D29, what a save from before F9 holds.
        private const float StaleScreenHeight = 1.45f;
        private const float HeightTolerance = 0.005f;

        // The children vanilla's PlaceShipObject reads (TurretConsoleFurnitureRegistry.ConfigurePlaceableHandle):
        // the handle (the placement collider's transform) and the mainMesh proxy, both on the Interact box
        // centre with identity rotation.
        private static readonly Vector3 HandleChildLocal = TurretConsoleSpec.InteractCentre;
        private static readonly Vector3 MainMeshChildLocal = TurretConsoleSpec.InteractCentre;

        // The ship frame as the world: an elevator at the origin, unturned and unscaled.
        private static readonly ModelElevator ShipAsWorld = new ModelElevator(new Vector3(0f, 0f, 0f), 0f, 1f);

        private static void RegistrationSpec()
        {
            string root = RepoRoot.Find();
            string listPath = Path.Combine(root, "src", "Y4NGZShipSystems", "assets", "runtime-bundles.txt");
            Check.That(File.Exists(listPath), "registration: the ShipSystems runtime bundle list must exist at " + listPath);
            string[] consoleEntries = File.ReadAllLines(listPath)
                .Select(line => line.Trim().Replace('\\', '/'))
                .Where(line => line.StartsWith("TurretConsole/", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            Check.Equal(1, consoleEntries.Length, "registration: runtime-bundles.txt must list exactly one TurretConsole/ bundle");
            Check.Equal(consoleEntries[0].Substring("TurretConsole/".Length), TurretConsoleSpec.BundleFileName,
                "registration: the loaded bundle file must be the one ShipSystems ships (runtime-bundles.txt)");

            string docPath = Path.Combine(root, "docs", "assets", "30-turret-console-asset.md");
            Check.That(File.Exists(docPath), "registration: the console asset doc must exist at " + docPath);
            string addressLine = File.ReadAllLines(docPath).FirstOrDefault(line => line.TrimStart().StartsWith("- Address: `", StringComparison.Ordinal));
            Check.That(addressLine != null, "registration: the asset doc must state the prefab '- Address: `...`'");
            int open = addressLine.IndexOf('`');
            int close = addressLine.IndexOf('`', open + 1);
            Check.Equal(addressLine.Substring(open + 1, close - open - 1), TurretConsoleSpec.PrefabAddress,
                "registration: the prefab address must be the asset doc's");
        }

        private static void SpawnGate()
        {
            foreach (bool isHost in new[] { false, true })
            foreach (bool ready in new[] { false, true })
            foreach (bool unlocked in new[] { false, true })
            foreach (bool spawned in new[] { false, true })
            {
                TurretConsoleSpawnAction expected = TurretConsoleSpawnAction.None;
                if (isHost && ready && unlocked && !spawned)
                    expected = TurretConsoleSpawnAction.Spawn;
                else if (isHost && ready && !unlocked && spawned)
                    expected = TurretConsoleSpawnAction.Despawn;

                string label = "host=" + isHost + " ready=" + ready + " unlocked=" + unlocked + " spawned=" + spawned;
                Check.Equal(expected, TurretConsolePlacement.ResolveSpawnAction(isHost, ready, unlocked, spawned, false, false, false, true, false),
                    "spawn gate: a client and an unready world never act, unlocked+absent spawns, level 0+present despawns, steady states do nothing: " + label);
            }
        }

        // The console the host placed, whose saved pose vanilla zeroed (a fired reset that kept TURRET, a
        // challenge round's end), goes back to the default once the ship is settled and the host is not placing it.
        private static TurretConsoleSpawnAction Repose(bool savedPoseCleared, bool leaving, bool suckingOut, bool atRest, bool placing,
            bool isHost = true, bool ready = true, bool unlocked = true, bool spawned = true)
        {
            return TurretConsolePlacement.ResolveSpawnAction(isHost, ready, unlocked, spawned, savedPoseCleared, leaving, suckingOut, atRest, placing);
        }

        private static void ReposeClearedSavedPoseWithTheShipSettled()
        {
            Check.Equal(TurretConsoleSpawnAction.Repose, Repose(true, false, false, true, false),
                "re-pose: a zero saved pose, parked, not leaving, no suck-out and not placing re-places the console");
        }

        private static void ReposeWaitsForTheShipAndTheHost()
        {
            Check.Equal(TurretConsoleSpawnAction.None, Repose(true, false, true, true, false), "re-pose waits while furniture is sucked out");
            Check.Equal(TurretConsoleSpawnAction.None, Repose(true, true, false, true, false), "re-pose waits while the ship is leaving");
            Check.Equal(TurretConsoleSpawnAction.None, Repose(true, false, false, false, false), "re-pose waits while the ship is not at rest");
            Check.Equal(TurretConsoleSpawnAction.None, Repose(true, false, false, true, true), "re-pose waits while the host is placing the console");
            Check.Equal(TurretConsoleSpawnAction.None, Repose(true, false, false, true, false, isHost: false), "a client never re-poses");
            Check.Equal(TurretConsoleSpawnAction.None, Repose(true, false, false, true, false, ready: false), "an unready world never re-poses");
        }

        private static void NoReposeWithASavedPose()
        {
            Check.Equal(TurretConsoleSpawnAction.None, Repose(false, false, false, true, false), "a non-zero saved pose is not re-placed");
            Check.Equal(TurretConsoleSpawnAction.Despawn, Repose(true, false, false, true, false, unlocked: false),
                "level 0 despawns the console whatever its saved pose");
            Check.Equal(TurretConsoleSpawnAction.Spawn, Repose(true, false, false, true, false, spawned: false),
                "no console spawns one; there is nothing to re-place");
        }

        private static void DefaultPosePerLayout()
        {
            // The fixture's chain, composed as pure math: HangarShip -> ShipModels2b -> MonitorWall.
            Vector3 wallFromChain = Add(ShipModels2bLocal, TurretConsolePlacement.RotateYaw(MonitorWallLocal, ShipModels2bYaw));
            float wallYawFromChain = ShipModels2bYaw + MonitorWallLocalYaw;
            AssertNear(TurretConsoleSpec.VanillaMonitorWallPosition, wallFromChain, 0.005f,
                "default pose: the spec's vanilla MonitorWall position must be the fixture chain's");
            Check.Near(wallYawFromChain, TurretConsoleSpec.VanillaMonitorWallYawDeg, 0.01f,
                "default pose: the spec's vanilla MonitorWall yaw must be the fixture chain's");
            Check.Near(MonitorWallScale, TurretConsoleSpec.VanillaMonitorWallScale, 0.001f,
                "default pose: the spec's vanilla MonitorWall scale must be the fixture's");

            TurretConsolePlacement.ComputeDefaultPose(wallFromChain, wallYawFromChain, MonitorWallScale,
                TurretConsolePlacement.DefaultWallMount(ShipLayoutType.Vanilla), out Vector3 vanilla, out float vanillaYaw);
            AssertNear(VanillaDefaultPlate, vanilla, PoseTolerance, "default pose: Vanilla must resolve onto the slanted back-wall panel left of the Terminal");
            Check.Near(VanillaDefaultYaw, vanillaYaw, 0.1f, "default pose: Vanilla must face out of that panel (HangarShip yaw 20.96)");
            Check.Near(VanillaDefaultFloorY + RuleScreenHeight, vanilla.y, PoseTolerance,
                "default pose: the unsnapped screen centre must sit 2.42 m above the fixture floor");
            Check.Near(VanillaDefaultFloorY + RuleScreenHeight, TurretConsolePlacement.ScreenHeight(vanilla.y, true, VanillaDefaultFloorY), 1e-4f,
                "default pose: a found floor puts the screen centre 2.42 m above it");
            Check.Near(vanilla.y, TurretConsolePlacement.ScreenHeight(vanilla.y, false, 0f), 0f,
                "default pose: a missed floor keeps the unsnapped height");

            // The live-wall snap: a wall hit lands the plate on it; a floor-like hit or a miss keeps the table pose.
            Vector3 hitPoint = new Vector3(3.478f, 1.2f, -9.566f);
            Vector3 panelNormal = TurretConsolePlacement.RotateYaw(new Vector3(0f, 0f, 1f), vanillaYaw);
            Check.That(TurretConsolePlacement.SnapToWall(vanilla, vanillaYaw, true, hitPoint, panelNormal, out Vector3 plate, out float plateYaw),
                "default pose: a wall hit behind the panel must snap");
            AssertNear(new Vector3(hitPoint.x, vanilla.y, hitPoint.z), plate, 1e-4f, "default pose: the plate lands on the wall hit, height unchanged");
            Check.Near(vanillaYaw, plateYaw, 1e-3f, "default pose: the plate turns out along the wall normal");
            Check.That(!TurretConsolePlacement.SnapToWall(vanilla, vanillaYaw, true, hitPoint, new Vector3(0f, 1f, 0f), out Vector3 floorPlate, out _),
                "default pose: a hit facing up is not a wall");
            AssertNear(vanilla, floorPlate, 0f, "default pose: a non-wall hit keeps the unsnapped plate");
            Check.That(!TurretConsolePlacement.SnapToWall(vanilla, vanillaYaw, false, hitPoint, panelNormal, out Vector3 missPlate, out _),
                "default pose: a miss does not snap");
            AssertNear(vanilla, missPlate, 0f, "default pose: a miss keeps the unsnapped plate");

            // The operator stands 0.8625 m out from the plate, on the fixture's stand point.
            Vector3 stand = TurretConsolePlacement.StandPoint(vanilla, vanillaYaw);
            Check.Near(0.8625f, Distance2D(vanilla, stand), 1e-4f, "default pose: the stand point must be OperatorAnchor's 0.8625 m out from the plate");
            Check.Near(VanillaDefaultStand.x, stand.x, PoseTolerance, "default pose: the stand x must be the fixture's stand point");
            Check.Near(VanillaDefaultStand.z, stand.z, PoseTolerance, "default pose: the stand z must be the fixture's stand point");

            // The handle's box (the ghost build mode checks and the selection box) stays inside the swept console
            // box grown by the tightest default clearance, so it touches nothing the sweep found.
            Vector3 box = TurretConsoleSpec.InteractCentre;
            Vector3 half = new Vector3(TurretConsoleSpec.InteractSize.x / 2f, TurretConsoleSpec.InteractSize.y / 2f, TurretConsoleSpec.InteractSize.z / 2f);
            Check.That(Math.Abs(box.x) + half.x <= ConsoleBoxHalfWidth + DefaultClearance,
                "default pose: the Interact box must stay inside the swept console box sideways (Plane.001 beside it)");
            Check.That(box.y + half.y <= ConsoleBoxTop + DefaultClearance, "default pose: the Interact box top must stay under the swept console box top");
            Check.That(box.y - half.y >= ConsoleBoxBottom - DefaultClearance, "default pose: the Interact box bottom must stay over the swept console box bottom");
            Check.That(box.z + half.z <= ConsoleBoxDepth + DefaultClearance, "default pose: the Interact box must not reach out past the swept console box");

            // TwoStory's ShipInside keeps the vanilla back wall; WiderAndTwoStory's ShipInsideWider moves that panel
            // 5 m aft; Wider takes ShipBoth's slanted wall beside the Terminal.
            foreach (ShipLayoutType layout in Enum.GetValues(typeof(ShipLayoutType)))
            {
                TurretConsolePlacement.ComputeDefaultPose(wallFromChain, wallYawFromChain, MonitorWallScale,
                    TurretConsolePlacement.DefaultWallMount(layout), out Vector3 pose, out float yaw);
                if (layout == ShipLayoutType.Wider)
                {
                    AssertNear(WiderDefaultPlate, pose, PoseTolerance, "default pose: Wider must resolve onto ShipBoth's slanted wall beside the Terminal");
                    Check.Near(WiderDefaultYaw, yaw, 0.1f, "default pose: Wider must face out of ShipBoth's slanted wall");
                    Check.Near(WiderDefaultFloorY + RuleScreenHeight, pose.y, PoseTolerance,
                        "default pose: Wider's unsnapped screen centre must sit 2.42 m above ShipBoth's floor");
                }
                else
                {
                    bool shifted = layout == ShipLayoutType.WiderAndTwoStory;
                    Vector3 expected = shifted ? Add(vanilla, new Vector3(0f, 0f, -5f)) : vanilla;
                    AssertNear(expected, pose, 1e-4f, "default pose: " + layout + (shifted ? " must be the Vanilla pose shifted -5 m z" : " must keep the Vanilla pose"));
                    Check.Near(vanillaYaw, yaw, 1e-4f, "default pose: " + layout + " must keep the Vanilla yaw");
                }

                Check.Near(0.8625f, Distance2D(pose, TurretConsolePlacement.StandPoint(pose, yaw)), 1e-4f,
                    "default pose: " + layout + "'s stand must sit 0.8625 m out");
            }
        }

        private static void StandProjection()
        {
            Vector3 anchor = TurretConsoleSpec.OperatorAnchorLocal;
            TurretConsolePlacement.ProjectStand(anchor, 180f, true, -1.47f, out Vector3 stand, out float yaw);
            AssertNear(new Vector3(anchor.x, -1.47f, anchor.z), stand, 0f, "stand: a floor hit puts the stand at the hit height straight under the anchor");
            Check.Near(180f, yaw, 0f, "stand: the stand keeps the anchor's yaw on a hit");

            TurretConsolePlacement.ProjectStand(anchor, 180f, false, -9f, out Vector3 missStand, out float missYaw);
            AssertNear(new Vector3(anchor.x, anchor.y - RuleScreenHeight, anchor.z), missStand, 1e-5f, "stand: a miss puts the stand 2.42 m below the anchor");
            Check.Near(180f, missYaw, 0f, "stand: the stand keeps the anchor's yaw on a miss");

            Vector3 offAxis = new Vector3(0.3f, 2.1f, -0.7f);
            TurretConsolePlacement.ProjectStand(offAxis, -37f, true, 0.05f, out Vector3 offStand, out float offYaw);
            AssertNear(new Vector3(0.3f, 0.05f, -0.7f), offStand, 0f, "stand: any anchor projects straight down, x and z unchanged");
            Check.Near(-37f, offYaw, 0f, "stand: any anchor yaw is kept");

            // TurretConsole.ProjectStand casts StandProbeMetres down from the anchor, which sits at the screen centre.
            float anchorAboveFloor = TurretConsoleSpec.ScreenCentreHeight + TurretConsoleSpec.OperatorAnchorLocal.y;
            Check.That(TurretConsoleSpec.StandProbeMetres - anchorAboveFloor >= 1f,
                "stand: the stand probe from the anchor at the screen centre must reach 1 m under the floor");
        }

        private static void ConsoleRegistrationTracking()
        {
            var tracking = new TurretConsoleRegistration();
            Check.Equal(TurretConsoleRegistrationCall.None, tracking.Moved(), "registration: a move before adoption registers nothing");
            Check.Equal(TurretConsoleRegistrationCall.None, tracking.Disable(), "registration: disabling a never-registered console unregisters nothing");
            Check.Equal(TurretConsoleRegistrationCall.Register, tracking.Adopt(), "registration: adoption registers");
            Check.That(tracking.IsRegistered, "registration: adopted is registered");
            Check.Equal(TurretConsoleRegistrationCall.Register, tracking.Moved(), "registration: every move registers again");
            Check.Equal(TurretConsoleRegistrationCall.Register, tracking.Moved(), "registration: a second move registers again");
            Check.Equal(TurretConsoleRegistrationCall.Unregister, tracking.Disable(), "registration: disable unregisters");
            Check.That(!tracking.IsRegistered, "registration: disabled is not registered");
            Check.Equal(TurretConsoleRegistrationCall.None, tracking.Moved(), "registration: a move while disabled registers nothing");
            Check.Equal(TurretConsoleRegistrationCall.None, tracking.Destroy(), "registration: destroy after disable unregisters nothing more (exactly once)");
            Check.Equal(TurretConsoleRegistrationCall.None, tracking.Disable(), "registration: a second disable unregisters nothing more");

            Check.Equal(TurretConsoleRegistrationCall.Register, tracking.Adopt(), "registration: re-enabling registers again");
            Check.Equal(TurretConsoleRegistrationCall.Unregister, tracking.Destroy(), "registration: destroy while enabled unregisters");
            Check.Equal(TurretConsoleRegistrationCall.None, tracking.Destroy(), "registration: a second destroy unregisters nothing more");
            Check.Equal(TurretConsoleRegistrationCall.None, tracking.Moved(), "registration: a move after destroy registers nothing");
        }

        private static void SavedPoseValidation()
        {
            Vector3 placed = new Vector3(26.79f, -5.92f, -1.01f);
            Check.Equal(TurretConsolePoseSource.Default, TurretConsolePlacement.ResolvePoseSource(new Vector3(0f, 0f, 0f), new Vector3(0f, 90f, 0f), true),
                "saved pose: vanilla's zero sentinel (never moved) uses the default");
            Check.Equal(TurretConsolePoseSource.Saved, TurretConsolePlacement.ResolvePoseSource(placed, new Vector3(0f, 123f, 0f), true),
                "saved pose: a moved, upright pose inside the ship room is restored");
            Check.Equal(TurretConsolePoseSource.Saved, TurretConsolePlacement.ResolvePoseSource(placed, new Vector3(359.5f, 10f, 0.5f), true),
                "saved pose: euler angles just under 360 are upright");
            Check.Equal(TurretConsolePoseSource.Default, TurretConsolePlacement.ResolvePoseSource(placed, new Vector3(0f, 0f, 0f), false),
                "saved pose: a pose outside the ship room uses the default");
            Check.Equal(TurretConsolePoseSource.Default, TurretConsolePlacement.ResolvePoseSource(placed, new Vector3(270f, 0f, 0f), true),
                "saved pose: a tipped pose (a floor-placed wall console) uses the default");
            Check.Equal(TurretConsolePoseSource.Default, TurretConsolePlacement.ResolvePoseSource(placed, new Vector3(0f, 0f, 5f), true),
                "saved pose: a rolled pose uses the default");
        }

        // Vanilla's wall placement puts the handle wallOffset out from the face and its PlaceShipObject (the
        // R91 model) moves the root with it; with the handle on the Interact box centre, WallSnap must land on
        // the wall point.
        private static void WallOffsetLandsWallSnapOnWall()
        {
            Check.Near(TurretConsoleSpec.InteractCentre.z, TurretConsolePlacement.WallOffset, 0f,
                "wall offset: the handle's wall offset must be the Interact box depth centre");
            foreach (float yaw in new[] { 0f, 37f, -120f })
            {
                Vector3 normal = TurretConsolePlacement.RotateYaw(new Vector3(0f, 0f, 1f), yaw);
                Vector3 wallPoint = new Vector3(8.08f, 1.33f, -9.98f);
                Vector3 handle = Add(wallPoint, Scale(normal, TurretConsolePlacement.WallOffset));
                VanillaPlaceShipObject(new Vector3(0f, 0f, 0f), 0f, handle, yaw, out Vector3 root, out float rootYaw);
                Vector3 wallSnap = Add(root, TurretConsolePlacement.RotateYaw(TurretConsoleSpec.WallSnapLocal, rootYaw));
                AssertNear(wallPoint, wallSnap, 1e-4f, "wall offset: vanilla's wall placement must land WallSnap on the wall (yaw " + yaw + ")");

                Vector3 plate = new Vector3(3f, 1.4f, -2f);
                Vector3 placed = TurretConsolePlacement.HandlePosition(plate, yaw);
                VanillaPlaceShipObject(new Vector3(-6f, 0.3f, 4f), 150f, placed, yaw, out Vector3 placedRoot, out _);
                AssertNear(plate, placedRoot, 1e-4f,
                    "wall offset: vanilla's PlaceShipObject must return the plate the host placed through HandlePosition (yaw " + yaw + ")");
            }

            Check.Near(90f, TurretConsolePlacement.YawOf(new Vector3(1f, 0f, 0f)), 1e-4f, "wall offset: yaw 90 faces +X (Unity convention)");
            AssertNear(new Vector3(1f, 0f, 0f), TurretConsolePlacement.RotateYaw(new Vector3(0f, 0f, 1f), 90f), 1e-5f,
                "wall offset: RotateYaw(+Z, 90) is +X, as Quaternion.Euler(0, 90, 0) * forward");
        }

        // A layout change that moves the default takes a console still at the previous default along (the
        // battery's FollowMountIfHeld rule: default change > 1 mm / 0.1 deg, held within 1 cm / 0.5 deg).
        private static void FollowDefaultOnLayoutChange()
        {
            LayoutFrame(ShipLayoutType.Vanilla, out TurretConsoleDefaultFrame vanillaFrame);
            LayoutFrame(ShipLayoutType.WiderAndTwoStory, out TurretConsoleDefaultFrame combinedFrame);
            Vector3 oldDefault = vanillaFrame.UnsnappedLocal;
            float oldYaw = vanillaFrame.UnsnappedYaw;
            Vector3 newDefault = combinedFrame.UnsnappedLocal;
            float newYaw = combinedFrame.UnsnappedYaw;

            Check.Equal(TurretConsoleDefaultFollow.Follow,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, oldYaw, oldDefault, oldYaw, newDefault, newYaw),
                "follow: a console at the old default follows the new one");
            Check.Equal(TurretConsoleDefaultFollow.Follow,
                TurretConsolePlacement.ResolveDefaultFollow(Add(oldDefault, new Vector3(0.006f, 0f, -0.006f)), oldYaw + 0.4f, oldDefault, oldYaw,
                    newDefault, newYaw),
                "follow: a console within 1 cm / 0.5 deg of the old default is held there and follows");
            Check.Equal(TurretConsoleDefaultFollow.Follow,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, oldYaw + 359.8f, oldDefault, oldYaw, newDefault, newYaw),
                "follow: the held yaw compares wrapped (359.8 deg off is 0.2 deg off)");

            Vector3 playerPlaced = new Vector3(3.2f, 1.4f, -12.6f);
            Check.Equal(TurretConsoleDefaultFollow.Adopt,
                TurretConsolePlacement.ResolveDefaultFollow(playerPlaced, 90f, oldDefault, oldYaw, newDefault, newYaw),
                "follow: a console the player moved elsewhere stays");
            Check.Equal(TurretConsoleDefaultFollow.Adopt,
                TurretConsolePlacement.ResolveDefaultFollow(Add(oldDefault, new Vector3(0f, 0.011f, 0f)), oldYaw, oldDefault, oldYaw, newDefault, newYaw),
                "follow: 1.1 cm off the old default is a player's pose and stays");
            Check.Equal(TurretConsoleDefaultFollow.Adopt,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, oldYaw + 0.6f, oldDefault, oldYaw, newDefault, newYaw),
                "follow: 0.6 deg off the old default is a player's pose and stays");
            Check.Equal(TurretConsoleDefaultFollow.Adopt,
                TurretConsolePlacement.ResolveDefaultFollow(newDefault, newYaw, oldDefault, oldYaw, newDefault, newYaw),
                "follow: a console already at the new default needs no move");

            Check.Equal(TurretConsoleDefaultFollow.Unchanged,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, oldYaw, oldDefault, oldYaw, oldDefault, oldYaw),
                "follow: the same default is a no-op for a console at it");
            Check.Equal(TurretConsoleDefaultFollow.Unchanged,
                TurretConsolePlacement.ResolveDefaultFollow(playerPlaced, 90f, oldDefault, oldYaw, oldDefault, oldYaw),
                "follow: the same default is a no-op for a moved console");
            Check.Equal(TurretConsoleDefaultFollow.Unchanged,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, oldYaw, oldDefault, oldYaw, Add(oldDefault, new Vector3(0.0009f, 0f, 0f)),
                    oldYaw + 0.09f),
                "follow: a default that moved under 1 mm / 0.1 deg (probe noise) is no change");
            Check.Equal(TurretConsoleDefaultFollow.Unchanged,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, 179.95f, oldDefault, 179.95f, oldDefault, -179.98f),
                "follow: the default yaw compares wrapped (179.95 to -179.98 is 0.07 deg)");
            Check.Equal(TurretConsoleDefaultFollow.Follow,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, oldYaw, oldDefault, oldYaw, oldDefault, oldYaw + 0.2f),
                "follow: a default that only turned (0.2 deg) is a change");

            Check.That(TurretConsolePlacement.SameDefaultFrame(vanillaFrame,
                    new TurretConsoleDefaultFrame(ShipLayoutType.Vanilla, Add(oldDefault, new Vector3(0f, 0f, 0.0009f)), oldYaw + 0.09f)),
                "frame: the same layout with its mount under 1 mm / 0.1 deg off is the same frame (no re-probe)");
            Check.That(!TurretConsolePlacement.SameDefaultFrame(vanillaFrame, new TurretConsoleDefaultFrame(ShipLayoutType.TwoStory, oldDefault, oldYaw)),
                "frame: a layout change re-resolves the default even when the unsnapped mount stays (TwoStory keeps Vanilla's mount)");
            Check.That(!TurretConsolePlacement.SameDefaultFrame(vanillaFrame, combinedFrame),
                "frame: the combined hull's 5 m shift re-resolves the default");
            Check.That(!TurretConsolePlacement.SameDefaultFrame(vanillaFrame,
                    new TurretConsoleDefaultFrame(ShipLayoutType.Vanilla, Add(oldDefault, new Vector3(0.002f, 0f, 0f)), oldYaw)),
                "frame: a MonitorWall moved 2 mm re-resolves the default");
        }

        // Vanilla's PlaceShipObject (the model below) returns the root the host placed through HandlePosition:
        // each layout's default 2.42 m above its floor from any current pose, with the operator anchor (the
        // focused camera) at that height. Vanilla's own floor ghost (hit + yOffset) lands the root there too.
        private static void VanillaPlaceShipObjectLandsRootAtScreenHeight()
        {
            (Vector3 Position, float Yaw)[] currentPoses =
            {
                (new Vector3(0f, 0f, 0f), 0f),
                (new Vector3(-3.5f, 0.2f, 11f), 133f),
                (new Vector3(8.08f, -1.2f, -9.98f), -80f),
            };
            foreach (ShipLayoutType layout in Enum.GetValues(typeof(ShipLayoutType)))
            {
                float floor = FixtureFloorY(layout);
                Vector3 root = FixtureDefaultRoot(layout, floor, out float yaw);
                Vector3 placed = TurretConsolePlacement.HandlePosition(root, yaw);
                foreach ((Vector3 current, float currentYaw) in currentPoses)
                {
                    string label = layout + " (floor " + floor + "), from yaw " + currentYaw;
                    VanillaPlaceShipObject(current, currentYaw, placed, yaw, out Vector3 landed, out float landedYaw);
                    Check.Near(floor + RuleScreenHeight, landed.y, HeightTolerance, "vanilla place: the default root must land 2.42 m above the floor: " + label);
                    Check.Near(root.x, landed.x, 1e-4f, "vanilla place: the default root keeps its x: " + label);
                    Check.Near(root.z, landed.z, 1e-4f, "vanilla place: the default root keeps its z: " + label);
                    Check.Near(0f, TurretConsolePlacement.WrapDegrees(landedYaw - yaw), 1e-3f, "vanilla place: the default root keeps its yaw: " + label);
                    Vector3 anchor = Add(landed, TurretConsolePlacement.RotateYaw(TurretConsoleSpec.OperatorAnchorLocal, landedYaw));
                    Check.Near(landed.y, anchor.y, 1e-5f, "vanilla place: the operator anchor must sit at the root's screen height: " + label);
                }

                foreach (float ghostYaw in new[] { 0f, 90f, -150f })
                {
                    Vector3 ghost = new Vector3(root.x, floor + TurretConsolePlacement.HandleYOffset, root.z);
                    VanillaPlaceShipObject(currentPoses[1].Position, currentPoses[1].Yaw, ghost, ghostYaw, out Vector3 ghostRoot, out _);
                    Check.Near(floor + RuleScreenHeight, ghostRoot.y, HeightTolerance,
                        "vanilla place: a floor ghost (hit + yOffset) must land the root 2.42 m above that floor: " + layout + " yaw " + ghostYaw);
                }
            }
        }

        // The floor under a stand is the nearest ship-owned face that is neither furniture nor the console and
        // faces up (vanilla build mode's 45 degree floor test); with none, the root keeps the MonitorWall
        // height, never another hit's.
        private static void ShipFloorProbeIgnoresNonFloorHits()
        {
            var worldRock = new TurretConsoleFloorCandidate(0.15f, false, false, false, 1f);
            var cabinetTop = new TurretConsoleFloorCandidate(0.25f, true, true, false, 1f);
            var ownCollider = new TurretConsoleFloorCandidate(0.05f, true, false, true, 1f);
            var steepFace = new TurretConsoleFloorCandidate(0.35f, true, false, false, 0.3f);
            var shipFloor = new TurretConsoleFloorCandidate(0.55f, true, false, false, 1f);
            var lowerFloor = new TurretConsoleFloorCandidate(1.9f, true, false, false, 1f);

            TurretConsoleFloorCandidate[] hits = { worldRock, cabinetTop, ownCollider, steepFace, lowerFloor, shipFloor };
            Check.Equal(5, TurretConsolePlacement.SelectShipFloor(hits, hits.Length),
                "ship floor: nearer world, furniture, self and steep hits are passed over for the nearest ship floor");
            Array.Reverse(hits);
            Check.Equal(0, TurretConsolePlacement.SelectShipFloor(hits, hits.Length), "ship floor: the pick must not depend on the hit order");

            TurretConsoleFloorCandidate[] noFloor = { worldRock, cabinetTop, ownCollider, steepFace };
            Check.Equal(-1, TurretConsolePlacement.SelectShipFloor(noFloor, noFloor.Length), "ship floor: none when no hit is a ship floor");
            TurretConsoleFloorCandidate[] stale = { worldRock, steepFace, shipFloor };
            Check.Equal(-1, TurretConsolePlacement.SelectShipFloor(stale, 2), "ship floor: buffer entries past the hit count are never read");

            Check.That(TurretConsolePlacement.IsShipFloor(new TurretConsoleFloorCandidate(0.5f, true, false, false, (float)Math.Cos(44.0 * Math.PI / 180.0))),
                "ship floor: a face 44 deg off up is floor (vanilla's Angle < 45)");
            Check.That(!TurretConsolePlacement.IsShipFloor(new TurretConsoleFloorCandidate(0.5f, true, false, false, (float)Math.Cos(46.0 * Math.PI / 180.0))),
                "ship floor: a face 46 deg off up is not floor");

            LayoutFrame(ShipLayoutType.Vanilla, out TurretConsoleDefaultFrame frame);
            bool found = TurretConsolePlacement.SelectShipFloor(noFloor, noFloor.Length) >= 0;
            float nearestHitY = frame.UnsnappedLocal.y + TurretConsolePlacement.LevelProbeRise - worldRock.Distance;
            Check.Near(VanillaDefaultPlate.y, TurretConsolePlacement.ScreenHeight(frame.UnsnappedLocal.y, found, nearestHitY), HeightTolerance,
                "ship floor: with no ship floor the default root keeps the MonitorWall height (the Vanilla default's 2.383), not a hit's");
        }

        // A pose vanilla saved with the root at or under the floor (what the nearest-hit probe produced) goes
        // back to 2.42 m above the floor under its stand, X/Z and yaw kept.
        private static void SavedLowPoseIsRelevelled()
        {
            foreach (ShipLayoutType layout in Enum.GetValues(typeof(ShipLayoutType)))
            {
                float floor = FixtureFloorY(layout);
                LayoutFrame(layout, out TurretConsoleDefaultFrame frame);
                foreach (float yaw in new[] { 0f, 37f, -120f })
                foreach (float underFloor in new[] { 0f, 0.4f })
                {
                    string label = layout + " (floor " + floor + ") yaw " + yaw + ", root " + underFloor + " m under the floor";
                    Vector3 lowRoot = new Vector3(frame.UnsnappedLocal.x - 0.6f, floor - underFloor, frame.UnsnappedLocal.z + 0.9f);
                    Vector3 savedHandle = TurretConsolePlacement.HandlePosition(lowRoot, yaw);

                    Vector3 root = TurretConsolePlacement.RootFromHandle(savedHandle, yaw);
                    AssertNear(lowRoot, root, 1e-4f, "saved low pose: the saved handle must give back its root: " + label);
                    Vector3 origin = TurretConsolePlacement.LevelProbeOrigin(root, yaw);
                    Check.That(origin.y > floor, "saved low pose: the floor probe must start above the floor: " + label + " (origin y " + origin.y + ")");
                    Check.That(origin.y - (TurretConsolePlacement.LevelProbeRise + TurretConsoleSpec.StandProbeMetres) < floor,
                        "saved low pose: the floor probe must reach the floor: " + label);
                    Check.Near(TurretConsoleSpec.OperatorAnchorLocal.z, Distance2D(root, origin), 1e-4f,
                        "saved low pose: the floor probe must run under the operator stand: " + label);

                    Vector3 levelled = new Vector3(root.x, TurretConsolePlacement.ScreenHeight(frame.UnsnappedLocal.y, true, floor), root.z);
                    Check.Near(floor + RuleScreenHeight, levelled.y, HeightTolerance, "saved low pose: the levelled root sits 2.42 m above the floor: " + label);
                    Vector3 levelledOrigin = TurretConsolePlacement.LevelProbeOrigin(levelled, yaw);
                    Check.That(levelledOrigin.y - (TurretConsolePlacement.LevelProbeRise + TurretConsoleSpec.StandProbeMetres) <= floor - 1f,
                        "saved low pose: the floor probe from the levelled root (every later placement's) must reach 1 m under the floor: " + label);
                    VanillaPlaceShipObject(lowRoot, yaw, TurretConsolePlacement.HandlePosition(levelled, yaw), yaw, out Vector3 landed, out float landedYaw);
                    Check.Near(floor + RuleScreenHeight, landed.y, HeightTolerance, "saved low pose: vanilla must re-place the root 2.42 m above the floor: " + label);
                    Check.Near(lowRoot.x, landed.x, 1e-4f, "saved low pose: the saved x is kept: " + label);
                    Check.Near(lowRoot.z, landed.z, 1e-4f, "saved low pose: the saved z is kept: " + label);
                    Check.Near(0f, TurretConsolePlacement.WrapDegrees(landedYaw - yaw), 1e-3f, "saved low pose: the saved yaw is kept: " + label);
                }
            }
        }

        // Build mode mounts the back plate on the faced wall with the screen centre 2.42 m above the ship floor
        // wherever on the wall the camera looked, and vanilla's PlaceShipObject keeps it there.
        private static void BuildModeMountsAtScreenHeight()
        {
            foreach (ShipLayoutType layout in Enum.GetValues(typeof(ShipLayoutType)))
            {
                float floor = FixtureFloorY(layout);
                foreach (float yaw in new[] { 0f, 90f, -150f })
                foreach (float facedAbove in new[] { 0.05f, 1.0f, 2.4f, 3.0f })
                {
                    string label = layout + " (floor " + floor + ") yaw " + yaw + ", faced " + facedAbove + " m above the floor";
                    Vector3 normal = TurretConsolePlacement.RotateYaw(new Vector3(0f, 0f, 1f), yaw);
                    Vector3 faced = new Vector3(4.2f, floor + facedAbove, -7.3f);
                    Vector3 mounted = TurretConsolePlacement.MountOnWall(faced, floor);
                    Check.Near(floor + RuleScreenHeight, mounted.y, HeightTolerance,
                        "build mode: the mounted screen centre must sit 2.42 m above the floor whatever height was faced: " + label);
                    Check.Near(faced.x, mounted.x, 0f, "build mode: the mount keeps the faced x: " + label);
                    Check.Near(faced.z, mounted.z, 0f, "build mode: the mount keeps the faced z: " + label);

                    // The guard's wall confirm runs at the mounted height; the plate lands on its hit, height kept.
                    Check.That(TurretConsolePlacement.SnapToWall(mounted, yaw, true, new Vector3(faced.x, mounted.y, faced.z), normal,
                        out Vector3 plate, out float plateYaw), "build mode: the faced wall must take the plate: " + label);
                    VanillaPlaceShipObject(new Vector3(0f, 0f, 0f), 0f, TurretConsolePlacement.HandlePosition(plate, plateYaw), plateYaw,
                        out Vector3 landed, out _);
                    Check.Near(floor + RuleScreenHeight, landed.y, HeightTolerance, "build mode: vanilla must place the mounted root 2.42 m above the floor: " + label);

                    float probeOriginY = faced.y + TurretConsolePlacement.LevelProbeRise;
                    Check.That(probeOriginY > floor, "build mode: the guard's floor probe must start above the floor: " + label);
                }
            }
        }

        // A layout change that moves the floor keeps the screen height: the followed default and a console a
        // player put elsewhere (re-levelled in place, X/Z and yaw kept) both end 2.42 m above the new floor.
        // Vanilla to Wider raises the floor (ShipBoth's sits 0.105 m over the vanilla one); Wider to Vanilla lowers it.
        private static void LayoutFollowKeepsScreenHeight()
        {
            LayoutFollowKeepsScreenHeight(ShipLayoutType.Vanilla, ShipLayoutType.Wider);
            LayoutFollowKeepsScreenHeight(ShipLayoutType.Wider, ShipLayoutType.Vanilla);
        }

        private static void LayoutFollowKeepsScreenHeight(ShipLayoutType from, ShipLayoutType to)
        {
            float oldFloor = FixtureFloorY(from);
            float newFloor = FixtureFloorY(to);
            Check.That(Math.Abs(newFloor - oldFloor) > 0.1f, "layout follow: fixture: " + from + " to " + to + " must move the floor");
            LayoutFrame(to, out TurretConsoleDefaultFrame newFrame);
            Vector3 oldDefault = FixtureDefaultRoot(from, oldFloor, out float oldYaw);
            Vector3 newDefault = FixtureDefaultRoot(to, newFloor, out float newYaw);
            Check.Near(newFloor + RuleScreenHeight, newDefault.y, HeightTolerance,
                "layout follow: the new default must sit 2.42 m above the new floor: " + from + " to " + to);
            Check.Equal(TurretConsoleDefaultFollow.Follow,
                TurretConsolePlacement.ResolveDefaultFollow(oldDefault, oldYaw, oldDefault, oldYaw, newDefault, newYaw),
                "layout follow: a console at the old default follows: " + from + " to " + to);
            VanillaPlaceShipObject(oldDefault, oldYaw, TurretConsolePlacement.HandlePosition(newDefault, newYaw), newYaw, out Vector3 followed, out _);
            Check.Near(newFloor + RuleScreenHeight, followed.y, HeightTolerance,
                "layout follow: the followed console must land 2.42 m above the new floor: " + from + " to " + to);

            (Vector3 Root, float Yaw)[] playerPlaced =
            {
                (new Vector3(3.2f, oldFloor + RuleScreenHeight, -12.6f), 90f),
                (new Vector3(-1.1f, oldFloor + RuleScreenHeight, -4.4f), -150f),
            };
            foreach ((Vector3 held, float heldYaw) in playerPlaced)
            {
                string label = from + " to " + to + ", held at " + held + " yaw " + heldYaw;
                Check.Equal(TurretConsoleDefaultFollow.Adopt,
                    TurretConsolePlacement.ResolveDefaultFollow(held, heldYaw, oldDefault, oldYaw, newDefault, newYaw),
                    "layout follow: a console a player put elsewhere is adopted: " + label);
                Check.That(TurretConsolePlacement.TryEnforceScreenHeight(held, true, newFloor, out Vector3 enforced),
                    "layout follow: the layout-change re-level must move the adopted console to the new floor: " + label);
                Check.Near(newFloor + RuleScreenHeight, enforced.y, HeightTolerance,
                    "layout follow: the layout-change re-level must end 2.42 m above the new floor: " + label);
                Vector3 origin = TurretConsolePlacement.LevelProbeOrigin(held, heldYaw);
                Check.That(origin.y > newFloor && origin.y - (TurretConsolePlacement.LevelProbeRise + TurretConsoleSpec.StandProbeMetres) < newFloor,
                    "layout follow: the re-level probe must span the new floor: " + label);
                Vector3 relevelled = new Vector3(held.x, TurretConsolePlacement.ScreenHeight(newFrame.UnsnappedLocal.y, true, newFloor), held.z);
                Check.That(Math.Abs(relevelled.y - held.y) > TurretConsolePlacement.FollowDefaultMetres,
                    "layout follow: the floor moved more than the hold tolerance, so the adopted console is placed: " + label);
                VanillaPlaceShipObject(held, heldYaw, TurretConsolePlacement.HandlePosition(relevelled, heldYaw), heldYaw, out Vector3 landed, out float landedYaw);
                Check.Near(newFloor + RuleScreenHeight, landed.y, HeightTolerance, "layout follow: the adopted console must land 2.42 m above the new floor: " + label);
                Check.Near(held.x, landed.x, 1e-4f, "layout follow: the adopted console keeps its x: " + label);
                Check.Near(held.z, landed.z, 1e-4f, "layout follow: the adopted console keeps its z: " + label);
                Check.Near(0f, TurretConsolePlacement.WrapDegrees(landedYaw - heldYaw), 1e-3f, "layout follow: the adopted console keeps its yaw: " + label);
            }
        }

        // The console reads only the applied layout (ShipLayoutManager.CurrentLayout): a refit bought but not
        // applied leaves its default alone, and the applied one resolves once it holds for a second probe.
        private static void FollowWaitsForAppliedLayout()
        {
            TurretConsoleDefaultFrame vanilla = ChainFrame(ShipLayoutType.Vanilla);
            TurretConsoleDefaultFrame combined = ChainFrame(ShipLayoutType.WiderAndTwoStory);
            TurretConsoleDefaultFrame enforced = vanilla;
            TurretConsoleDefaultFrame lastSeen = vanilla;

            // A WiderAndTwoStory refit is bought but not applied: the applied layout stays Vanilla. The queued layout
            // is not an input; the console reads only ShipLayoutManager.CurrentLayout.
            foreach (int probe in new[] { 1, 2 })
            {
                Check.That(!TurretConsolePlacement.ShouldResolveDefault(ChainFrame(ShipLayoutType.Vanilla), ref lastSeen, enforced),
                    "applied layout: a queued refit must not move the console (probe " + probe + ")");
            }

            // The lever refit applies WiderAndTwoStory.
            Check.That(!TurretConsolePlacement.ShouldResolveDefault(combined, ref lastSeen, enforced),
                "applied layout: one unsettled probe must not resolve");
            Check.That(TurretConsolePlacement.ShouldResolveDefault(combined, ref lastSeen, enforced),
                "applied layout: the applied layout resolves once it holds for a probe");
            Check.Equal(TurretConsoleDefaultFollow.Follow,
                TurretConsolePlacement.ResolveDefaultFollow(vanilla.UnsnappedLocal, vanilla.UnsnappedYaw, vanilla.UnsnappedLocal, vanilla.UnsnappedYaw,
                    combined.UnsnappedLocal, combined.UnsnappedYaw),
                "applied layout: a console held at the Vanilla default follows the WiderAndTwoStory one");
            AssertNear(Add(vanilla.UnsnappedLocal, new Vector3(0f, 0f, -5f)), combined.UnsnappedLocal, 1e-4f,
                "applied layout: the WiderAndTwoStory default is the Vanilla one 5 m aft");

            enforced = combined;
            Check.That(!TurretConsolePlacement.ShouldResolveDefault(combined, ref lastSeen, enforced),
                "applied layout: the enforced default is not resolved again");
        }

        // Vanilla to TwoStory keeps the vanilla panel and changes only the layout: the default is still
        // re-resolved, so the floor re-level runs for the TwoStory hull.
        private static void LayoutOnlyChangeReresolvesDefault()
        {
            TurretConsoleDefaultFrame vanilla = ChainFrame(ShipLayoutType.Vanilla);
            TurretConsoleDefaultFrame twoStory = ChainFrame(ShipLayoutType.TwoStory);
            TurretConsoleDefaultFrame enforced = vanilla;
            TurretConsoleDefaultFrame lastSeen = vanilla;

            Check.Equal(ShipLayoutType.TwoStory, twoStory.Layout, "layout-only change: the frame carries the applied layout");
            AssertNear(vanilla.UnsnappedLocal, twoStory.UnsnappedLocal, 1e-4f, "layout-only change: TwoStory keeps the Vanilla panel");
            Check.Near(vanilla.UnsnappedYaw, twoStory.UnsnappedYaw, 1e-4f, "layout-only change: TwoStory keeps the Vanilla yaw");

            Check.That(!TurretConsolePlacement.ShouldResolveDefault(twoStory, ref lastSeen, enforced),
                "layout-only change: one unsettled probe must not resolve");
            Check.That(TurretConsolePlacement.ShouldResolveDefault(twoStory, ref lastSeen, enforced),
                "layout-only change: a layout-only change re-resolves the default so the floor re-level runs for the TwoStory hull");

            enforced = twoStory;
            Check.That(!TurretConsolePlacement.ShouldResolveDefault(twoStory, ref lastSeen, enforced),
                "layout-only change: the enforced default is not resolved again");
        }

        // After every vanilla PlaceShipObject on every peer the root ends 2.42 m above the ship floor under its
        // stand, X/Z kept, whatever handle vanilla placed: the host's default, the same vectors relayed to a
        // client, a stale save and a floor ghost. In a moved and turned elevator (scale 1, as HangarShip's).
        private static void PostPlaceEnforcementLevelsRootToScreenHeight()
        {
            var elevator = new ModelElevator(new Vector3(-12.5f, 3.25f, 40.75f), 30f, 1f);
            TurretConsoleElevatorFrame frame = FrameOf(elevator);
            foreach (ShipLayoutType layout in Enum.GetValues(typeof(ShipLayoutType)))
            {
                float floor = FixtureFloorY(layout);
                Vector3 root = FixtureDefaultRoot(layout, floor, out float yaw);
                // PlaceRootEverywhere's world pose: the handle through the frame helper, ship.rotation * Euler(0, yaw, 0).
                float placedYaw = elevator.YawDeg + yaw;
                Vector3 defaultHandle = TurretConsolePlacement.FromAutoParentOffset(frame, TurretConsolePlacement.HandlePosition(root, yaw));
                Vector3 staleRoot = new Vector3(root.x, floor + StaleScreenHeight, root.z);
                Vector3 underRoot = new Vector3(root.x - 0.6f, floor - 0.4f, root.z + 0.9f);
                Vector3 ghostOnFloor = TurretConsolePlacement.FromAutoParentOffset(frame,
                    new Vector3(root.x + 0.3f, floor + TurretConsolePlacement.HandleYOffset, root.z - 0.2f));
                Vector3 ghostOnLowerHit = TurretConsolePlacement.FromAutoParentOffset(frame,
                    new Vector3(root.x + 0.3f, floor - 0.25f + TurretConsolePlacement.HandleYOffset, root.z - 0.2f));
                (string Label, Vector3 Handle, float HandleYaw, Vector3 Current, bool Writes)[] paths =
                {
                    ("host default", defaultHandle, placedYaw, root, false),
                    ("client relayed default", defaultHandle, placedYaw, new Vector3(0f, 0f, 0f), false),
                    ("stale 1.45 m save", TurretConsolePlacement.FromAutoParentOffset(frame, TurretConsolePlacement.HandlePosition(staleRoot, yaw)),
                        placedYaw, new Vector3(0f, 0f, 0f), true),
                    ("save under the floor", TurretConsolePlacement.FromAutoParentOffset(frame, TurretConsolePlacement.HandlePosition(underRoot, yaw)),
                        placedYaw, root, true),
                    ("floor ghost on the stand floor", ghostOnFloor, elevator.YawDeg + 90f, root, false),
                    ("floor ghost on a hit 0.25 m lower", ghostOnLowerHit, elevator.YawDeg - 150f, new Vector3(0f, 0f, 0f), true),
                };

                foreach ((string pathLabel, Vector3 handle, float handleYaw, Vector3 current, bool writes) in paths)
                {
                    string label = layout + " (floor " + floor + "), " + pathLabel;
                    Vector3 currentWorld = ModelMoveToOffset(elevator, current);
                    VanillaPlaceShipObject(elevator, currentWorld, elevator.YawDeg + 133f, handle, handleYaw, out Vector3 offset, out float rotationYaw);
                    // The probe runs in the ship frame: the turned root's yaw less the elevator's.
                    bool found = ModelProbeFloorUnderStand(frame, offset, rotationYaw - elevator.YawDeg, floor, out float floorLocalY);
                    Check.That(found, "post-place: the stand probe must find the ship floor: " + label);

                    bool wrote = TurretConsolePlacement.TryEnforceScreenHeight(offset, found, floorLocalY, out Vector3 levelled);
                    Check.Equal(writes, wrote, "post-place: the enforcement writes only a root off the screen height: " + label);
                    Check.Near(floor + RuleScreenHeight, levelled.y, HeightTolerance, "post-place: the root must end 2.42 m above the ship floor: " + label);
                    Check.Near(offset.x, levelled.x, 0f, "post-place: vanilla's x is kept: " + label);
                    Check.Near(offset.z, levelled.z, 0f, "post-place: vanilla's z is kept: " + label);

                    Vector3 rootWorld = ModelMoveToOffset(elevator, levelled);
                    Vector3 floorWorld = TurretConsolePlacement.FromAutoParentOffset(frame, new Vector3(levelled.x, floor, levelled.z));
                    Check.Near(RuleScreenHeight, rootWorld.y - floorWorld.y, HeightTolerance,
                        "post-place: MoveToOffset must put the root 2.42 m (world) above the floor: " + label);

                    // The saved handle moves with the root; vanilla's next PlaceShipObject from it (a reload, a late
                    // joiner's sync) gives back the levelled root, with nothing more to write.
                    Vector3 movedHandle = Add(handle, Sub(rootWorld, ModelMoveToOffset(elevator, offset)));
                    VanillaPlaceShipObject(elevator, rootWorld, rotationYaw, movedHandle, handleYaw, out Vector3 replaced, out _);
                    AssertNear(levelled, replaced, 1e-3f, "post-place: the moved saved handle must give back the levelled root: " + label);
                    Check.That(!TurretConsolePlacement.TryEnforceScreenHeight(replaced, true, floorLocalY, out _),
                        "post-place: a placement from the moved saved handle writes nothing more: " + label);
                }

                // The host's default lands where the host meant it, in the AutoParentToShip frame.
                VanillaPlaceShipObject(elevator, ModelMoveToOffset(elevator, new Vector3(0f, 0f, 0f)), elevator.YawDeg, defaultHandle, placedYaw,
                    out Vector3 defaultOffset, out _);
                AssertNear(root, defaultOffset, 1e-3f, "post-place: vanilla must land the host's default root in the AutoParentToShip frame: " + layout);

                // No ship floor: vanilla's root is kept as it is.
                Vector3 staleOffset = new Vector3(staleRoot.x, staleRoot.y, staleRoot.z);
                Check.That(!TurretConsolePlacement.TryEnforceScreenHeight(staleOffset, false, 0f, out Vector3 kept),
                    "post-place: with no ship floor nothing is written: " + layout);
                AssertNear(staleOffset, kept, 0f, "post-place: with no ship floor vanilla's root is kept: " + layout);
            }
        }

        // The offset the frame helper produces is AutoParentToShip's own: vanilla's MoveToOffset (E.position +
        // E.rotation * offset, no scale) lands the root on the intended world point on a turned, scaled
        // elevator, where an InverseTransformPoint (scaled) offset misses, and heights stay metres.
        private static void PositionOffsetUsesAutoParentToShipFrame()
        {
            var elevator = new ModelElevator(new Vector3(12.5f, -3.25f, 40.75f), 37f, 1.25f);
            TurretConsoleElevatorFrame frame = FrameOf(elevator);
            Vector3[] targets = { new Vector3(14.2f, -0.8f, 37.9f), new Vector3(8.1f, 2.4f, 45.3f) };
            foreach (Vector3 target in targets)
            {
                string label = "target " + target;
                Vector3 offset = TurretConsolePlacement.ToAutoParentOffset(frame, target);
                AssertNear(target, ModelMoveToOffset(elevator, offset), 1e-4f,
                    "frame: the helper's offset, applied by vanilla's MoveToOffset, must land the root on the intended world point: " + label);
                AssertNear(ModelMoveToOffset(elevator, offset), TurretConsolePlacement.FromAutoParentOffset(frame, offset), 1e-4f,
                    "frame: FromAutoParentOffset must be vanilla's MoveToOffset: " + label);
                Vector3 scaledOffset = ModelInverseTransformPoint(elevator, target);
                Check.That(Distance3D(target, ModelMoveToOffset(elevator, scaledOffset)) > 0.1f,
                    "frame: control: an InverseTransformPoint offset applied by MoveToOffset misses the intended point: " + label);
            }

            // A root levelled through the helper sits 2.42 m (world) above the floor it read, scale or not.
            Vector3 floorWorld = new Vector3(13.0f, -3.2f, 38.4f);
            float floorLocalY = TurretConsolePlacement.ToAutoParentOffset(frame, floorWorld).y;
            Vector3 vanillaRoot = TurretConsolePlacement.ToAutoParentOffset(frame, new Vector3(13.0f, -1.0f, 38.4f));
            Check.That(TurretConsolePlacement.TryEnforceScreenHeight(vanillaRoot, true, floorLocalY, out Vector3 levelled),
                "frame: a root 2.2 m over the floor is levelled");
            Vector3 rootWorld = ModelMoveToOffset(elevator, levelled);
            Check.Near(floorWorld.y + RuleScreenHeight, rootWorld.y, HeightTolerance,
                "frame: the levelled root must sit 2.42 m (world) above the floor on a scaled elevator");
        }

        // The layout-change re-level fires once per change of the applied layout, after a physics step, with the
        // ship ready and the console free; the host leaves a console at its default to the staging's follow.
        private static void LayoutChangeRelevelsOnce()
        {
            var watch = default(TurretConsoleLayoutWatch);
            TurretConsolePlacement.NoteAppliedLayout(ref watch, ShipLayoutType.Vanilla, 10f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 10.02f, true, true),
                "layout re-level: the first layout seen is the baseline, not a change");
            TurretConsolePlacement.NoteAppliedLayout(ref watch, ShipLayoutType.Vanilla, 10.02f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 10.04f, true, true), "layout re-level: an unchanged layout does not re-level");

            TurretConsolePlacement.NoteAppliedLayout(ref watch, ShipLayoutType.Wider, 10.04f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 10.04f, true, true),
                "layout re-level: not before a physics step has synced the new hull");
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 10.06f, false, true), "layout re-level: it waits for the ship ready");
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 10.06f, true, false),
                "layout re-level: it waits while the console is held in build mode, sucked out, disabled or stored");
            TurretConsolePlacement.NoteAppliedLayout(ref watch, ShipLayoutType.Wider, 10.06f);
            Check.That(TurretConsolePlacement.TakeLayoutRelevel(ref watch, 10.08f, true, true),
                "layout re-level: the change re-levels once the hull is synced, the ship ready and the console free");
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 10.1f, true, true), "layout re-level: exactly once per change");

            TurretConsolePlacement.NoteAppliedLayout(ref watch, ShipLayoutType.TwoStory, 11f);
            TurretConsolePlacement.NoteAppliedLayout(ref watch, ShipLayoutType.WiderAndTwoStory, 11.02f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 11.02f, true, true),
                "layout re-level: a second change before the re-level waits for its own physics step");
            Check.That(TurretConsolePlacement.TakeLayoutRelevel(ref watch, 11.04f, true, true), "layout re-level: two quick changes re-level once");
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 11.06f, true, true), "layout re-level: and only once");

            // A late joiner's console levelled on the vanilla hull before its Wider hull arrived goes to ShipBoth's floor.
            float vanillaFloor = FixtureFloorY(ShipLayoutType.Vanilla);
            Vector3 wider = FixtureDefaultRoot(ShipLayoutType.Wider, vanillaFloor, out float widerYaw);
            Check.That(TurretConsolePlacement.TryEnforceScreenHeight(wider, true, WiderDefaultFloorY, out Vector3 relevelled),
                "layout re-level: a console levelled on the old hull's floor is re-levelled on the new one");
            Check.Near(WiderDefaultFloorY + RuleScreenHeight, relevelled.y, HeightTolerance, "layout re-level: it ends 2.42 m above the new floor");

            // Late join: the placement (AutoParentToShip.Awake's PlaceShipObject) seeds the watch with the layout it
            // levelled against; the replicated layout may apply before the console's first Update.
            var lateJoin = default(TurretConsoleLayoutWatch);
            TurretConsolePlacement.NoteAppliedLayout(ref lateJoin, ShipLayoutType.Vanilla, 20f);
            TurretConsolePlacement.NoteAppliedLayout(ref lateJoin, ShipLayoutType.Wider, 20.5f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref lateJoin, 20.5f, true, true),
                "layout re-level: a late joiner's first observation of another layout waits for a physics step");
            Check.That(TurretConsolePlacement.TakeLayoutRelevel(ref lateJoin, 20.52f, true, true),
                "layout re-level: a placement seeded with Vanilla and a first observation of Wider re-levels once");
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref lateJoin, 20.54f, true, true),
                "layout re-level: the late joiner's re-level fires exactly once");
            var sameLayout = default(TurretConsoleLayoutWatch);
            TurretConsolePlacement.NoteAppliedLayout(ref sameLayout, ShipLayoutType.Wider, 30f);
            TurretConsolePlacement.NoteAppliedLayout(ref sameLayout, ShipLayoutType.Wider, 30.5f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref sameLayout, 30.52f, true, true),
                "layout re-level: a placement seeded with the layout the first Update sees does not re-level");

            // The host's skip is the follow's own test against the follow's cached default.
            Check.That(TurretConsolePlacement.LayoutRelevelLeftToFollow(true, true, wider, widerYaw, wider, widerYaw),
                "layout re-level: the host leaves a console at the follow's default to the staging's follow");
            Check.That(!TurretConsolePlacement.LayoutRelevelLeftToFollow(false, true, wider, widerYaw, wider, widerYaw),
                "layout re-level: a client has no follow and re-levels in place");
            Check.That(!TurretConsolePlacement.LayoutRelevelLeftToFollow(true, false, wider, widerYaw, wider, widerYaw),
                "layout re-level: with no follow default for this ship the host re-levels in place");
            Check.That(!TurretConsolePlacement.LayoutRelevelLeftToFollow(true, true, Add(wider, new Vector3(0.3f, 0f, 0f)), widerYaw, wider, widerYaw),
                "layout re-level: the host re-levels a console a player moved off the default");
            // A refit adopted a customised console: the follow's default advanced to the new layout's while the
            // console (and AutoParentToShip.startingPosition) stay at the first default.
            Vector3 firstDefault = FixtureDefaultRoot(ShipLayoutType.Vanilla, vanillaFloor, out float firstYaw);
            Check.That(TurretConsolePlacement.ResolveDefaultFollow(Add(firstDefault, new Vector3(0f, 0f, 0.3f)), firstYaw, firstDefault, firstYaw, wider,
                    widerYaw) == TurretConsoleDefaultFollow.Adopt, "layout re-level: fixture: the follow adopts a customised console");
            Check.That(!TurretConsolePlacement.LayoutRelevelLeftToFollow(true, true, firstDefault, firstYaw, wider, widerYaw),
                "layout re-level: a console at the first default is not the follow's once its default advanced; the host re-levels it");
            Check.That(TurretConsolePlacement.ResolveDefaultFollow(wider, widerYaw, wider, widerYaw, newDefault: firstDefault, newDefaultYawDeg: firstYaw) ==
                    TurretConsoleDefaultFollow.Follow,
                "layout re-level: a console the skip leaves at the follow's default is one the follow moves");
        }

        // A console saved untouched at the pre-F9 default (base 1aba81cb: panel C beside Cube.001, the two-story hulls
        // 5 m aft), under any layout, takes the current default; a pose off it, or one a player moved, is kept.
        private static void LegacyDefaultSaveTakesNewDefault()
        {
            // The base default roots (FurnitureChecks' PanelCPlate at base), X/Z and yaw.
            (Vector3 Root, float Yaw)[] legacy =
            {
                (new Vector3(8.080f, 1.404f, -9.982f), 0f),
                (new Vector3(8.080f, 1.404f, -14.982f), 0f),
            };
            float[] heights = { 1.404f, VanillaDefaultFloorY + StaleScreenHeight, VanillaDefaultFloorY + RuleScreenHeight, -0.4f };
            foreach ((Vector3 root, float yaw) in legacy)
            foreach (float height in heights)
            {
                string label = "legacy root " + root + " at height " + height;
                Vector3 saved = new Vector3(root.x, height, root.z);
                Check.That(TurretConsolePlacement.IsLegacyDefaultPose(saved, yaw), "legacy default: a save at the pre-F9 default matches: " + label);
                Check.That(TurretConsolePlacement.IsLegacyDefaultPose(Add(saved, new Vector3(0.02f, 0f, -0.02f)), yaw + 0.5f),
                    "legacy default: the live-wall snap's few centimetres still match: " + label);
                Check.That(!TurretConsolePlacement.IsLegacyDefaultPose(Add(saved, new Vector3(0.2f, 0f, 0f)), yaw),
                    "legacy default: a save 0.2 m along the wall is a player's and is kept: " + label);
                Check.That(!TurretConsolePlacement.IsLegacyDefaultPose(Add(saved, new Vector3(0f, 0f, 0.2f)), yaw),
                    "legacy default: a save 0.2 m out from the wall is a player's and is kept: " + label);
                Check.That(!TurretConsolePlacement.IsLegacyDefaultPose(saved, yaw + 3f), "legacy default: a save turned 3 deg is a player's and is kept: " + label);
            }

            // Every layout's current default and a pose a player moved elsewhere are kept as saved (no loop back).
            foreach (ShipLayoutType layout in Enum.GetValues(typeof(ShipLayoutType)))
            {
                Vector3 current = FixtureDefaultRoot(layout, FixtureFloorY(layout), out float currentYaw);
                Check.That(!TurretConsolePlacement.IsLegacyDefaultPose(current, currentYaw),
                    "legacy default: the current " + layout + " default is not a pre-F9 default");
            }

            Check.That(!TurretConsolePlacement.IsLegacyDefaultPose(new Vector3(3.2f, 2.38f, -12.6f), 90f),
                "legacy default: a console a player moved to another wall is kept");
        }

        // The console's default frame for a Wider hull of each side, through the production face and fixture layout.
        private static TurretConsoleDefaultFrame SideFrame(WiderShipSide side)
        {
            return ChainFrame(WiderShipSideRules.FixtureLayout(ShipLayoutType.Wider, side, TurretConsolePlacement.DefaultFace));
        }

        // #1904 S2: the console stands on the -Z (Left) face beside the Terminal. Left-only and Both extend it and take
        // the Wider slanted wall; Right-only leaves it where vanilla has it and keeps the Vanilla panel.
        private static void DefaultFrameFollowsConsoleFace()
        {
            Check.Equal(HullFace.Left, TurretConsolePlacement.DefaultFace, "console face: the console stands on the -Z (Left) face");
            foreach (WiderShipSide side in new[] { WiderShipSide.Left, WiderShipSide.Both })
            {
                TurretConsoleDefaultFrame frame = SideFrame(side);
                Check.Equal(ShipLayoutType.Wider, frame.Layout, "console face: Wider " + side + " keys the Wider default");
                AssertNear(WiderDefaultPlate, frame.UnsnappedLocal, PoseTolerance, "console face: Wider " + side + " takes the slanted wall beside the Terminal");
                Check.Near(WiderDefaultYaw, frame.UnsnappedYaw, 0.1f, "console face: Wider " + side + " faces out of the slanted wall");
            }

            TurretConsoleDefaultFrame right = SideFrame(WiderShipSide.Right);
            Check.Equal(ShipLayoutType.Vanilla, right.Layout, "console face: Wider Right keys the Vanilla default");
            AssertNear(VanillaDefaultPlate, right.UnsnappedLocal, PoseTolerance, "console face: Wider Right keeps the vanilla back-wall panel");
            Check.Near(VanillaDefaultYaw, right.UnsnappedYaw, 0.1f, "console face: Wider Right keeps the Vanilla yaw");
        }

        // #1904 S2: Vanilla to a Right-only Wider hull leaves the console's face alone, so its default never moves; a
        // Left-only hull moves it once the frame holds for a second probe.
        private static void FollowIgnoresWiderOffConsoleFace()
        {
            TurretConsoleDefaultFrame vanilla = ChainFrame(ShipLayoutType.Vanilla);
            TurretConsoleDefaultFrame enforced = vanilla;
            TurretConsoleDefaultFrame lastSeen = vanilla;
            foreach (int probe in new[] { 1, 2, 3 })
            {
                Check.That(!TurretConsolePlacement.ShouldResolveDefault(SideFrame(WiderShipSide.Right), ref lastSeen, enforced),
                    "console face: a Right-only Wider hull must not move the console (probe " + probe + ")");
            }

            TurretConsoleDefaultFrame left = SideFrame(WiderShipSide.Left);
            Check.That(!TurretConsolePlacement.ShouldResolveDefault(left, ref lastSeen, enforced),
                "console face: one unsettled Left-only probe must not resolve");
            Check.That(TurretConsolePlacement.ShouldResolveDefault(left, ref lastSeen, enforced),
                "console face: the Left-only default resolves once it holds for a probe");
            Check.Equal(TurretConsoleDefaultFollow.Follow,
                TurretConsolePlacement.ResolveDefaultFollow(vanilla.UnsnappedLocal, vanilla.UnsnappedYaw, vanilla.UnsnappedLocal, vanilla.UnsnappedYaw,
                    left.UnsnappedLocal, left.UnsnappedYaw),
                "console face: a console held at the Vanilla default follows the Left-only Wider one");
        }

        // #1904 S2: the re-level watch sees the console's fixture layout, so a Right-only Wider hull is no change for it
        // and a Left-only one re-levels once.
        private static void RelevelArmsOnlyForConsoleFace()
        {
            var watch = default(TurretConsoleLayoutWatch);
            TurretConsolePlacement.NoteAppliedLayout(ref watch, ShipLayoutType.Vanilla, 40f);
            TurretConsolePlacement.NoteAppliedLayout(ref watch, SideFrame(WiderShipSide.Right).Layout, 40.02f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 40.06f, true, true),
                "console face: a Right-only Wider hull does not re-level the console");
            TurretConsolePlacement.NoteAppliedLayout(ref watch, SideFrame(WiderShipSide.Left).Layout, 41f);
            Check.That(TurretConsolePlacement.TakeLayoutRelevel(ref watch, 41.02f, true, true),
                "console face: a Left-only Wider hull re-levels once its hull is synced");
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 41.04f, true, true), "console face: and only once");
            TurretConsolePlacement.NoteAppliedLayout(ref watch, SideFrame(WiderShipSide.Both).Layout, 42f);
            Check.That(!TurretConsolePlacement.TakeLayoutRelevel(ref watch, 42.04f, true, true),
                "console face: Left-only to Both keeps the console's Wider layout and does not re-level");
        }

        private static void LayoutFrame(ShipLayoutType layout, out TurretConsoleDefaultFrame frame)
        {
            frame = TurretConsolePlacement.ComputeDefaultFrame(layout, TurretConsoleSpec.VanillaMonitorWallPosition,
                TurretConsoleSpec.VanillaMonitorWallYawDeg, TurretConsoleSpec.VanillaMonitorWallScale);
        }

        // A layout's default frame on R42's fixture chain: HangarShip -> ShipModels2b -> MonitorWall.
        private static TurretConsoleDefaultFrame ChainFrame(ShipLayoutType layout)
        {
            Vector3 wallFromChain = Add(ShipModels2bLocal, TurretConsolePlacement.RotateYaw(MonitorWallLocal, ShipModels2bYaw));
            float wallYawFromChain = ShipModels2bYaw + MonitorWallLocalYaw;
            return TurretConsolePlacement.ComputeDefaultFrame(layout, wallFromChain, wallYawFromChain, MonitorWallScale);
        }

        // The ship floor under each layout's default stand, measured by the sweep: ShipBoth's for Wider, the vanilla
        // floor (and the 2-story hulls', the same height) otherwise.
        private static float FixtureFloorY(ShipLayoutType layout)
        {
            return layout == ShipLayoutType.Wider ? WiderDefaultFloorY : VanillaDefaultFloorY;
        }

        // A layout's default root on the fixture's MonitorWall, levelled 2.42 m above the given floor.
        private static Vector3 FixtureDefaultRoot(ShipLayoutType layout, float floorY, out float yaw)
        {
            LayoutFrame(layout, out TurretConsoleDefaultFrame frame);
            yaw = frame.UnsnappedYaw;
            Vector3 unsnapped = frame.UnsnappedLocal;
            return new Vector3(unsnapped.x, TurretConsolePlacement.ScreenHeight(unsnapped.y, true, floorY), unsnapped.z);
        }

        // ShipBuildModeManager.PlaceShipObject (ShipBuildModeManager.cs:578-601), yaw-only, in the elevator's world:
        // q2 = Euler(placementRotation) * Inverse(mainMesh.rotation) turns the root in place (its children turn with
        // it); then positionOffset = elevatorTransform.InverseTransformPoint(placed + (root - mainMesh) + (mainMesh -
        // collider)), read after the turn, and rotationOffset is the turned root's world rotation.
        private static void VanillaPlaceShipObject(ModelElevator elevator, Vector3 rootWorld, float rootWorldYaw, Vector3 placedWorld, float placedWorldYaw,
            out Vector3 positionOffset, out float rotationOffsetYaw)
        {
            // The mainMesh proxy has identity local rotation.
            float mainMeshYaw = rootWorldYaw;
            float q2 = placedWorldYaw - mainMeshYaw;
            float turnedRootYaw = q2 + rootWorldYaw;
            Vector3 mainMesh = Add(rootWorld, TurretConsolePlacement.RotateYaw(MainMeshChildLocal, turnedRootYaw));
            Vector3 collider = Add(rootWorld, TurretConsolePlacement.RotateYaw(HandleChildLocal, turnedRootYaw));
            Vector3 target = Add(Add(placedWorld, Sub(rootWorld, mainMesh)), Sub(mainMesh, collider));
            positionOffset = ModelInverseTransformPoint(elevator, target);
            rotationOffsetYaw = TurretConsolePlacement.WrapDegrees(turnedRootYaw);
        }

        // The same with the ship frame as the world.
        private static void VanillaPlaceShipObject(Vector3 rootPosition, float rootYaw, Vector3 placed, float placedYaw,
            out Vector3 positionOffset, out float rotationOffsetYaw)
        {
            VanillaPlaceShipObject(ShipAsWorld, rootPosition, rootYaw, placed, placedYaw, out positionOffset, out rotationOffsetYaw);
        }

        // The elevator (StartOfRound.elevatorTransform) the vanilla model runs in: world position, yaw, uniform scale.
        private readonly struct ModelElevator
        {
            internal readonly Vector3 Position;
            internal readonly float YawDeg;
            internal readonly float Scale;

            internal ModelElevator(Vector3 position, float yawDeg, float scale)
            {
                Position = position;
                YawDeg = yawDeg;
                Scale = scale;
            }
        }

        // What TurretConsoleFurnitureRegistry.ElevatorFrame reads off the elevator's Transform.
        private static TurretConsoleElevatorFrame FrameOf(ModelElevator elevator)
        {
            return new TurretConsoleElevatorFrame(elevator.Position, TurretConsolePlacement.RotateYaw(new Vector3(1f, 0f, 0f), elevator.YawDeg),
                new Vector3(0f, 1f, 0f), TurretConsolePlacement.RotateYaw(new Vector3(0f, 0f, 1f), elevator.YawDeg),
                new Vector3(elevator.Scale, elevator.Scale, elevator.Scale));
        }

        // AutoParentToShip.MoveToOffset (AutoParentToShip.cs:95-103): E.position + E.rotation * positionOffset, no scale.
        private static Vector3 ModelMoveToOffset(ModelElevator elevator, Vector3 offset)
        {
            return Add(elevator.Position, TurretConsolePlacement.RotateYaw(offset, elevator.YawDeg));
        }

        // Transform.InverseTransformPoint of the elevator: Inverse(E.rotation) * (world - E.position) / lossyScale.
        private static Vector3 ModelInverseTransformPoint(ModelElevator elevator, Vector3 world)
        {
            return Scale(TurretConsolePlacement.RotateYaw(Sub(world, elevator.Position), -elevator.YawDeg), 1f / elevator.Scale);
        }

        // TurretConsoleFurnitureRegistry.TryProbeFloorUnderStand over a flat ship floor at floorLocalY: the ray from
        // LevelProbeOrigin down LevelProbeRise + StandProbeMetres along -E.up, its hit read back through the helper.
        private static bool ModelProbeFloorUnderStand(TurretConsoleElevatorFrame frame, Vector3 rootLocal, float rootYaw, float floorLocalY,
            out float hitLocalY)
        {
            Vector3 origin = TurretConsolePlacement.LevelProbeOrigin(rootLocal, rootYaw);
            float reach = TurretConsolePlacement.LevelProbeRise + TurretConsoleSpec.StandProbeMetres;
            bool found = origin.y >= floorLocalY && origin.y - reach <= floorLocalY;
            Vector3 hitWorld = TurretConsolePlacement.FromAutoParentOffset(frame, new Vector3(origin.x, floorLocalY, origin.z));
            hitLocalY = found ? TurretConsolePlacement.ToAutoParentOffset(frame, hitWorld).y : 0f;
            return found;
        }

        private static Vector3 Add(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);

        private static Vector3 Sub(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);

        private static Vector3 Scale(Vector3 v, float s) => new Vector3(v.x * s, v.y * s, v.z * s);

        private static float Distance2D(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static float Distance3D(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dy = a.y - b.y;
            float dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance, string message)
        {
            if (Math.Abs(expected.x - actual.x) > tolerance || Math.Abs(expected.y - actual.y) > tolerance || Math.Abs(expected.z - actual.z) > tolerance)
                throw new CheckFailedException(message + " (expected " + expected + ", got " + actual + ")");
        }
    }
}
