using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXNetRegression
{
    /// <summary>
    /// #1301 BloodFX network core: wire codec, capability registry, host policy decision and epoch
    /// rule, client policy view, Hello retry rule, cause mask, latch relatch rule, gib asset
    /// contract, gib claim slot ownership and the round clear hooks, executed against the production
    /// sources linked by the csproj.
    /// </summary>
    internal static class Program
    {
        private const ulong Host = 0;
        private const int BlastValue = 3;

        // Unity Netcode's UnityTransport default "Max Payload Size".
        private const int UnityTransportDefaultMaxPayloadSize = 6144;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            // Codec.
            Run("codec round-trips every primitive and a bounded string", CodecRoundTripsEveryPrimitive);
            Run("codec writes little-endian after the schema byte", CodecIsLittleEndian);
            Run("writer overflow drops the write and every later one", WriterOverflowIsSticky);
            Run("string past its bound is cut at a whole character", StringIsCutAtWholeCharacter);
            Run("reader rejects a truncated payload and stays failed", ReaderRejectsTruncation);
            Run("reader refuses empty, oversized, past-buffer and wrong-schema payloads", ReaderRefusesBadFrames);
            Run("string length prefix past its bound or the payload is rejected", ReaderRejectsHostileStringLength);
            Run("bool accepts only 0 and 1", ReaderBoolIsStrict);
            Run("sendable payload needs the schema byte and fits the ceiling", SendableNeedsSchemaAndCeiling);
            Run("wire kinds: unique names, packets fit, snapshots fragment within the transport payload", WireKindsFitTheirDelivery);
            Run("Hello round-trips and rejects truncation and trailing bytes", HelloRoundTripsAndRejectsMalformed);
            Run("Hello version past its bound is cut by the writer and rejected by the reader", HelloVersionIsBounded);
            Run("Hello round-trips the HeadBody bit", HelloCarriesHeadBodyBit);
            Run("Hello keeps the Tear and Spill kind bits and reads them as neither Gib, HeadBody nor Footprint", HelloKeepsTearAndSpillBits);
            Run("Policy round-trips every field", PolicyRoundTrips);
            Run("Policy rejects unknown flags, bad lifetime, truncation and trailing bytes", PolicyRejectsMalformed);
            Run("#1414 Policy.v1 round-trips without rules, even from a policy that has them", PolicyV1CarriesNoRules);
            Run("#1414 Policy.v2 round-trips every v1 field and every gib rule; rules from a v3 policy read back without velocity rules",
                PolicyV2RoundTrips);
            Run("#1414 Policy.v2 rejects a chance over 100, another source count, a kind its slot does not allow (retired slots included), unknown limb and kind bits, truncation and a trailing byte",
                PolicyV2RejectsMalformed);
            Run("#1414 Hello round-trips the GibRules bit", HelloCarriesGibRulesBit);
            Run("#1414 wire kinds: Policy.v1 kept, Policy.v2 appended to clients, GibClaim/GibOutcome only under their v2 names", WireKindsCarryV2Names);
            Run("#1571 wire kinds: Policy.v3 at 10 to clients as a control kind, GibClaim.v3 at 11 to the host, unfragmented and within their ceilings",
                WireKindsCarryV3Names);
            Run("#1414 S2 GibPartial.v1 sits at 8, host to clients only, unfragmented within 64 bytes", WireKindCarriesGibPartial);
            Run("#1414 S2 kind mask <-> capability bits: one bit per kind past Full, Full only from Gib + GibRules, no Gib or no GibRules gives 0, unknown kinds ignored",
                KindMaskMapsToCapabilities);
            Run("#1414 S2 a Hello carrying kind bits round-trips through the Hello codec and the registry", HelloCarriesKindBits);
            Run("#1414 S3 wire kinds: GibSpill.v1 is appended at 9, host to clients only, unfragmented and not a control kind", WireKindsCarryGibSpill);

            // #1702 Policy.v5 source allowances.
            Run("#1702 wire kinds: Policy.v5 appended at 15 to clients as a control kind, unfragmented, its longest payload within the ceiling",
                WireKindsCarryPolicyV5);
            Run("#1702 Policy.v5 round-trips the Policy.v4 content and the Stranger chainsaw allowance (Off included); none writes a count of 0 and reads back with none",
                PolicyV5RoundTrips);
            Run("#1702 Policy.v5 rejects a trailing byte, truncation, kind-mask bits 0/6/7, a chance over 100, a count over 8, a 33-byte, invalid, registered, retired or duplicate key",
                PolicyV5RejectsMalformed);
            Run("#1702 Policy.v4, v3, v2 and v1 bytes are the same with and without allowances, and Policy.v5 is the Policy.v4 payload plus the allowances",
                OlderPolicyBytesIgnoreAllowances);
            Run("#1702 same epoch: a client keeps Policy.v5 against the v4, v3 and v2 copies after it and takes it after them; an older epoch's v5 never replaces a newer policy",
                ClientPrefersPolicyV5InEpoch);
            Run("#1702 HelloFeatures keeps GibSourceAllowances (bit 2) beside GibImpactTear; a client that sent no HelloFeatures has None, a disconnect forgets the bit",
                HelloFeaturesCarrySourceAllowances);
            Run("HelloFeatures carries HeadBodyNoPickup (bit 4) beside the older bits, and the registry keeps it",
                HelloFeaturesCarryHeadBodyNoPickup);
            Run("this build's HelloFeatures: always GibSourceAllowances and GibHeadCrush, GibImpactTear with its flag, HeadBodyNoPickup exactly with HeadBody (set with Gib, not with Gib only or none)",
                LocalFeaturesFollowCapabilities);
            Run("#1702 the decision issues the host's allowances whatever the peers announced; an allowance change issues a new epoch, the same one does not",
                DecisionCarriesAllowances);

            // Head crush: Policy.v6, GibPartial.v2 and the GibHeadCrush feature.
            Run("head crush wire kinds: Policy.v6 at 16 to clients as a control kind within 384 bytes, GibPartial.v2 at 17 to clients within 64 bytes, neither fragmented; the older kinds keep their places",
                WireKindsCarryHeadCrush);
            Run("head crush HelloFeatures carries GibHeadCrush (bit 8) beside the older bits, this build announces it with every capability set, the registry keeps it and a feature-filtered recipient list leaves out a peer without it",
                HelloFeaturesCarryGibHeadCrush);
            Run("head crush Policy.v6 round-trips the chainsaw and head crush rows (Off, 0%, 50% included); the default two-row policy is 97 bytes against 75 for Policy.v5, byte for byte the hand-assembled layout, and Version is 6",
                PolicyV6RoundTrips);
            Run("head crush Policy.v6 is strict: every truncation, a trailing byte, a crush kind mask past Off or Partial, a chance over 100, a count over 8, a duplicate crush key; other rows keep their wider masks",
                PolicyV6RejectsMalformed);
            Run("head crush Policy.v5 to v1 bytes from a policy holding both rows equal the chainsaw-only fixture assembled by hand, in either row order, with the crush row alone and with none",
                OlderPolicyBytesLeaveOutHeadCrush);
            Run("head crush a Policy.v5 carrying the crush key decodes exactly as before (accepted and rejected alike) and the key reads Off; the same bytes read as Policy.v6 honour it",
                PolicyV5WithCrushKeyReadsOff);
            Run("head crush same epoch: a client that received Policy.v6 keeps it against the v5, v4, v3 and v2 copies after it and takes it after them; a newer epoch's v5 drops the crush to Off, an older epoch's v6 never returns",
                ClientKeepsPolicyV6AgainstSameEpochV5);
            Run("head crush Version is 6 only with the crush row, SameContentAs differs when only its chance or mask differs, a change issues a new epoch, and a host without the head in its limbs writes the row Off",
                HeadCrushRowDrivesVersionContentAndEpoch);

            // Policy decision table.
            Run("solo host with config and gib kit allows gibs", SoloHostAllowsGibs);
            Run("every connected client capable allows gibs", AllCapableAllowsGibs);
            Run("one silent peer keeps gibs off", SilentPeerKeepsGibsOff);
            Run("one protocol mismatch keeps gibs off", ProtocolMismatchKeepsGibsOff);
            Run("a peer without the gib kit keeps gibs off", PeerWithoutKitKeepsGibsOff);
            Run("joiner revokes with a new epoch until its Hello", JoinerRevokesUntilHello);
            Run("leaver restores gibs", LeaverRestoresGibs);
            Run("host config off keeps gibs off", HostConfigOffKeepsGibsOff);
            Run("host missing gib kit keeps gibs off", HostMissingAssetsKeepsGibsOff);
            Run("footprint relay follows the host setting alone", FootprintRelayFollowsHostSetting);
            Run("unchanged decision keeps the epoch", UnchangedDecisionKeepsEpoch);
            Run("authority reset restarts epochs and issues the first decision", AuthorityResetRestartsEpochs);
            Run("#1414 a connected peer without GibRules keeps gibs off for everyone", PeerWithoutGibRulesKeepsGibsOff);
            Run("#1414 a gib rule change issues a new epoch, identical rules do not", RulesChangeIssuesNewEpoch);
            Run("#1414 issued history finds the last IssuedHistory epochs, not one older; reset forgets them", AuthorityKeepsLastIssued);

            // Registry.
            Run("recipients are protocol-1 peers with the capability, minus the excepted one", RecipientsFilterByCapability);
            Run("#1414 announced peers split into Policy.v2 (GibRules) and Policy.v1 recipients; silent ones get neither", PolicyRecipientsSplitByGibRules);
            Run("announce reports added, unchanged and changed; host id never joins", AnnounceResults);
            Run("remove forgets a client; unknown remove is false", RemoveForgetsClient);
            Run("a Gib-only peer is missing a capability once HeadBody is required", GibOnlyPeerLacksHeadBody);

            // Client policy view.
            Run("client policy defaults to nothing allowed, ignores stale epochs, resets", ClientPolicyLifecycle);
            Run("#1571 a client keeps its Policy.v3 when the Policy.v2 copy of the same epoch arrives after it, and takes the v3 after a v2", ClientKeepsV3AgainstSameEpochV2);
            Run("#1571 a lower-version policy of a NEW epoch is applied: the velocity rules are the new epoch's to drop", ClientAppliesLowerVersionOfNewEpoch);
            Run("gib needs both the grant and the cause bit", GibNeedsGrantAndCause);

            // Hello retry rule.
            Run("Hello goes at once, then every 2 s, at most 15 times", HelloRetryCadence);
            Run("a Policy stops the Hellos; reset starts over", PolicyStopsHellos);
            Run("unanswered Hellos report exhaustion once", HelloExhaustionReportedOnce);

            // Latch.
            Run("latch registers on a new manager, never twice on one", LatchRelatchesOnlyOnNewManager);
            Run("latch compares references, not equality", LatchUsesReferenceIdentity);
            Run("latch does not relatch while the session is ending", LatchHoldsWhileSessionEnds);

            // Cause mask.
            Run("Blast selects its CauseOfDeath bit, any case and spacing", BlastSelectsItsBit);
            Run("unsupported and unknown causes are ignored and reported once", UnsupportedCausesIgnored);
            Run("a supported value past the mask is ignored", OutOfMaskValueIgnored);
            Run("blank lists select nothing", BlankListSelectsNothing);

            // Gib asset contract.
            Run("one static mesh with one root primitive collider passes", ValidGibPrefabPasses);
            Run("gib contract rejects every listed violation", GibContractRejectsViolations);
            Run("gib kit is complete only with every limb and a chunk", GibKitNeedsEveryPart);

            // Gib claim slot ownership.
            Run("server claims a host dummy slot", ServerClaimsHostDummySlot);
            Run("a client cannot claim a host dummy slot", ClientCannotClaimHostDummySlot);
            Run("server cannot claim a connected client's slot", ServerCannotClaimClientSlot);
            Run("server cannot claim a server-unowned dummy-shaped slot", ServerCannotClaimUnownedDummySlot);
            Run("server claims its own slot", ServerClaimsOwnSlot);

            // Round clear hooks.
            Run("round gore clears at ShipHasLeft, ReviveDeadPlayers and Disconnect, never at ShipLeave or ShipLeaveAutomatically",
                RoundGoreClearsOnlyOnceTheShipHasLeft);

            if (_failed == 0)
            {
                Console.WriteLine($"BloodFX net regression passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"BloodFX net regression failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------------ codec

        private static void CodecRoundTripsEveryPrimitive()
        {
            var writer = new BloodFXWireWriter(128);
            writer.Begin(BloodFXWire.SchemaV1);
            writer.WriteByte(0xAB);
            writer.WriteBool(true);
            writer.WriteBool(false);
            writer.WriteUInt16(0xBEEF);
            writer.WriteInt32(-123456789);
            writer.WriteUInt32(0xDEADBEEF);
            writer.WriteUInt64(0x0123456789ABCDEFUL);
            writer.WriteSingle(-0f);
            writer.WriteSingle(3.25f);
            writer.WriteString("Blüt \u2713 \U0001F600", 64);
            writer.WriteString(string.Empty, 8);
            writer.WriteString(null, 8);
            Assert(!writer.Overflowed, "A payload well inside capacity reported overflow.");

            BloodFXWireReader reader = Open(writer, 128);
            Assert(reader.TryReadByte(out byte b) && b == 0xAB, "Byte did not round-trip.");
            Assert(reader.TryReadBool(out bool t) && t, "True did not round-trip.");
            Assert(reader.TryReadBool(out bool f) && !f, "False did not round-trip.");
            Assert(reader.TryReadUInt16(out ushort u16) && u16 == 0xBEEF, "UInt16 did not round-trip.");
            Assert(reader.TryReadInt32(out int i32) && i32 == -123456789, "Negative Int32 did not round-trip.");
            Assert(reader.TryReadUInt32(out uint u32) && u32 == 0xDEADBEEF, "UInt32 did not round-trip.");
            Assert(reader.TryReadUInt64(out ulong u64) && u64 == 0x0123456789ABCDEFUL, "UInt64 did not round-trip.");
            Assert(reader.TryReadSingle(out float negativeZero)
                   && BitConverter.SingleToInt32Bits(negativeZero) == BitConverter.SingleToInt32Bits(-0f),
                "Single lost its exact bit pattern (-0).");
            Assert(reader.TryReadSingle(out float single) && single == 3.25f, "Single did not round-trip.");
            Assert(reader.TryReadString(64, out string text) && text == "Blüt \u2713 \U0001F600",
                "Multi-byte UTF-8 string did not round-trip.");
            Assert(reader.TryReadString(8, out string empty) && empty.Length == 0, "Empty string did not round-trip.");
            Assert(reader.TryReadString(8, out string fromNull) && fromNull.Length == 0, "Null did not write as empty.");
            Assert(reader.IsAtEnd, "Reader did not end exactly where the writer stopped.");
        }

        private static void CodecIsLittleEndian()
        {
            var writer = new BloodFXWireWriter(16);
            writer.Begin(7);
            writer.WriteUInt32(0x04030201u);
            writer.WriteUInt16(0x0605);
            byte[] expected = { 7, 1, 2, 3, 4, 5, 6 };
            Assert(writer.Length == expected.Length, "Little-endian frame has the wrong length.");
            for (int i = 0; i < expected.Length; i++)
                Assert(writer.Buffer[i] == expected[i], $"Byte {i} is {writer.Buffer[i]}, expected {expected[i]}: not schema-first little-endian.");
        }

        private static void WriterOverflowIsSticky()
        {
            var writer = new BloodFXWireWriter(4);
            writer.Begin(BloodFXWire.SchemaV1);
            writer.WriteUInt32(1u);
            Assert(writer.Overflowed, "A 5-byte payload in a 4-byte writer did not report overflow.");
            Assert(writer.Length == 1, "An overflowing write was partly written.");
            writer.WriteByte(9);
            Assert(writer.Length == 1, "A write after an overflow still landed, so a truncated payload could be sent.");

            writer.Begin(BloodFXWire.SchemaV1);
            writer.WriteByte(9);
            Assert(!writer.Overflowed && writer.Length == 2, "Begin did not rewind an overflowed writer.");
        }

        private static void StringIsCutAtWholeCharacter()
        {
            var writer = new BloodFXWireWriter(64);
            writer.Begin(BloodFXWire.SchemaV1);
            writer.WriteString("ab\U0001F600", 4);
            writer.WriteString("\u00E9\u00E9\u00E9", 5);
            BloodFXWireReader reader = Open(writer, 64);
            Assert(reader.TryReadString(4, out string cutPair) && cutPair == "ab",
                "A surrogate pair that does not fit was split instead of dropped whole.");
            Assert(reader.TryReadString(5, out string cutTwoByte) && cutTwoByte == "\u00E9\u00E9",
                "A 2-byte character that does not fit was split instead of dropped whole.");
            Assert(reader.IsAtEnd, "Cut strings left stray bytes.");
        }

        private static void ReaderRejectsTruncation()
        {
            var writer = new BloodFXWireWriter(16);
            writer.Begin(BloodFXWire.SchemaV1);
            writer.WriteUInt32(42u);
            writer.WriteByte(1);

            Assert(BloodFXWireReader.TryOpen(writer.Buffer, 3, 16, BloodFXWire.SchemaV1, out BloodFXWireReader reader),
                "A short but non-empty frame should open; its reads must fail instead.");
            Assert(!reader.TryReadUInt32(out _), "Reading 4 bytes from a 2-byte remainder succeeded.");
            Assert(reader.Failed, "A failed read did not mark the reader failed.");
            Assert(!reader.TryReadByte(out _), "The reader recovered after a failed read, so a truncated payload could still be acted on.");
            Assert(!reader.IsAtEnd, "A failed reader reported a clean end.");
        }

        private static void ReaderRefusesBadFrames()
        {
            var buffer = new byte[8];
            buffer[0] = BloodFXWire.SchemaV1;
            Assert(!BloodFXWireReader.TryOpen(buffer, 0, 8, BloodFXWire.SchemaV1, out BloodFXWireReader empty) && empty.Failed,
                "An empty payload opened.");
            Assert(!BloodFXWireReader.TryOpen(buffer, 8, 7, BloodFXWire.SchemaV1, out _),
                "A payload past the kind's ceiling opened.");
            Assert(!BloodFXWireReader.TryOpen(buffer, 9, 64, BloodFXWire.SchemaV1, out _),
                "A length past the buffer opened.");
            Assert(!BloodFXWireReader.TryOpen(null, 1, 64, BloodFXWire.SchemaV1, out _), "A null buffer opened.");
            buffer[0] = 2;
            Assert(!BloodFXWireReader.TryOpen(buffer, 4, 64, BloodFXWire.SchemaV1, out _),
                "A payload with another schema byte opened.");
        }

        private static void ReaderRejectsHostileStringLength()
        {
            byte[] overBound = { BloodFXWire.SchemaV1, 200, 0, (byte)'a' };
            BloodFXWireReader reader = OpenRaw(overBound, overBound.Length, 64);
            Assert(!reader.TryReadString(32, out _), "A string longer than its bound was accepted.");

            byte[] overPayload = { BloodFXWire.SchemaV1, 10, 0, (byte)'a', (byte)'b', (byte)'c' };
            reader = OpenRaw(overPayload, overPayload.Length, 64);
            Assert(!reader.TryReadString(32, out _), "A string longer than the remaining payload was accepted.");
        }

        private static void ReaderBoolIsStrict()
        {
            byte[] payload = { BloodFXWire.SchemaV1, 2 };
            BloodFXWireReader reader = OpenRaw(payload, payload.Length, 8);
            Assert(!reader.TryReadBool(out _), "Byte 2 decoded as a boolean.");
            Assert(reader.Failed, "A bad boolean did not fail the reader.");
        }

        private static void SendableNeedsSchemaAndCeiling()
        {
            BloodFXWireKind kind = BloodFXWire.Footprint;
            var payload = new byte[kind.MaxPayloadBytes + 1];
            payload[0] = kind.Schema;
            Assert(BloodFXWire.IsSendable(kind, payload, kind.MaxPayloadBytes), "A payload at the ceiling was refused.");
            Assert(!BloodFXWire.IsSendable(kind, payload, kind.MaxPayloadBytes + 1), "A payload past the ceiling was sendable.");
            Assert(!BloodFXWire.IsSendable(kind, payload, 0), "An empty payload was sendable.");
            Assert(!BloodFXWire.IsSendable(kind, payload, payload.Length + 1), "A length past the buffer was sendable.");
            payload[0] = (byte)(kind.Schema + 1);
            Assert(!BloodFXWire.IsSendable(kind, payload, 4), "A payload without the kind's schema byte was sendable.");
        }

        private static void WireKindsFitTheirDelivery()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < BloodFXWire.All.Length; i++)
            {
                BloodFXWireKind kind = BloodFXWire.All[i];
                Assert(kind.Index == i, $"{kind.Name} sits at {i} but claims index {kind.Index}; handler tables would misroute it.");
                Assert(names.Add(kind.Name), $"Wire name {kind.Name} is used twice.");
                Assert(BloodFXWire.TryGetKind(kind.Name, out BloodFXWireKind found) && found.Index == i,
                    $"{kind.Name} cannot be found by name.");
                if (!kind.Fragmented)
                {
                    Assert(kind.MaxPayloadBytes <= BloodFXWire.UnfragmentedMaxPayloadBytes,
                        $"{kind.Name} is sent unfragmented but allows {kind.MaxPayloadBytes} bytes.");
                }
                else
                {
                    // UnityTransport refuses a message past its MaxPayloadSize (6144 by default),
                    // fragmented or not, so a larger snapshot would never reach a joiner.
                    Assert(kind.MaxPayloadBytes <= UnityTransportDefaultMaxPayloadSize,
                        $"{kind.Name} allows {kind.MaxPayloadBytes} bytes, past UnityTransport's default {UnityTransportDefaultMaxPayloadSize}.");
                }
            }

            Assert(BloodFXWire.GibSnapshot.Fragmented && BloodFXWire.FootprintSnapshot.Fragmented,
                "Join snapshots must travel fragmented.");
            Assert(BloodFXWire.Hello.MaxPayloadBytes >= 1 + 1 + 1 + 2 + BloodFXHello.MaxVersionBytes,
                "The largest Hello does not fit the Hello ceiling, so it would be refused.");
            Assert(BloodFXWire.Policy.MaxPayloadBytes >= BloodFXPolicy.PayloadBytes,
                "A Policy does not fit the Policy ceiling, so it would be refused.");
            Assert(BloodFXWire.Hello.Allows(BloodFXWireDirection.ToServer) && !BloodFXWire.Hello.Allows(BloodFXWireDirection.ToClients),
                "Hello must travel client to host only.");
            Assert(BloodFXWire.Policy.Allows(BloodFXWireDirection.ToClients) && !BloodFXWire.Policy.Allows(BloodFXWireDirection.ToServer),
                "Policy must travel host to client only.");
            Assert(BloodFXWire.Footprint.Allows(BloodFXWireDirection.ToServer) && BloodFXWire.Footprint.Allows(BloodFXWireDirection.ToClients),
                "Footprint must travel owner to host and host to clients.");
            Assert(!BloodFXWire.TryGetKind("y4ngz.bloodfx.hello.v1", out _), "Wire names must match exactly (ordinal).");
        }

        private static void HelloRoundTripsAndRejectsMalformed()
        {
            var writer = new BloodFXWireWriter(BloodFXWire.Hello.MaxPayloadBytes);
            new BloodFXHello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint, "1.1.0").Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.Hello.MaxPayloadBytes);
            Assert(BloodFXHello.TryRead(ref reader, out BloodFXHello hello), "A valid Hello was rejected.");
            Assert(hello.Protocol == BloodFXHello.ProtocolV1
                   && hello.Capabilities == (BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint)
                   && hello.PluginVersion == "1.1.0",
                "Hello fields did not round-trip.");

            reader = OpenRaw(writer.Buffer, writer.Length - 1, BloodFXWire.Hello.MaxPayloadBytes);
            Assert(!BloodFXHello.TryRead(ref reader, out _), "A truncated Hello was accepted.");

            byte[] trailing = new byte[writer.Length + 1];
            Array.Copy(writer.Buffer, trailing, writer.Length);
            reader = OpenRaw(trailing, trailing.Length, BloodFXWire.Hello.MaxPayloadBytes);
            Assert(!BloodFXHello.TryRead(ref reader, out _), "A Hello with trailing bytes was accepted.");
        }

        private static void HelloCarriesHeadBodyBit()
        {
            BloodFXCapabilities all = BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint | BloodFXCapabilities.HeadBody;
            Assert(RoundTripHelloCapabilities((byte)all) == (byte)all, "The HeadBody bit did not survive a Hello.");
            Assert(RoundTripHelloCapabilities((byte)BloodFXCapabilities.HeadBody) == (byte)BloodFXCapabilities.HeadBody,
                "HeadBody alone did not survive a Hello.");
        }

        private static void HelloKeepsTearAndSpillBits()
        {
            // 0x40 and 0x80, once bits no build named, are KindTear and KindSpill since #1414 S2. A
            // peer announcing them keeps them through the codec, and they neither hide the feature
            // bits announced beside them nor stand in for one it did not announce.
            byte newer = (byte)(BloodFXCapabilities.KindSpill | BloodFXCapabilities.KindTear | BloodFXCapabilities.Gib | BloodFXCapabilities.HeadBody);
            Assert(RoundTripHelloCapabilities(newer) == newer, "A Hello with the Tear and Spill bits lost or changed them.");

            var peers = NewPeers();
            peers.Announce(5, Hello(BloodFXHello.ProtocolV1, (BloodFXCapabilities)newer));
            Assert(peers.FindGap(BloodFXCapabilities.Gib | BloodFXCapabilities.HeadBody, out _) == BloodFXPeerGap.None,
                "The Tear and Spill bits hid the Gib and HeadBody bits the peer announced.");
            Assert(peers.FindGap(BloodFXCapabilities.Footprint, out ulong lacking) == BloodFXPeerGap.MissingCapability && lacking == 5,
                "The Tear or Spill bit was read as Footprint, which the peer did not announce.");
        }

        private static byte RoundTripHelloCapabilities(byte capabilities)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.Hello.MaxPayloadBytes);
            new BloodFXHello(BloodFXHello.ProtocolV1, (BloodFXCapabilities)capabilities, "1.1.0").Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.Hello.MaxPayloadBytes);
            Assert(BloodFXHello.TryRead(ref reader, out BloodFXHello hello), $"A Hello with capabilities 0x{capabilities:X2} was rejected.");
            return (byte)hello.Capabilities;
        }

        private static void HelloVersionIsBounded()
        {
            string longVersion = new string('9', BloodFXHello.MaxVersionBytes + 8);
            var writer = new BloodFXWireWriter(BloodFXWire.Hello.MaxPayloadBytes);
            new BloodFXHello(BloodFXHello.ProtocolV1, BloodFXCapabilities.None, longVersion).Write(writer);
            Assert(!writer.Overflowed, "An over-long version overflowed the Hello instead of being cut.");
            BloodFXWireReader reader = Open(writer, BloodFXWire.Hello.MaxPayloadBytes);
            Assert(BloodFXHello.TryRead(ref reader, out BloodFXHello hello)
                   && hello.PluginVersion.Length == BloodFXHello.MaxVersionBytes,
                "The cut version did not come back at its bound.");

            var hostile = new byte[1 + 1 + 1 + 2 + 40];
            hostile[0] = BloodFXWire.SchemaV1;
            hostile[1] = BloodFXHello.ProtocolV1;
            hostile[3] = 40;
            reader = OpenRaw(hostile, hostile.Length, BloodFXWire.Hello.MaxPayloadBytes);
            Assert(!BloodFXHello.TryRead(ref reader, out _), "A Hello whose version exceeds the bound was accepted.");
        }

        private static void PolicyRoundTrips()
        {
            var policy = new BloodFXPolicy(77u, true, true, 1u << BlastValue | 1u << 18, 42.5f);
            BloodFXPolicy back = RoundTripPolicy(policy);
            Assert(back.Epoch == 77u && back.GibAllowed && back.HostRelaysFootprints
                   && back.CauseMask == (1u << BlastValue | 1u << 18) && back.GibPieceLifetimeSeconds == 42.5f,
                "Policy fields did not round-trip.");

            back = RoundTripPolicy(new BloodFXPolicy(3u, false, true, 0u, 10f));
            Assert(!back.GibAllowed && back.HostRelaysFootprints, "Flags did not round-trip independently.");
        }

        private static void PolicyRejectsMalformed()
        {
            var writer = new BloodFXWireWriter(BloodFXWire.Policy.MaxPayloadBytes);
            new BloodFXPolicy(1u, true, false, 8u, 60f).Write(writer);

            byte[] bytes = Copy(writer);
            bytes[5] = 0x04;
            Assert(!DecodePolicy(bytes, bytes.Length), "A Policy with an unknown flag bit was accepted.");

            bytes = PolicyBytesWithLifetime(float.NaN);
            Assert(!DecodePolicy(bytes, bytes.Length), "A Policy with a NaN lifetime was accepted.");
            bytes = PolicyBytesWithLifetime(-1f);
            Assert(!DecodePolicy(bytes, bytes.Length), "A Policy with a negative lifetime was accepted.");
            bytes = PolicyBytesWithLifetime(float.PositiveInfinity);
            Assert(!DecodePolicy(bytes, bytes.Length), "A Policy with an infinite lifetime was accepted.");

            bytes = Copy(writer);
            Assert(!DecodePolicy(bytes, bytes.Length - 1), "A truncated Policy was accepted.");

            byte[] trailing = new byte[writer.Length + 1];
            Array.Copy(writer.Buffer, trailing, writer.Length);
            Assert(!DecodePolicy(trailing, trailing.Length), "A Policy with trailing bytes was accepted.");
        }

        private static void PolicyV1CarriesNoRules()
        {
            BloodFXPolicy back = RoundTripPolicy(new BloodFXPolicy(4u, true, false, BlastMask, 30f));
            Assert(!back.HasRules, "A Policy.v1 read back with gib rules.");

            // The host sends v1 to a peer without GibRules; the rules it holds must not leak into the
            // 14-byte layout, and the old peer must still read the footprint and cause fields.
            var withRules = new BloodFXPolicy(9u, true, true, BlastMask, 45f, CustomRules());
            var writer = new BloodFXWireWriter(BloodFXWire.Policy.MaxPayloadBytes);
            withRules.Write(writer);
            Assert(!writer.Overflowed && writer.Length == BloodFXPolicy.PayloadBytes,
                $"A Policy.v1 of a policy with rules is {writer.Length} bytes, expected {BloodFXPolicy.PayloadBytes}.");
            back = RoundTripPolicy(withRules);
            Assert(!back.HasRules && back.Epoch == 9u && back.GibAllowed && back.HostRelaysFootprints
                   && back.CauseMask == BlastMask && back.GibPieceLifetimeSeconds == 45f,
                "A Policy.v1 of a policy with rules lost a v1 field or gained rules.");
        }

        private static void PolicyV2RoundTrips()
        {
            BloodFXGibRules rules = CustomRules();
            var policy = new BloodFXPolicy(0xA1B2C3D4u, true, true, BlastMask | 1u << 18, 77.5f, rules);
            byte[] bytes = PolicyV2Bytes(policy);
            Assert(bytes.Length == BloodFXPolicy.PayloadBytesV2 && bytes.Length <= BloodFXWire.PolicyV2.MaxPayloadBytes,
                $"A Policy.v2 is {bytes.Length} bytes, expected {BloodFXPolicy.PayloadBytesV2} within the {BloodFXWire.PolicyV2.MaxPayloadBytes}-byte ceiling.");
            Assert(BloodFXWire.IsSendable(BloodFXWire.PolicyV2, bytes, bytes.Length), "A Policy.v2 is not sendable as Policy.v2.");

            Assert(DecodePolicyV2(bytes, bytes.Length, out BloodFXPolicy back), "A valid Policy.v2 was rejected.");
            Assert(back.Epoch == 0xA1B2C3D4u && back.GibAllowed && back.HostRelaysFootprints
                   && back.CauseMask == (BlastMask | 1u << 18) && back.GibPieceLifetimeSeconds == 77.5f,
                "A Policy.v2 lost a v1 field.");
            Assert(back.HasRules, "A Policy.v2 read back without rules.");

            BloodFXGibRules got = back.Rules;
            Assert(got.RoundSalt == 0x0BADF00Du && got.DeathChance == 37 && got.PartialCauseMask == (1u << 7 | 1u << 18)
                   && got.PartialChance == 12 && got.PartialLimbs == (BloodFXGibLimbs.Head | BloodFXGibLimbs.Leg)
                   && got.HostKindMask == (byte)(BloodFXGibKinds.Bit(BloodFXGibKind.Full) | BloodFXGibKinds.Bit(BloodFXGibKind.Spill)),
                "A Policy.v2 lost a rule field.");
            for (int i = 0; i < BloodFXGibSourceTable.Count; i++)
            {
                BloodFXGibSourceRule sent = rules.Source(i);
                BloodFXGibSourceRule read = got.Source(i);
                Assert(read.Kind == sent.Kind && read.Chance == sent.Chance,
                    $"Source {BloodFXGibSourceTable.Key(i)} came back {read.Kind} {read.Chance}%, sent {sent.Kind} {sent.Chance}%.");
            }

            // The velocity rules are not on the v2 layout: a 1.1.0 peer has none, and rules read from it carry none.
            Assert(rules.HasVelocityRules && policy.Version == 3 && !got.HasVelocityRules && back.Version == 2 && !back.SameContentAs(policy),
                $"A Policy.v2 written from v3 rules is version {back.Version} with {got.DescribeVelocity()}; expected version 2 with no velocity rules.");

            // The v2 slots keep BloodVFX 1.1.0's order; the retired Spike Trap (0) and Barber (3) are written Off.
            Assert(bytes[26] == BloodFXGibSourceTable.V2SlotCount
                   && bytes[27 + 2 * SlotSpikeTrap] == 0 && bytes[28 + 2 * SlotSpikeTrap] == 0
                   && bytes[27 + 2 * SlotBarber] == 0 && bytes[28 + 2 * SlotBarber] == 0
                   && bytes[27 + 2 * SlotJester] == (byte)rules.Source(BloodFXGibSourceTable.JesterIndex).Kind
                   && bytes[28 + 2 * SlotJester] == rules.Source(BloodFXGibSourceTable.JesterIndex).Chance
                   && bytes[27 + 2 * SlotEyelessDog] == (byte)rules.Source(BloodFXGibSourceTable.EyelessDogIndex).Kind
                   && bytes[28 + 2 * SlotEyelessDog] == rules.Source(BloodFXGibSourceTable.EyelessDogIndex).Chance,
                "The Policy.v2 source slots are not BloodVFX 1.1.0's: eight slots, Spike Trap and Barber Off.");
        }

        private static void PolicyV2RejectsMalformed()
        {
            byte[] good = PolicyV2Bytes(new BloodFXPolicy(2u, true, false, BlastMask, 60f, CustomRules()));
            Assert(DecodePolicyV2(good, good.Length, out _), "A valid Policy.v2 was rejected.");

            // Rules start after the 14 v1 bytes: salt 14-17, death chance 18, partial causes 19-22,
            // partial chance 23, limbs 24, kind mask 25, source count 26, then (kind, chance) pairs.
            AssertPolicyV2Rejected(good, 18, 101, "a death chance of 101");
            AssertPolicyV2Rejected(good, 23, 101, "a partial chance of 101");
            AssertPolicyV2Rejected(good, 28 + 2 * SlotJester, 101, "a source chance of 101");
            AssertPolicyV2Rejected(good, 26, BloodFXGibSourceTable.V2SlotCount - 1, "one source fewer than the eight slots");
            AssertPolicyV2Rejected(good, 26, BloodFXGibSourceTable.V2SlotCount + 1, "one source more than the eight slots");
            AssertPolicyV2Rejected(good, 26, BloodFXGibSourceTable.Count, "the Policy.v3 source count");
            AssertPolicyV2Rejected(good, 27 + 2 * SlotBarber, (byte)BloodFXGibKind.Tear, "a retired Barber slot of Tear");
            AssertPolicyV2Rejected(good, 27 + 2 * SlotSpikeTrap, (byte)BloodFXGibKind.Split, "a retired Spike Trap slot of Split");
            AssertPolicyV2Rejected(good, 27 + 2 * SlotEyelessDog, (byte)BloodFXGibKind.Full, "an Eyeless Dog rule of Full");
            AssertPolicyV2Rejected(good, 27 + 2 * SlotSpikeTrap, 6, "a source kind past Spill");
            AssertPolicyV2Rejected(good, 24, 0x08, "an unknown limb bit");
            AssertPolicyV2Rejected(good, 25, 0x01, "the None bit in the kind mask");
            AssertPolicyV2Rejected(good, 25, 0x40, "a kind-mask bit past Spill");

            // A 1.1.0 host's retired slots may carry what 1.1.0 allowed there: Spike Trap Full, Barber Full or Split. They are read past.
            byte[] oldHost = (byte[])good.Clone();
            oldHost[27 + 2 * SlotSpikeTrap] = (byte)BloodFXGibKind.Full;
            oldHost[27 + 2 * SlotBarber] = (byte)BloodFXGibKind.Split;
            Assert(DecodePolicyV2(oldHost, oldHost.Length, out BloodFXPolicy fromOldHost) && fromOldHost.Rules.SameContentAs(DecodedGood(good)),
                "A Policy.v2 from a 1.1.0 host (Spike Trap Full, Barber Split) was rejected, or its retired slots changed a current rule.");

            byte[] edge = (byte[])good.Clone();
            edge[18] = 100;
            edge[24] = (byte)BloodFXGibLimbs.All;
            edge[25] = 0x3E;
            Assert(DecodePolicyV2(edge, edge.Length, out BloodFXPolicy atEdge)
                   && atEdge.Rules.DeathChance == 100 && atEdge.Rules.PartialLimbs == BloodFXGibLimbs.All && atEdge.Rules.HostKindMask == 0x3E,
                "A Policy.v2 at every boundary (chance 100, every limb, every kind) was rejected.");

            Assert(!DecodePolicyV2(good, good.Length - 1, out _), "A truncated Policy.v2 was accepted.");
            Assert(!DecodePolicyV2(good, BloodFXPolicy.PayloadBytes, out _), "A Policy.v2 with only the v1 fields was accepted.");
            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!DecodePolicyV2(trailing, trailing.Length, out _), "A Policy.v2 with a trailing byte was accepted.");
            Assert(!DecodePolicy(good, good.Length), "The Policy.v1 decoder accepted a Policy.v2 payload.");
        }

        private static void HelloCarriesGibRulesBit()
        {
            BloodFXCapabilities current = BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint | BloodFXCapabilities.HeadBody
                                          | BloodFXCapabilities.GibRules;
            Assert(RoundTripHelloCapabilities((byte)current) == (byte)current, "The GibRules bit did not survive a Hello.");
            Assert(RoundTripHelloCapabilities((byte)BloodFXCapabilities.GibRules) == (byte)BloodFXCapabilities.GibRules,
                "GibRules alone did not survive a Hello.");

            var peers = NewPeers();
            peers.Announce(3, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.GibRules));
            Assert(peers.FindGap(BloodFXCapabilities.GibRules, out _) == BloodFXPeerGap.None
                   && peers.FindGap(BloodFXCapabilities.Gib, out _) == BloodFXPeerGap.MissingCapability,
                "GibRules was read as the Gib kit, or the kit as GibRules.");
        }

        private static void KindMaskMapsToCapabilities()
        {
            const BloodFXCapabilities gibRules = BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules;
            const byte fullBit = 1 << (int)BloodFXGibKind.Full;
            const byte kindBitsPastFull = (1 << (int)BloodFXGibKind.Partial) | (1 << (int)BloodFXGibKind.Split)
                                          | (1 << (int)BloodFXGibKind.Tear) | (1 << (int)BloodFXGibKind.Spill);

            // Each kind past Full takes its own bit, clear of the four S1 capabilities.
            BloodFXCapabilities seen = BloodFXCapabilities.None;
            foreach (BloodFXGibKind kind in new[] { BloodFXGibKind.Partial, BloodFXGibKind.Split, BloodFXGibKind.Tear, BloodFXGibKind.Spill })
            {
                BloodFXCapabilities bit = BloodFXKindCapabilities.ForKindMask(BloodFXGibKinds.Bit(kind));
                byte value = (byte)bit;
                Assert(value != 0 && (value & (value - 1)) == 0 && (value & 0x0F) == 0 && (bit & seen) == 0,
                    $"{kind} maps to capabilities 0x{value:X2}; expected one bit of its own above GibRules.");
                seen |= bit;
                Assert(BloodFXKindCapabilities.KindMaskOf(gibRules | bit) == (fullBit | BloodFXGibKinds.Bit(kind)),
                    $"{kind}'s capability bit did not come back as Full and {kind}.");
            }

            Assert(BloodFXKindCapabilities.ForKindMask(fullBit) == BloodFXCapabilities.None
                   && BloodFXKindCapabilities.ForKindMask(1 << (int)BloodFXGibKind.None) == BloodFXCapabilities.None,
                "Full or None set a kind capability bit; Full is the Gib bit itself.");

            // Every mask a newer build could register, its unknown kinds (6, 7) included.
            for (int mask = 0; mask <= byte.MaxValue; mask++)
            {
                byte back = BloodFXKindCapabilities.KindMaskOf(gibRules | BloodFXKindCapabilities.ForKindMask((byte)mask));
                Assert(back == (fullBit | (mask & kindBitsPastFull)),
                    $"Kind mask 0x{mask:X2} came back as 0x{back:X2} through the capability bits.");
            }

            BloodFXCapabilities everyKind = BloodFXKindCapabilities.ForKindMask(byte.MaxValue);
            Assert(BloodFXKindCapabilities.KindMaskOf(BloodFXCapabilities.GibRules | everyKind) == 0,
                "A peer without the gib kit (no Gib) was given gib kinds.");
            Assert(BloodFXKindCapabilities.KindMaskOf(BloodFXCapabilities.Gib | everyKind) == 0,
                "A peer without GibRules (an older build that cannot read the v2 gib messages) was given gib kinds.");
            Assert(BloodFXKindCapabilities.KindMaskOf(gibRules | BloodFXCapabilities.Footprint | BloodFXCapabilities.HeadBody) == fullBit,
                "Footprint or HeadBody was read as a gib kind.");
        }

        private static void HelloCarriesKindBits()
        {
            BloodFXCapabilities announced = BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules | BloodFXCapabilities.Footprint
                                            | BloodFXKindCapabilities.ForKindMask(
                                                (1 << (int)BloodFXGibKind.Full) | (1 << (int)BloodFXGibKind.Split) | (1 << (int)BloodFXGibKind.Tear));
            byte back = RoundTripHelloCapabilities((byte)announced);
            Assert(back == (byte)announced, $"A Hello with kind bits came back as 0x{back:X2}, sent 0x{(byte)announced:X2}.");

            var peers = NewPeers();
            peers.Announce(4, Hello(BloodFXHello.ProtocolV1, (BloodFXCapabilities)back));
            Assert(peers.TryGet(4, out BloodFXPeerInfo info)
                   && BloodFXKindCapabilities.KindMaskOf(info.Capabilities)
                      == ((1 << (int)BloodFXGibKind.Full) | (1 << (int)BloodFXGibKind.Split) | (1 << (int)BloodFXGibKind.Tear)),
                "The host did not read Full, Split and Tear back from the announced peer.");
            Assert(peers.FindGap(BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules | BloodFXCapabilities.Footprint, out _) == BloodFXPeerGap.None
                   && peers.FindGap(BloodFXCapabilities.HeadBody, out _) == BloodFXPeerGap.MissingCapability,
                "The kind bits hid a capability the peer announced, or were read as one it did not.");
        }

        private static void WireKindsCarryV2Names()
        {
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibClaim.v2", out BloodFXWireKind claim) && claim.Index == BloodFXWire.GibClaim.Index
                   && claim.Allows(BloodFXWireDirection.ToServer) && !claim.Allows(BloodFXWireDirection.ToClients),
                "GibClaim.v2 does not route to the GibClaim handler, owner to host.");
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibOutcome.v2", out BloodFXWireKind outcome) && outcome.Index == BloodFXWire.GibOutcome.Index
                   && outcome.Allows(BloodFXWireDirection.ToClients) && !outcome.Allows(BloodFXWireDirection.ToServer),
                "GibOutcome.v2 does not route to the GibOutcome handler, host to clients.");
            Assert(!BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibClaim.v1", out _) && !BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibOutcome.v1", out _),
                "A v1 gib claim or outcome still has a handler; its layout would be read as v2.");

            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.Policy.v1", out BloodFXWireKind v1) && v1.Index == 1,
                "Policy.v1 lost its place; a peer without GibRules would get no footprint policy.");
            // Policy.v2 keeps the index S1 gave it; later kinds (GibPartial.v1 at 8, GibSpill.v1 at 9) append after it.
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.Policy.v2", out BloodFXWireKind v2) && v2.Index == 7 && v2.Index == BloodFXWire.PolicyV2.Index,
                "Policy.v2 left index 7: the kinds before it were renumbered, or it moved past a kind appended later.");
            Assert(v2.Allows(BloodFXWireDirection.ToClients) && !v2.Allows(BloodFXWireDirection.ToServer),
                "Policy.v2 must travel host to client only.");
            Assert(BloodFXWire.IsControl(v1) && BloodFXWire.IsControl(v2) && BloodFXWire.IsControl(BloodFXWire.Hello)
                   && !BloodFXWire.IsControl(claim) && !BloodFXWire.IsControl(outcome),
                "The control kinds are not exactly Hello and both Policy versions.");
            Assert(BloodFXPolicy.PayloadBytesV2 <= v2.MaxPayloadBytes, "Policy.v2 does not fit its own ceiling, so it would be refused.");
        }

        private static void WireKindsCarryV3Names()
        {
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.Policy.v3", out BloodFXWireKind v3) && v3.Index == 10 && v3.Index == BloodFXWire.PolicyV3.Index
                   && BloodFXWire.All[10].Name == BloodFXWire.PolicyV3Name,
                "Policy.v3 is not appended at index 10 under its own name.");
            Assert(v3.Allows(BloodFXWireDirection.ToClients) && !v3.Allows(BloodFXWireDirection.ToServer),
                "Policy.v3 must travel host to client only.");
            Assert(BloodFXWire.IsControl(v3), "Policy.v3 is not a control kind, so a client could not receive it before its Hello.");
            Assert(!v3.Fragmented && v3.Schema == BloodFXWire.SchemaV1 && BloodFXPolicy.PayloadBytesV3 <= v3.MaxPayloadBytes,
                $"Policy.v3 is fragmented {v3.Fragmented} or needs {BloodFXPolicy.PayloadBytesV3} bytes of its {v3.MaxPayloadBytes}-byte ceiling.");

            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibClaim.v3", out BloodFXWireKind claim) && claim.Index == 11 && claim.Index == BloodFXWire.GibClaimV3.Index
                   && BloodFXWire.All[11].Name == BloodFXWire.GibClaimV3Name,
                "GibClaim.v3 is not appended at index 11 under its own name.");
            Assert(claim.Allows(BloodFXWireDirection.ToServer) && !claim.Allows(BloodFXWireDirection.ToClients),
                "GibClaim.v3 must travel owner to host only; a client could otherwise forge a claim at its peers.");
            Assert(!BloodFXWire.IsControl(claim) && !claim.Fragmented && claim.Schema == BloodFXWire.SchemaV1
                   && 49 + BloodFXGibSourceTable.MaxKeyBytes <= claim.MaxPayloadBytes,
                $"GibClaim.v3 is a control kind, fragmented ({claim.Fragmented}), or does not fit its {claim.MaxPayloadBytes}-byte ceiling with the longest key.");
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.Policy.v2", out BloodFXWireKind v2) && v2.Index == 7
                   && BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibClaim.v2", out BloodFXWireKind oldClaim) && oldClaim.Index == 2,
                "Policy.v2 or GibClaim.v2 moved: a BloodVFX 1.1.0 peer would route them wrongly.");
        }

        private static void WireKindCarriesGibPartial()
        {
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibPartial.v1", out BloodFXWireKind partial) && partial.Index == 8
                   && partial.Index == BloodFXWire.GibPartial.Index && BloodFXWire.All[8].Name == BloodFXWire.GibPartialName,
                "GibPartial.v1 does not sit at index 8 under its own name.");
            Assert(partial.Allows(BloodFXWireDirection.ToClients) && !partial.Allows(BloodFXWireDirection.ToServer),
                "GibPartial.v1 must travel host to clients only.");
            Assert(!partial.Fragmented && partial.MaxPayloadBytes == 64 && partial.Schema == BloodFXWire.SchemaV1,
                $"GibPartial.v1 allows {partial.MaxPayloadBytes} bytes (fragmented {partial.Fragmented}, schema {partial.Schema}); expected 64, unfragmented, schema 1.");
            Assert(!BloodFXWire.IsControl(partial), "GibPartial.v1 was made a control kind; the gib network could neither register its handler nor send it.");
        }

        private static void WireKindsCarryGibSpill()
        {
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibSpill.v1", out BloodFXWireKind spill) && spill.Index == 9
                   && spill.Index == BloodFXWire.GibSpill.Index,
                "GibSpill.v1 is not appended at index 9 or does not route to the GibSpill handler.");
            Assert(spill.Allows(BloodFXWireDirection.ToClients) && !spill.Allows(BloodFXWireDirection.ToServer),
                "GibSpill.v1 must travel host to client only; a client could otherwise forge a spill at the host.");
            Assert(!BloodFXWire.IsControl(spill), "GibSpill.v1 is a control kind, so no feature could register its handler.");
            Assert(!spill.Fragmented && spill.Schema == BloodFXWire.SchemaV1 && spill.MaxPayloadBytes == 96,
                $"GibSpill.v1 is fragmented {spill.Fragmented}, schema {spill.Schema}, ceiling {spill.MaxPayloadBytes}; expected one packet, schema 1, 96 bytes.");
        }

        // ------------------------------------------------------------------ policy decision

        private static void SoloHostAllowsGibs()
        {
            var peers = NewPeers();
            BloodFXPolicy policy = BloodFXPolicyDecision.Decide(Inputs(), peers, out BloodFXGibVerdict verdict);
            Assert(policy.GibAllowed && verdict == BloodFXGibVerdict.Allowed, "A host alone, with config on and the kit, did not allow gibs.");
            Assert(policy.CauseMask == BlastMask && policy.GibPieceLifetimeSeconds == 60f, "Decision dropped the host's causes or lifetime.");
            Assert(policy.HasRules && policy.Rules.SameContentAs(HostRules), "Decision dropped the host's gib rules.");
        }

        private static void AllCapableAllowsGibs()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.Announce(2, Hello(BloodFXHello.ProtocolV1, GibCapable | BloodFXCapabilities.Footprint));
            Assert(Decide(peers, out _).GibAllowed, "Every client announced the gib kit but gibs stayed off.");
        }

        private static void SilentPeerKeepsGibsOff()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            peers.MarkConnected(2);
            BloodFXPolicy policy = Decide(peers, out BloodFXGibVerdict verdict);
            Assert(!policy.GibAllowed, "A connected client that never announced did not keep gibs off (silence is not consent).");
            Assert(verdict == BloodFXGibVerdict.PeerSilent, $"Silent peer reported as {verdict}.");
        }

        private static void ProtocolMismatchKeepsGibsOff()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            peers.Announce(2, Hello(2, BloodFXCapabilities.Gib));
            BloodFXPolicy policy = Decide(peers, out BloodFXGibVerdict verdict);
            Assert(!policy.GibAllowed, "A client on another protocol, even with the Gib bit, did not keep gibs off.");
            Assert(verdict == BloodFXGibVerdict.PeerProtocolMismatch, $"Protocol mismatch reported as {verdict}.");
        }

        private static void PeerWithoutKitKeepsGibsOff()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Footprint));
            BloodFXPolicy policy = Decide(peers, out BloodFXGibVerdict verdict);
            Assert(!policy.GibAllowed && verdict == BloodFXGibVerdict.PeerMissingGibAssets,
                "A protocol-1 client without the Gib bit did not keep gibs off.");
        }

        private static void JoinerRevokesUntilHello()
        {
            var peers = NewPeers();
            var authority = new BloodFXPolicyAuthority();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, GibCapable));
            Assert(authority.Apply(Decide(peers, out _)) && authority.Current.GibAllowed, "Setup: gibs should start allowed.");
            uint granted = authority.Current.Epoch;

            Assert(peers.MarkConnected(2), "A new joiner was not recorded as connected.");
            Assert(authority.Apply(Decide(peers, out _)), "A joiner did not issue a new epoch.");
            Assert(!authority.Current.GibAllowed, "A joiner did not revoke gibs before its Hello.");
            uint revoked = authority.Current.Epoch;
            Assert(revoked > granted, "The revoking epoch is not newer than the grant it replaces.");

            peers.Announce(2, Hello(BloodFXHello.ProtocolV1, GibCapable));
            Assert(authority.Apply(Decide(peers, out _)) && authority.Current.GibAllowed,
                "The joiner's capable Hello did not restore gibs.");
            Assert(authority.Current.Epoch > revoked, "The restoring epoch is not newer than the revocation.");
        }

        private static void LeaverRestoresGibs()
        {
            var peers = NewPeers();
            var authority = new BloodFXPolicyAuthority();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.MarkConnected(2);
            authority.Apply(Decide(peers, out _));
            Assert(!authority.Current.GibAllowed, "Setup: a silent peer should keep gibs off.");

            Assert(peers.Remove(2), "The silent peer's disconnect was not recorded.");
            Assert(authority.Apply(Decide(peers, out _)) && authority.Current.GibAllowed,
                "Gibs stayed off after the only blocking client left.");
        }

        private static void HostConfigOffKeepsGibsOff()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            BloodFXPolicy policy = BloodFXPolicyDecision.Decide(Inputs(gibEnabled: false), peers, out BloodFXGibVerdict verdict);
            Assert(!policy.GibAllowed && verdict == BloodFXGibVerdict.HostConfigOff,
                "Gibs were allowed with the host's 'Gore Deaths' Off.");
        }

        private static void HostMissingAssetsKeepsGibsOff()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            BloodFXPolicy policy = BloodFXPolicyDecision.Decide(Inputs(hostAssets: false), peers, out BloodFXGibVerdict verdict);
            Assert(!policy.GibAllowed && verdict == BloodFXGibVerdict.HostMissingAssets,
                "Gibs were allowed on a host without the gib kit.");
        }

        private static void FootprintRelayFollowsHostSetting()
        {
            var peers = NewPeers();
            peers.MarkConnected(1);
            Assert(BloodFXPolicyDecision.Decide(Inputs(), peers, out _).HostRelaysFootprints,
                "A silent peer turned off footprint relay; relay is filtered per recipient, not lobby-wide.");
            Assert(!BloodFXPolicyDecision.Decide(Inputs(footprints: false), peers, out _).HostRelaysFootprints,
                "Footprint relay stayed on with the host's setting off.");
        }

        private static void UnchangedDecisionKeepsEpoch()
        {
            var peers = NewPeers();
            var authority = new BloodFXPolicyAuthority();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, GibCapable));
            authority.Apply(Decide(peers, out _));
            uint epoch = authority.Current.Epoch;

            Assert(peers.Announce(1, Hello(BloodFXHello.ProtocolV1, GibCapable)) == BloodFXAnnounceResult.Unchanged,
                "A repeated identical Hello was not reported unchanged.");
            Assert(!authority.Apply(Decide(peers, out _)), "An unchanged decision issued a new epoch (policy churn).");
            Assert(authority.Current.Epoch == epoch, "An unchanged decision moved the epoch.");

            peers.MarkConnected(2);
            authority.Apply(Decide(peers, out _));
            uint revoked = authority.Current.Epoch;
            peers.MarkConnected(3);
            Assert(!authority.Apply(Decide(peers, out _)) && authority.Current.Epoch == revoked,
                "A second joiner re-revoked an already revoked policy.");
        }

        private static void AuthorityResetRestartsEpochs()
        {
            var authority = new BloodFXPolicyAuthority();
            var decided = new BloodFXPolicy(0u, false, false, 0u, 0f);
            Assert(authority.Apply(decided) && authority.Current.Epoch == 1u,
                "The first decision of a session was not issued as epoch 1, even though it equals the default.");
            authority.Apply(decided.WithEpoch(0u));
            authority.Apply(new BloodFXPolicy(0u, true, false, 0u, 0f));
            Assert(authority.Current.Epoch == 2u, "A content change did not advance the epoch by one.");

            authority.Reset();
            Assert(!authority.HasIssued && authority.Current.Epoch == 0u && !authority.Current.GibAllowed,
                "Reset did not return to nothing issued and nothing allowed.");
            Assert(authority.Apply(new BloodFXPolicy(0u, true, false, 0u, 0f)) && authority.Current.Epoch == 1u,
                "Epochs did not restart after a session reset.");
        }

        private static void PeerWithoutGibRulesKeepsGibsOff()
        {
            // A BloodVFX build from before #1414 announces the gib kit but cannot read the rules: it
            // would decide its own deaths by the cause list alone.
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.Announce(2, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint));
            BloodFXPolicy policy = Decide(peers, out BloodFXGibVerdict verdict);
            Assert(!policy.GibAllowed && verdict == BloodFXGibVerdict.PeerMissingGibRules,
                $"A peer with the kit but without GibRules gave {verdict}, gibAllowed={policy.GibAllowed}.");
            Assert(policy.HostRelaysFootprints, "A peer without GibRules turned off footprint relay.");

            // The kit gap is reported first: a peer lacking both is missing the assets.
            peers.Announce(2, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Footprint));
            Decide(peers, out verdict);
            Assert(verdict == BloodFXGibVerdict.PeerMissingGibAssets, $"A peer without the kit or GibRules gave {verdict}.");

            peers.Announce(2, Hello(BloodFXHello.ProtocolV1, GibCapable));
            Assert(Decide(peers, out verdict).GibAllowed && verdict == BloodFXGibVerdict.Allowed,
                "Gibs stayed off once the old peer announced GibRules.");
        }

        private static void RulesChangeIssuesNewEpoch()
        {
            var peers = NewPeers();
            var authority = new BloodFXPolicyAuthority();
            Assert(authority.Apply(BloodFXPolicyDecision.Decide(Inputs(), peers, out _)), "Setup: the first decision was not issued.");
            uint first = authority.Current.Epoch;

            Assert(!authority.Apply(BloodFXPolicyDecision.Decide(Inputs(rules: HostRules.WithSalt(HostRules.RoundSalt)), peers, out _)),
                "Identical rules issued a new epoch (policy churn).");
            Assert(authority.Apply(BloodFXPolicyDecision.Decide(Inputs(rules: HostRules.WithSalt(HostRules.RoundSalt + 1u)), peers, out _))
                   && authority.Current.Epoch == first + 1u,
                "A new round salt did not issue a new epoch; clients would keep rolling with the old one.");
            Assert(authority.Apply(BloodFXPolicyDecision.Decide(Inputs(rules: CustomRules()), peers, out _))
                   && authority.Current.Rules.SameContentAs(CustomRules()),
                "A changed source rule did not issue a new epoch carrying it.");
        }

        private static void AuthorityKeepsLastIssued()
        {
            const int history = BloodFXPolicyAuthority.IssuedHistory;
            const uint last = history + 1;
            var authority = new BloodFXPolicyAuthority();
            for (int i = 1; i <= last; i++)
            {
                // Each policy differs in its lifetime so every Apply issues an epoch (1..last).
                Assert(authority.Apply(new BloodFXPolicy(0u, true, false, BlastMask, 10f * i, HostRules)), $"Policy {i} was not issued.");
            }

            Assert(authority.Current.Epoch == last, $"{last} issues ended at epoch {authority.Current.Epoch}.");
            Assert(!authority.TryGetIssued(1u, out _), $"Epoch 1, {last} issues old, was still remembered.");
            for (uint epoch = 2u; epoch <= last; epoch++)
            {
                Assert(authority.TryGetIssued(epoch, out BloodFXPolicy issued) && issued.Epoch == epoch
                       && issued.GibPieceLifetimeSeconds == 10f * epoch && issued.HasRules,
                    $"Epoch {epoch}, one of the last {history}, was not found with its own content.");
            }

            Assert(!authority.TryGetIssued(last + 1u, out _) && !authority.TryGetIssued(0u, out _),
                "An epoch never issued was found.");

            authority.Reset();
            Assert(!authority.TryGetIssued(last, out _) && !authority.TryGetIssued(2u, out _),
                "A session reset kept the issued history; a claim from the old session would be judged by it.");
            authority.Apply(new BloodFXPolicy(0u, true, false, BlastMask, 99f, HostRules));
            Assert(authority.TryGetIssued(1u, out BloodFXPolicy fresh) && fresh.GibPieceLifetimeSeconds == 99f,
                "After a reset, epoch 1 resolved to an old session's policy.");
        }

        // ------------------------------------------------------------------ registry

        private static void RecipientsFilterByCapability()
        {
            var peers = NewPeers();
            peers.Announce(5, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint));
            peers.MarkConnected(6);
            peers.Announce(7, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Footprint));
            peers.Announce(8, Hello(2, BloodFXCapabilities.Footprint));
            peers.Announce(9, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));

            AssertSequence(Collect(peers, BloodFXCapabilities.Footprint, null), new ulong[] { 5, 7 },
                "Footprint recipients must be the protocol-1 clients with the Footprint bit, in connection order.");
            AssertSequence(Collect(peers, BloodFXCapabilities.Footprint, 5), new ulong[] { 7 },
                "The excepted client (the print's owner) was not left out.");
            AssertSequence(Collect(peers, BloodFXCapabilities.Gib, null), new ulong[] { 5, 9 },
                "Gib recipients must be the protocol-1 clients with the Gib bit.");
            AssertSequence(Collect(peers, BloodFXCapabilities.None, null), new ulong[] { 5, 7, 9 },
                "Capability None must mean every protocol-1 client, and never a silent or mismatched one.");
        }

        private static void PolicyRecipientsSplitByGibRules()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(2, BloodFXCapabilities.None));
            peers.MarkConnected(2);
            peers.Announce(3, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            peers.Announce(4, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.Announce(5, Hello(2, BloodFXCapabilities.GibRules));
            peers.Announce(6, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.GibRules));

            var v1 = new List<ulong>();
            var v2 = new List<ulong>();
            peers.PartitionAnnounced(BloodFXCapabilities.GibRules, v1, v2);
            AssertSequence(v2, new ulong[] { 4, 6 }, "Policy.v2 must reach exactly the protocol-1 peers that announced GibRules.");
            AssertSequence(v1, new ulong[] { 1, 3, 5 },
                "Policy.v1 must reach every other announced peer (mismatched ones included, so their Hellos stop) and no silent one.");
        }

        private static void AnnounceResults()
        {
            var peers = NewPeers();
            Assert(peers.Announce(4, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib)) == BloodFXAnnounceResult.Added,
                "A first Hello was not reported as added.");
            Assert(peers.IsConnected(4), "A Hello did not mark its sender connected.");
            Assert(peers.Announce(4, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib)) == BloodFXAnnounceResult.Unchanged,
                "A retried identical Hello was not unchanged (ClientReady would fire twice).");
            Assert(peers.Announce(4, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint))
                   == BloodFXAnnounceResult.Changed,
                "A Hello with new capabilities was not reported as changed.");
            Assert(peers.TryGet(4, out BloodFXPeerInfo info) && info.Has(BloodFXCapabilities.Footprint),
                "A changed Hello did not replace the stored capabilities.");

            Assert(peers.Announce(Host, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib)) == BloodFXAnnounceResult.Unchanged,
                "The host's own id was accepted as an announcing client.");
            Assert(!peers.MarkConnected(Host) && !peers.IsConnected(Host), "The host's own id joined the connected set.");
        }

        private static void RemoveForgetsClient()
        {
            var peers = NewPeers();
            peers.Announce(4, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            peers.MarkConnected(5);
            Assert(peers.Remove(4) && !peers.IsConnected(4) && !peers.TryGet(4, out _),
                "Removing an announced client left it in the registry.");
            Assert(peers.Remove(5) && !peers.IsConnected(5), "Removing a silent client left it connected.");
            Assert(!peers.Remove(99), "Removing an unknown client reported a change.");
            Assert(peers.ConnectedCount == 0 && peers.AnnouncedCount == 0, "Registry is not empty after every client left.");
        }

        private static void GibOnlyPeerLacksHeadBody()
        {
            // A BloodVFX build from before the grabbable head announces Gib and Footprint only.
            var peers = NewPeers();
            peers.Announce(4, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib | BloodFXCapabilities.HeadBody));
            peers.Announce(6, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint));

            Assert(peers.FindGap(BloodFXCapabilities.Gib, out _) == BloodFXPeerGap.None,
                "A Gib-only peer blocked gib deaths, which need no HeadBody.");
            Assert(peers.FindGap(BloodFXCapabilities.Gib | BloodFXCapabilities.HeadBody, out ulong lacking) == BloodFXPeerGap.MissingCapability
                   && lacking == 6,
                "A Gib-only peer was not reported as missing HeadBody.");
            AssertSequence(Collect(peers, BloodFXCapabilities.Gib | BloodFXCapabilities.HeadBody, null), new ulong[] { 4 },
                "Only the HeadBody peer may be a head recipient.");
        }

        // ------------------------------------------------------------------ client view

        private static void ClientPolicyLifecycle()
        {
            var view = new BloodFXClientPolicy();
            Assert(!view.Received && !view.Current.GibAllowed && !view.Current.HostRelaysFootprints,
                "A client allowed something before the host answered.");

            Assert(view.TryApply(new BloodFXPolicy(5u, true, true, BlastMask, 60f)) && view.Current.GibAllowed,
                "A first policy was not applied.");
            Assert(view.TryApply(new BloodFXPolicy(5u, true, true, BlastMask, 60f)),
                "The same epoch (a targeted reply to a retried Hello) was refused.");
            Assert(!view.TryApply(new BloodFXPolicy(4u, false, false, 0u, 60f)) && view.Current.GibAllowed && view.Current.Epoch == 5u,
                "An older epoch overwrote a newer policy.");
            Assert(view.TryApply(new BloodFXPolicy(6u, false, true, BlastMask, 60f)) && !view.Current.GibAllowed,
                "A newer revoking policy was not applied.");

            view.Reset();
            Assert(!view.Received && !view.Current.GibAllowed && view.Current.Epoch == 0u,
                "After a disconnect the client still held the old host's policy.");
            Assert(view.TryApply(new BloodFXPolicy(1u, true, false, BlastMask, 60f)),
                "A new host's epoch 1 was refused as stale after a reset.");
        }

        // A host on this build sends each epoch as Policy.v3 and then Policy.v2, so a 1.1.0 peer gets
        // its own layout. The v2 copy arrives after the v3 one and must not drop the velocity rules.
        private static void ClientKeepsV3AgainstSameEpochV2()
        {
            BloodFXPolicy v3 = RoundTripPolicyV3(new BloodFXPolicy(5u, true, true, BlastMask, 60f, CustomRules()));
            BloodFXPolicy v2 = RoundTripPolicyV2(new BloodFXPolicy(5u, true, true, BlastMask, 60f, CustomRules()));
            Assert(v3.Version == 3 && v3.Rules.HasVelocityRules && v2.Version == 2 && !v2.Rules.HasVelocityRules && v3.Epoch == v2.Epoch,
                "Setup: the two copies of the epoch are not a v3 and a v2 without velocity rules.");

            var view = new BloodFXClientPolicy();
            Assert(view.TryApply(v3) && view.Current.Rules.HasVelocityRules, "A first Policy.v3 was not applied.");
            Assert(!view.TryApply(v2), "The Policy.v2 copy of the same epoch replaced the Policy.v3.");
            Assert(view.Current.Version == 3 && view.Current.Rules.HasVelocityRules
                   && view.Current.Rules.FullVelocity == 45.5f && view.Current.Rules.PartialVelocity == 7.25f && view.Current.Epoch == 5u,
                "The Policy.v3 lost its velocity rules to the Policy.v2 copy of the same epoch.");
            Assert(view.TryApply(v3) && view.Current.Rules.HasVelocityRules,
                "The same Policy.v3 again (a targeted reply to a retried Hello) was refused.");

            // Whichever copy arrives first, the client ends on the v3.
            view.Reset();
            Assert(view.TryApply(v2) && !view.Current.Rules.HasVelocityRules, "A Policy.v2 on its own was not applied.");
            Assert(view.TryApply(v3) && view.Current.Rules.HasVelocityRules && view.Current.Version == 3,
                "A Policy.v3 arriving after the v2 copy of its epoch did not replace it.");
        }

        private static void ClientAppliesLowerVersionOfNewEpoch()
        {
            BloodFXPolicy v3 = RoundTripPolicyV3(new BloodFXPolicy(5u, true, true, BlastMask, 60f, CustomRules()));
            var view = new BloodFXClientPolicy();
            Assert(view.TryApply(v3), "Setup: the first Policy.v3 was not applied.");

            // A new epoch from a host that no longer sends velocity rules (v2), or no rules at all (v1), is the host's current word.
            BloodFXPolicy newerV2 = RoundTripPolicyV2(new BloodFXPolicy(6u, true, true, BlastMask, 60f, CustomRules()));
            Assert(view.TryApply(newerV2) && view.Current.Epoch == 6u && view.Current.Version == 2 && !view.Current.Rules.HasVelocityRules,
                "A Policy.v2 of a NEW epoch was refused for being a lower version than the held Policy.v3.");

            BloodFXPolicy newerV1 = RoundTripPolicy(new BloodFXPolicy(7u, true, true, BlastMask, 60f));
            Assert(view.TryApply(newerV1) && view.Current.Epoch == 7u && view.Current.Version == 1 && !view.Current.HasRules,
                "A Policy.v1 of a NEW epoch was refused for being a lower version than the held Policy.v2.");

            // The older epoch stays refused whatever its version.
            Assert(!view.TryApply(v3) && view.Current.Epoch == 7u, "An older epoch's Policy.v3 replaced the newer policy.");
        }

        private static void GibNeedsGrantAndCause()
        {
            var granted = new BloodFXPolicy(1u, true, false, BlastMask, 60f);
            Assert(granted.AllowsGibFor(BlastValue), "A granted, selected cause was not allowed.");
            Assert(!granted.AllowsGibFor(7), "An unselected cause was allowed.");
            Assert(!granted.AllowsGibFor(-1) && !granted.AllowsGibFor(40), "An out-of-range cause was allowed.");
            var revoked = new BloodFXPolicy(2u, false, false, BlastMask, 60f);
            Assert(!revoked.AllowsGibFor(BlastValue), "A selected cause was allowed without the grant.");
        }

        // ------------------------------------------------------------------ Hello schedule

        private static void HelloRetryCadence()
        {
            var schedule = new BloodFXHelloSchedule();
            Assert(schedule.ShouldSend(100d), "The first Hello was not due as soon as the client was ready.");
            schedule.OnSent(100d);
            Assert(!schedule.ShouldSend(101.9d), "A retry was due before the 2 s interval.");
            Assert(schedule.ShouldSend(102d), "A retry was not due after 2 s.");

            double now = 100d;
            int sent = 1;
            for (int step = 0; step < 100; step++)
            {
                now += BloodFXHelloSchedule.RetrySeconds;
                if (!schedule.ShouldSend(now))
                    continue;
                schedule.OnSent(now);
                sent++;
            }

            Assert(sent == BloodFXHelloSchedule.MaxAttempts && BloodFXHelloSchedule.MaxAttempts == 15,
                $"Sent {sent} Hellos without an answer; the cap is 15.");
        }

        private static void PolicyStopsHellos()
        {
            var schedule = new BloodFXHelloSchedule();
            schedule.OnSent(0d);
            schedule.OnAnswered();
            Assert(!schedule.ShouldSend(100d), "A Hello was still due after a Policy answered.");
            Assert(!schedule.TryTakeExhausted(1000d), "An answered client reported the host as silent.");

            schedule.Reset();
            Assert(schedule.ShouldSend(0d) && schedule.Attempts == 0 && !schedule.Answered,
                "A new session did not start the Hellos over.");
        }

        private static void HelloExhaustionReportedOnce()
        {
            var schedule = new BloodFXHelloSchedule();
            double now = 0d;
            for (int i = 0; i < BloodFXHelloSchedule.MaxAttempts; i++)
            {
                Assert(!schedule.TryTakeExhausted(now), "Exhaustion was reported while attempts remained.");
                schedule.OnSent(now);
                now += BloodFXHelloSchedule.RetrySeconds;
            }

            Assert(!schedule.TryTakeExhausted(now - 0.5d), "Exhaustion was reported before the last retry window passed.");
            Assert(schedule.TryTakeExhausted(now), "Exhaustion was not reported after the last retry window.");
            Assert(!schedule.TryTakeExhausted(now + 10d), "Exhaustion was reported twice.");
        }

        // ------------------------------------------------------------------ latch

        private static void LatchRelatchesOnlyOnNewManager()
        {
            object first = new object();
            object second = new object();
            Assert(!BloodFXNamedMessageLatch.ShouldRelatch(null, null, false), "Latched with no live messaging manager.");
            Assert(BloodFXNamedMessageLatch.ShouldRelatch(first, null, false), "Did not latch onto the first live manager.");
            Assert(!BloodFXNamedMessageLatch.ShouldRelatch(first, first, false),
                "Re-registered on the manager already latched (every-tick case).");
            Assert(BloodFXNamedMessageLatch.ShouldRelatch(second, first, false),
                "Did not relatch onto a rehost's new messaging manager (#435: handlers go deaf in the second lobby).");
            Assert(!BloodFXNamedMessageLatch.ShouldRelatch(null, first, false), "Latched with the live manager gone.");
        }

        private static void LatchUsesReferenceIdentity()
        {
            var latched = new AlwaysEqual();
            var live = new AlwaysEqual();
            Assert(BloodFXNamedMessageLatch.ShouldRelatch(live, latched, false),
                "Two distinct managers that compare Equal were treated as the same one.");
        }

        private static void LatchHoldsWhileSessionEnds()
        {
            object dying = new object();
            Assert(!BloodFXNamedMessageLatch.ShouldRelatch(dying, null, true),
                "The tick latched back onto a session that GameNetworkManager.Disconnect is tearing down.");
        }

        // ------------------------------------------------------------------ cause mask

        private static void BlastSelectsItsBit()
        {
            Assert(BloodFXCauseMask.Parse("Blast", Supported(), null) == BlastMask, "'Blast' did not select bit 3.");
            Assert(BloodFXCauseMask.Parse("  bLaSt , ", Supported(), null) == BlastMask,
                "Case or surrounding whitespace stopped a supported cause from matching.");
        }

        private static void UnsupportedCausesIgnored()
        {
            var ignored = new List<string>();
            uint mask = BloodFXCauseMask.Parse("Blast, Gunshots, Nonsense, gunshots", Supported(), ignored);
            Assert(mask == BlastMask, "An unsupported cause set a bit.");
            AssertSequence(ignored, new[] { "Gunshots", "Nonsense" },
                "Ignored causes must each be reported once, for one warning.");
        }

        private static void OutOfMaskValueIgnored()
        {
            var supported = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "Far", 40 }, { "Edge", 31 } };
            var ignored = new List<string>();
            uint mask = BloodFXCauseMask.Parse("Far,Edge", supported, ignored);
            Assert(mask == 1u << 31, "A cause value of 31 did not map to the top bit.");
            AssertSequence(ignored, new[] { "Far" }, "A cause value the mask cannot carry was not ignored.");
        }

        private static void BlankListSelectsNothing()
        {
            Assert(BloodFXCauseMask.Parse(null, Supported(), null) == 0u, "A null list selected a cause.");
            Assert(BloodFXCauseMask.Parse("  ", Supported(), null) == 0u, "A blank list selected a cause.");
            Assert(BloodFXCauseMask.Parse(" , ,", Supported(), null) == 0u, "Empty entries selected a cause.");
        }

        // ------------------------------------------------------------------ gib contract

        private static void ValidGibPrefabPasses()
        {
            Assert(BloodFXGibPrefabContract.FindViolation(ValidShape()) == null, "A prefab meeting the contract was rejected.");
        }

        private static void GibContractRejectsViolations()
        {
            AssertRejected(Shape(meshFilters: 2), "two MeshFilters");
            AssertRejected(Shape(meshFilters: 0), "no MeshFilter");
            AssertRejected(Shape(meshAssigned: false), "a MeshFilter without a mesh");
            AssertRejected(Shape(rendererBeside: false), "no MeshRenderer beside the MeshFilter");
            AssertRejected(Shape(skinned: 1), "a SkinnedMeshRenderer");
            AssertRejected(Shape(colliders: 2, rootColliders: 1), "a second collider on a child");
            AssertRejected(Shape(colliders: 2, rootColliders: 2), "two root colliders");
            AssertRejected(Shape(colliders: 1, rootColliders: 0), "a collider only on a child");
            AssertRejected(Shape(colliders: 0, rootColliders: 0), "no collider");
            AssertRejected(Shape(primitive: false), "a mesh (non-primitive) root collider");
            AssertRejected(Shape(rigidbodies: 1), "a Rigidbody");
        }

        private static void GibKitNeedsEveryPart()
        {
            Assert(BloodFXGibPrefabContract.IsCompleteKit(1, 1, 1, 1, 1, 1), "A full kit was not complete.");
            Assert(!BloodFXGibPrefabContract.IsCompleteKit(1, 1, 1, 1, 0, 3), "A kit without a right leg was complete.");
            Assert(!BloodFXGibPrefabContract.IsCompleteKit(0, 1, 1, 1, 1, 3), "A kit without a head was complete.");
            Assert(!BloodFXGibPrefabContract.IsCompleteKit(1, 1, 1, 1, 1, 0), "A kit without a chunk was complete.");
        }

        // ------------------------------------------------------------------ gib claim slot

        private const ulong Client = 5;

        private static void ServerClaimsHostDummySlot()
        {
            // Host dummy in slot 2: server-owned, actualClientId = server id, no client entry.
            var list = new Dictionary<ulong, int> { { Host, 0 } };
            Assert(BloodFXSlotClaim.SenderOwnsSlot(Host, Host, 2, Host, Host, list),
                "The server's claim for a host dummy slot was refused.");
        }

        private static void ClientCannotClaimHostDummySlot()
        {
            var list = new Dictionary<ulong, int> { { Host, 0 }, { Client, 1 } };
            Assert(!BloodFXSlotClaim.SenderOwnsSlot(Client, Host, 2, Host, Host, list),
                "A client's claim for a host dummy slot was accepted.");
        }

        private static void ServerCannotClaimClientSlot()
        {
            var list = new Dictionary<ulong, int> { { Host, 0 }, { Client, 1 } };
            Assert(!BloodFXSlotClaim.SenderOwnsSlot(Host, Host, 1, Client, Client, list),
                "The server's claim for a connected client's slot was accepted.");
            // Even if the server still owned the slot's NetworkObject, a listed client holds it.
            Assert(!BloodFXSlotClaim.SenderOwnsSlot(Host, Host, 1, Client, Host, list),
                "The server's claim for a listed client's server-owned slot was accepted.");
        }

        private static void ServerCannotClaimUnownedDummySlot()
        {
            // Dummy-shaped slot 2 (actualClientId = server id, no client entry) whose NetworkObject
            // the server does not own.
            var list = new Dictionary<ulong, int> { { Host, 0 } };
            Assert(!BloodFXSlotClaim.SenderOwnsSlot(Host, Host, 2, Host, Client, list),
                "The server's claim for a dummy-shaped slot it does not own was accepted.");
        }

        private static void ServerClaimsOwnSlot()
        {
            var list = new Dictionary<ulong, int> { { Host, 0 }, { Client, 1 } };
            Assert(BloodFXSlotClaim.SenderOwnsSlot(Host, Host, 0, Host, Host, list),
                "The server's claim for its own slot was refused.");
        }

        // ------------------------------------------------------------------ round clear hooks

        private static void RoundGoreClearsOnlyOnceTheShipHasLeft()
        {
            // The last death calls ShipLeaveAutomatically, and ShipLeave follows a frame later: a
            // clear at either wipes the gib pieces, decals and pool that death just placed.
            Assert(BloodFXRoundClearHooks.IndexOf("StartOfRound", "ShipLeave") < 0,
                "StartOfRound.ShipLeave clears the round, so the last death's gore is gone a frame after it lands.");
            Assert(BloodFXRoundClearHooks.IndexOf("StartOfRound", "ShipLeaveAutomatically") < 0,
                "StartOfRound.ShipLeaveAutomatically clears the round, inside the last player's death.");

            var hooks = new List<string>();
            foreach (BloodFXRoundClearHook hook in BloodFXRoundClearHooks.All)
                hooks.Add(hook.TypeName + "." + hook.MethodName + (hook.ReleasesCorpseMaterials ? " (releases corpse materials)" : string.Empty));

            hooks.Sort(StringComparer.Ordinal);
            AssertSequence(hooks, new[]
                {
                    "GameNetworkManager.Disconnect",
                    "StartOfRound.ReviveDeadPlayers (releases corpse materials)",
                    "StartOfRound.ShipHasLeft"
                },
                "The round clear hooks are wrong: gore must clear in orbit, at revive (after the corpses go) and on disconnect.");

            // The postfix finds its hook by declaring type and method; a name alone is not a hook.
            int revive = BloodFXRoundClearHooks.IndexOf("StartOfRound", "ReviveDeadPlayers");
            Assert(revive >= 0 && BloodFXRoundClearHooks.All[revive].ReleasesCorpseMaterials,
                "ReviveDeadPlayers does not resolve to the hook that releases corpse materials.");
            Assert(BloodFXRoundClearHooks.IndexOf("StartOfRound", "Disconnect") < 0,
                "A Disconnect on StartOfRound matched GameNetworkManager.Disconnect.");
        }

        // ------------------------------------------------------------------ #1702 Policy.v5

        private static void WireKindsCarryPolicyV5()
        {
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.Policy.v5", out BloodFXWireKind v5) && v5.Index == 15 && v5.Index == BloodFXWire.PolicyV5.Index
                   && BloodFXWire.All[15].Name == BloodFXWire.PolicyV5Name,
                "Policy.v5 is not appended at index 15 under its own name.");
            Assert(v5.Allows(BloodFXWireDirection.ToClients) && !v5.Allows(BloodFXWireDirection.ToServer),
                "Policy.v5 must travel host to client only.");
            Assert(BloodFXWire.IsControl(v5), "Policy.v5 is not a control kind, so a client could not receive it before its Hello.");
            Assert(!v5.Fragmented && v5.Schema == BloodFXWire.SchemaV1 && BloodFXPolicy.MaxPayloadBytesV5 <= v5.MaxPayloadBytes,
                $"Policy.v5 is fragmented {v5.Fragmented} or its longest payload ({BloodFXPolicy.MaxPayloadBytesV5} bytes) passes its {v5.MaxPayloadBytes}-byte ceiling.");

            // The longest allowances there can be: MaxCount entries, each with a 32-byte key.
            var longest = new BloodFXGibSourceAllowance[BloodFXGibSourceAllowances.MaxCount];
            for (int i = 0; i < longest.Length; i++)
                longest[i] = new BloodFXGibSourceAllowance(new string('k', BloodFXGibSourceTable.MaxKeyBytes - 1) + i, VariantMask, 100);
            byte[] bytes = PolicyBytes(V5Policy(3u, BloodFXGibSourceAllowances.From(longest)), 5);
            Assert(bytes.Length == BloodFXPolicy.MaxPayloadBytesV5,
                $"The longest Policy.v5 is {bytes.Length} bytes, expected {BloodFXPolicy.MaxPayloadBytesV5}.");
            Assert(DecodePolicyV5(bytes, bytes.Length, out BloodFXPolicy back) && back.Allowances.Count == BloodFXGibSourceAllowances.MaxCount,
                "The longest Policy.v5 did not read back with every allowance.");
        }

        private static void PolicyV5RoundTrips()
        {
            BloodFXPolicy sent = V5Policy(9u, ChainsawAllowance(VariantMask, 75));
            Assert(sent.Version == 5 && sent.HasAllowances, $"Setup: the policy is v{sent.Version}, expected v5 with allowances.");
            byte[] bytes = PolicyBytes(sent, 5);
            // count | key (ushort length + 14 bytes) | kind mask | chance
            int expectedLength = BloodFXPolicy.PayloadBytesV4 + 1 + 2 + Chainsaw.Length + 1 + 1;
            Assert(bytes.Length == expectedLength, $"Policy.v5 with one allowance is {bytes.Length} bytes, expected {expectedLength}.");

            Assert(DecodePolicyV5(bytes, bytes.Length, out BloodFXPolicy back), "A valid Policy.v5 was rejected.");
            Assert(back.Epoch == 9u && back.Version == 5 && back.SameContentAs(sent),
                $"Policy.v5 read back as epoch {back.Epoch} v{back.Version} ({back}); expected epoch 9 v5 with every field of ({sent}).");
            Assert(back.Rules.SameContentAs(CustomRules()) && back.Impact.SameContentAs(BloodFXGibImpactRules.Defaults),
                "Policy.v5 lost the gib rules or the impact tear rules it carries as Policy.v4 content.");
            Assert(back.TryGetAllowance("bundy.chainsaw", out BloodFXGibSourceAllowance allowance)
                   && allowance.SourceKey == Chainsaw && allowance.KindMask == VariantMask && allowance.Chance == 75,
                $"The Stranger chainsaw allowance read back as '{allowance.SourceKey}' mask 0x{allowance.KindMask:X2} at {allowance.Chance}%.");
            Assert(!back.TryGetAllowance("MyMod.Wolf", out _), "A key the host sent no allowance for found one.");

            // Off is an allowance with no kind, not a missing one: the key keeps no legacy rule.
            BloodFXPolicy off = RoundTripPolicyV5(V5Policy(9u, ChainsawAllowance(0, 100)));
            Assert(off.TryGetAllowance(Chainsaw, out BloodFXGibSourceAllowance offAllowance) && offAllowance.KindMask == 0,
                "An Off allowance did not read back as an allowance with no kind.");

            // A host with no allowances still writes Policy.v5: a count of 0, read back as none.
            BloodFXPolicy none = V5Policy(9u, null);
            byte[] empty = PolicyBytes(none, 5);
            Assert(!none.HasAllowances && empty.Length == BloodFXPolicy.PayloadBytesV4 + 1 && empty[BloodFXPolicy.PayloadBytesV4] == 0,
                $"A policy without allowances wrote a {empty.Length}-byte Policy.v5, expected the v4 payload and a count of 0.");
            Assert(DecodePolicyV5(empty, empty.Length, out BloodFXPolicy emptyBack) && emptyBack.Version == 5
                   && emptyBack.Allowances.Count == 0 && !emptyBack.TryGetAllowance(Chainsaw, out _),
                "A Policy.v5 with no allowances did not read back as v5 with none.");
        }

        private static void PolicyV5RejectsMalformed()
        {
            byte[] good = PolicyBytes(V5Policy(9u, ChainsawAllowance(VariantMask, 100)), 5);
            Assert(DecodePolicyV5(good, good.Length, out _), "Setup: the good Policy.v5 did not decode.");

            // Offsets after the Policy.v4 payload: count, key length (ushort), key, kind mask, chance.
            int count = BloodFXPolicy.PayloadBytesV4;
            int key = count + 3;
            int mask = key + Chainsaw.Length;
            int chance = mask + 1;
            Assert(chance == good.Length - 1, "Setup: the allowance offsets do not end at the payload's last byte.");

            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!DecodePolicyV5(trailing, trailing.Length, out _), "A Policy.v5 with a trailing byte was accepted.");
            for (int length = 1; length < good.Length; length++)
                Assert(!DecodePolicyV5(good, length, out _), $"A Policy.v5 truncated to {length} of {good.Length} bytes was accepted.");

            AssertPolicyV5Rejected(good, mask, VariantMask | 0x01, "kind-mask bit 0 (None)");
            AssertPolicyV5Rejected(good, mask, VariantMask | 0x40, "kind-mask bit 6");
            AssertPolicyV5Rejected(good, mask, 0x80, "kind-mask bit 7");
            AssertPolicyV5Rejected(good, chance, 101, "a chance of 101");
            AssertPolicyV5Rejected(good, count, BloodFXGibSourceAllowances.MaxCount + 1, "a count over 8");
            AssertPolicyV5Rejected(good, count, 2, "a count of 2 with one entry");
            AssertPolicyV5Rejected(good, key + 5, ' ', "the key 'Bundy Chainsaw' (a space)");

            Assert(DecodeRawAllowances(out _, ("MyMod.Wolf", VariantMask, 100), (Chainsaw, BloodFXGibKinds.Bit(BloodFXGibKind.Tear), 0)),
                "Setup: two valid allowances written by hand did not decode.");
            Assert(!DecodeRawAllowances(out _, (new string('k', BloodFXGibSourceTable.MaxKeyBytes + 1), VariantMask, 100)),
                "A Policy.v5 with a 33-byte key was accepted.");
            Assert(!DecodeRawAllowances(out _, ("", VariantMask, 100)), "A Policy.v5 with an empty key was accepted.");
            foreach (string owned in new[] { "Jester", "jester", "CreatureMod", "SpikeTrap", "Barber" })
            {
                Assert(!DecodeRawAllowances(out _, (owned, VariantMask, 100)),
                    $"A Policy.v5 allowance for '{owned}', a key with its own source rule, was accepted.");
            }

            Assert(!DecodeRawAllowances(out _, (Chainsaw, VariantMask, 100), ("bundy.chainsaw", VariantMask, 50)),
                "A Policy.v5 listing the same key twice (another case) was accepted.");

            bool threw = false;
            try
            {
                BloodFXGibSourceAllowances.From(new BloodFXGibSourceAllowance("Jester", VariantMask, 100));
            }
            catch (ArgumentException)
            {
                threw = true;
            }

            Assert(threw, "The host could build an allowance its own clients would reject.");
        }

        private static void OlderPolicyBytesIgnoreAllowances()
        {
            BloodFXPolicy with = V5Policy(9u, ChainsawAllowance(VariantMask, 60));
            BloodFXPolicy without = V5Policy(9u, null);
            for (int version = 1; version <= 4; version++)
                AssertSequence(PolicyBytes(with, version), PolicyBytes(without, version), $"Policy.v{version} changed when the policy carries allowances.");

            byte[] v4 = PolicyBytes(with, 4);
            Assert(v4.Length == BloodFXPolicy.PayloadBytesV4 && PolicyBytes(with, 3).Length == BloodFXPolicy.PayloadBytesV3
                   && PolicyBytes(with, 2).Length == BloodFXPolicy.PayloadBytesV2 && PolicyBytes(with, 1).Length == BloodFXPolicy.PayloadBytes,
                "An older Policy layout changed length.");
            byte[] v5 = PolicyBytes(with, 5);
            bool prefix = v5.Length > v4.Length;
            for (int i = 0; prefix && i < v4.Length; i++)
                prefix = v5[i] == v4[i];
            Assert(prefix, "Policy.v5 does not start with the Policy.v4 payload of the same policy.");

            BloodFXWireReader reader = OpenRaw(v4, v4.Length, BloodFXWire.PolicyV4.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV4(ref reader, out BloodFXPolicy v4Back) && !v4Back.HasAllowances && v4Back.Version == 4
                   && v4Back.SameContentAs(RoundTripPolicyV4(without)),
                "A Policy.v4 peer read the allowance policy as something other than its Policy.v4 content.");
        }

        // A host on this build sends each epoch as Policy.v5, then v4, v3 and v2 for older peers.
        private static void ClientPrefersPolicyV5InEpoch()
        {
            BloodFXPolicy issued = V5Policy(5u, ChainsawAllowance(VariantMask, 100));
            BloodFXPolicy v5 = RoundTripPolicyV5(issued);
            BloodFXPolicy v4 = RoundTripPolicyV4(issued);
            BloodFXPolicy v3 = RoundTripPolicyV3(issued);
            BloodFXPolicy v2 = RoundTripPolicyV2(issued);
            Assert(v5.Version == 5 && v4.Version == 4 && v3.Version == 3 && v2.Version == 2 && !v4.HasAllowances,
                $"Setup: the copies are v{v5.Version}, v{v4.Version}, v{v3.Version} and v{v2.Version}; expected 5, 4, 3 and 2, only the v5 with allowances.");

            var view = new BloodFXClientPolicy();
            Assert(view.TryApply(v5) && view.Current.HasAllowances, "A first Policy.v5 was not applied.");
            Assert(!view.TryApply(v4) && !view.TryApply(v3) && !view.TryApply(v2),
                "A Policy.v4, v3 or v2 copy of the same epoch replaced the Policy.v5.");
            Assert(view.Current.Version == 5 && view.Current.TryGetAllowance(Chainsaw, out BloodFXGibSourceAllowance held) && held.KindMask == VariantMask,
                "The Policy.v5 lost its allowances to an older copy of the same epoch.");
            Assert(view.TryApply(v5), "The same Policy.v5 again (a targeted reply to a retried Hello) was refused.");

            view.Reset();
            Assert(view.TryApply(v4) && !view.Current.HasAllowances, "A Policy.v4 on its own was not applied.");
            Assert(view.TryApply(v5) && view.Current.HasAllowances && view.Current.Version == 5,
                "A Policy.v5 arriving after the v4 copy of its epoch did not replace it.");

            // A newer epoch is the host's word whatever its version; an older v5 never comes back.
            BloodFXPolicy newerV4 = RoundTripPolicyV4(V5Policy(6u, ChainsawAllowance(VariantMask, 100)));
            Assert(view.TryApply(newerV4) && view.Current.Epoch == 6u && !view.Current.HasAllowances,
                "A Policy.v4 of a NEW epoch was refused for being a lower version than the held Policy.v5.");
            Assert(!view.TryApply(v5) && view.Current.Epoch == 6u && !view.Current.HasAllowances,
                "An older epoch's Policy.v5 replaced the newer policy.");
        }

        private static void HelloFeaturesCarrySourceAllowances()
        {
            Assert((byte)BloodFXFeatures.GibImpactTear == 1 && (byte)BloodFXFeatures.GibSourceAllowances == 2,
                "A feature bit moved; a BloodVFX 1.1.1 host would read another feature.");
            foreach (BloodFXFeatures features in new[]
                     {
                         BloodFXFeatures.GibSourceAllowances, BloodFXFeatures.GibImpactTear | BloodFXFeatures.GibSourceAllowances
                     })
            {
                var writer = new BloodFXWireWriter(BloodFXWire.HelloFeatures.MaxPayloadBytes);
                new BloodFXHelloFeatures(features).Write(writer);
                BloodFXWireReader reader = Open(writer, BloodFXWire.HelloFeatures.MaxPayloadBytes);
                Assert(BloodFXHelloFeatures.TryRead(ref reader, out BloodFXHelloFeatures back) && back.Features == features,
                    $"HelloFeatures {features} read back as {back.Features}.");
            }

            var peers = NewPeers();
            peers.Announce(1ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.AnnounceFeatures(1ul, BloodFXFeatures.GibImpactTear | BloodFXFeatures.GibSourceAllowances);
            peers.Announce(2ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.Announce(3ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.AnnounceFeatures(3ul, BloodFXFeatures.GibImpactTear);
            Assert((peers.FeaturesOf(1ul) & BloodFXFeatures.GibSourceAllowances) != 0, "A client's GibSourceAllowances bit was not kept.");
            Assert(peers.FeaturesOf(2ul) == BloodFXFeatures.None, $"A client that sent no HelloFeatures (BloodVFX 1.1.0) reads as {peers.FeaturesOf(2ul)}.");
            Assert(peers.FeaturesOf(3ul) == BloodFXFeatures.GibImpactTear,
                $"A BloodVFX 1.1.1 client (impact tears only) reads as {peers.FeaturesOf(3ul)}.");

            peers.Announce(1ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            Assert((peers.FeaturesOf(1ul) & BloodFXFeatures.GibSourceAllowances) != 0, "A retried Hello dropped the client's GibSourceAllowances bit.");
            peers.Remove(1ul);
            Assert(peers.FeaturesOf(1ul) == BloodFXFeatures.None, "A disconnect kept the client's feature bits for whoever reuses its id.");
        }

        private static void HelloFeaturesCarryHeadBodyNoPickup()
        {
            Assert((byte)BloodFXFeatures.HeadBodyNoPickup == 4, "HeadBodyNoPickup is not bit 4; bits 1 and 2 are taken by older builds.");
            BloodFXFeatures all = BloodFXFeatures.GibImpactTear | BloodFXFeatures.GibSourceAllowances | BloodFXFeatures.HeadBodyNoPickup;
            var writer = new BloodFXWireWriter(BloodFXWire.HelloFeatures.MaxPayloadBytes);
            new BloodFXHelloFeatures(all).Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.HelloFeatures.MaxPayloadBytes);
            Assert(BloodFXHelloFeatures.TryRead(ref reader, out BloodFXHelloFeatures back) && back.Features == all,
                $"HelloFeatures {all} read back as {back.Features}.");

            var peers = NewPeers();
            peers.Announce(1ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.AnnounceFeatures(1ul, all);
            Assert((peers.FeaturesOf(1ul) & BloodFXFeatures.HeadBodyNoPickup) != 0, "A client's HeadBodyNoPickup bit was not kept.");
        }

        private static void LocalFeaturesFollowCapabilities()
        {
            const BloodFXFeatures Known = BloodFXFeatures.GibSourceAllowances | BloodFXFeatures.GibImpactTear | BloodFXFeatures.HeadBodyNoPickup
                                          | BloodFXFeatures.GibHeadCrush;
            foreach (BloodFXCapabilities capabilities in new[]
                     {
                         BloodFXCapabilities.Gib | BloodFXCapabilities.HeadBody, BloodFXCapabilities.Gib, BloodFXCapabilities.None
                     })
            {
                foreach (bool readsImpactTears in new[] { false, true })
                {
                    BloodFXFeatures features = BloodFXHelloFeatures.ForLocal(capabilities, readsImpactTears);
                    bool headBody = (capabilities & BloodFXCapabilities.HeadBody) != 0;
                    Assert((features & BloodFXFeatures.GibSourceAllowances) != 0,
                        $"Capabilities {capabilities} (tears {readsImpactTears}) announced no GibSourceAllowances: {features}.");
                    Assert(((features & BloodFXFeatures.GibImpactTear) != 0) == readsImpactTears,
                        $"GibImpactTear did not follow its flag ({readsImpactTears}) for {capabilities}: {features}.");
                    Assert(((features & BloodFXFeatures.HeadBodyNoPickup) != 0) == headBody,
                        $"HeadBodyNoPickup did not follow HeadBody for {capabilities}: {features}.");
                    Assert((features & ~Known) == 0, $"Capabilities {capabilities} announced an unknown feature bit: {features}.");
                }
            }
        }

        private static void DecisionCarriesAllowances()
        {
            // Client 2 announced no features: the allowance is still issued, the host judges its claims by the legacy rule.
            var peers = NewPeers();
            peers.Announce(2ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            BloodFXPolicy decided = BloodFXPolicyDecision.Decide(InputsWithAllowances(ChainsawAllowance(VariantMask, 100)), peers, out BloodFXGibVerdict verdict);
            Assert(verdict == BloodFXGibVerdict.Allowed && decided.HasAllowances
                   && decided.TryGetAllowance(Chainsaw, out BloodFXGibSourceAllowance allowance) && allowance.KindMask == VariantMask && allowance.Chance == 100,
                $"The decision ({verdict}) dropped the host's Stranger chainsaw allowance: {decided}.");
            Assert(!Decide(peers, out _).HasAllowances, "A decision without allowances issued some.");

            var authority = new BloodFXPolicyAuthority();
            Assert(authority.Apply(decided), "Setup: the first decision was not issued.");
            uint epoch = authority.Current.Epoch;
            Assert(!authority.Apply(BloodFXPolicyDecision.Decide(InputsWithAllowances(ChainsawAllowance(VariantMask, 100)), peers, out _))
                   && authority.Current.Epoch == epoch,
                "The same allowance issued a new epoch.");
            Assert(authority.Apply(BloodFXPolicyDecision.Decide(InputsWithAllowances(ChainsawAllowance(BloodFXGibKinds.Bit(BloodFXGibKind.Full), 100)), peers, out _))
                   && authority.Current.Epoch == epoch + 1u,
                "Changing the allowed kinds did not issue a new epoch, so clients would keep the old ones.");
            Assert(authority.Apply(BloodFXPolicyDecision.Decide(InputsWithAllowances(ChainsawAllowance(BloodFXGibKinds.Bit(BloodFXGibKind.Full), 50)), peers, out _))
                   && authority.Current.Epoch == epoch + 2u,
                "Changing the allowance's chance did not issue a new epoch.");
        }

        // ------------------------------------------------------------------ head crush (Policy.v6)

        /// <summary>The head crush source key, as the design documents it.</summary>
        private const string HeadCrush = "Creature.HeadCrush";

        /// <summary>Kind mask of Partial alone, the only kind the head crush row may hold.</summary>
        private const byte PartialMask = 0x04;

        /// <summary>Kind mask 'Variant' as it sits on the wire: Full (bit 1), Partial (bit 2) and Split (bit 3).</summary>
        private const byte HandVariantMask = 0x0E;

        private static readonly (string Key, byte Mask, byte Chance) ChainsawRow = (Chainsaw, HandVariantMask, 100);
        private static readonly (string Key, byte Mask, byte Chance) CrushRow = (HeadCrush, PartialMask, 100);

        private static BloodFXGibSourceAllowances CrushAllowances(byte crushMask, byte crushChance)
        {
            return BloodFXGibSourceAllowances.From(
                new BloodFXGibSourceAllowance(Chainsaw, VariantMask, 100), new BloodFXGibSourceAllowance(HeadCrush, crushMask, crushChance));
        }

        private static void AssertCrushRow(in BloodFXPolicy policy, byte mask, byte chance, string what)
        {
            Assert(policy.TryGetAllowance(HeadCrush, out BloodFXGibSourceAllowance row) && row.KindMask == mask && row.Chance == chance,
                $"{what}: the head crush row reads mask 0x{row.KindMask:X2} at {row.Chance}%, expected 0x{mask:X2} at {chance}%.");
        }

        private static void WireKindsCarryHeadCrush()
        {
            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.Policy.v6", out BloodFXWireKind v6) && v6.Index == 16 && v6.Index == BloodFXWire.PolicyV6.Index
                   && BloodFXWire.All[16].Name == BloodFXWire.PolicyV6Name,
                "Policy.v6 is not appended at index 16 under its own name.");
            Assert(v6.Allows(BloodFXWireDirection.ToClients) && !v6.Allows(BloodFXWireDirection.ToServer),
                "Policy.v6 must travel host to client only.");
            Assert(BloodFXWire.IsControl(v6), "Policy.v6 is not a control kind, so a client could not receive it before its Hello.");
            Assert(!v6.Fragmented && v6.Schema == BloodFXWire.SchemaV1 && v6.MaxPayloadBytes == 384,
                $"Policy.v6 is fragmented {v6.Fragmented}, schema {v6.Schema}, ceiling {v6.MaxPayloadBytes}; expected one packet, schema 1, 384 bytes.");

            Assert(BloodFXWire.TryGetKind("Y4NGZ.BloodFX.GibPartial.v2", out BloodFXWireKind partial) && partial.Index == 17
                   && partial.Index == BloodFXWire.GibPartialV2.Index && BloodFXWire.All[17].Name == BloodFXWire.GibPartialV2Name,
                "GibPartial.v2 is not appended at index 17 under its own name.");
            Assert(partial.Allows(BloodFXWireDirection.ToClients) && !partial.Allows(BloodFXWireDirection.ToServer),
                "GibPartial.v2 must travel host to clients only; a client could otherwise forge a crush at its peers.");
            Assert(!BloodFXWire.IsControl(partial), "GibPartial.v2 is a control kind, so the gib network could not register its handler.");
            Assert(!partial.Fragmented && partial.Schema == BloodFXWire.SchemaV1 && partial.MaxPayloadBytes == 64,
                $"GibPartial.v2 is fragmented {partial.Fragmented}, schema {partial.Schema}, ceiling {partial.MaxPayloadBytes}; expected one packet, schema 1, 64 bytes.");
            Assert(BloodFXWire.All.Length == 18, $"The wire table holds {BloodFXWire.All.Length} kinds; expected 18 with the two appended.");

            Assert(BloodFXWire.PolicyV5.Index == 15 && BloodFXWire.PolicyV5.MaxPayloadBytes == 384
                   && BloodFXWire.GibPartial.Index == 8 && BloodFXWire.GibPartial.MaxPayloadBytes == 64 && !BloodFXWire.IsControl(BloodFXWire.GibPartial),
                "Policy.v5 or GibPartial.v1 moved or changed its ceiling.");

            // The longest Policy.v6: the crush row beside seven rows with the longest key.
            var rows = new BloodFXGibSourceAllowance[BloodFXGibSourceAllowances.MaxCount];
            for (int i = 0; i < rows.Length - 1; i++)
                rows[i] = new BloodFXGibSourceAllowance(new string('k', BloodFXGibSourceTable.MaxKeyBytes - 1) + i, VariantMask, 100);
            rows[rows.Length - 1] = new BloodFXGibSourceAllowance(HeadCrush, PartialMask, 100);
            byte[] longest = PolicyBytes(V5Policy(3u, BloodFXGibSourceAllowances.From(rows)), 6);
            Assert(longest.Length <= v6.MaxPayloadBytes, $"The longest Policy.v6 is {longest.Length} bytes, past its {v6.MaxPayloadBytes}-byte ceiling.");
            Assert(DecodePolicyV6(longest, longest.Length, out BloodFXPolicy back) && back.Allowances.Count == BloodFXGibSourceAllowances.MaxCount,
                "The longest Policy.v6 did not read back with every allowance.");
            AssertCrushRow(back, PartialMask, 100, "The longest Policy.v6");
        }

        private static void HelloFeaturesCarryGibHeadCrush()
        {
            Assert((byte)BloodFXFeatures.GibHeadCrush == 8 && (byte)BloodFXFeatures.HeadBodyNoPickup == 4 && (byte)BloodFXFeatures.GibSourceAllowances == 2
                   && (byte)BloodFXFeatures.GibImpactTear == 1,
                "A feature bit moved or GibHeadCrush is not bit 8; an older build would read another feature.");
            BloodFXFeatures all = BloodFXFeatures.GibImpactTear | BloodFXFeatures.GibSourceAllowances | BloodFXFeatures.HeadBodyNoPickup | BloodFXFeatures.GibHeadCrush;
            var writer = new BloodFXWireWriter(BloodFXWire.HelloFeatures.MaxPayloadBytes);
            new BloodFXHelloFeatures(all).Write(writer);
            Assert(writer.Length == BloodFXHelloFeatures.PayloadBytes, $"HelloFeatures with GibHeadCrush is {writer.Length} bytes, expected {BloodFXHelloFeatures.PayloadBytes}.");
            BloodFXWireReader reader = Open(writer, BloodFXWire.HelloFeatures.MaxPayloadBytes);
            Assert(BloodFXHelloFeatures.TryRead(ref reader, out BloodFXHelloFeatures back) && back.Features == all,
                $"HelloFeatures {all} read back as {back.Features}.");

            foreach (BloodFXCapabilities capabilities in new[]
                     {
                         BloodFXCapabilities.None, BloodFXCapabilities.Gib, BloodFXCapabilities.Gib | BloodFXCapabilities.HeadBody, GibCapable
                     })
            {
                foreach (bool readsImpactTears in new[] { false, true })
                {
                    Assert((BloodFXHelloFeatures.ForLocal(capabilities, readsImpactTears) & BloodFXFeatures.GibHeadCrush) != 0,
                        $"Capabilities {capabilities} (tears {readsImpactTears}) did not announce GibHeadCrush.");
                }
            }

            const BloodFXCapabilities partialCapable = GibCapable | BloodFXCapabilities.KindPartial;
            var peers = NewPeers();
            peers.Announce(1ul, Hello(BloodFXHello.ProtocolV1, partialCapable));
            peers.AnnounceFeatures(1ul, all);
            peers.Announce(2ul, Hello(BloodFXHello.ProtocolV1, partialCapable));
            peers.AnnounceFeatures(2ul, BloodFXFeatures.GibImpactTear | BloodFXFeatures.GibSourceAllowances | BloodFXFeatures.HeadBodyNoPickup);
            peers.Announce(3ul, Hello(BloodFXHello.ProtocolV1, partialCapable));
            peers.Announce(4ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            peers.AnnounceFeatures(4ul, all);
            Assert((peers.FeaturesOf(1ul) & BloodFXFeatures.GibHeadCrush) != 0, "A client's GibHeadCrush bit was not kept.");
            Assert((peers.FeaturesOf(2ul) & BloodFXFeatures.GibHeadCrush) == 0 && peers.FeaturesOf(3ul) == BloodFXFeatures.None,
                "A client that announced no GibHeadCrush reads as having it.");
            Assert(peers.FindFeatureGap(BloodFXFeatures.GibHeadCrush, out ulong gap) && (gap == 2ul || gap == 3ul),
                "The registry did not report the client without GibHeadCrush.");

            var recipients = new List<ulong>();
            peers.CollectCapable(partialCapable, BloodFXFeatures.GibHeadCrush, null, recipients);
            AssertSequence(recipients, new[] { 1ul }, "The feature-filtered recipients of a head crush are not exactly the peer with Partial and GibHeadCrush.");

            peers.Announce(1ul, Hello(BloodFXHello.ProtocolV1, partialCapable));
            Assert((peers.FeaturesOf(1ul) & BloodFXFeatures.GibHeadCrush) != 0, "A retried Hello dropped the client's GibHeadCrush bit.");
            peers.Remove(1ul);
            Assert(peers.FeaturesOf(1ul) == BloodFXFeatures.None, "A disconnect kept the client's GibHeadCrush bit for whoever reuses its id.");
        }

        private static void PolicyV6RoundTrips()
        {
            Assert(PartialMask == BloodFXGibKinds.Bit(BloodFXGibKind.Partial) && HandVariantMask == VariantMask,
                "Setup: the hand-written kind masks are not the Partial bit and the Variant kinds.");
            BloodFXPolicy sent = V5Policy(9u, BloodFXGibSourceAllowances.Defaults);
            Assert(sent.Version == 6 && sent.HasAllowances && sent.HasHeadCrush && sent.Allowances.Count == 2,
                $"Setup: the default two-row policy is v{sent.Version} with {sent.Allowances.Count} rows, expected v6 with 2.");

            byte[] v6 = PolicyBytes(sent, 6);
            byte[] v5 = PolicyBytes(sent, 5);
            Assert(v6.Length == 97 && v5.Length == 75, $"The default two-row policy is {v6.Length} bytes as Policy.v6 and {v5.Length} as Policy.v5, expected 97 and 75.");
            AssertSequence(v6, HandPolicyBytes(9u, ChainsawRow, CrushRow), "Policy.v6 is not the Policy.v4 payload plus the hand-assembled allowance block.");

            Assert(DecodePolicyV6(v6, v6.Length, out BloodFXPolicy back), "A valid Policy.v6 was rejected.");
            Assert(back.Epoch == 9u && back.Version == 6 && back.HasHeadCrush && back.SameContentAs(sent),
                $"Policy.v6 read back as epoch {back.Epoch} v{back.Version} ({back}); expected epoch 9 v6 with every field of ({sent}).");
            Assert(back.Rules.SameContentAs(CustomRules()) && back.Impact.SameContentAs(BloodFXGibImpactRules.Defaults),
                "Policy.v6 lost the gib rules or the impact tear rules it carries as Policy.v4 content.");
            Assert(back.TryGetAllowance("bundy.chainsaw", out BloodFXGibSourceAllowance chainsaw) && chainsaw.SourceKey == Chainsaw
                   && chainsaw.KindMask == VariantMask && chainsaw.Chance == 100,
                "The Stranger chainsaw allowance did not read back from Policy.v6.");
            AssertCrushRow(back, PartialMask, 100, "Policy.v6");

            foreach ((byte mask, byte chance) in new (byte, byte)[] { (0, 100), (PartialMask, 0), (PartialMask, 50), (0, 0) })
            {
                BloodFXPolicy row = RoundTripPolicyV6(V5Policy(9u, CrushAllowances(mask, chance)));
                AssertCrushRow(row, mask, chance, $"A crush row at mask 0x{mask:X2}, {chance}%");
                Assert(row.Version == 6 && row.Allowances.Count == 2, $"A crush row at mask 0x{mask:X2}, {chance}% read back as v{row.Version} with {row.Allowances.Count} rows.");
            }

            // The crush row alone: count | ushort length + 18 bytes | mask | chance.
            BloodFXPolicy crushOnly = V5Policy(9u, BloodFXGibSourceAllowances.From(new BloodFXGibSourceAllowance(HeadCrush, PartialMask, 100)));
            byte[] alone = PolicyBytes(crushOnly, 6);
            Assert(alone.Length == BloodFXPolicy.PayloadBytesV4 + 1 + 2 + HeadCrush.Length + 1 + 1,
                $"A Policy.v6 with only the crush row is {alone.Length} bytes.");
            AssertSequence(alone, HandPolicyBytes(9u, CrushRow), "A Policy.v6 with only the crush row is not the hand-assembled layout.");

            // A Policy.v6 without the row still reads as v6, and the crush reads Off.
            BloodFXPolicy chainsawOnly = RoundTripPolicyV6(V5Policy(9u, ChainsawAllowance(VariantMask, 100)));
            Assert(chainsawOnly.Version == 6 && chainsawOnly.Allowances.Count == 1 && chainsawOnly.TryGetAllowance(Chainsaw, out _),
                "A Policy.v6 holding only the chainsaw row lost the row or its version.");
            AssertCrushRow(chainsawOnly, 0, 0, "A Policy.v6 without the crush row");
            BloodFXPolicy none = RoundTripPolicyV6(V5Policy(9u, null));
            Assert(none.Version == 6 && none.Allowances.Count == 0 && PolicyBytes(V5Policy(9u, null), 6)[BloodFXPolicy.PayloadBytesV4] == 0,
                "A Policy.v6 without allowances did not write a count of 0 and read back with none.");
            AssertCrushRow(none, 0, 0, "A Policy.v6 with no allowances");
        }

        private static void PolicyV6RejectsMalformed()
        {
            byte[] good = PolicyBytes(V5Policy(9u, BloodFXGibSourceAllowances.Defaults), 6);
            Assert(DecodePolicyV6(good, good.Length, out _), "Setup: the good Policy.v6 did not decode.");

            // Offsets after the Policy.v4 payload: count, then per row ushort length, key, kind mask, chance.
            int count = BloodFXPolicy.PayloadBytesV4;
            int chainsawMask = count + 3 + Chainsaw.Length;
            int crushMask = chainsawMask + 4 + HeadCrush.Length;
            int crushChance = crushMask + 1;
            Assert(crushChance == good.Length - 1, "Setup: the allowance offsets do not end at the payload's last byte.");

            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!DecodePolicyV6(trailing, trailing.Length, out _), "A Policy.v6 with a trailing byte was accepted.");
            for (int length = 1; length < good.Length; length++)
                Assert(!DecodePolicyV6(good, length, out _), $"A Policy.v6 truncated to {length} of {good.Length} bytes was accepted.");

            foreach (int bad in new[] { 0x01, 0x02, 0x06, 0x08, 0x0C, 0x0E, 0x10, 0x14, 0x20, 0x40, 0x80 })
                AssertPolicyV6Rejected(good, crushMask, bad, $"a head crush kind mask of 0x{bad:X2}");
            foreach (int accepted in new[] { 0x00, PartialMask })
            {
                byte[] ok = (byte[])good.Clone();
                ok[crushMask] = (byte)accepted;
                Assert(DecodePolicyV6(ok, ok.Length, out BloodFXPolicy policy), $"A Policy.v6 with a head crush kind mask of 0x{accepted:X2} was rejected.");
                AssertCrushRow(policy, (byte)accepted, 100, "A valid crush mask");
            }

            AssertPolicyV6Rejected(good, crushChance, 101, "a head crush chance of 101");
            AssertPolicyV6Rejected(good, count, BloodFXGibSourceAllowances.MaxCount + 1, "a count over 8");
            AssertPolicyV6Rejected(good, count, 3, "a count of 3 with two entries");
            AssertPolicyV6Rejected(good, count, 1, "a count of 1 with two entries");
            foreach (int accepted in new[] { 0, 50, 100 })
            {
                byte[] ok = (byte[])good.Clone();
                ok[crushChance] = (byte)accepted;
                Assert(DecodePolicyV6(ok, ok.Length, out _), $"A Policy.v6 with a head crush chance of {accepted} was rejected.");
            }

            // The bound is the crush row's alone: another row keeps every kind the layout allows.
            byte[] wide = (byte[])good.Clone();
            wide[chainsawMask] = 0x3E;
            Assert(DecodePolicyV6(wide, wide.Length, out _), "A Policy.v6 narrowed another row's kind mask to the crush row's.");
            AssertPolicyV6Rejected(good, chainsawMask, 0x01, "a chainsaw kind-mask bit 0 (None)");

            Assert(DecodeRawV6(out BloodFXPolicy crushFirst, CrushRow, ChainsawRow) && crushFirst.Allowances.Count == 2,
                "A Policy.v6 listing the crush row before the chainsaw was rejected.");
            AssertCrushRow(crushFirst, PartialMask, 100, "The crush row listed first");
            Assert(!DecodeRawV6(out _, CrushRow, (HeadCrush.ToLowerInvariant(), PartialMask, 50)),
                "A Policy.v6 listing the crush key twice (another case) was accepted.");
            Assert(!DecodeRawV6(out _, (HeadCrush.ToLowerInvariant(), 0x02, 100)),
                "A Policy.v6 whose crush key is spelled in lower case escaped the crush kind bound.");
            Assert(DecodeRawV6(out BloodFXPolicy lower, (HeadCrush.ToLowerInvariant(), PartialMask, 80)),
                "A Policy.v6 with a lower-case crush key and a Partial mask was rejected.");
            AssertCrushRow(lower, PartialMask, 80, "A lower-case crush key");
            Assert(!DecodeRawV6(out _, (HeadCrush, 0x02, 100)), "A Policy.v6 crush row at Full was accepted.");
            Assert(!DecodeRawV6(out _, (HeadCrush, 0x00, 101)), "A Policy.v6 crush row at Off with a chance of 101 was accepted.");
        }

        private static void OlderPolicyBytesLeaveOutHeadCrush()
        {
            // The known-good fixture is assembled here: the Policy.v4 payload of a policy that never held an
            // allowance, then the documented block (count, ushort length, key, kind mask, chance).
            BloodFXPolicy fixture = V5Policy(9u, null);
            byte[] expectedV5 = HandPolicyBytes(9u, ChainsawRow);

            // Policy.v1 written out in full from its documented layout.
            var expectedV1 = new List<byte> { BloodFXWire.SchemaV1, 9, 0, 0, 0, 3, 8, 0, 0, 0 };
            expectedV1.AddRange(BitConverter.GetBytes(60f));

            var variants = new (string Name, BloodFXPolicy Policy, byte[] V5)[]
            {
                ("chainsaw then crush", V5Policy(9u, BloodFXGibSourceAllowances.Defaults), expectedV5),
                ("crush then chainsaw", V5Policy(9u, BloodFXGibSourceAllowances.From(
                    new BloodFXGibSourceAllowance(HeadCrush, PartialMask, 100), new BloodFXGibSourceAllowance(Chainsaw, VariantMask, 100))), expectedV5),
                ("crush at Off", V5Policy(9u, CrushAllowances(0, 0)), expectedV5),
                ("chainsaw only", V5Policy(9u, ChainsawAllowance(VariantMask, 100)), expectedV5),
                ("crush only", V5Policy(9u, BloodFXGibSourceAllowances.From(new BloodFXGibSourceAllowance(HeadCrush, PartialMask, 100))), HandPolicyBytes(9u)),
                ("no allowances", fixture, HandPolicyBytes(9u))
            };

            foreach ((string name, BloodFXPolicy policy, byte[] v5) in variants)
            {
                AssertSequence(PolicyBytes(policy, 5), v5, $"Policy.v5 of the policy '{name}' is not the hand-assembled chainsaw-only layout.");
                AssertSequence(PolicyBytes(policy, 1), expectedV1, $"Policy.v1 of the policy '{name}' is not the hand-assembled layout.");
                for (int version = 2; version <= 4; version++)
                    AssertSequence(PolicyBytes(policy, version), PolicyBytes(fixture, version), $"Policy.v{version} of the policy '{name}' differs from the same policy without allowances.");
            }

            Assert(PolicyBytes(variants[0].Policy, 5).Length == 75, "The default two-row policy is not 75 bytes as Policy.v5.");
            BloodFXPolicy back = RoundTripPolicyV5(variants[0].Policy);
            Assert(back.Version == 5 && !back.HasHeadCrush && back.Allowances.Count == 1 && back.TryGetAllowance(Chainsaw, out _),
                "The Policy.v5 of the default two-row policy did not read back as the chainsaw row alone.");
            AssertCrushRow(back, 0, 0, "The Policy.v5 of the default two-row policy");
        }

        private static void PolicyV5WithCrushKeyReadsOff()
        {
            // Accepted exactly as before: every kind mask the layout allows, any case of the key.
            foreach (byte mask in new byte[] { 0x00, PartialMask, 0x02, 0x08, 0x0C, HandVariantMask, 0x3E })
            {
                Assert(DecodeRawAllowances(out BloodFXPolicy policy, ChainsawRow, (HeadCrush, mask, 100)),
                    $"A Policy.v5 carrying the crush key at mask 0x{mask:X2} was rejected.");
                Assert(policy.Version == 5 && !policy.HasHeadCrush && policy.Allowances.Count == 2 && policy.TryGetAllowance(Chainsaw, out BloodFXGibSourceAllowance chainsaw)
                       && chainsaw.KindMask == HandVariantMask && chainsaw.Chance == 100,
                    $"A Policy.v5 carrying the crush key at mask 0x{mask:X2} read as v{policy.Version} ({policy}).");
                AssertCrushRow(policy, 0, 0, $"A Policy.v5 carrying the crush key at mask 0x{mask:X2}");
            }

            Assert(DecodeRawAllowances(out BloodFXPolicy lower, (HeadCrush.ToLowerInvariant(), PartialMask, 100)) && !lower.HasHeadCrush,
                "A Policy.v5 carrying the crush key in lower case was rejected or honoured.");
            AssertCrushRow(lower, 0, 0, "A Policy.v5 carrying the crush key in lower case");
            Assert(DecodeRawAllowances(out BloodFXPolicy alone, (HeadCrush, PartialMask, 0)) && alone.Allowances.Count == 1,
                "A Policy.v5 carrying only the crush key was rejected.");

            // Rejected exactly as before.
            Assert(!DecodeRawAllowances(out _, (HeadCrush, 0x01, 100)), "A Policy.v5 crush key with kind-mask bit 0 was accepted.");
            Assert(!DecodeRawAllowances(out _, (HeadCrush, 0x80, 100)), "A Policy.v5 crush key with kind-mask bit 7 was accepted.");
            Assert(!DecodeRawAllowances(out _, (HeadCrush, PartialMask, 101)), "A Policy.v5 crush key with a chance of 101 was accepted.");
            Assert(!DecodeRawAllowances(out _, (HeadCrush, PartialMask, 100), (HeadCrush.ToUpperInvariant(), PartialMask, 100)),
                "A Policy.v5 listing the crush key twice (another case) was accepted.");

            // The same bytes as Policy.v6 honour the row, and hold it to its bound.
            Assert(DecodeRawV6(out BloodFXPolicy v6, ChainsawRow, CrushRow) && v6.HasHeadCrush && v6.Version == 6, "Setup: the Policy.v6 twin did not decode.");
            AssertCrushRow(v6, PartialMask, 100, "The Policy.v6 twin");
            Assert(!DecodeRawV6(out _, ChainsawRow, (HeadCrush, 0x02, 100)), "A Policy.v6 crush row at Full, accepted as Policy.v5, was accepted as Policy.v6.");

            // A client holding that Policy.v5 has no honoured row.
            var view = new BloodFXClientPolicy();
            Assert(DecodeRawAllowances(out BloodFXPolicy carried, ChainsawRow, CrushRow) && view.TryApply(carried), "A Policy.v5 carrying the crush key was not applied.");
            Assert(view.Current.Version == 5 && !view.Current.HasHeadCrush, $"The client holds v{view.Current.Version} with a head crush row, expected v5 without.");
            AssertCrushRow(view.Current, 0, 0, "The client's Policy.v5");
        }

        // A host on this build sends each epoch as Policy.v6, then v5, v4, v3 and v2.
        private static void ClientKeepsPolicyV6AgainstSameEpochV5()
        {
            BloodFXPolicy issued = V5Policy(5u, BloodFXGibSourceAllowances.Defaults);
            BloodFXPolicy v6 = RoundTripPolicyV6(issued);
            BloodFXPolicy v5 = RoundTripPolicyV5(issued);
            BloodFXPolicy v4 = RoundTripPolicyV4(issued);
            BloodFXPolicy v3 = RoundTripPolicyV3(issued);
            BloodFXPolicy v2 = RoundTripPolicyV2(issued);
            Assert(v6.Version == 6 && v5.Version == 5 && v4.Version == 4 && v3.Version == 3 && v2.Version == 2 && v6.Epoch == v5.Epoch,
                $"Setup: the copies are v{v6.Version}, v{v5.Version}, v{v4.Version}, v{v3.Version} and v{v2.Version}; expected 6, 5, 4, 3 and 2.");

            // The lowest linked seam: BloodFXClientPolicy.TryApply, the rule every received copy goes through.
            var view = new BloodFXClientPolicy();
            Assert(view.TryApply(v6), "A first Policy.v6 was not applied.");
            Assert(!view.TryApply(v5) && !view.TryApply(v4) && !view.TryApply(v3) && !view.TryApply(v2),
                "A Policy.v5, v4, v3 or v2 copy of the same epoch replaced the Policy.v6.");
            Assert(view.Current.Version == 6 && view.Current.HasHeadCrush, "The Policy.v6 lost its version to an older copy of the same epoch.");
            AssertCrushRow(view.Current, PartialMask, 100, "The held Policy.v6");
            Assert(view.TryApply(v6), "The same Policy.v6 again (a targeted reply to a retried Hello) was refused.");

            view.Reset();
            Assert(view.TryApply(v5) && !view.Current.HasHeadCrush, "A Policy.v5 on its own was not applied.");
            AssertCrushRow(view.Current, 0, 0, "A Policy.v5 on its own");
            Assert(view.TryApply(v6) && view.Current.Version == 6 && view.Current.HasHeadCrush,
                "A Policy.v6 arriving after the v5 copy of its epoch did not replace it.");
            AssertCrushRow(view.Current, PartialMask, 100, "The Policy.v6 after a v5");

            // A newer epoch is the host's word whatever its version; an older v6 never comes back.
            BloodFXPolicy newerV5 = RoundTripPolicyV5(V5Policy(6u, BloodFXGibSourceAllowances.Defaults));
            Assert(view.TryApply(newerV5) && view.Current.Epoch == 6u && !view.Current.HasHeadCrush,
                "A Policy.v5 of a NEW epoch was refused for being a lower version than the held Policy.v6.");
            AssertCrushRow(view.Current, 0, 0, "The newer epoch's Policy.v5");
            Assert(!view.TryApply(v6) && view.Current.Epoch == 6u && !view.Current.HasHeadCrush, "An older epoch's Policy.v6 replaced the newer policy.");
        }

        private static void HeadCrushRowDrivesVersionContentAndEpoch()
        {
            BloodFXPolicy both = V5Policy(5u, BloodFXGibSourceAllowances.Defaults);
            Assert(both.Version == 6 && V5Policy(5u, ChainsawAllowance(VariantMask, 100)).Version == 5 && V5Policy(5u, null).Version == 4,
                "Version is not 6 with the crush row, 5 with allowances alone and 4 with none.");

            Assert(both.SameContentAs(V5Policy(9u, BloodFXGibSourceAllowances.Defaults)) && both.SameContentAs(both.WithEpoch(7u)),
                "The same two rows at another epoch differ in content.");
            Assert(!both.SameContentAs(V5Policy(5u, CrushAllowances(PartialMask, 50))), "Policies differing only in the crush row's chance have the same content.");
            Assert(!both.SameContentAs(V5Policy(5u, CrushAllowances(0, 100))), "Policies differing only in the crush row's kind mask have the same content.");
            Assert(!V5Policy(5u, CrushAllowances(0, 100)).SameContentAs(both), "SameContentAs is not symmetrical for the crush row's mask.");
            Assert(!both.SameContentAs(V5Policy(5u, ChainsawAllowance(VariantMask, 100))), "A policy with and without the crush row have the same content.");
            Assert(!both.SameContentAs(RoundTripPolicyV5(both)), "A policy and its Policy.v5 copy (no crush row) have the same content.");

            var peers = NewPeers();
            peers.Announce(2ul, Hello(BloodFXHello.ProtocolV1, GibCapable));
            BloodFXPolicy decided = BloodFXPolicyDecision.Decide(InputsWithAllowances(BloodFXGibSourceAllowances.Defaults), peers, out _);
            Assert(decided.Version == 6 && decided.HasHeadCrush, $"The decision with the default allowances is v{decided.Version}: {decided}.");
            AssertCrushRow(decided, PartialMask, 100, "The decision");
            Assert(BloodFXPolicyDecision.Decide(InputsWithAllowances(ChainsawAllowance(VariantMask, 100)), peers, out _).Version == 5
                   && Decide(peers, out _).Version == 4,
                "A decision without the crush row is not Policy.v5 content, or one without allowances not Policy.v4.");

            var authority = new BloodFXPolicyAuthority();
            Assert(authority.Apply(decided), "Setup: the first decision was not issued.");
            uint epoch = authority.Current.Epoch;
            Assert(!authority.Apply(BloodFXPolicyDecision.Decide(InputsWithAllowances(BloodFXGibSourceAllowances.Defaults), peers, out _)) && authority.Current.Epoch == epoch,
                "The same crush row issued a new epoch.");
            Assert(authority.Apply(BloodFXPolicyDecision.Decide(InputsWithAllowances(CrushAllowances(PartialMask, 50)), peers, out _)) && authority.Current.Epoch == epoch + 1u,
                "Changing the crush chance did not issue a new epoch, so clients would keep the old one.");
            Assert(authority.Apply(BloodFXPolicyDecision.Decide(InputsWithAllowances(CrushAllowances(0, 50)), peers, out _)) && authority.Current.Epoch == epoch + 2u,
                "Changing the crush mask did not issue a new epoch.");

            // Without the head in 'Limbs That Can Come Off' the row goes out Off, the chance as set, and nothing else moves.
            foreach (bool head in new[] { true, false })
            {
                BloodFXGibLimbs limbs = head ? BloodFXGibLimbs.Head | BloodFXGibLimbs.Leg : BloodFXGibLimbs.Arm | BloodFXGibLimbs.Leg;
                var inputs = new BloodFXPolicyInputs(
                    true, true, true, BlastMask, 60f, CustomRules(limbs), BloodFXGibImpactRules.Off, BloodFXGibSourceAllowances.Defaults);
                BloodFXPolicy limited = BloodFXPolicyDecision.Decide(inputs, peers, out _);
                byte[] wire = PolicyBytes(limited, 6);
                Assert(DecodePolicyV6(wire, wire.Length, out BloodFXPolicy back) && back.Version == 6, $"The decision with head {head} did not travel as Policy.v6.");
                AssertCrushRow(limited, head ? PartialMask : (byte)0, 100, $"The decision with head {head}");
                AssertCrushRow(back, head ? PartialMask : (byte)0, 100, $"The Policy.v6 of the decision with head {head}");
                Assert(limited.TryGetAllowance(Chainsaw, out BloodFXGibSourceAllowance chainsaw) && chainsaw.KindMask == VariantMask && chainsaw.Chance == 100,
                    $"The decision with head {head} changed the chainsaw row.");
                // Policy.v5 carries the chainsaw row alone: count | ushort length + 14 bytes | mask | chance.
                byte[] v5Wire = PolicyBytes(limited, 5);
                Assert(v5Wire.Length == BloodFXPolicy.PayloadBytesV4 + 1 + 2 + Chainsaw.Length + 1 + 1 && v5Wire[BloodFXPolicy.PayloadBytesV4] == 1,
                    $"The Policy.v5 of the decision with head {head} is {v5Wire.Length} bytes with a count of {v5Wire[BloodFXPolicy.PayloadBytesV4]}; expected the chainsaw row alone.");
                BloodFXPolicy v5Back = RoundTripPolicyV5(limited);
                Assert(v5Back.Allowances.Count == 1 && !v5Back.HasHeadCrush && v5Back.TryGetAllowance(Chainsaw, out _),
                    $"The Policy.v5 of the decision with head {head} holds a crush row.");
                AssertCrushRow(v5Back, 0, 0, $"The Policy.v5 of the decision with head {head}");
            }
        }

        // ------------------------------------------------------------------ helpers

        private const uint BlastMask = 1u << BlastValue;

        /// <summary>What every #1414 build with the gib kit announces.</summary>
        private const BloodFXCapabilities GibCapable = BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules;

        /// <summary>The rules <see cref="Inputs"/> decides with: every default, the host showing Full only.</summary>
        private static readonly BloodFXGibRules HostRules = BloodFXGibRules.Defaults(0x5EED5EEDu, BloodFXGibKinds.Bit(BloodFXGibKind.Full));

        /// <summary>Rules with no field at its default, every source rule different.</summary>
        private static BloodFXGibRules CustomRules(BloodFXGibLimbs limbs = BloodFXGibLimbs.Head | BloodFXGibLimbs.Leg)
        {
            var sources = new[]
            {
                new BloodFXGibSourceRule(BloodFXGibKind.Full, 90),
                new BloodFXGibSourceRule(BloodFXGibKind.None, 0),
                new BloodFXGibSourceRule(BloodFXGibKind.Tear, 10),
                new BloodFXGibSourceRule(BloodFXGibKind.None, 100),
                new BloodFXGibSourceRule(BloodFXGibKind.Spill, 1),
                new BloodFXGibSourceRule(BloodFXGibKind.Full, 66)
            };
            return new BloodFXGibRules(
                0x0BADF00Du,
                37,
                1u << 7 | 1u << 18,
                12,
                limbs,
                (byte)(BloodFXGibKinds.Bit(BloodFXGibKind.Full) | BloodFXGibKinds.Bit(BloodFXGibKind.Spill)),
                45.5f,
                7.25f,
                sources);
        }

        // Policy.v2's slots in BloodVFX 1.1.0's order (a retired source's slot is read past).
        private const int SlotSpikeTrap = 0;
        private const int SlotJester = 1;
        private const int SlotBarber = 3;
        private const int SlotEyelessDog = 4;

        private static BloodFXGibRules DecodedGood(byte[] good)
        {
            Assert(DecodePolicyV2(good, good.Length, out BloodFXPolicy policy), "Setup: the good Policy.v2 did not decode.");
            return policy.Rules;
        }

        private static BloodFXCapabilityRegistry NewPeers()
        {
            var peers = new BloodFXCapabilityRegistry();
            peers.Reset(Host);
            return peers;
        }

        private static BloodFXHello Hello(byte protocol, BloodFXCapabilities capabilities)
        {
            return new BloodFXHello(protocol, capabilities, "1.1.0");
        }

        private static BloodFXPolicyInputs Inputs(
            bool gibEnabled = true, bool hostAssets = true, bool footprints = true, BloodFXGibRules? rules = null)
        {
            return new BloodFXPolicyInputs(gibEnabled, hostAssets, footprints, BlastMask, 60f, rules ?? HostRules);
        }

        private static BloodFXPolicy Decide(BloodFXCapabilityRegistry peers, out BloodFXGibVerdict verdict)
        {
            return BloodFXPolicyDecision.Decide(Inputs(), peers, out verdict);
        }

        private static List<ulong> Collect(BloodFXCapabilityRegistry peers, BloodFXCapabilities required, ulong? except)
        {
            var into = new List<ulong>();
            peers.CollectCapable(required, except, into);
            return into;
        }

        private static Dictionary<string, int> Supported()
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "Blast", BlastValue } };
        }

        private static BloodFXWireReader Open(BloodFXWireWriter writer, int maxPayloadBytes)
        {
            Assert(!writer.Overflowed, "Test payload overflowed its writer.");
            return OpenRaw(writer.Buffer, writer.Length, maxPayloadBytes);
        }

        private static BloodFXWireReader OpenRaw(byte[] buffer, int length, int maxPayloadBytes)
        {
            Assert(BloodFXWireReader.TryOpen(buffer, length, maxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader),
                "A well-framed payload did not open.");
            return reader;
        }

        private static byte[] Copy(BloodFXWireWriter writer)
        {
            var bytes = new byte[writer.Length];
            Array.Copy(writer.Buffer, bytes, writer.Length);
            return bytes;
        }

        private static BloodFXPolicy RoundTripPolicy(BloodFXPolicy policy)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.Policy.MaxPayloadBytes);
            policy.Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.Policy.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryRead(ref reader, out BloodFXPolicy back), "A valid Policy was rejected.");
            return back;
        }

        private static BloodFXPolicy RoundTripPolicyV2(in BloodFXPolicy policy)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV2.MaxPayloadBytes);
            policy.WriteV2(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV2.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV2(ref reader, out BloodFXPolicy back), "A valid Policy.v2 was rejected.");
            return back;
        }

        private static BloodFXPolicy RoundTripPolicyV3(in BloodFXPolicy policy)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV3.MaxPayloadBytes);
            policy.WriteV3(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV3.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV3(ref reader, out BloodFXPolicy back), "A valid Policy.v3 was rejected.");
            return back;
        }

        private static bool DecodePolicy(byte[] bytes, int length)
        {
            if (!BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.Policy.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXPolicy.TryRead(ref reader, out _);
        }

        private static byte[] PolicyV2Bytes(in BloodFXPolicy policy)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV2.MaxPayloadBytes);
            policy.WriteV2(writer);
            Assert(!writer.Overflowed, "A Policy.v2 overflowed its ceiling.");
            return Copy(writer);
        }

        private static bool DecodePolicyV2(byte[] bytes, int length, out BloodFXPolicy policy)
        {
            policy = default;
            if (!BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.PolicyV2.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXPolicy.TryReadV2(ref reader, out policy);
        }

        private static void AssertPolicyV2Rejected(byte[] good, int offset, int value, string what)
        {
            byte[] bytes = (byte[])good.Clone();
            bytes[offset] = (byte)value;
            Assert(!DecodePolicyV2(bytes, bytes.Length, out _), $"A Policy.v2 with {what} was accepted.");
        }

        private static byte[] PolicyBytesWithLifetime(float lifetime)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.Policy.MaxPayloadBytes);
            new BloodFXPolicy(1u, true, false, BlastMask, lifetime).Write(writer);
            return Copy(writer);
        }

        private const string Chainsaw = "Bundy.Chainsaw";

        /// <summary>'Variant': Full, Partial and Split.</summary>
        private const byte VariantMask = BloodFXGibSourceAllowances.VariantKindMask;

        private static BloodFXGibSourceAllowances ChainsawAllowance(byte kindMask, byte chance)
        {
            return BloodFXGibSourceAllowances.From(new BloodFXGibSourceAllowance(Chainsaw, kindMask, chance));
        }

        /// <summary>Policy.v4 content (the custom rules, the default impact tear rules) with <paramref name="allowances"/> when given.</summary>
        private static BloodFXPolicy V5Policy(uint epoch, BloodFXGibSourceAllowances? allowances)
        {
            BloodFXPolicy policy = new BloodFXPolicy(epoch, true, true, BlastMask, 60f, CustomRules()).WithImpact(BloodFXGibImpactRules.Defaults);
            return allowances.HasValue ? policy.WithAllowances(allowances.Value) : policy;
        }

        private static BloodFXPolicyInputs InputsWithAllowances(in BloodFXGibSourceAllowances allowances)
        {
            return new BloodFXPolicyInputs(true, true, true, BlastMask, 60f, HostRules, BloodFXGibImpactRules.Off, allowances);
        }

        /// <summary>The Policy.v<paramref name="version"/> payload (1-6) of <paramref name="policy"/>.</summary>
        private static byte[] PolicyBytes(in BloodFXPolicy policy, int version)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV6.MaxPayloadBytes);
            switch (version)
            {
                case 1:
                    policy.Write(writer);
                    break;
                case 2:
                    policy.WriteV2(writer);
                    break;
                case 3:
                    policy.WriteV3(writer);
                    break;
                case 4:
                    policy.WriteV4(writer);
                    break;
                case 5:
                    policy.WriteV5(writer);
                    break;
                case 6:
                    policy.WriteV6(writer);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(version));
            }

            Assert(!writer.Overflowed, $"A Policy.v{version} overflowed its writer.");
            return Copy(writer);
        }

        private static BloodFXPolicy RoundTripPolicyV4(in BloodFXPolicy policy)
        {
            byte[] bytes = PolicyBytes(policy, 4);
            BloodFXWireReader reader = OpenRaw(bytes, bytes.Length, BloodFXWire.PolicyV4.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV4(ref reader, out BloodFXPolicy back), "A valid Policy.v4 was rejected.");
            return back;
        }

        private static BloodFXPolicy RoundTripPolicyV5(in BloodFXPolicy policy)
        {
            byte[] bytes = PolicyBytes(policy, 5);
            Assert(DecodePolicyV5(bytes, bytes.Length, out BloodFXPolicy back), "A valid Policy.v5 was rejected.");
            return back;
        }

        private static bool DecodePolicyV5(byte[] bytes, int length, out BloodFXPolicy policy)
        {
            policy = default;
            if (!BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.PolicyV5.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXPolicy.TryReadV5(ref reader, out policy);
        }

        private static void AssertPolicyV5Rejected(byte[] good, int offset, int value, string what)
        {
            byte[] bytes = (byte[])good.Clone();
            bytes[offset] = (byte)value;
            Assert(!DecodePolicyV5(bytes, bytes.Length, out _), $"A Policy.v5 with {what} was accepted.");
        }

        private static BloodFXPolicy RoundTripPolicyV6(in BloodFXPolicy policy)
        {
            byte[] bytes = PolicyBytes(policy, 6);
            Assert(DecodePolicyV6(bytes, bytes.Length, out BloodFXPolicy back), "A valid Policy.v6 was rejected.");
            return back;
        }

        private static bool DecodePolicyV6(byte[] bytes, int length, out BloodFXPolicy policy)
        {
            policy = default;
            if (!BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.PolicyV6.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXPolicy.TryReadV6(ref reader, out policy);
        }

        private static void AssertPolicyV6Rejected(byte[] good, int offset, int value, string what)
        {
            byte[] bytes = (byte[])good.Clone();
            bytes[offset] = (byte)value;
            Assert(!DecodePolicyV6(bytes, bytes.Length, out _), $"A Policy.v6 with {what} was accepted.");
        }

        /// <summary>
        /// The Policy.v5 or v6 layout assembled by hand: the Policy.v4 payload of the custom-rules policy at
        /// <paramref name="epoch"/> (which never held an allowance), then the count, and per row the ushort
        /// key length (little endian), the ASCII key, the kind mask and the chance.
        /// </summary>
        private static byte[] HandPolicyBytes(uint epoch, params (string Key, byte Mask, byte Chance)[] rows)
        {
            var bytes = new List<byte>(PolicyBytes(V5Policy(epoch, null), 4)) { (byte)rows.Length };
            foreach ((string key, byte mask, byte chance) in rows)
            {
                bytes.Add((byte)key.Length);
                bytes.Add(0);
                foreach (char c in key)
                    bytes.Add((byte)c);
                bytes.Add(mask);
                bytes.Add(chance);
            }

            return bytes.ToArray();
        }

        /// <summary>A Policy.v6 whose rows are written by hand, so rows the host would never build can be sent.</summary>
        private static bool DecodeRawV6(out BloodFXPolicy policy, params (string Key, byte Mask, byte Chance)[] rows)
        {
            byte[] bytes = HandPolicyBytes(9u, rows);
            return DecodePolicyV6(bytes, bytes.Length, out policy);
        }

        /// <summary>A Policy.v5 whose allowances are written by hand, so entries the host would never build can be sent.</summary>
        private static bool DecodeRawAllowances(out BloodFXPolicy policy, params (string Key, byte Mask, byte Chance)[] entries)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV5.MaxPayloadBytes);
            V5Policy(9u, null).WriteV4(writer);
            writer.WriteByte((byte)entries.Length);
            foreach ((string key, byte mask, byte chance) in entries)
            {
                writer.WriteString(key, key.Length);
                writer.WriteByte(mask);
                writer.WriteByte(chance);
            }

            Assert(!writer.Overflowed, "A hand-written Policy.v5 overflowed its writer.");
            return DecodePolicyV5(writer.Buffer, writer.Length, out policy);
        }

        private static BloodFXGibPrefabShape ValidShape()
        {
            return Shape();
        }

        private static BloodFXGibPrefabShape Shape(
            int meshFilters = 1,
            bool meshAssigned = true,
            bool rendererBeside = true,
            int skinned = 0,
            int colliders = 1,
            int rootColliders = 1,
            bool primitive = true,
            int rigidbodies = 0)
        {
            return new BloodFXGibPrefabShape(
                meshFilters, meshAssigned, rendererBeside, skinned, colliders, rootColliders, primitive, rigidbodies);
        }

        private static void AssertRejected(BloodFXGibPrefabShape shape, string violation)
        {
            Assert(BloodFXGibPrefabContract.FindViolation(shape) != null, $"A gib prefab with {violation} passed the contract.");
        }

        private static void AssertSequence<T>(IReadOnlyList<T> actual, IReadOnlyList<T> expected, string message)
        {
            bool same = actual.Count == expected.Count;
            for (int i = 0; same && i < actual.Count; i++)
                same = EqualityComparer<T>.Default.Equals(actual[i], expected[i]);

            Assert(same, $"{message} Got [{string.Join(", ", actual)}], expected [{string.Join(", ", expected)}].");
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {ex.Message}");
            }
        }

        /// <summary>Stands in for a messaging manager whose Equals claims every instance is the same.</summary>
        private sealed class AlwaysEqual
        {
            public override bool Equals(object obj) => obj is AlwaysEqual;

            public override int GetHashCode() => 1;
        }
    }
}
