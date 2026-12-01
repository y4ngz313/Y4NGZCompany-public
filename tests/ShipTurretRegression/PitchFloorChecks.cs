using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 W14-D row R15, W14-F risk 2: on Wider, SideMachineryLeft meets the port gun's barrels at pitch -46 for yaw +80..+90,
    // so that gun's floor is -40 beyond yaw +75. The host authority, every client's mirror (live and late-join) and the
    // console's look clamp through the same rule, so all three agree on every pose.
    internal static class PitchFloorChecks
    {
        private const ulong Operator = 7;
        private const TurretSide Port = TurretSide.Port;
        private const TurretSide Starboard = TurretSide.Starboard;

        private static readonly ShipLayoutType[] AllLayouts =
        {
            ShipLayoutType.Vanilla, ShipLayoutType.Wider, ShipLayoutType.TwoStory, ShipLayoutType.WiderAndTwoStory,
        };

        private static TurretShipFacts Ship() => new TurretShipFacts { Level = 1, Spawned = true, PowerOnline = true };

        private static TurretSenderFacts Who() => new TurretSenderFacts { Alive = true, HasConsole = true, ConsoleDistance = 1f };

        internal static void WiderPortPitchFloorHoldsOnHostClientAndConsole()
        {
            // The floor itself: -40 only for the port gun on Wider, only past yaw +75.
            Check.Equal(-46f, TurretWallMount.PitchMinDeg(Port, ShipLayoutType.Wider, 75f), "Wider port at yaw 75 keeps -46 (clear in the W14-F sweep)");
            Check.Equal(-40f, TurretWallMount.PitchMinDeg(Port, ShipLayoutType.Wider, 75.5f), "Wider port just past yaw 75 stops at -40");
            Check.Equal(-40f, TurretWallMount.PitchMinDeg(Port, ShipLayoutType.Wider, 90f), "Wider port at its yaw limit stops at -40");
            Check.Equal(-46f, TurretWallMount.PitchMinDeg(Port, ShipLayoutType.Wider, -90f), "Wider port turned toward the stern keeps -46");
            Check.Equal(-46f, TurretWallMount.PitchMinDeg(Starboard, ShipLayoutType.Wider, 90f), "Wider starboard keeps -46");
            Check.Equal(-46f, TurretWallMount.PitchMinDeg(Port, (ShipLayoutType)99, 90f), "an undefined layout reads as Vanilla: -46");

            // Host: the operator's aim through the authority on each layout.
            foreach (ShipLayoutType layout in AllLayouts)
            {
                float expected80 = layout == ShipLayoutType.Wider ? -40f : -46f;
                ShipTurretAuthority host = OperatedOn(layout, Port);
                AssertHostAim(host, Port, 80f, -46f, 80f, expected80, layout + " port at 80/-46");
                AssertHostAim(host, Port, 200f, -80f, 90f, expected80, layout + " port at 200/-80 (yaw clamps to 90 first)");
                AssertHostAim(host, Port, 75f, -46f, 75f, -46f, layout + " port at 75/-46");
                AssertHostAim(host, Port, 80f, -38f, 80f, -38f, layout + " port at 80/-38 (above the floor)");
                AssertHostAim(host, Port, -80f, -46f, -80f, -46f, layout + " port at -80/-46");

                Check.That(host.TrySelect(Operator, Starboard), layout + ": setup: the operator switches to starboard");
                AssertHostAim(host, Starboard, 80f, -46f, 80f, -46f, layout + " starboard at 80/-46");
                AssertHostAim(host, Starboard, 95f, -46f, 95f, -46f, layout + " starboard at 95/-46");
            }

            // Host, client mirror and console agree on every pose and layout.
            foreach (ShipLayoutType layout in AllLayouts)
            {
                foreach (TurretSide side in new[] { Port, Starboard })
                {
                    foreach (float yaw in new[] { -95f, -80f, 0f, 75f, 75.5f, 80f, 85f, 90f, 95f })
                    {
                        foreach (float pitch in new[] { -80f, -46f, -43f, -40f, 0f, 25f })
                        {
                            string pose = layout + " " + side + " " + yaw + "/" + pitch;
                            ShipTurretAuthority host = OperatedOn(layout, side);
                            Check.That(host.TryApplyAim(Operator, side, yaw, pitch), pose + ": the host stores the aim");

                            TurretGunWire gun = TurretPeerRules.Mirror(side, layout, new TurretGunWire(yaw, pitch, 0f));
                            TurretAimStateWire aim = TurretPeerRules.Mirror(layout, new TurretAimStateWire(side, yaw, pitch));
                            TurretConsoleRules.ApplyLook(side, layout, 0f, 0f, yaw, pitch, out float lookYaw, out float lookPitch);

                            Check.Equal(host.Yaw(side), gun.Yaw, pose + ": the State mirror's yaw is the host's");
                            Check.Equal(host.Pitch(side), gun.Pitch, pose + ": the State mirror's pitch is the host's");
                            Check.Equal(host.Yaw(side), aim.Yaw, pose + ": the AimState mirror's yaw is the host's");
                            Check.Equal(host.Pitch(side), aim.Pitch, pose + ": the AimState mirror's pitch is the host's");
                            Check.Equal(host.Yaw(side), lookYaw, pose + ": the console's yaw is the host's");
                            Check.Equal(host.Pitch(side), lookPitch, pose + ": the console's pitch is the host's");
                        }
                    }
                }
            }

            // The console: turning the barrel past +75 at -46 lifts it to the floor; pushing it lower there moves nothing.
            Check.That(TurretConsoleRules.ApplyLook(Port, ShipLayoutType.Wider, 70f, -46f, 10f, 0f, out float y1, out float p1), "Wider port: the turn from 70 to 80 moves the aim");
            Check.Equal(80f, y1, "Wider port: the turn reaches yaw 80");
            Check.Equal(-40f, p1, "Wider port: turning past 75 at -46 lifts the barrels to -40");
            Check.That(!TurretConsoleRules.ApplyLook(Port, ShipLayoutType.Wider, 80f, -40f, 0f, -10f, out _, out float p2), "Wider port at the floor: looking down moves nothing");
            Check.Equal(-40f, p2, "Wider port at the floor stays at -40");
            TurretConsoleRules.ApplyLook(Port, ShipLayoutType.Vanilla, 70f, -46f, 10f, 0f, out _, out float p3);
            Check.Equal(-46f, p3, "Vanilla port: the same turn keeps -46");

            // The guns move to Wider: the stored aim is re-clamped once; a reset keeps the mounted layout.
            var moved = new ShipTurretAuthority();
            Check.Equal(ShipLayoutType.Vanilla, moved.MountedLayout, "a new authority starts on Vanilla");
            Check.Equal(TurretClaimReason.Accepted, moved.TryClaim(Operator, Ship(), Who(), 1.5f, Port), "setup: the operator claims port");
            Check.That(moved.TryApplyAim(Operator, Port, 85f, -46f), "setup: port aims 85/-46 on Vanilla");
            Check.Equal(-46f, moved.Pitch(Port), "Vanilla keeps -46 at yaw 85");
            Check.That(moved.SetMountedLayout(ShipLayoutType.Wider), "moving to Wider must report the re-clamped aim");
            Check.Equal(85f, moved.Yaw(Port), "the re-clamp keeps the yaw");
            Check.Equal(-40f, moved.Pitch(Port), "the re-clamp lifts the port gun to Wider's -40 floor");
            Check.That(!moved.SetMountedLayout(ShipLayoutType.Wider), "the same layout again moves nothing");
            moved.Reset();
            Check.Equal(ShipLayoutType.Wider, moved.MountedLayout, "a session reset keeps the mounted layout");
            Check.Equal(TurretClaimReason.Accepted, moved.TryClaim(Operator, Ship(), Who(), 1.5f, Port), "setup: the operator claims port again");
            Check.That(moved.TryApplyAim(Operator, Port, 85f, -46f), "setup: port aims 85/-46 after the reset");
            Check.Equal(-40f, moved.Pitch(Port), "after the reset the Wider floor still holds");

            // A late joiner on Wider sees the floored aim the host stored.
            TurretStateWire snapshot = new TurretStateWire(moved.OperatorClientId, moved.SelectedSide,
                new TurretGunWire(moved.Yaw(Port), moved.Pitch(Port), 0f), new TurretGunWire(moved.Yaw(Starboard), moved.Pitch(Starboard), 0f),
                ShipTurretAuthority.NoOperator);
            TurretStateWire joined = PeerMirrorChecks.Join(Wire.Encode(snapshot), ShipLayoutType.Wider);
            Check.Equal(85f, joined.Port.Yaw, "the late joiner sees the port yaw");
            Check.Equal(-40f, joined.Port.Pitch, "the late joiner sees the port gun at the Wider floor");
        }

        // A fresh authority with its guns on layout, operated, with side selected.
        private static ShipTurretAuthority OperatedOn(ShipLayoutType layout, TurretSide side)
        {
            var host = new ShipTurretAuthority();
            host.SetMountedLayout(layout);
            Check.Equal(TurretClaimReason.Accepted, host.TryClaim(Operator, Ship(), Who(), 1.5f, side), layout + ": setup: the operator claims " + side);
            return host;
        }

        private static void AssertHostAim(ShipTurretAuthority host, TurretSide side, float yaw, float pitch, float expectedYaw, float expectedPitch, string label)
        {
            Check.That(host.TryApplyAim(Operator, side, yaw, pitch), label + ": the host stores the aim");
            Check.Equal(expectedYaw, host.Yaw(side), label + ": yaw");
            Check.Equal(expectedPitch, host.Pitch(side), label + ": pitch");
        }
    }
}
