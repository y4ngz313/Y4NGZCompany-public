using System;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXGibRegression
{
    /// <summary>
    /// #1571 the velocity gib rules: the thresholds and their off switch, the order against the
    /// source, velocity and cause rules, the sliced death's Split, the owner and the host judging the
    /// same quantised velocity, the aimed limb, the Policy.v3 and GibClaim.v3 codecs and the
    /// Policy.v2 written for BloodVFX 1.1.0 peers.
    /// </summary>
    internal static partial class Program
    {
        private static void RunVelocityRows()
        {
            Run("#1571 (a) a threshold of 0 is off: Full off leaves a fast body to Partial, Partial off to the cause rules, and a still body never gibs",
                VelocityZeroThresholdIsOff);
            Run("#1571 (b) 31 m/s with Blast is Full, 15 m/s with Crushing is Partial with one limb, 5 m/s leaves the cause list to decide; the host agrees on each",
                VelocityThresholdsChooseKinds);
            Run("#1571 (c) a source rule, Off included, beats the velocity rules; a source kind nobody can show lets them decide",
                VelocitySourceBeatsVelocity);
            Run("#1571 (d) a sliced death (deathAnimation 7) at 15 m/s upward is Split, below 12 m/s nothing, at 31 m/s Full; a body-less or unsupported-Split death is not",
                VelocitySlicedDeathSplits);
            Run("#1571 (e) the host's ExpectedKind equals the owner's kind at 12, 29.9, 30 and 80 m/s, in any yaw, from the quantised velocity the claim carries",
                VelocityHostMatchesOwner);
            Run("#1571 (f) AimedLimb: +X picks a right-side limb, -X a left-side one, -Y a leg, +Y the head when allowed else an arm; owner and host pick the same limb",
                VelocityAimedLimb);
            Run("#1571 (g) Policy.v3 round-trips every rule field and rejects malformed velocity and source counts", VelocityPolicyV3RoundTrips);
            Run("#1571 (g) Policy.v2 written from v3 rules keeps the 1.1.0 layout, writes the retired slots Off, reads back without velocity rules and decides none by velocity",
                VelocityPolicyV2FromV3Rules);
            Run("#1571 (g) GibClaim.v3 round-trips every field including the death-flags byte and rejects unknown flag bits; a v3 payload is no v2 claim",
                VelocityClaimV3RoundTrips);
            Run("#1571 claim velocity: 1/64 m/s grid cut toward zero, capped at 100 m/s, quantising to itself, zero when not finite",
                VelocityClaimQuantisation);
            Run("#1571 the retired Spike Trap and Barber keys follow the Creature Mod rule, and the claim carries the CreatureMod key",
                VelocityRetiredKeysFollowCreatureMod);
        }

        // ------------------------------------------------------------------ helpers

        private static BloodFXGibDeathFlags DeathFlags(bool bodyKept, bool sliced)
        {
            return (bodyKept ? BloodFXGibDeathFlags.BodyKept : BloodFXGibDeathFlags.None)
                   | (sliced ? BloodFXGibDeathFlags.Sliced : BloodFXGibDeathFlags.None);
        }

        private static BloodFXGibVec3 Up(float speed)
        {
            return new BloodFXGibVec3(0f, speed, 0f);
        }

        /// <summary>The GibClaim.v3 the owner frames before it resolves (BloodFXGibNetwork): the pose, the velocity and the death's facts, Full as a placeholder kind.</summary>
        private static BloodFXGibClaim VelocityClaim(
            in BloodFXPolicy policy, int cause, uint counter, BloodFXGibVec3 velocity, bool sliced = false, bool bodyKept = true,
            string sourceKey = "", float yaw = 90f)
        {
            return new BloodFXGibClaim(
                Slot, cause, policy.Epoch, Place(), yaw, velocity, 4, false, BloodFXGibKind.Full, counter, sourceKey, DeathFlags(bodyKept, sliced));
        }

        private static BloodFXGibRules VelocityRulesWith(
            float full, float partial, byte hostKinds, uint partialCauseMask, byte partialChance, BloodFXGibLimbs limbs,
            (int Index, BloodFXGibKind Kind, byte Chance)[] overrides)
        {
            BloodFXGibSourceRule[] sources = DefaultSources();
            foreach ((int index, BloodFXGibKind kind, byte chance) in overrides)
                sources[index] = new BloodFXGibSourceRule(kind, chance);
            return new BloodFXGibRules(Salt, 100, partialCauseMask, partialChance, limbs, hostKinds, full, partial, sources);
        }

        private static BloodFXPolicy VelocityPolicyWith(
            float full, float partial, uint causeMask, uint partialCauseMask, byte partialChance, byte hostKinds,
            params (int Index, BloodFXGibKind Kind, byte Chance)[] overrides)
        {
            return RulesPolicy(
                VelocityRulesWith(full, partial, hostKinds, partialCauseMask, partialChance, BloodFXGibLimbs.All, overrides), causeMask);
        }

        private static BloodFXPolicy VelocityPolicy(float full, float partial, uint causeMask, params (int Index, BloodFXGibKind Kind, byte Chance)[] overrides)
        {
            return VelocityPolicyWith(full, partial, causeMask, 0u, 0, AllKindsMask, overrides);
        }

        private static BloodFXGibClaim RoundTripClaimV3(in BloodFXGibClaim claim)
        {
            Assert(claim.VelocityRules && claim.IsEncodable, "The owner could not encode its GibClaim.v3.");
            var writer = new BloodFXWireWriter(BloodFXWire.GibClaimV3.MaxPayloadBytes);
            claim.Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.GibClaimV3.MaxPayloadBytes);
            Assert(BloodFXGibClaim.TryReadV3(ref reader, out BloodFXGibClaim back), "The host rejected the owner's GibClaim.v3 on the wire.");
            return back;
        }

        /// <summary>
        /// For counters 1..5: the owner resolves its death from the claim's own motion and gets
        /// <paramref name="expected"/>, and the host, from that claim after the wire, expects it too.
        /// Returns the owner's last resolution.
        /// </summary>
        private static BloodFXGibResolution AssertDecision(
            string what, in BloodFXPolicy policy, string key, int cause, BloodFXGibVec3 velocity, BloodFXGibKind expected,
            bool sliced = false, bool bodyKept = true, float yaw = 90f)
        {
            uint mask = SupportedMask();
            BloodFXGibResolution resolution = default;
            for (uint counter = 1u; counter <= 5u; counter++)
            {
                BloodFXGibClaim asked = VelocityClaim(policy, cause, counter, velocity, sliced, bodyKept, key, yaw);
                resolution = BloodFXGibResolver.ResolveOwner(policy, key, BloodFXGibKind.None, cause, bodyKept, asked.Motion, RollSeed(counter), mask);
                Assert(resolution.Kind == expected,
                    $"{what}, counter {counter}: the owner resolved {resolution.Kind} ({resolution.Reason}), expected {expected}.");

                BloodFXGibClaim decided = asked.WithDecision(expected == BloodFXGibKind.None ? BloodFXGibKind.Full : resolution.Kind, resolution.SourceKey);
                BloodFXGibKind host = BloodFXGibResolver.ExpectedKind(
                    policy, RoundTripClaimV3(decided), mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out uint hostSeed);
                Assert(host == expected && hostSeed == RollSeed(counter),
                    $"{what}, counter {counter}: the host expects {host} (seed 0x{hostSeed:X8}), the owner got {expected} (seed 0x{RollSeed(counter):X8}).");
            }

            return resolution;
        }

        // ------------------------------------------------------------------ (a) off

        private static void VelocityZeroThresholdIsOff()
        {
            WithHandlers(() =>
            {
                // Gunshots is on no cause list here, so only a velocity rule could take it.
                BloodFXPolicy off = VelocityPolicy(0f, 0f, Bits(Blast));
                foreach (float speed in new[] { 5f, 12f, 31f, 100f })
                    AssertDecision($"Both thresholds 0 at {speed} m/s", off, "", Gunshots, Up(speed), BloodFXGibKind.None);

                BloodFXPolicy partialOnly = VelocityPolicy(0f, 12f, Bits(Blast));
                AssertDecision("Full 0 at 80 m/s takes a limb, not a burst", partialOnly, "", Gunshots, Up(80f), BloodFXGibKind.Partial);

                BloodFXPolicy fullOnly = VelocityPolicy(30f, 0f, Bits(Blast));
                AssertDecision("Partial 0 at 20 m/s", fullOnly, "", Gunshots, Up(20f), BloodFXGibKind.None);
                AssertDecision("Partial 0 at 31 m/s", fullOnly, "", Gunshots, Up(31f), BloodFXGibKind.Full);

                // 0 is not "every speed": a body that does not move never gibs under the defaults.
                AssertDecision("A still body under 30/12", VelocityPolicy(30f, 12f, Bits(Blast)), "", Gunshots, Up(0f), BloodFXGibKind.None);
            }, FullHandler, PartialHandler, SplitHandler);
        }

        // ------------------------------------------------------------------ (b) kinds

        private static void VelocityThresholdsChooseKinds()
        {
            WithHandlers(() =>
            {
                // Death causes: Blast only. Partial causes: Gunshots at 100%.
                BloodFXPolicy policy = VelocityPolicyWith(30f, 12f, Bits(Blast), Bits(Gunshots), 100, AllKindsMask);

                BloodFXGibResolution blast = AssertDecision("31 m/s Blast", policy, "", Blast, Up(31f), BloodFXGibKind.Full);
                Assert(blast.Reason == BloodFXGibResolveReason.Selected && blast.SourceIndex == -1, "A velocity Full named a source rule.");
                AssertDecision("31 m/s Gunshots, a Partial cause: the velocity rule decides first", policy, "", Gunshots, Up(31f), BloodFXGibKind.Full);
                AssertDecision("31 m/s Crushing, on no cause list", policy, "", Crushing, Up(31f), BloodFXGibKind.Full);
                AssertDecision("31 m/s Mauling, a cause refused for a body-less death: no burst, the limb instead", policy, "", Mauling, Up(31f), BloodFXGibKind.Partial);

                AssertDecision("15 m/s Crushing", policy, "", Crushing, Up(15f), BloodFXGibKind.Partial);
                AssertDecision("15 m/s Snipping", policy, "", Snipping, Up(15f), BloodFXGibKind.Partial);

                // One limb, aimed by the velocity; below the threshold nothing is aimed.
                BloodFXGibMotion fifteen = VelocityClaim(policy, Crushing, 1u, Up(15f)).Motion;
                BloodFXGibVec3 aim = BloodFXGibResolver.PartialLimbAim(policy.Rules, fifteen);
                BloodFXGibPartialLimb limb = BloodFXGibPartialPlan.AimedLimb(RollSeed(1u), policy.Rules.PartialLimbs, aim);
                Assert(BloodFXGibPartialLimbs.Count(limb) == 1 && limb == BloodFXGibPartialLimb.Head,
                    $"A 15 m/s Partial straight up took {limb}, expected the single limb Head.");

                // 5 m/s: the cause list decides, as before.
                AssertDecision("5 m/s Blast, in 'Deaths That Burst The Body'", policy, "", Blast, Up(5f), BloodFXGibKind.Full);
                BloodFXGibResolution refused = AssertDecision("5 m/s Crushing, on no list", policy, "", Crushing, Up(5f), BloodFXGibKind.None);
                Assert(refused.Reason == BloodFXGibResolveReason.CauseNotSelected, $"A 5 m/s Crushing death was refused for {refused.Reason}.");
                AssertDecision("5 m/s Gunshots, in 'Limb Loss Deaths'", policy, "", Gunshots, Up(5f), BloodFXGibKind.Partial);

                BloodFXGibMotion five = VelocityClaim(policy, Gunshots, 1u, Up(5f)).Motion;
                Assert(Same(BloodFXGibResolver.PartialLimbAim(policy.Rules, five), default),
                    "A Partial from the cause list below 'Limb Loss Speed' was aimed.");

                // A death that leaves no body is not judged by velocity.
                AssertDecision("31 m/s Crushing without a body", policy, "", Crushing, Up(31f), BloodFXGibKind.None, bodyKept: false);
            }, FullHandler, PartialHandler, SplitHandler);
        }

        // ------------------------------------------------------------------ (c) source first

        private static void VelocitySourceBeatsVelocity()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy jesterOff = VelocityPolicy(30f, 12f, Bits(Blast), (BloodFXGibSourceTable.JesterIndex, BloodFXGibKind.None, 100));
                foreach (float speed in new[] { 15f, 31f, 80f })
                {
                    BloodFXGibResolution off = AssertDecision(
                        $"A Jester death at {speed} m/s with the Jester Off", jesterOff, "Jester", Gunshots, Up(speed), BloodFXGibKind.None);
                    Assert(off.Reason == BloodFXGibResolveReason.SourceOff && off.SourceIndex == BloodFXGibSourceTable.JesterIndex,
                        $"A Jester Off death at {speed} m/s was refused for {off.Reason}.");
                }

                AssertDecision("The same speed with no source, the control", jesterOff, "", Gunshots, Up(80f), BloodFXGibKind.Full);

                BloodFXPolicy modOff = VelocityPolicy(30f, 12f, Bits(Blast), (BloodFXGibSourceTable.CreatureModIndex, BloodFXGibKind.None, 100));
                BloodFXGibResolution mod = AssertDecision("A creature mod's death at 80 m/s under Creature Mod Off", modOff, "MyMod.Wolf", Gunshots, Up(80f), BloodFXGibKind.None);
                Assert(mod.Reason == BloodFXGibResolveReason.SourceOff, $"A creature mod's Off death was refused for {mod.Reason}.");

                // An enabled source rule is followed whatever the speed.
                BloodFXPolicy jester = VelocityPolicy(30f, 12f, Bits(Blast));
                AssertDecision("A Jester death at 5 m/s", jester, "Jester", Mauling, Up(5f), BloodFXGibKind.Full);

                // A source kind no one can show falls through to the velocity rules and names the missing kind.
                BloodFXGibResolution dog = AssertDecision("An Eyeless Dog death at 31 m/s without a Tear handler", jester, "EyelessDog", Gunshots, Up(31f), BloodFXGibKind.Full);
                Assert(dog.MissingKind == BloodFXGibKind.Tear && dog.SourceKey == "EyelessDog",
                    $"The dog's death named missing kind {dog.MissingKind} and key '{dog.SourceKey}', expected Tear and EyelessDog.");
            }, FullHandler, PartialHandler, SplitHandler);
        }

        // ------------------------------------------------------------------ (d) sliced

        private static void VelocitySlicedDeathSplits()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy policy = VelocityPolicy(30f, 12f, Bits(Blast));

                Assert(DeathFlags(true, true) == (BloodFXGibDeathFlags.BodyKept | BloodFXGibDeathFlags.Sliced), "Setup: the death flags are not BodyKept | Sliced.");
                Assert(VelocityClaim(policy, Snipping, 1u, Up(15f), sliced: true).Motion.Sliced
                       && !VelocityClaim(policy, Snipping, 1u, Up(15f)).Motion.Sliced
                       && !VelocityClaim(policy, Snipping, 1u, Up(15f), sliced: true, bodyKept: false).Motion.Applies,
                    "The claim's motion did not follow its death flags.");

                AssertDecision("A sliced 15 m/s upward Snipping death", policy, "", Snipping, Up(15f), BloodFXGibKind.Split, sliced: true);
                AssertDecision("A sliced death at exactly 12 m/s", policy, "", Snipping, Up(12f), BloodFXGibKind.Split, sliced: true);
                AssertDecision("The same death without the sliced flag", policy, "", Snipping, Up(15f), BloodFXGibKind.Partial);
                AssertDecision("A sliced death at 5 m/s", policy, "", Snipping, Up(5f), BloodFXGibKind.None, sliced: true);
                AssertDecision("A sliced death at 31 m/s: the burst comes first", policy, "", Snipping, Up(31f), BloodFXGibKind.Full, sliced: true);
                AssertDecision("A sliced death that left no body", policy, "", Snipping, Up(15f), BloodFXGibKind.None, sliced: true, bodyKept: false);

                // A host without a Split handler: the sliced death is not given a limb instead.
                BloodFXPolicy noSplit = VelocityPolicyWith(30f, 12f, Bits(Blast), 0u, 0, (byte)(FullMask | PartialMask));
                AssertDecision("A sliced 15 m/s death on a host without Split", noSplit, "", Snipping, Up(15f), BloodFXGibKind.None, sliced: true);
            }, FullHandler, PartialHandler, SplitHandler);
        }

        // ------------------------------------------------------------------ (e) host and owner

        private static void VelocityHostMatchesOwner()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy policy = VelocityPolicy(30f, 12f, Bits(Blast));
                (float Speed, float Quantised, BloodFXGibKind Kind)[] cases =
                {
                    (12f, 12f, BloodFXGibKind.Partial),
                    (29.9f, 29.890625f, BloodFXGibKind.Partial),
                    (30f, 30f, BloodFXGibKind.Full),
                    (80f, 80f, BloodFXGibKind.Full)
                };

                foreach ((float speed, float quantised, BloodFXGibKind kind) in cases)
                {
                    foreach (float yaw in new[] { 0f, 90f, 200f })
                    {
                        BloodFXGibClaim claim = VelocityClaim(policy, Gunshots, 1u, Up(speed), yaw: yaw);
                        Assert(claim.Velocity.Y == quantised && claim.Motion.Speed == quantised,
                            $"A {speed} m/s body was held at {claim.Velocity.Y} m/s, expected {quantised}.");
                        AssertDecision($"{speed} m/s in yaw {yaw}", policy, "", Gunshots, Up(speed), kind, yaw: yaw);
                    }
                }

                // The quantised speed decides, on both sides: this body is 12.006 m/s raw, 11.998 m/s on the grid.
                var diagonal = new BloodFXGibVec3(8.49f, 8.49f, 0f);
                Assert(diagonal.Magnitude >= 12f && VelocityClaim(policy, Gunshots, 1u, diagonal).Motion.Speed < 12f,
                    "Setup: the diagonal body is not above 12 m/s raw and under it on the grid.");
                AssertDecision("A body that is 12.006 m/s raw and 11.998 on the grid", policy, "", Gunshots, diagonal, BloodFXGibKind.None);
            }, FullHandler, PartialHandler, SplitHandler);
        }

        // ------------------------------------------------------------------ (f) aimed limb

        private static void VelocityAimedLimb()
        {
            BloodFXGibLimbs all = BloodFXGibLimbs.All;
            BloodFXGibLimbs armLeg = BloodFXGibLimbs.Arm | BloodFXGibLimbs.Leg;
            bool sawLeftLeg = false;
            bool sawRightLeg = false;
            bool sawLeftArm = false;
            bool sawRightArm = false;
            for (uint counter = 1u; counter <= 64u; counter++)
            {
                uint seed = RollSeed(counter);
                Assert(BloodFXGibPartialPlan.AimedLimb(seed, all, new BloodFXGibVec3(15f, 0f, 0f)) == BloodFXGibPartialLimb.ArmRight,
                    $"Counter {counter}: a body thrown to +X did not lose its right arm.");
                Assert(BloodFXGibPartialPlan.AimedLimb(seed, all, new BloodFXGibVec3(-15f, 0f, 0f)) == BloodFXGibPartialLimb.ArmLeft,
                    $"Counter {counter}: a body thrown to -X did not lose its left arm.");
                Assert(BloodFXGibPartialPlan.AimedLimb(seed, BloodFXGibLimbs.Leg, new BloodFXGibVec3(15f, 0f, 0f)) == BloodFXGibPartialLimb.LegRight,
                    $"Counter {counter}: with only legs allowed, +X did not take the right leg.");
                Assert(BloodFXGibPartialPlan.AimedLimb(seed, BloodFXGibLimbs.Head, new BloodFXGibVec3(15f, 0f, 0f)) == BloodFXGibPartialLimb.Head,
                    $"Counter {counter}: with only the head allowed, +X did not take the head.");

                BloodFXGibPartialLimb down = BloodFXGibPartialPlan.AimedLimb(seed, all, new BloodFXGibVec3(0f, -15f, 0f));
                Assert(down == BloodFXGibPartialLimb.LegLeft || down == BloodFXGibPartialLimb.LegRight, $"Counter {counter}: -Y took {down}, not a leg.");
                sawLeftLeg |= down == BloodFXGibPartialLimb.LegLeft;
                sawRightLeg |= down == BloodFXGibPartialLimb.LegRight;

                Assert(BloodFXGibPartialPlan.AimedLimb(seed, all, new BloodFXGibVec3(0f, 15f, 0f)) == BloodFXGibPartialLimb.Head,
                    $"Counter {counter}: +Y with the head allowed did not take the head.");
                BloodFXGibPartialLimb up = BloodFXGibPartialPlan.AimedLimb(seed, armLeg, new BloodFXGibVec3(0f, 15f, 0f));
                Assert(up == BloodFXGibPartialLimb.ArmLeft || up == BloodFXGibPartialLimb.ArmRight, $"Counter {counter}: +Y with the head not allowed took {up}, not an arm.");
                sawLeftArm |= up == BloodFXGibPartialLimb.ArmLeft;
                sawRightArm |= up == BloodFXGibPartialLimb.ArmRight;

                Assert(BloodFXGibPartialPlan.AimedLimb(seed, all, default) == BloodFXGibPartialPlan.GenericLimb(seed, all),
                    $"Counter {counter}: no aim did not fall back to the generic limb draw.");
                Assert(BloodFXGibPartialPlan.AimedLimb(seed, BloodFXGibLimbs.None, new BloodFXGibVec3(15f, 0f, 0f)) == BloodFXGibPartialLimb.None,
                    $"Counter {counter}: a limb was taken with none allowed.");
            }

            Assert(sawLeftLeg && sawRightLeg && sawLeftArm && sawRightArm,
                "A tie between two sides (straight down, straight up without the head) never reached both sides over 64 seeds.");

            // The aim is in the victim's frame: facing +X (yaw 90), world -Z is their right.
            BloodFXPolicy policy = VelocityPolicy(30f, 12f, Bits(Blast));
            BloodFXGibMotion yawed = VelocityClaim(policy, Crushing, 1u, new BloodFXGibVec3(0f, 0f, -15f), yaw: 90f).Motion;
            Assert(BloodFXGibPartialPlan.AimedLimb(RollSeed(1u), all, BloodFXGibResolver.PartialLimbAim(policy.Rules, yawed)) == BloodFXGibPartialLimb.ArmRight,
                "A body thrown toward its own right (world -Z at yaw 90) did not lose its right arm.");

            // The owner's ragdoll pick and the host's published limb come from the same aim.
            var sink = new S2RecordingSink();
            S2WithPartialHandlers(S2HandlerRagdollNames, sink, () =>
            {
                IBloodFXGibKindHandler partial = S2Handler(BloodFXGibKind.Partial);
                const int slot = 3;
                uint deathId = 500u;
                foreach (BloodFXGibVec3 aimed in new[] { new BloodFXGibVec3(15f, 0f, 0f), new BloodFXGibVec3(0f, 15f, 0f), new BloodFXGibVec3(0f, -15f, 0f) })
                {
                    for (uint counter = 1u; counter <= 16u; counter++)
                    {
                        uint rollSeed = RollSeed(counter);
                        BloodFXGibPartialLimb expected = BloodFXGibPartialPlan.AimedLimb(rollSeed, all, aimed);

                        BloodFXGibKillArgs args = S2KillArgs(S2HandlerPlain, rollSeed, all, false);
                        args.LimbAim = aimed;
                        partial.ApplyOwner(ref args);
                        Assert((args.DeathAnimation != S2HandlerPlain) == (expected == BloodFXGibPartialLimb.Head),
                            $"Aim {aimed}, counter {counter}: the owner chose ragdoll {args.DeathAnimation} for the limb {expected}.");

                        sink.Clear();
                        BloodFXGibPartialClaimStash.Note(slot, BloodFXGibKind.Partial, rollSeed, all, aimed);
                        BloodFXGibOutcome outcome = S2Outcome(++deathId, BloodFXGibRoll.Mix(counter ^ 0x5A5A5A5Au), BloodFXGibKind.Partial);
                        partial.OnHostCertified(slot, outcome);
                        BloodFXGibPartialMessage message = S2SinglePublish(sink, slot, outcome, BloodFXGibKind.Partial, $"Aim {aimed}, counter {counter}");
                        Assert(message.Limbs == expected,
                            $"Aim {aimed}, counter {counter}: the host published {message.Limbs}, the owner aimed {expected}.");
                    }
                }
            });
        }

        // ------------------------------------------------------------------ (g) wire

        private static BloodFXGibRules WireRules()
        {
            var sources = new[]
            {
                new BloodFXGibSourceRule(BloodFXGibKind.Full, 80),
                new BloodFXGibSourceRule(BloodFXGibKind.None, 100),
                new BloodFXGibSourceRule(BloodFXGibKind.Tear, 10),
                new BloodFXGibSourceRule(BloodFXGibKind.Spill, 55),
                new BloodFXGibSourceRule(BloodFXGibKind.None, 0),
                new BloodFXGibSourceRule(BloodFXGibKind.Full, 0)
            };
            return new BloodFXGibRules(
                Salt, 37, Bits(Gunshots, Crushing), 12, BloodFXGibLimbs.Head | BloodFXGibLimbs.Leg, AllKindsMask, 45.5f, 7.25f, sources);
        }

        private static BloodFXPolicy WirePolicy()
        {
            return new BloodFXPolicy(0xA1B2C3D4u, true, true, Bits(Blast) | 1u << 18, 77.5f, WireRules());
        }

        private static bool DecodePolicyV3(byte[] bytes, int length)
        {
            if (!BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.PolicyV3.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXPolicy.TryReadV3(ref reader, out _);
        }

        private static void VelocityPolicyV3RoundTrips()
        {
            BloodFXPolicy policy = WirePolicy();
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV3.MaxPayloadBytes);
            policy.WriteV3(writer);
            byte[] bytes = Copy(writer);
            Assert(bytes.Length == BloodFXPolicy.PayloadBytesV3 && BloodFXWire.IsSendable(BloodFXWire.PolicyV3, bytes, bytes.Length),
                $"A Policy.v3 is {bytes.Length} bytes, expected {BloodFXPolicy.PayloadBytesV3} and sendable as Policy.v3.");

            BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV3.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV3(ref reader, out BloodFXPolicy back) && back.HasRules, "A valid Policy.v3 was rejected.");
            Assert(back.Epoch == 0xA1B2C3D4u && back.GibAllowed && back.HostRelaysFootprints && back.CauseMask == (Bits(Blast) | 1u << 18)
                   && back.GibPieceLifetimeSeconds == 77.5f,
                "A Policy.v3 lost a v1 field.");
            AssertSameRules(back.Rules, policy.Rules, "Policy.v3");
            Assert(back.Version == 3 && policy.Version == 3 && back.Rules.HasVelocityRules && back.Rules.FullVelocity == 45.5f && back.Rules.PartialVelocity == 7.25f,
                $"Policy.v3 came back as version {back.Version}, velocity {back.Rules.DescribeVelocity()}.");
            Assert(back.SameContentAs(policy), "A Policy.v3 round trip is not SameContentAs the policy.");

            // Layout: v1 fields 0-13, then salt 14-17, death chance 18, partial causes 19-22, partial chance 23,
            // limbs 24, kind mask 25, source count 26, six pairs 27-38, full velocity 39-42, partial velocity 43-46.
            Assert(DecodePolicyV3(bytes, bytes.Length), "Setup: the Policy.v3 bytes did not decode.");
            Assert(!DecodePolicyV3(bytes, bytes.Length - 1), "A truncated Policy.v3 was accepted.");
            var trailing = new byte[bytes.Length + 1];
            Array.Copy(bytes, trailing, bytes.Length);
            Assert(!DecodePolicyV3(trailing, trailing.Length), "A Policy.v3 with a trailing byte was accepted.");

            byte[] velocity = WithSingle(bytes, 39, 100f);
            Assert(DecodePolicyV3(velocity, velocity.Length) && DecodePolicyV3(WithSingle(bytes, 39, 0f), bytes.Length) && DecodePolicyV3(WithSingle(bytes, 43, 100f), bytes.Length),
                "A velocity threshold of 0 or 100 m/s was rejected.");
            Assert(!DecodePolicyV3(WithSingle(bytes, 39, 100.5f), bytes.Length) && !DecodePolicyV3(WithSingle(bytes, 43, 100.5f), bytes.Length),
                "A velocity threshold past 100 m/s was accepted.");
            Assert(!DecodePolicyV3(WithSingle(bytes, 39, -1f), bytes.Length) && !DecodePolicyV3(WithSingle(bytes, 43, -0.5f), bytes.Length),
                "A negative velocity threshold was accepted.");
            Assert(!DecodePolicyV3(WithSingle(bytes, 39, float.NaN), bytes.Length) && !DecodePolicyV3(WithSingle(bytes, 43, float.PositiveInfinity), bytes.Length),
                "A NaN or infinite velocity threshold was accepted.");
            Assert(!DecodePolicyV3(WithByte(bytes, 26, BloodFXGibSourceTable.V2SlotCount), bytes.Length) && !DecodePolicyV3(WithByte(bytes, 26, BloodFXGibSourceTable.Count - 1), bytes.Length),
                "A Policy.v3 with another source count (the v2 table's 8, or one fewer) was accepted.");
            Assert(!DecodePolicyV3(WithByte(bytes, 28, 101), bytes.Length), "A Policy.v3 source chance of 101 was accepted.");
            Assert(!DecodePolicyV3(WithByte(bytes, 27 + 2 * BloodFXGibSourceTable.EyelessDogIndex, (byte)BloodFXGibKind.Full), bytes.Length),
                "A Policy.v3 Eyeless Dog rule of Full was accepted.");
        }

        private static void VelocityPolicyV2FromV3Rules()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy v3 = WirePolicy();
                var writer = new BloodFXWireWriter(BloodFXWire.PolicyV2.MaxPayloadBytes);
                v3.WriteV2(writer);
                byte[] bytes = Copy(writer);
                Assert(bytes.Length == BloodFXPolicy.PayloadBytesV2 && BloodFXWire.IsSendable(BloodFXWire.PolicyV2, bytes, bytes.Length),
                    $"A Policy.v2 of v3 rules is {bytes.Length} bytes, expected {BloodFXPolicy.PayloadBytesV2} and sendable as Policy.v2.");

                // BloodVFX 1.1.0's layout: source count 8 at 26, then (kind, chance) per slot from 27:
                // 0 Spike Trap, 1 Jester, 2 Ghost Girl, 3 Barber, 4 Eyeless Dog, 5 Forest Giant, 6 Cadaver Bloom, 7 Creature Mod.
                Assert(bytes[26] == BloodFXGibSourceTable.V2SlotCount, $"The v2 source count is {bytes[26]}, expected {BloodFXGibSourceTable.V2SlotCount}.");
                Assert(bytes[27] == 0 && bytes[28] == 0, $"The retired Spike Trap slot is ({bytes[27]}, {bytes[28]}), expected Off at 0%.");
                Assert(bytes[33] == 0 && bytes[34] == 0, $"The retired Barber slot is ({bytes[33]}, {bytes[34]}), expected Off at 0%.");
                Assert(bytes[29] == (byte)BloodFXGibKind.Full && bytes[30] == 80, $"The Jester slot is ({bytes[29]}, {bytes[30]}), expected (Full, 80).");
                Assert(bytes[35] == (byte)BloodFXGibKind.Tear && bytes[36] == 10, $"The Eyeless Dog slot is ({bytes[35]}, {bytes[36]}), expected (Tear, 10).");
                Assert(bytes[41] == (byte)BloodFXGibKind.Full && bytes[42] == 0, $"The Creature Mod slot is ({bytes[41]}, {bytes[42]}), expected (Full, 0).");

                BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV2.MaxPayloadBytes);
                Assert(BloodFXPolicy.TryReadV2(ref reader, out BloodFXPolicy v2) && v2.HasRules, "A Policy.v2 of v3 rules was rejected.");
                BloodFXGibRules sent = v3.Rules;
                BloodFXGibRules got = v2.Rules;
                Assert(got.RoundSalt == sent.RoundSalt && got.DeathChance == sent.DeathChance && got.PartialCauseMask == sent.PartialCauseMask
                       && got.PartialChance == sent.PartialChance && got.PartialLimbs == sent.PartialLimbs && got.HostKindMask == sent.HostKindMask,
                    "A Policy.v2 lost a rule field.");
                for (int i = 0; i < BloodFXGibSourceTable.Count; i++)
                {
                    Assert(got.Source(i).Kind == sent.Source(i).Kind && got.Source(i).Chance == sent.Source(i).Chance,
                        $"A Policy.v2 changed the {BloodFXGibSourceTable.ConfigName(i)} rule.");
                }

                Assert(!got.HasVelocityRules && got.FullVelocity == 0f && got.PartialVelocity == 0f && v2.Version == 2 && v3.Version == 3,
                    $"Rules read from Policy.v2 report {got.DescribeVelocity()}, policy versions v2={v2.Version} v3={v3.Version}.");
                Assert(!v2.SameContentAs(v3), "A policy without velocity rules is SameContentAs one with them.");

                // A GibClaim.v3 under a Policy.v2 (no velocity rules): neither the owner nor the host judges by velocity.
                BloodFXPolicy under3 = VelocityPolicy(30f, 12f, Bits(Blast));
                BloodFXPolicy under2 = RulesPolicy(
                    VelocityRulesWith(30f, 12f, AllKindsMask, 0u, 0, BloodFXGibLimbs.All, Array.Empty<(int Index, BloodFXGibKind Kind, byte Chance)>()), Bits(Blast));
                var v2Writer = new BloodFXWireWriter(BloodFXWire.PolicyV2.MaxPayloadBytes);
                under2.WriteV2(v2Writer);
                BloodFXWireReader v2Reader = Open(v2Writer, BloodFXWire.PolicyV2.MaxPayloadBytes);
                Assert(BloodFXPolicy.TryReadV2(ref v2Reader, out BloodFXPolicy received2), "Setup: the defaults did not read back from Policy.v2.");

                AssertDecision("An 80 m/s Gunshots death under velocity rules", under3, "", Gunshots, Up(80f), BloodFXGibKind.Full);
                BloodFXGibClaim asked = VelocityClaim(received2, Gunshots, 1u, Up(80f));
                Assert(BloodFXGibResolver.ResolveOwner(received2, "", BloodFXGibKind.None, Gunshots, true, asked.Motion, RollSeed(1u), SupportedMask()).Kind == BloodFXGibKind.None,
                    "An owner under Policy.v2 rules judged a death by velocity.");
                Assert(BloodFXGibResolver.ExpectedKind(received2, asked, SupportedMask(), BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == BloodFXGibKind.None,
                    "The host under Policy.v2 rules expected a velocity gib.");
                BloodFXGibClaim v2Claim = new BloodFXGibClaim(Slot, Snipping, received2.Epoch, Place(), 90f, Up(15f), 4, false, BloodFXGibKind.Split, 1u, "");
                Assert(!v2Claim.Motion.Applies && !v2Claim.VelocityRules, "A GibClaim.v2 carried motion the velocity rules would judge.");
            }, FullHandler, PartialHandler, SplitHandler);
        }

        private static bool DecodeClaimV3(byte[] bytes, int length)
        {
            if (!BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.GibClaimV3.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXGibClaim.TryReadV3(ref reader, out _);
        }

        private static void VelocityClaimV3RoundTrips()
        {
            const string key = "MyMod.Wolf-2_x";
            var claim = new BloodFXGibClaim(
                513, 18, 0xDEADBEEF, new BloodFXGibVec3(-1.5f, 2.25f, 300.125f), 271.5f, new BloodFXGibVec3(0f, -9f, 4f), -3, true,
                BloodFXGibKind.Split, 0xFEEDF00Du, key, BloodFXGibDeathFlags.BodyKept | BloodFXGibDeathFlags.Sliced);
            var writer = new BloodFXWireWriter(BloodFXWire.GibClaimV3.MaxPayloadBytes);
            claim.Write(writer);
            byte[] bytes = Copy(writer);
            Assert(claim.WireName == BloodFXWire.GibClaimV3Name && bytes.Length == BloodFXGibClaim.PayloadBytesV3 + key.Length
                   && BloodFXWire.IsSendable(BloodFXWire.GibClaimV3, bytes, bytes.Length),
                $"A keyed GibClaim.v3 is {bytes.Length} bytes as '{claim.WireName}', expected {BloodFXGibClaim.PayloadBytesV3 + key.Length} as GibClaim.v3.");

            // v2's 46 bytes (through the death counter), then the death flags at 46 and the key after.
            Assert(bytes[46] == (byte)(BloodFXGibDeathFlags.BodyKept | BloodFXGibDeathFlags.Sliced), $"The death-flags byte is {bytes[46]}, expected 3.");

            BloodFXWireReader reader = Open(writer, BloodFXWire.GibClaimV3.MaxPayloadBytes);
            Assert(BloodFXGibClaim.TryReadV3(ref reader, out BloodFXGibClaim back), "A valid GibClaim.v3 was rejected.");
            Assert(back.Slot == 513 && back.Cause == 18 && back.Epoch == 0xDEADBEEF && back.Yaw == 271.5f && back.SuitId == -3 && back.InShip
                   && back.Kind == BloodFXGibKind.Split && back.DeathCounter == 0xFEEDF00Du && back.SourceKey == key,
                "A GibClaim.v3 scalar, kind, counter or key did not round-trip.");
            AssertClose(back.Position, claim.Position, "The GibClaim.v3 position did not round-trip.");
            Assert(Same(back.Velocity, claim.Velocity), "The GibClaim.v3 velocity did not round-trip bit for bit.");
            Assert(back.VelocityRules && back.DeathFlags == (BloodFXGibDeathFlags.BodyKept | BloodFXGibDeathFlags.Sliced)
                   && back.Motion.Applies && back.Motion.Sliced && back.Motion.Yaw == 271.5f && Same(back.Motion.Velocity, claim.Velocity),
                $"The GibClaim.v3 came back with flags {back.DeathFlags} and motion applies={back.Motion.Applies}, sliced={back.Motion.Sliced}.");

            foreach (BloodFXGibDeathFlags flags in new[] { BloodFXGibDeathFlags.None, BloodFXGibDeathFlags.BodyKept, BloodFXGibDeathFlags.Sliced })
            {
                BloodFXGibClaim other = RoundTripClaimV3(new BloodFXGibClaim(
                    Slot, Blast, 1u, Place(), 0f, Up(15f), 4, false, BloodFXGibKind.Full, 1u, "", flags));
                Assert(other.DeathFlags == flags && other.Motion.Applies == ((flags & BloodFXGibDeathFlags.BodyKept) != 0)
                       && other.Motion.Sliced == ((flags & BloodFXGibDeathFlags.Sliced) != 0 && other.Motion.Applies),
                    $"Death flags {flags} came back as {other.DeathFlags} with motion applies={other.Motion.Applies}, sliced={other.Motion.Sliced}.");
            }

            Assert(DecodeClaimV3(bytes, bytes.Length), "Setup: the GibClaim.v3 bytes did not decode.");
            Assert(!DecodeClaimV3(WithByte(bytes, 46, 4), bytes.Length) && !DecodeClaimV3(WithByte(bytes, 46, 0x80), bytes.Length) && !DecodeClaimV3(WithByte(bytes, 46, 7), bytes.Length),
                "A GibClaim.v3 with an unknown death-flag bit was accepted.");
            Assert(!DecodeClaimV3(bytes, bytes.Length - 1), "A truncated GibClaim.v3 was accepted.");
            var trailing = new byte[bytes.Length + 1];
            Array.Copy(bytes, trailing, bytes.Length);
            Assert(!DecodeClaimV3(trailing, trailing.Length), "A GibClaim.v3 with a trailing byte was accepted.");
            Assert(!DecodeClaim(bytes, bytes.Length), "A GibClaim.v3 payload was read as a GibClaim.v2.");

            var longest = new BloodFXWireWriter(BloodFXWire.GibClaimV3.MaxPayloadBytes);
            new BloodFXGibClaim(
                Slot, Blast, 1u, Place(), 0f, default, 4, false, BloodFXGibKind.Full, 1u, new string('k', BloodFXGibSourceTable.MaxKeyBytes), BloodFXGibDeathFlags.BodyKept)
                .Write(longest);
            Assert(!longest.Overflowed && longest.Length == BloodFXGibClaim.MaxPayloadBytesWithKeyV3 && BloodFXGibClaim.MaxPayloadBytesWithKeyV3 <= BloodFXWire.GibClaimV3.MaxPayloadBytes,
                $"A GibClaim.v3 with a 32-byte key is {longest.Length} bytes, documented {BloodFXGibClaim.MaxPayloadBytesWithKeyV3}.");
        }

        // ------------------------------------------------------------------ quantisation

        private static void VelocityClaimQuantisation()
        {
            Assert(BloodFXGibClaim.MaxBodySpeed == 100f && BloodFXGibClaim.VelocityStep == 1f / 64f,
                $"The velocity cap is {BloodFXGibClaim.MaxBodySpeed} m/s on a {BloodFXGibClaim.VelocityStep} m/s grid, expected 100 and 1/64.");

            Assert(BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(0.015f, -0.015f, 0f)).X == 0f, "0.015 m/s was not cut to 0.");
            Assert(BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(-0.1f, 0f, 0f)).X == -0.09375f, "-0.1 m/s was not cut toward zero to -6/64.");
            Assert(BloodFXGibClaim.QuantizeVelocity(Up(29.9f)).Y == 29.890625f, "29.9 m/s was not cut to 1913/64.");
            Assert(Same(BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(0f, 0f, 160f)), new BloodFXGibVec3(0f, 0f, 100f)),
                "A 160 m/s body was not capped to 100 m/s.");
            Assert(Same(BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(0f, 0f, 100.01f)), new BloodFXGibVec3(0f, 0f, 100f)),
                "A body less than one step past the cap was not cut onto 100 m/s.");
            Assert(BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(0f, 0f, 100.5f)).Magnitude <= BloodFXGibClaim.MaxBodySpeed + BloodFXGibClaim.VelocityStep,
                "A 100.5 m/s body kept more than one step past the cap.");
            Assert(Same(BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(float.NaN, 1f, 1f)), default)
                   && Same(BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(0f, float.NegativeInfinity, 0f)), default),
                "A non-finite velocity was not zeroed.");

            foreach (BloodFXGibVec3 sample in new[]
                     {
                         new BloodFXGibVec3(8.49f, 8.49f, 0f), new BloodFXGibVec3(-3.3f, 29.9f, 0.007f), new BloodFXGibVec3(0f, 0f, 160f),
                         new BloodFXGibVec3(57.3f, -57.3f, 57.3f), new BloodFXGibVec3(0.001f, -0.001f, 0.001f), new BloodFXGibVec3(100f, 0f, 0f)
                     })
            {
                BloodFXGibVec3 once = BloodFXGibClaim.QuantizeVelocity(sample);
                Assert(Same(BloodFXGibClaim.QuantizeVelocity(once), once), $"{sample} quantised to {once}, which quantises again to another value.");
                Assert(once.Magnitude <= Math.Max(sample.Magnitude, 0f) + 0.0001f && once.Magnitude <= BloodFXGibClaim.MaxBodySpeed + BloodFXGibClaim.VelocityStep,
                    $"{sample} became longer ({once.Magnitude} m/s) or passed the cap.");
            }

            // The claim holds the quantised value, however it is built or copied.
            var claim = new BloodFXGibClaim(Slot, Blast, 1u, Place(), 90f, Up(29.9f), 4, false, BloodFXGibKind.Full, 1u, "");
            Assert(claim.Velocity.Y == 29.890625f, $"A claim built with 29.9 m/s holds {claim.Velocity.Y}.");
            BloodFXGibClaim moved = claim.WithPose(Place(), 10f, claim.Velocity, true);
            Assert(Same(moved.Velocity, claim.Velocity), "Re-posing a claim changed its quantised velocity.");
        }

        // ------------------------------------------------------------------ retired keys

        private static void VelocityRetiredKeysFollowCreatureMod()
        {
            WithHandlers(() =>
            {
                string modKey = BloodFXGibSourceTable.Key(BloodFXGibSourceTable.CreatureModIndex);
                uint mask = SupportedMask();
                BloodFXPolicy policy = RulesPolicy(BloodFXGibRules.Defaults(Salt, AllKindsMask), Bits(Blast));
                foreach (string retired in new[] { "Barber", "barber", "SpikeTrap", "SPIKETRAP" })
                {
                    BloodFXGibResolution resolution = BloodFXGibResolver.ResolveOwner(
                        policy, retired, BloodFXGibKind.None, Snipping, true, BloodFXGibMotion.None, RollSeed(1u), mask);
                    Assert(resolution.Kind == BloodFXGibKind.Full && resolution.Reason == BloodFXGibResolveReason.Selected
                           && resolution.SourceIndex == BloodFXGibSourceTable.CreatureModIndex && resolution.SourceKey == modKey,
                        $"A '{retired}' Snipping death resolved {resolution.Kind} ({resolution.Reason}, source {resolution.SourceIndex} '{resolution.SourceKey}'), "
                        + $"expected Full under the Creature Mod rule with key '{modKey}'.");

                    // The claim carries the key the owner resolved, and the host holds it to the same rule.
                    BloodFXGibClaim back = RoundTripClaim(OwnerClaim(policy, Snipping, 1u, resolution));
                    Assert(back.SourceKey == modKey && back.Kind == BloodFXGibKind.Full,
                        $"The claim of a '{retired}' death carried key '{back.SourceKey}' and kind {back.Kind}.");
                    Assert(BloodFXGibResolver.ExpectedKind(policy, back, mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == BloodFXGibKind.Full,
                        $"The host would refuse the owner's '{retired}' claim.");
                }

                BloodFXPolicy modOff = RulesPolicy(
                    GibRules(AllKindsMask, 100, 0u, 0, (BloodFXGibSourceTable.CreatureModIndex, BloodFXGibKind.None, 100)), Bits(Blast));
                BloodFXGibResolution off = BloodFXGibResolver.ResolveOwner(
                    modOff, "Barber", BloodFXGibKind.None, Snipping, true, BloodFXGibMotion.None, RollSeed(1u), mask);
                Assert(off.Kind == BloodFXGibKind.None && off.Reason == BloodFXGibResolveReason.SourceOff,
                    $"A Barber death under Creature Mod Off took {off.Kind} ({off.Reason}).");
            }, FullHandler, PartialHandler, SplitHandler);
        }
    }
}
