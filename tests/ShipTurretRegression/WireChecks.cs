using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 W14-D rows R8-R10 (W15-A reshaped the shot result inside them): the six turret payloads of protocol revision 14
    // through the real TurretWire codec, with a byte-list writer and reader standing in for NGO's buffers (little-endian, as
    // NGO writes on x64).
    internal static class WireChecks
    {
        private const TurretSide Port = TurretSide.Port;
        private const TurretSide Starboard = TurretSide.Starboard;

        // A double a float cannot hold: at this magnitude a float's 24-bit mantissa keeps only about 0.008 of resolution.
        private const double LaunchTime = 123456.789012d;

        internal static void EveryMessageRoundTripsAtItsV13Size()
        {
            Check.Equal(2, TurretWire.OperatorRequestBytes, "OperatorRequest is 2 bytes");
            Check.Equal(9, TurretWire.AimBytes, "Aim is 9 bytes");
            Check.Equal(9, TurretWire.ShotRequestBytes, "ShotRequest is 9 bytes");
            Check.Equal(41, TurretWire.StateBytes, "State is 41 bytes");
            Check.Equal(9, TurretWire.AimStateBytes, "AimState is 9 bytes");
            Check.Equal(76, TurretWire.ShotResultBytes, "ShotResult is 76 bytes");

            foreach (TurretOperatorOp op in new[] { TurretOperatorOp.Claim, TurretOperatorOp.Select })
            {
                foreach (TurretSide side in new[] { Port, Starboard })
                {
                    byte[] bytes = Wire.Encode(new TurretOperatorRequestWire(op, side));
                    Check.Equal(TurretWire.OperatorRequestBytes, bytes.Length, op + " " + side + ": written length");
                    TurretOperatorRequestWire back = Wire.DecodeOperatorRequest(bytes);
                    Check.Equal(op, back.Op, op + " " + side + ": op round-trips");
                    Check.Equal(side, back.Side, op + " " + side + ": side round-trips");
                }
            }

            TurretOperatorRequestWire release = Wire.DecodeOperatorRequest(Wire.Encode(new TurretOperatorRequestWire(TurretOperatorOp.Release, Starboard)));
            Check.Equal(TurretOperatorOp.Release, release.Op, "Release round-trips");
            Check.Equal(Port, release.Side, "a Release carries no gun: it reads as Port");

            byte[] aimBytes = Wire.Encode(new TurretAimWire(Starboard, -87.25f, 12.5f));
            Check.Equal(TurretWire.AimBytes, aimBytes.Length, "Aim: written length");
            TurretAimWire aim = Wire.DecodeAim(aimBytes);
            Check.That(aim.Side == Starboard && aim.Yaw == -87.25f && aim.Pitch == 12.5f, "Aim round-trips side, yaw and pitch");

            byte[] shotBytes = Wire.Encode(new TurretShotRequestWire(Port, 44.5f, -45.75f));
            Check.Equal(TurretWire.ShotRequestBytes, shotBytes.Length, "ShotRequest: written length");
            TurretShotRequestWire shot = Wire.DecodeShotRequest(shotBytes);
            Check.That(shot.Side == Port && shot.YawHint == 44.5f && shot.PitchHint == -45.75f, "ShotRequest round-trips side and hints");

            var state = new TurretStateWire(42UL, Starboard, new TurretGunWire(-30.5f, 10.25f, 1.75f), new TurretGunWire(60f, -20.5f, 3.5f), 42UL);
            byte[] stateBytes = Wire.Encode(state);
            Check.Equal(TurretWire.StateBytes, stateBytes.Length, "State: written length");
            TurretStateWire stateBack = Wire.DecodeState(stateBytes);
            Check.That(stateBack.OperatorClientId == 42UL && stateBack.SelectedSide == Starboard && stateBack.ReplyTo == 42UL,
                "State round-trips operator, selection and replyTo");
            AssertGun(state.Port, stateBack.Port, "State port gun");
            AssertGun(state.Starboard, stateBack.Starboard, "State starboard gun");

            byte[] aimStateBytes = Wire.Encode(new TurretAimStateWire(Port, 89.5f, -46f));
            Check.Equal(TurretWire.AimStateBytes, aimStateBytes.Length, "AimState: written length");
            TurretAimStateWire aimState = Wire.DecodeAimState(aimStateBytes);
            Check.That(aimState.Side == Port && aimState.Yaw == 89.5f && aimState.Pitch == -46f, "AimState round-trips side, yaw and pitch");

            var result = new TurretShotResultWire(ulong.MaxValue - 3, Starboard, true, ShipTurretShotReason.Accepted, ShipTurretHitKind.Enemy,
                new Vector3(0.5f, 4.8f, -9.25f), new Vector3(-0.25f, 0.125f, -0.75f), LaunchTime, 1.375f,
                new Vector3(3f, 2f, -40f), new Vector3(0f, 1f, 0f), 3.75f);
            byte[] resultBytes = Wire.Encode(result);
            Check.Equal(TurretWire.ShotResultBytes, resultBytes.Length, "ShotResult: written length");
            TurretShotResultWire resultBack = Wire.DecodeShotResult(resultBytes);
            Check.That(resultBack.Requester == result.Requester && resultBack.Side == Starboard && resultBack.Accepted
                && resultBack.Reason == ShipTurretShotReason.Accepted && resultBack.HitKind == ShipTurretHitKind.Enemy,
                "ShotResult round-trips requester, side, verdict, reason and hit kind");
            Check.That(resultBack.Origin == result.Origin && resultBack.Direction == result.Direction
                && resultBack.BurstPoint == result.BurstPoint && resultBack.BurstNormal == result.BurstNormal && resultBack.CooldownRemaining == 3.75f,
                "ShotResult round-trips every vector and the cooldown");
            Check.That(resultBack.LaunchServerTime == LaunchTime,
                "ShotResult round-trips the launch server time as a double (a float would lose its fraction): " + resultBack.LaunchServerTime.ToString("R"));
            Check.That(resultBack.FlightSeconds == 1.375f, "ShotResult round-trips the flight seconds");

            var refused = new TurretShotResultWire(7UL, Port, false, ShipTurretShotReason.SideNotSelected, ShipTurretHitKind.None,
                new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 0f), 0d, 0f, new Vector3(0f, 0f, 0f), new Vector3(0f, 1f, 0f), 0f);
            TurretShotResultWire refusedBack = Wire.DecodeShotResult(Wire.Encode(refused));
            Check.That(!refusedBack.Accepted && refusedBack.Reason == ShipTurretShotReason.SideNotSelected && refusedBack.Side == Port,
                "a SideNotSelected refusal round-trips");
        }

        internal static void SideByteSitsWhereTheV13TableSays()
        {
            AssertBytes(new byte[] { 1, 1 }, Wire.Encode(new TurretOperatorRequestWire(TurretOperatorOp.Claim, Starboard)), "Claim starboard is [op 1][side 1]");
            AssertBytes(new byte[] { 3, 0 }, Wire.Encode(new TurretOperatorRequestWire(TurretOperatorOp.Select, Port)), "Select port is [op 3][side 0]");
            AssertBytes(new byte[] { 2, 0 }, Wire.Encode(new TurretOperatorRequestWire(TurretOperatorOp.Release, Starboard)), "Release is [op 2][side 0]");

            AssertSideAim(Wire.Encode(new TurretAimWire(Starboard, 33.5f, -7.25f)), 33.5f, -7.25f, "Aim");
            AssertSideAim(Wire.Encode(new TurretShotRequestWire(Starboard, 33.5f, -7.25f)), 33.5f, -7.25f, "ShotRequest");
            AssertSideAim(Wire.Encode(new TurretAimStateWire(Starboard, 33.5f, -7.25f)), 33.5f, -7.25f, "AimState");

            var state = new TurretStateWire(0x0102030405060708UL, Starboard,
                new TurretGunWire(-11f, 12f, 13f), new TurretGunWire(21f, -22f, 23f), 0x1112131415161718UL);
            byte[] s = Wire.Encode(state);
            Check.Equal(0x0102030405060708UL, BinaryPrimitives.ReadUInt64LittleEndian(s.AsSpan(0)), "State: the operator is the first 8 bytes");
            Check.Equal((byte)Starboard, s[8], "State: the selected side sits right after the 8-byte operator");
            Check.Equal(-11f, Float(s, 9), "State: port yaw at byte 9");
            Check.Equal(12f, Float(s, 13), "State: port pitch at byte 13");
            Check.Equal(13f, Float(s, 17), "State: port cooldown at byte 17");
            Check.Equal(21f, Float(s, 21), "State: starboard yaw at byte 21");
            Check.Equal(-22f, Float(s, 25), "State: starboard pitch at byte 25");
            Check.Equal(23f, Float(s, 29), "State: starboard cooldown at byte 29");
            Check.Equal(0x1112131415161718UL, BinaryPrimitives.ReadUInt64LittleEndian(s.AsSpan(33)), "State: replyTo is the last 8 bytes");

            var result = new TurretShotResultWire(0x2122232425262728UL, Starboard, true, ShipTurretShotReason.CoolingDown, ShipTurretHitKind.World,
                new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f), LaunchTime, 2.5f, new Vector3(7f, 8f, 9f), new Vector3(10f, 11f, 12f), 13f);
            byte[] r = Wire.Encode(result);
            Check.Equal(0x2122232425262728UL, BinaryPrimitives.ReadUInt64LittleEndian(r.AsSpan(0)), "ShotResult: the requester is the first 8 bytes");
            Check.Equal((byte)Starboard, r[8], "ShotResult: the side sits right after the 8-byte requester");
            Check.Equal((byte)1, r[9], "ShotResult: accepted is one byte (1) after the side");
            Check.Equal((byte)ShipTurretShotReason.CoolingDown, r[10], "ShotResult: the reason byte follows");
            Check.Equal((byte)ShipTurretHitKind.World, r[11], "ShotResult: the hit kind byte follows");
            for (int i = 0; i < 6; i++)
                Check.Equal(i + 1f, Float(r, 12 + i * 4), "ShotResult: vector float " + i + " (origin then direction, three floats each, at bytes 12-35)");
            Check.Equal(LaunchTime, BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(r.AsSpan(36))),
                "ShotResult: the launch server time is the double bits at byte 36");
            Check.Equal(2.5f, Float(r, 44), "ShotResult: the flight seconds float is at byte 44");
            for (int i = 0; i < 6; i++)
                Check.Equal(i + 7f, Float(r, 48 + i * 4), "ShotResult: burst float " + i + " (point then normal, three floats each, at bytes 48-71)");
            Check.Equal(13f, Float(r, 72), "ShotResult: the cooldown is the last float, at byte 72");
            Check.Equal(76, r.Length, "ShotResult: nothing follows the cooldown");
        }

        internal static void BadSideReasonOrNonFiniteFieldIsRejected()
        {
            foreach (byte bad in new byte[] { 2, 255 })
            {
                string label = "side byte " + bad;
                Check.That(!Wire.TryOperatorRequest(new byte[] { (byte)TurretOperatorOp.Claim, bad }, out _), label + ": a Claim must be rejected");
                Check.That(!Wire.TryOperatorRequest(new byte[] { (byte)TurretOperatorOp.Select, bad }, out _), label + ": a Select must be rejected");
                Check.That(Wire.TryOperatorRequest(new byte[] { (byte)TurretOperatorOp.Release, bad }, out TurretOperatorRequestWire release)
                    && release.Side == Port, label + ": a Release ignores its side byte");

                Check.That(!Wire.TryAim(WithByte(Wire.Encode(new TurretAimWire(Port, 1f, 2f)), 0, bad), out _), label + ": Aim must be rejected");
                Check.That(!Wire.TryShotRequest(WithByte(Wire.Encode(new TurretShotRequestWire(Port, 1f, 2f)), 0, bad), out _), label + ": ShotRequest must be rejected");
                Check.That(!Wire.TryAimState(WithByte(Wire.Encode(new TurretAimStateWire(Port, 1f, 2f)), 0, bad), out _), label + ": AimState must be rejected");
                Check.That(!Wire.TryState(WithByte(Wire.Encode(ValidState()), 8, bad), out _), label + ": State must be rejected");
                Check.That(!Wire.TryShotResult(WithByte(Wire.Encode(ValidResult()), 8, bad), out _), label + ": ShotResult must be rejected");
            }

            foreach (byte op in new byte[] { 0, 4, 255 })
                Check.That(!Wire.TryOperatorRequest(new byte[] { op, 0 }, out _), "unknown op " + op + " must be rejected");

            byte[] result = Wire.Encode(ValidResult());
            Check.That(Wire.TryShotResult(WithByte(result, 10, (byte)ShipTurretShotReason.SideNotSelected), out _), "reason SideNotSelected is the last valid reason");
            foreach (byte reason in new byte[] { (byte)ShipTurretShotReason.SideNotSelected + 1, 255 })
                Check.That(!Wire.TryShotResult(WithByte(result, 10, reason), out _), "reason " + reason + " (above SideNotSelected) must be rejected");
            Check.That(!Wire.TryShotResult(WithByte(result, 11, (byte)ShipTurretHitKind.Enemy + 1), out _), "a hit kind above Enemy must be rejected");
            Check.That(!Wire.TryShotResult(WithByte(result, 9, 2), out _), "an accepted byte other than 0 or 1 must be rejected");
            foreach (int offset in new[] { 12, 28, 44, 48, 60, 72 })
            {
                Check.That(!Wire.TryShotResult(WithFloat(result, offset, float.NaN), out _), "ShotResult NaN at byte " + offset + " must be rejected");
                Check.That(!Wire.TryShotResult(WithFloat(result, offset, float.NegativeInfinity), out _), "ShotResult -Infinity at byte " + offset + " must be rejected");
            }

            foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
                Check.That(!Wire.TryShotResult(WithDouble(result, 36, bad), out _), "ShotResult launch time " + bad + " must be rejected");
            foreach (float bad in new[] { -0.001f, ShipTurretShell.MaxFlightSeconds + 0.001f, 100f })
                Check.That(!Wire.TryShotResult(WithFloat(result, 44, bad), out _), "ShotResult flight seconds " + bad + " (outside 0 to the fuse) must be rejected");
            foreach (float good in new[] { 0f, ShipTurretShell.MaxFlightSeconds })
                Check.That(Wire.TryShotResult(WithFloat(result, 44, good), out _), "ShotResult flight seconds " + good + " (a bound) must be accepted");

            // Revision 12's shot result was 64 bytes: a peer still sending it must not decode as a shell launch.
            Check.That(!Wire.TryShotResult(result.AsSpan(0, 64).ToArray(), out _), "a 64-byte (revision 12) ShotResult must be rejected");
            Check.That(!Wire.TryShotResult(Padded(result), out _), "a ShotResult with a trailing byte must be rejected");

            byte[] state = Wire.Encode(ValidState());
            for (int offset = 9; offset <= 29; offset += 4)
            {
                foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                    Check.That(!Wire.TryState(WithFloat(state, offset, bad), out _), "State " + bad + " at gun float byte " + offset + " must be rejected");
            }

            byte[] aimState = Wire.Encode(new TurretAimStateWire(Starboard, 10f, 5f));
            Check.That(!Wire.TryAimState(WithFloat(aimState, 1, float.NaN), out _), "AimState NaN yaw must be rejected");
            Check.That(!Wire.TryAimState(WithFloat(aimState, 5, float.PositiveInfinity), out _), "AimState infinite pitch must be rejected");

            // The operator's own floats reach the authority, which refuses a non-finite aim and judges a shot from the stored aim.
            Check.That(Wire.TryAim(Wire.Encode(new TurretAimWire(Port, float.NaN, 0f)), out _), "an Aim's floats pass through to the authority");
            Check.That(Wire.TryShotRequest(Wire.Encode(new TurretShotRequestWire(Port, 0f, float.NaN)), out _), "a ShotRequest's hints pass through to the authority");

            Check.That(!Wire.TryOperatorRequest(new byte[] { 1 }, out _), "a short OperatorRequest must be rejected");
            Check.That(!Wire.TryAim(Truncated(Wire.Encode(new TurretAimWire(Port, 1f, 2f))), out _), "a short Aim must be rejected");
            Check.That(!Wire.TryShotRequest(Truncated(Wire.Encode(new TurretShotRequestWire(Port, 1f, 2f))), out _), "a short ShotRequest must be rejected");
            Check.That(!Wire.TryAimState(Truncated(Wire.Encode(new TurretAimStateWire(Port, 1f, 2f))), out _), "a short AimState must be rejected");
            Check.That(!Wire.TryState(Truncated(state), out _), "a short State must be rejected");
            Check.That(!Wire.TryShotResult(Truncated(result), out _), "a short ShotResult must be rejected");
        }

        private static TurretStateWire ValidState()
        {
            return new TurretStateWire(3UL, Port, new TurretGunWire(-10f, 5f, 1f), new TurretGunWire(20f, -5f, 2f), ShipTurretAuthority.NoOperator);
        }

        private static TurretShotResultWire ValidResult()
        {
            return new TurretShotResultWire(3UL, Port, true, ShipTurretShotReason.Accepted, ShipTurretHitKind.World,
                new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, 1f), LaunchTime, 0.8f, new Vector3(1f, 2f, 30f), new Vector3(0f, 0f, -1f), 4f);
        }

        private static void AssertGun(TurretGunWire expected, TurretGunWire actual, string label)
        {
            Check.That(expected.Yaw == actual.Yaw && expected.Pitch == actual.Pitch && expected.CooldownRemaining == actual.CooldownRemaining,
                label + " round-trips yaw, pitch and cooldown");
        }

        private static void AssertSideAim(byte[] bytes, float yaw, float pitch, string label)
        {
            Check.Equal(9, bytes.Length, label + ": 9 bytes");
            Check.Equal((byte)Starboard, bytes[0], label + ": the side is the first byte");
            Check.Equal(yaw, Float(bytes, 1), label + ": yaw at byte 1");
            Check.Equal(pitch, Float(bytes, 5), label + ": pitch at byte 5");
        }

        private static void AssertBytes(byte[] expected, byte[] actual, string label)
        {
            Check.Equal(BitConverter.ToString(expected), BitConverter.ToString(actual), label);
        }

        private static float Float(byte[] bytes, int offset)
        {
            return BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset));
        }

        private static byte[] WithByte(byte[] bytes, int offset, byte value)
        {
            byte[] copy = (byte[])bytes.Clone();
            copy[offset] = value;
            return copy;
        }

        private static byte[] WithFloat(byte[] bytes, int offset, float value)
        {
            byte[] copy = (byte[])bytes.Clone();
            BinaryPrimitives.WriteSingleLittleEndian(copy.AsSpan(offset), value);
            return copy;
        }

        private static byte[] WithDouble(byte[] bytes, int offset, double value)
        {
            byte[] copy = (byte[])bytes.Clone();
            BinaryPrimitives.WriteInt64LittleEndian(copy.AsSpan(offset), BitConverter.DoubleToInt64Bits(value));
            return copy;
        }

        private static byte[] Padded(byte[] bytes)
        {
            byte[] copy = new byte[bytes.Length + 1];
            bytes.CopyTo(copy, 0);
            return copy;
        }

        private static byte[] Truncated(byte[] bytes)
        {
            return bytes.AsSpan(0, bytes.Length - 1).ToArray();
        }
    }

    /// <summary>The real <see cref="TurretWire"/> codec over a byte list; every decode must consume the whole payload.</summary>
    internal static class Wire
    {
        internal static byte[] Encode(in TurretOperatorRequestWire message)
        {
            var w = new ByteListWriter();
            TurretWire.Write(ref w, in message);
            return w.Bytes.ToArray();
        }

        internal static byte[] Encode(in TurretAimWire message)
        {
            var w = new ByteListWriter();
            TurretWire.Write(ref w, in message);
            return w.Bytes.ToArray();
        }

        internal static byte[] Encode(in TurretShotRequestWire message)
        {
            var w = new ByteListWriter();
            TurretWire.Write(ref w, in message);
            return w.Bytes.ToArray();
        }

        internal static byte[] Encode(in TurretStateWire message)
        {
            var w = new ByteListWriter();
            TurretWire.Write(ref w, in message);
            return w.Bytes.ToArray();
        }

        internal static byte[] Encode(in TurretAimStateWire message)
        {
            var w = new ByteListWriter();
            TurretWire.Write(ref w, in message);
            return w.Bytes.ToArray();
        }

        internal static byte[] Encode(in TurretShotResultWire message)
        {
            var w = new ByteListWriter();
            TurretWire.Write(ref w, in message);
            return w.Bytes.ToArray();
        }

        internal static bool TryOperatorRequest(byte[] bytes, out TurretOperatorRequestWire message)
        {
            var r = new ByteListReader(bytes);
            return TurretWire.TryRead(ref r, out message) && r.AtEnd;
        }

        internal static bool TryAim(byte[] bytes, out TurretAimWire message)
        {
            var r = new ByteListReader(bytes);
            return TurretWire.TryRead(ref r, out message) && r.AtEnd;
        }

        internal static bool TryShotRequest(byte[] bytes, out TurretShotRequestWire message)
        {
            var r = new ByteListReader(bytes);
            return TurretWire.TryRead(ref r, out message) && r.AtEnd;
        }

        internal static bool TryState(byte[] bytes, out TurretStateWire message)
        {
            var r = new ByteListReader(bytes);
            return TurretWire.TryRead(ref r, out message) && r.AtEnd;
        }

        internal static bool TryAimState(byte[] bytes, out TurretAimStateWire message)
        {
            var r = new ByteListReader(bytes);
            return TurretWire.TryRead(ref r, out message) && r.AtEnd;
        }

        internal static bool TryShotResult(byte[] bytes, out TurretShotResultWire message)
        {
            var r = new ByteListReader(bytes);
            return TurretWire.TryRead(ref r, out message) && r.AtEnd;
        }

        internal static TurretOperatorRequestWire DecodeOperatorRequest(byte[] bytes)
        {
            Check.That(TryOperatorRequest(bytes, out TurretOperatorRequestWire message), "a valid OperatorRequest must decode");
            return message;
        }

        internal static TurretAimWire DecodeAim(byte[] bytes)
        {
            Check.That(TryAim(bytes, out TurretAimWire message), "a valid Aim must decode");
            return message;
        }

        internal static TurretShotRequestWire DecodeShotRequest(byte[] bytes)
        {
            Check.That(TryShotRequest(bytes, out TurretShotRequestWire message), "a valid ShotRequest must decode");
            return message;
        }

        internal static TurretStateWire DecodeState(byte[] bytes)
        {
            Check.That(TryState(bytes, out TurretStateWire message), "a valid State must decode");
            return message;
        }

        internal static TurretAimStateWire DecodeAimState(byte[] bytes)
        {
            Check.That(TryAimState(bytes, out TurretAimStateWire message), "a valid AimState must decode");
            return message;
        }

        internal static TurretShotResultWire DecodeShotResult(byte[] bytes)
        {
            Check.That(TryShotResult(bytes, out TurretShotResultWire message), "a valid ShotResult must decode");
            return message;
        }

        private struct ByteListWriter : ITurretWireWriter
        {
            private List<byte> _bytes;

            internal List<byte> Bytes => _bytes ?? (_bytes = new List<byte>());

            public void WriteByte(byte value) => Bytes.Add(value);

            public void WriteFloat(float value)
            {
                Span<byte> buffer = stackalloc byte[sizeof(float)];
                BinaryPrimitives.WriteSingleLittleEndian(buffer, value);
                foreach (byte b in buffer)
                    Bytes.Add(b);
            }

            public void WriteULong(ulong value)
            {
                Span<byte> buffer = stackalloc byte[sizeof(ulong)];
                BinaryPrimitives.WriteUInt64LittleEndian(buffer, value);
                foreach (byte b in buffer)
                    Bytes.Add(b);
            }
        }

        private struct ByteListReader : ITurretWireReader
        {
            private readonly byte[] _bytes;
            private int _position;

            internal ByteListReader(byte[] bytes)
            {
                _bytes = bytes;
                _position = 0;
            }

            internal bool AtEnd => _position == _bytes.Length;

            public bool TryReadByte(out byte value)
            {
                value = 0;
                if (_position + sizeof(byte) > _bytes.Length)
                    return false;
                value = _bytes[_position++];
                return true;
            }

            public bool TryReadFloat(out float value)
            {
                value = 0f;
                if (_position + sizeof(float) > _bytes.Length)
                    return false;
                value = BinaryPrimitives.ReadSingleLittleEndian(_bytes.AsSpan(_position));
                _position += sizeof(float);
                return true;
            }

            public bool TryReadULong(out ulong value)
            {
                value = 0UL;
                if (_position + sizeof(ulong) > _bytes.Length)
                    return false;
                value = BinaryPrimitives.ReadUInt64LittleEndian(_bytes.AsSpan(_position));
                _position += sizeof(ulong);
                return true;
            }
        }
    }
}
