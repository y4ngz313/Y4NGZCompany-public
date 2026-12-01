using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1560 S7: row R19, the mount's idempotent lifecycle (per ship root and layout). #1760 W14-D rows R1-R2: one refit
    // level builds and tears down both wall guns together, at the P16 / S7 mounts of every layout.
    internal static class MountChecks
    {
        private static readonly ShipLayoutType[] AllLayouts =
        {
            ShipLayoutType.Vanilla, ShipLayoutType.Wider, ShipLayoutType.TwoStory, ShipLayoutType.WiderAndTwoStory,
        };

        internal static void Lifecycle()
        {
            var lifecycle = new TurretMountLifecycle();
            var rootA = new object();
            var rootB = new object();
            var builder = new RigBuilder();
            Func<TurretSide, ITurretMountRig> resolve = builder.Resolve;
            int teardowns = 0;
            Action teardown = () => teardowns++;

            lifecycle.Apply(1, rootA, 0, resolve, teardown);
            lifecycle.Apply(1, rootA, 0, resolve, teardown);
            Check.Equal(2, builder.Resolves, "Apply(1) twice on the same root must resolve each gun's rig once");
            Check.Equal(1, lifecycle.Level, "resolved rigs must hold level 1");
            Check.That(ReferenceEquals(lifecycle.Rig(TurretSide.Port), builder.Last[TurretSide.Port]), "the lifecycle must hold the port rig the resolver returned");
            Check.That(ReferenceEquals(lifecycle.Rig(TurretSide.Starboard), builder.Last[TurretSide.Starboard]), "the lifecycle must hold the starboard rig the resolver returned");
            Check.Equal(0, teardowns, "an idempotent second Apply(1) must not tear anything down");
            FakeRig firstPort = builder.Last[TurretSide.Port];
            FakeRig firstStarboard = builder.Last[TurretSide.Starboard];

            lifecycle.Apply(0, rootA, 0, resolve, teardown);
            Check.Equal(1, firstPort.Destroyed, "Apply(0) must destroy the port rig exactly once");
            Check.Equal(1, firstStarboard.Destroyed, "Apply(0) must destroy the starboard rig exactly once");
            Check.Equal(1, teardowns, "Apply(0) must call the teardown exactly once for the pair");
            Check.Equal(0, lifecycle.Level, "Apply(0) must leave level 0");
            Check.That(lifecycle.Rig(TurretSide.Port) == null && lifecycle.Rig(TurretSide.Starboard) == null, "Apply(0) must drop both rigs");
            lifecycle.Apply(0, rootA, 0, resolve, teardown);
            Check.Equal(1, teardowns, "a second Apply(0) must not tear down again");
            Check.Equal(1, firstPort.Destroyed, "a second Apply(0) must not destroy again");

            lifecycle.Apply(1, rootA, 0, resolve, teardown);
            Check.Equal(4, builder.Resolves, "Apply(1) after level 0 must resolve both rigs again");
            FakeRig secondPort = builder.Last[TurretSide.Port];
            FakeRig secondStarboard = builder.Last[TurretSide.Starboard];
            lifecycle.Apply(1, rootB, 0, resolve, teardown);
            Check.Equal(6, builder.Resolves, "Apply(1) with a new root (layout rebuild) must re-resolve both rigs");
            Check.Equal(1, secondPort.Destroyed, "re-resolving on a new root must destroy the old port rig");
            Check.Equal(1, secondStarboard.Destroyed, "re-resolving on a new root must destroy the old starboard rig");
            Check.Equal(2, teardowns, "re-resolving on a new root must call the teardown once for the old pair");
            Check.Equal(1, lifecycle.Level, "the rebuilt mounts must hold level 1");

            var failing = new TurretMountLifecycle();
            failing.Apply(1, rootA, 0, side => null, teardown);
            Check.Equal(0, failing.Level, "a resolver returning null must leave level 0");
            Check.That(failing.Rig(TurretSide.Port) == null && failing.Rig(TurretSide.Starboard) == null, "a resolver returning null must leave no rig");

            var noRoot = new TurretMountLifecycle();
            noRoot.Apply(1, rootA, 0, resolve, teardown);
            noRoot.Apply(1, null, 0, resolve, teardown);
            Check.Equal(0, noRoot.Level, "a missing root key must tear the mounts down to level 0");
            Check.That(noRoot.Rig(TurretSide.Port) == null && noRoot.Rig(TurretSide.Starboard) == null, "a missing root key must drop both rigs");
        }

        // #1760 W14-D R1: both wall guns stand at the contract mounts (P16 port, S7 starboard) on every layout, built from one
        // refit level; a re-apply keeps them and a layout change rebuilds both exactly once. #1760 W14-F: the root is the wall
        // plate on the hull face, and the pitch pivot keeps W14-E's height 3.30. The starboard gun mirrors the port gun.
        internal static void BothGunsMountPerLayout()
        {
            var expectedPortZ = new Dictionary<ShipLayoutType, float>
            {
                [ShipLayoutType.Vanilla] = -2.78f, [ShipLayoutType.Wider] = -2.78f,
                [ShipLayoutType.TwoStory] = -0.78f, [ShipLayoutType.WiderAndTwoStory] = 2.22f,
            };
            var expectedStarboardZ = new Dictionary<ShipLayoutType, float>
            {
                [ShipLayoutType.Vanilla] = -10.51f, [ShipLayoutType.Wider] = -10.51f,
                [ShipLayoutType.TwoStory] = -10.51f, [ShipLayoutType.WiderAndTwoStory] = -15.51f,
            };
            float pitchPivotAboveRoot = StandInY(ShipTurretRigContract.YawPivotPath) + StandInY(ShipTurretRigContract.PitchPivotPath);
            Check.Near(0.64f, pitchPivotAboveRoot, 1e-4f, "the stand-in's pitch pivot sits 0.64 above the plate centre, as the W14-F bracket's");

            foreach (ShipLayoutType layout in AllLayouts)
            {
                TurretWallPose port = TurretWallMount.Get(TurretSide.Port, layout);
                TurretWallPose starboard = TurretWallMount.Get(TurretSide.Starboard, layout);
                AssertPose(7.00f, 2.66f, expectedPortZ[layout], 0f, port, layout + " port (P16)");
                AssertPose(7.00f, 2.66f, expectedStarboardZ[layout], 180f, starboard, layout + " starboard (S7)");
                Check.Near(3.30f, port.Y + pitchPivotAboveRoot, 1e-4f, layout + ": the port pitch pivot must stay 3.30 up");
                Check.Near(port.X, starboard.X, 0f, layout + ": the starboard gun mirrors the port gun's X");
                Check.Near(port.Y, starboard.Y, 0f, layout + ": the starboard gun mirrors the port gun's height");
                Check.Near(180f, starboard.YawDeg - port.YawDeg, 0f, layout + ": the starboard mount is the port mount turned 180");
                Check.That(port.Z > starboard.Z, layout + ": the port mount must be on the +Z side of the starboard mount");
            }

            foreach (ShipLayoutType undefined in new[] { (ShipLayoutType)99, (ShipLayoutType)(-1) })
            {
                AssertSamePose(TurretWallMount.Get(TurretSide.Port, ShipLayoutType.Vanilla),
                    TurretWallMount.Get(TurretSide.Port, undefined), "an undefined layout's port mount must read as Vanilla");
                AssertSamePose(TurretWallMount.Get(TurretSide.Starboard, ShipLayoutType.Vanilla),
                    TurretWallMount.Get(TurretSide.Starboard, undefined), "an undefined layout's starboard mount must read as Vanilla");
            }

            var lifecycle = new TurretMountLifecycle();
            var root = new object();
            var builder = new RigBuilder();
            int teardowns = 0;
            FakeRig previousPort = null;
            FakeRig previousStarboard = null;
            foreach (ShipLayoutType layout in AllLayouts)
            {
                int resolvesBefore = builder.Resolves;
                int teardownsBefore = teardowns;
                lifecycle.Apply(1, root, (int)layout, builder.Resolve, () => teardowns++);
                Check.Equal(resolvesBefore + 2, builder.Resolves, layout + ": one refit level must build exactly both guns");
                Check.Equal(TurretSide.Port + "," + TurretSide.Starboard, builder.LastPair(), layout + ": the resolver must be asked for port, then starboard");
                Check.Equal(1, lifecycle.Level, layout + ": both rigs standing must hold the level");
                Check.That(lifecycle.Rig(TurretSide.Port).IsAlive && lifecycle.Rig(TurretSide.Starboard).IsAlive, layout + ": both rigs must be live");
                if (previousPort != null)
                {
                    Check.Equal(teardownsBefore + 1, teardowns, layout + ": the layout change must tear the old pair down exactly once");
                    Check.Equal(1, previousPort.Destroyed, layout + ": the layout change must destroy the old port rig exactly once");
                    Check.Equal(1, previousStarboard.Destroyed, layout + ": the layout change must destroy the old starboard rig exactly once");
                }

                FakeRig standingPort = builder.Last[TurretSide.Port];
                FakeRig standingStarboard = builder.Last[TurretSide.Starboard];
                lifecycle.Apply(1, root, (int)layout, builder.Resolve, () => teardowns++);
                Check.Equal(resolvesBefore + 2, builder.Resolves, layout + ": re-applying the same layout must keep both rigs");
                Check.Equal(0, standingPort.Destroyed + standingStarboard.Destroyed, layout + ": re-applying the same layout must destroy nothing");
                previousPort = standingPort;
                previousStarboard = standingStarboard;
            }
        }

        // #1760 W14-D R2: one dead gun, level 0 or a lost root tears the pair down once; a half-built pair is destroyed
        // without the teardown callback (nothing was spawned on it).
        internal static void OneDeadGunOrHalfBuiltPairTearsDownBoth()
        {
            var root = new object();
            var builder = new RigBuilder();
            int teardowns = 0;
            Action teardown = () => teardowns++;

            var lifecycle = new TurretMountLifecycle();
            lifecycle.Apply(1, root, 0, builder.Resolve, teardown);
            FakeRig livePort = builder.Last[TurretSide.Port];
            FakeRig deadStarboard = builder.Last[TurretSide.Starboard];
            deadStarboard.Alive = false;
            lifecycle.Apply(1, root, 0, builder.Resolve, teardown);
            Check.Equal(1, teardowns, "one dead gun must tear the pair down exactly once");
            Check.Equal(1, livePort.Destroyed, "one dead gun must also destroy the live gun exactly once");
            Check.Equal(4, builder.Resolves, "one dead gun must rebuild both guns");
            Check.That(lifecycle.Rig(TurretSide.Port).IsAlive && lifecycle.Rig(TurretSide.Starboard).IsAlive, "the rebuilt pair must be live");

            FakeRig port = builder.Last[TurretSide.Port];
            FakeRig starboard = builder.Last[TurretSide.Starboard];
            lifecycle.Apply(1, new object(), 0, builder.Resolve, teardown);
            Check.Equal(2, teardowns, "a new ship root must tear the pair down exactly once");
            Check.Equal(1, port.Destroyed, "a new ship root must destroy the port rig exactly once");
            Check.Equal(1, starboard.Destroyed, "a new ship root must destroy the starboard rig exactly once");

            lifecycle.Apply(0, root, 0, builder.Resolve, teardown);
            Check.Equal(3, teardowns, "level 0 must tear the pair down exactly once");
            Check.Equal(0, lifecycle.Level, "level 0 must leave level 0");

            var halfBuilt = new TurretMountLifecycle();
            FakeRig orphan = null;
            int halfTeardowns = 0;
            halfBuilt.Apply(1, root, 0, side =>
            {
                if (side == TurretSide.Starboard)
                    return null;
                orphan = new FakeRig();
                return orphan;
            }, () => halfTeardowns++);
            Check.Equal(0, halfBuilt.Level, "a pair whose starboard rig fails must leave level 0");
            Check.That(orphan != null, "setup: the port rig was built first");
            Check.Equal(1, orphan.Destroyed, "the half-built pair's port rig must be destroyed exactly once");
            Check.Equal(0, halfTeardowns, "a half-built pair must be destroyed without the teardown callback (OnDespawn)");
            Check.That(halfBuilt.Rig(TurretSide.Port) == null && halfBuilt.Rig(TurretSide.Starboard) == null, "a half-built pair must leave no rig");

            halfBuilt.Apply(1, root, 0, builder.Resolve, () => halfTeardowns++);
            Check.Equal(1, halfBuilt.Level, "the next pass after a half-built pair must build both guns");
            Check.Equal(0, halfTeardowns, "building after a half-built pair must not run the teardown callback");
        }

        private static void AssertPose(float x, float y, float z, float yaw, TurretWallPose pose, string label)
        {
            Check.Near(x, pose.X, 1e-4f, label + " X");
            Check.Near(y, pose.Y, 1e-4f, label + " mount Y");
            Check.Near(z, pose.Z, 1e-4f, label + " Z");
            Check.Near(yaw, pose.YawDeg, 1e-4f, label + " yaw");
        }

        private static void AssertSamePose(TurretWallPose expected, TurretWallPose actual, string label)
        {
            AssertPose(expected.X, expected.Y, expected.Z, expected.YawDeg, actual, label);
        }

        private static float StandInY(string path)
        {
            foreach (ShipTurretRigContract.FallbackPart part in ShipTurretRigContract.FallbackParts)
            {
                if (part.Path == path)
                    return part.PosY;
            }

            Check.That(false, "the stand-in has no " + path);
            return 0f;
        }

        // Builds a fresh rig per resolve and remembers the last rig and order per side.
        private sealed class RigBuilder
        {
            internal readonly Dictionary<TurretSide, FakeRig> Last = new Dictionary<TurretSide, FakeRig>();
            private readonly List<TurretSide> _order = new List<TurretSide>();

            internal int Resolves => _order.Count;

            internal ITurretMountRig Resolve(TurretSide side)
            {
                _order.Add(side);
                var rig = new FakeRig();
                Last[side] = rig;
                return rig;
            }

            internal string LastPair()
            {
                return _order.Count < 2 ? string.Empty : _order[_order.Count - 2] + "," + _order[_order.Count - 1];
            }
        }

        private sealed class FakeRig : ITurretMountRig
        {
            internal bool Alive = true;
            internal int Destroyed;

            public bool IsAlive => Alive;

            public void Destroy()
            {
                Destroyed++;
                Alive = false;
            }
        }
    }
}
