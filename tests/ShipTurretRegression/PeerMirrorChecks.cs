using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 W14-D rows R11-R13: a host + client fixture without a second game. The host's ShipTurretAuthority state goes
    // out as the TurretState the host sends (the late-join snapshot is SendStateTo: replyTo NoOperator), through the real
    // TurretWire codec, and is mirrored on the client by TurretPeerRules exactly as ShipTurret.ApplyState does.
    internal static class PeerMirrorChecks
    {
        private const ulong Operator = 7;
        private const TurretSide Port = TurretSide.Port;
        private const TurretSide Starboard = TurretSide.Starboard;

        private static TurretShipFacts Ship() => new TurretShipFacts { Level = 1, Spawned = true, PowerOnline = true };

        private static TurretSenderFacts Who() => new TurretSenderFacts { Alive = true, HasConsole = true, ConsoleDistance = 1f };

        private static TurretSettings Settings() => new TurretSettings { CooldownSeconds = 4f, ReachMetres = 1.5f };

        // The TurretState payload as ShipTurret.HostState builds it from the authority.
        private static TurretStateWire HostState(ShipTurretAuthority authority, ulong replyTo, float now)
        {
            var port = new TurretGunWire(authority.Yaw(Port), authority.Pitch(Port), authority.CooldownRemaining(Port, now));
            var starboard = new TurretGunWire(authority.Yaw(Starboard), authority.Pitch(Starboard), authority.CooldownRemaining(Starboard, now));
            return new TurretStateWire(authority.OperatorClientId, authority.SelectedSide, in port, in starboard, replyTo);
        }

        // A joining client whose guns stand on layout: decode the bytes and mirror them as ApplyState does.
        internal static TurretStateWire Join(byte[] snapshot, ShipLayoutType layout = ShipLayoutType.Vanilla)
        {
            Check.Equal(TurretWire.StateBytes, snapshot.Length, "the snapshot is one 41-byte TurretState");
            TurretStateWire received = Wire.DecodeState(snapshot);
            return TurretPeerRules.Mirror(layout, in received);
        }

        internal static void LateJoinSnapshotRestoresBothGunsAndTheSelection()
        {
            var host = new ShipTurretAuthority();
            var muzzle = new NullMuzzle();
            Check.Equal(TurretClaimReason.Accepted, host.TryClaim(Operator, Ship(), Who(), Settings().ReachMetres, Port), "setup: the operator claims port");
            Check.Equal(ShipTurretShotReason.Accepted, host.TryShoot(Operator, Port, -30f, 10f, Ship(), Who(), Settings(), 100f, muzzle).Reason, "setup: port fires");
            Check.That(host.TrySelect(Operator, Starboard), "setup: the operator switches to starboard");
            Check.Equal(ShipTurretShotReason.Accepted, host.TryShoot(Operator, Starboard, 60f, -20f, Ship(), Who(), Settings(), 101.5f, muzzle).Reason, "setup: starboard fires");

            TurretStateWire mirror = Join(Wire.Encode(HostState(host, ShipTurretAuthority.NoOperator, 102f)));
            Check.Equal(Operator, mirror.OperatorClientId, "the late joiner must learn who operates");
            Check.Equal(Starboard, mirror.SelectedSide, "the late joiner must learn that starboard is selected");
            Check.Equal(ShipTurretAuthority.NoOperator, mirror.ReplyTo, "the late-join snapshot answers no claimant");
            AssertGun(-30f, 10f, 2f, mirror.Port, "port");
            AssertGun(60f, -20f, 3.5f, mirror.Starboard, "starboard");

            // After a release the next joiner still sees both guns where they stopped, and the kept selection.
            Check.That(host.TryRelease(Operator), "setup: the operator releases");
            TurretStateWire released = Join(Wire.Encode(HostState(host, ShipTurretAuthority.NoOperator, 110f)));
            Check.Equal(ShipTurretAuthority.NoOperator, released.OperatorClientId, "a joiner after the release sees nobody operating");
            Check.Equal(Starboard, released.SelectedSide, "a joiner after the release sees the kept selection");
            AssertGun(-30f, 10f, 0f, released.Port, "port after the release");
            AssertGun(60f, -20f, 0f, released.Starboard, "starboard after the release");

            // A reset snapshot puts a joiner back on a clean port gun.
            host.Reset();
            TurretStateWire reset = Join(Wire.Encode(HostState(host, ShipTurretAuthority.NoOperator, 120f)));
            Check.Equal(Port, reset.SelectedSide, "a joiner after a reset sees Port selected");
            AssertGun(0f, 0f, 0f, reset.Port, "port after a reset");
            AssertGun(0f, 0f, 0f, reset.Starboard, "starboard after a reset");
        }

        internal static void DisplayedSideKeepsTheLocalOperatorsChoice()
        {
            var host = new ShipTurretAuthority();
            Check.Equal(TurretClaimReason.Accepted, host.TryClaim(Operator, Ship(), Who(), Settings().ReachMetres, Port), "setup: the operator claims port");
            TurretStateWire beforeSwitch = Join(Wire.Encode(HostState(host, Operator, 10f)));

            // The operator predicts starboard at once; the host's state still says port until its select arrives.
            Check.Equal(Starboard, TurretPeerRules.DisplayedSide(true, Starboard, beforeSwitch.SelectedSide),
                "the operator must show its own selection while the host's mirror still says port");
            Check.Equal(Port, TurretPeerRules.DisplayedSide(false, Port, beforeSwitch.SelectedSide),
                "a spectator must show the host's selection");

            Check.That(host.TrySelect(Operator, Starboard), "setup: the host applies the select");
            TurretStateWire afterSwitch = Join(Wire.Encode(HostState(host, ShipTurretAuthority.NoOperator, 11f)));
            Check.Equal(Starboard, TurretPeerRules.DisplayedSide(false, Port, afterSwitch.SelectedSide),
                "a spectator must follow the host's new selection");

            // The operator switches back to port while an older starboard state is still arriving: its choice stands.
            Check.Equal(Port, TurretPeerRules.DisplayedSide(true, Port, afterSwitch.SelectedSide),
                "a stale host mirror must never flip the operator's own selection");
            Check.Equal(Starboard, TurretPeerRules.DisplayedSide(false, Port, afterSwitch.SelectedSide),
                "once the peer stops operating it must show the host's selection again");
        }

        internal static void ClientMirrorClampsEachGunToItsOwnLimits()
        {
            var wild = new TurretStateWire(Operator, Starboard,
                new TurretGunWire(120f, 40f, -3f), new TurretGunWire(-120f, -80f, 2.5f), Operator);
            TurretStateWire mirror = TurretPeerRules.Mirror(ShipLayoutType.Vanilla, in wild);
            Check.Equal(Operator, mirror.OperatorClientId, "the mirror keeps the operator");
            Check.Equal(Starboard, mirror.SelectedSide, "the mirror keeps the selection");
            Check.Equal(Operator, mirror.ReplyTo, "the mirror keeps replyTo");
            AssertGun(90f, ShipTurretAuthority.PitchMaxDeg, 0f, mirror.Port, "a wild port gun (yaw 120 -> 90, pitch 40 -> 25, cooldown -3 -> ready)");
            AssertGun(-95f, ShipTurretAuthority.PitchMinDeg, 2.5f, mirror.Starboard, "a wild starboard gun (yaw -120 -> -95, pitch -80 -> -46)");

            TurretAimStateWire aim = TurretPeerRules.Mirror(ShipLayoutType.Vanilla, new TurretAimStateWire(Starboard, 200f, 10f));
            Check.Equal(Starboard, aim.Side, "the aim mirror keeps the gun");
            Check.Equal(95f, aim.Yaw, "a starboard aim of 200 clamps to 95, never wraps to -160");
            Check.Equal(10f, aim.Pitch, "a pitch inside the limits passes through");
            Check.Equal(90f, TurretPeerRules.Mirror(ShipLayoutType.Vanilla, new TurretAimStateWire(Port, 200f, 0f)).Yaw, "a port aim of 200 clamps to 90");
            Check.Equal(0f, TurretPeerRules.Cooldown(-1f), "a negative cooldown reads as ready");
            Check.Equal(1.25f, TurretPeerRules.Cooldown(1.25f), "a positive cooldown passes through");
        }

        private static void AssertGun(float yaw, float pitch, float cooldown, TurretGunWire gun, string label)
        {
            Check.Equal(yaw, gun.Yaw, label + " yaw");
            Check.Equal(pitch, gun.Pitch, label + " pitch");
            Check.Near(cooldown, gun.CooldownRemaining, 1e-4f, label + " cooldown");
        }

        private sealed class NullMuzzle : ITurretMuzzle
        {
            public bool TryGetRay(TurretSide side, float yawDeg, float pitchDeg, out UnityEngine.Vector3 origin, out UnityEngine.Vector3 direction)
            {
                origin = new UnityEngine.Vector3(0f, 0f, 0f);
                direction = new UnityEngine.Vector3(0f, 0f, 1f);
                return true;
            }
        }
    }
}
