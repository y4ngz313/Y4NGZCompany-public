using System;
using System.Reflection;
using GameNetcodeStuff;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXGibRegression
{
    /// <summary>
    /// #1702 Policy.v5 source allowances: the Stranger's chainsaw finisher (<c>Bundy.Chainsaw</c>)
    /// asks for Full, Partial or Split by its variant. The API gate, the owner's resolver and the
    /// host's ExpectedKind follow the allowance, the chance rolls on the Source channel, 'Off'
    /// holds the death vanilla through a refused request, and an older host or victim degrades to
    /// the Creature Mod rule. AuthorizedKindMask reads it back. The creature head crush
    /// (<c>Creature.HeadCrush</c>, Policy.v6) takes Partial of the head alone, is Off under an
    /// older host, and AuthorizedFixedLimbMask reads it back.
    /// </summary>
    internal static partial class Program
    {
        private const string Chainsaw = BloodFXGibSourceAllowances.StrangerChainsawKey;
        private const byte VariantMask = FullMask | PartialMask | SplitMask;

        private static readonly BloodFXGibKind[] VariantKinds = { BloodFXGibKind.Full, BloodFXGibKind.Partial, BloodFXGibKind.Split };

        private static void RunAllowanceRows()
        {
            Run("#1702 (a) gate: under 'Variant' Bundy.Chainsaw takes Full, Partial and Split in any key case and the tag keeps the asked kind; "
                + "Tear is refused (KindNotAllowed: the Eyeless Dog's limb tear is not in the chainsaw's allowance), Spill too; a single-kind choice takes only its kind, "
                + "'Off' refuses every kind (SourceOff), a kind without a handler here or on the host is NoHandler, another mod key keeps the Creature Mod rule",
                ChainsawGateFollowsTheAllowance);
            Run("#1702 (b) no Policy.v5 (an older host, or the Policy.v4 copy): Bundy.Chainsaw accepts only the Creature Mod kind; the owner and the host resolve "
                + "it by the Creature Mod rule whatever the victim announced",
                ChainsawWithoutPolicyV5FollowsCreatureMod);
            Run("#1702 (c) host: a GibSourceAllowances victim's Bundy.Chainsaw claim is expected as Full, Partial or Split when the allowance holds it, refused for Tear, "
                + "outside a single-kind choice or a kind the victim cannot show; a victim without the bit (BloodVFX 1.1.1) is judged by the Creature Mod rule it decided by",
                HostJudgesChainsawClaimsByVictimFeatures);
            Run("#1702 (d) the allowance chance rolls on the Source channel: at 0 the request is accepted but no death gibs and the host expects none; "
                + "at 50 some hit, some miss, and the host agrees on every death",
                ChainsawChanceRollsOnTheSourceChannel);
            Run("#1702 (e) AuthorizedKindMask('Bundy.Chainsaw') from the real config keys: Variant 14, Full 2, Partial 4, Split 8, Off 0, an unlisted value as Variant, "
                + "chance 0 unchanged; an older host gives the Creature Mod kind; 0 without the API host, the kit, granted gib rules or a valid key; "
                + "a kind without a handler drops out; it binds by reflection as the one public static int AuthorizedKindMask(string)",
                AuthorizedKindMaskFollowsTheConfig);
            Run("#1702 (f) 'Off' keeps the finisher death vanilla through request, tag and resolver: at 'Limb Loss Speed' 1 an untagged 9 m/s Mauling "
                + "death takes a limb, but RequestGib('Bundy.Chainsaw') under 'Off' is refused yet holds that death (key, no kind) and the owner resolves it vanilla "
                + "(SourceOff) whatever the variant asked; the host expects no Bundy.Chainsaw kind and still the untagged Partial; the hold is taken by that one "
                + "death, a stale one by none, and a dead or remote victim, kind 0, an older host's Creature Mod Off, the Jester's Off or another mod's key holds nothing",
                ChainsawOffHoldsTheDeathVanilla);
            Run("head crush (a) gate: 'Crush' takes Partial alone for Creature.HeadCrush in any key case, limb mask 1 and kind mask 4; 'Off', or 'Limbs That Can "
                + "Come Off' without the head, gives 0 and holds the death vanilla, and the owner and the host keep it vanilla; an unlisted value reads as 'Crush'",
                HeadCrushGateFollowsTheSetting);
            Run("head crush (b) the chance rolls on the Source channel: 0, 50 and 100% hit none, some and all deaths, the owner and the host alike; the limb mask ignores it",
                HeadCrushChanceRollsOnTheSourceChannel);
            Run("head crush (c) Gore Deaths: Standard, Explosions Only and Custom crush, Off and Custom with the crush 'Off' do not; the owner, the host and RequestGib agree",
                HeadCrushFollowsEveryGoreMode);
            Run("head crush (d) AuthorizedFixedLimbMask binds by reflection as the one public static int AuthorizedFixedLimbMask(string); it is 1 exactly when "
                + "RequestGib accepts: 0 and refused, with no tag, without the API host, the kit, a Partial handler here or on the host, or a head-gone ragdoll away "
                + "from vanilla's 9; every other key is 0",
                HeadCrushNeedsKitHandlerAndHeadGone);
            Run("head crush (e) an older host (the Policy.v5 or v4 copy, or rules alone) holds the head crush Off: 0, refused, the death held vanilla; the host expects "
                + "a head crush claim only from a victim announcing GibHeadCrush",
                HeadCrushIsOffWithoutPolicyV6);
            Run("head crush (f) no request gives anything but Partial: Full, Split, Tear and Spill resolve vanilla on the owner and the host; only the head crush key's "
                + "Partial is a crush of the head",
                HeadCrushIsNeverAnotherKind);
            Run("head crush (g) a refused request (no head-gone ragdoll, or an older host's Off hold) and the creature's Unknown 0 m/s kill stay vanilla under "
                + "Standard, Explosions Only, Off, Custom and an every-cause Custom; an untagged Crushing under that Custom still bursts",
                RefusedHeadCrushKeepsTheDeathPlain);
            Run("head crush (h) a kill that keeps no body resolves vanilla, a deathAnimation 9 ragdoll is never swapped, and a refused kill leaves no tag and no "
                + "stash (the lowest seams: the Harmony prefix and postfix do not run headless)",
                RefusedHeadCrushLeavesNothing);
            Run("head crush (i) each head crush setting raises one policy rebuild and the host issues a new epoch for it, none for an unchanged one",
                HeadCrushSettingsIssueANewEpoch);
        }

        private static void ChainsawGateFollowsTheAllowance()
        {
            WithHandlers(() =>
            {
                var living = new BloodFXGibApiVictim(true, true, Slot);
                BloodFXPolicy variant = ReceivedV5(ChainsawIssued(VariantMask, 100));

                var local = new PlayerControllerB();
                BloodFXGibApi.Host = new FakeApiHost(variant, local) { Frame = 8200 };
                foreach (BloodFXGibKind kind in VariantKinds)
                {
                    Assert(BloodFXGibApiGate.Evaluate(living, true, true, variant, Chainsaw, (int)kind, out string canonical) == BloodFXGibApiVerdict.Accepted
                           && canonical == Chainsaw,
                        $"Variant refused Bundy.Chainsaw {kind}, or named it '{canonical}'.");
                    Assert(BloodFXGibApi.RequestGib(local, "bundy.CHAINSAW", (int)kind)
                           && BloodFXGibPending.TryConsume(Slot, 8200, out BloodFXGibPendingSource tag)
                           && tag.SourceKey == Chainsaw && tag.RequestedKind == kind,
                        $"RequestGib for {kind} did not tag the death as {Chainsaw} asking for {kind}.");
                }

                Assert(BloodFXGibApiGate.Evaluate(living, true, true, variant, Chainsaw, (int)BloodFXGibKind.Tear, out _) == BloodFXGibApiVerdict.KindNotAllowed,
                    "Variant accepted Tear for Bundy.Chainsaw; its allowance holds only Full, Partial and Split.");
                Assert(BloodFXGibApiGate.Evaluate(living, true, true, variant, Chainsaw, (int)BloodFXGibKind.Spill, out _) == BloodFXGibApiVerdict.KindNotAllowed,
                    "Variant accepted Spill for Bundy.Chainsaw.");
                Assert(!BloodFXGibApi.RequestGib(local, Chainsaw, (int)BloodFXGibKind.Tear) && !BloodFXGibPending.HasPending,
                    "RequestGib accepted Tear for Bundy.Chainsaw, or left a tag.");

                foreach (BloodFXGibKind only in VariantKinds)
                {
                    BloodFXPolicy single = ReceivedV5(ChainsawIssued(BloodFXGibKinds.Bit(only), 100));
                    for (int kind = 1; kind <= BloodFXGibKinds.MaxKindValue; kind++)
                    {
                        BloodFXGibApiVerdict verdict = BloodFXGibApiGate.Evaluate(living, true, true, single, Chainsaw, kind, out _);
                        Assert(kind == (int)only ? verdict == BloodFXGibApiVerdict.Accepted : verdict == BloodFXGibApiVerdict.KindNotAllowed,
                            $"'{only}' gave kind {kind} {verdict}.");
                    }
                }

                BloodFXPolicy off = ReceivedV5(ChainsawIssued(0, 100));
                for (int kind = 1; kind <= BloodFXGibKinds.MaxKindValue; kind++)
                {
                    BloodFXGibApiVerdict verdict = BloodFXGibApiGate.Evaluate(living, true, true, off, Chainsaw, kind, out _);
                    Assert(verdict == BloodFXGibApiVerdict.SourceOff, $"'Off' gave Bundy.Chainsaw kind {kind} {verdict}, expected SourceOff.");
                }

                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Split);
                Assert(BloodFXGibApiGate.Evaluate(living, true, true, variant, Chainsaw, (int)BloodFXGibKind.Split, out _) == BloodFXGibApiVerdict.NoHandler,
                    "Variant accepted Split on a machine without a Split handler.");
                BloodFXGibKindRegistry.Register(SplitHandler);

                BloodFXPolicy hostWithoutSplit = ReceivedV5(ChainsawIssued(VariantMask, 100, FullMask | PartialMask));
                Assert(BloodFXGibApiGate.Evaluate(living, true, true, hostWithoutSplit, Chainsaw, (int)BloodFXGibKind.Split, out _) == BloodFXGibApiVerdict.NoHandler,
                    "Variant accepted Split from a host that cannot show it.");

                Assert(BloodFXGibApiGate.Evaluate(living, true, true, variant, "MyMod.Wolf", (int)BloodFXGibKind.Full, out _) == BloodFXGibApiVerdict.Accepted
                       && BloodFXGibApiGate.Evaluate(living, true, true, variant, "MyMod.Wolf", (int)BloodFXGibKind.Partial, out _) == BloodFXGibApiVerdict.KindNotAllowed,
                    "Another mod's key did not keep the Creature Mod rule (Full) under a Policy.v5 with the chainsaw allowance.");
            }, FullHandler, PartialHandler, SplitHandler, TearHandler, SpillHandler);
        }

        private static void ChainsawWithoutPolicyV5FollowsCreatureMod()
        {
            WithHandlers(() =>
            {
                uint mask = SupportedMask();
                var living = new BloodFXGibApiVictim(true, true, Slot);
                BloodFXPolicy issued = ChainsawIssued(VariantMask, 100);
                BloodFXPolicy v4 = ReceivedV4(issued);
                Assert(!v4.HasAllowances && !v4.TryGetAllowance(Chainsaw, out _), "Setup: the Policy.v4 copy carried the allowance.");

                for (int kind = 1; kind <= BloodFXGibKinds.MaxKindValue; kind++)
                {
                    BloodFXGibApiVerdict verdict = BloodFXGibApiGate.Evaluate(living, true, true, v4, Chainsaw, kind, out string canonical);
                    Assert(kind == (int)BloodFXGibKind.Full
                            ? verdict == BloodFXGibApiVerdict.Accepted && canonical == Chainsaw
                            : verdict == BloodFXGibApiVerdict.KindNotAllowed,
                        $"Without Policy.v5, Bundy.Chainsaw kind {kind} gave {verdict}; only the Creature Mod kind (Full) may pass.");
                }

                BloodFXPolicy partialRule = RulesPolicy(
                    GibRules(AllKindsMask, 100, 0u, 0, (BloodFXGibSourceTable.CreatureModIndex, BloodFXGibKind.Partial, 100)), Bits(Blast));
                for (int kind = 1; kind <= BloodFXGibKinds.MaxKindValue; kind++)
                {
                    BloodFXGibApiVerdict verdict = BloodFXGibApiGate.Evaluate(living, true, true, partialRule, Chainsaw, kind, out _);
                    Assert(kind == (int)BloodFXGibKind.Partial ? verdict == BloodFXGibApiVerdict.Accepted : verdict == BloodFXGibApiVerdict.KindNotAllowed,
                        $"An older host's Creature Mod Partial gave Bundy.Chainsaw kind {kind} {verdict}.");
                }

                const uint counter = 31u;
                BloodFXGibResolution owner = BloodFXGibResolver.ResolveOwner(
                    v4, Chainsaw, BloodFXGibKind.Full, Mauling, true, BloodFXGibMotion.None, RollSeed(counter), mask);
                Assert(owner.Kind == BloodFXGibKind.Full && owner.SourceIndex == BloodFXGibSourceTable.CreatureModIndex && owner.SourceKey == Chainsaw,
                    $"The owner under Policy.v4 resolved {owner.Kind} ({owner.Reason}) under source {owner.SourceIndex}, not the Creature Mod rule.");

                // A host on 1.1.1 has no allowances to judge by: its policy is the Policy.v4 content.
                BloodFXGibClaim claim = RoundTripClaim(OwnerClaim(v4, Mauling, counter, owner));
                foreach (BloodFXFeatures features in new[] { ThisBuildFeatures, BloodFXFeatures.None })
                {
                    Assert(BloodFXGibResolver.ExpectedKind(v4, claim, mask, AllKindsMask, features, out _) == BloodFXGibKind.Full,
                        $"A host without allowances refused the Creature Mod Full claim from a victim announcing {features}.");
                }
            }, FullHandler, PartialHandler, SplitHandler);
        }

        private static void HostJudgesChainsawClaimsByVictimFeatures()
        {
            WithHandlers(() =>
            {
                uint mask = SupportedMask();
                BloodFXPolicy issued = ChainsawIssued(VariantMask, 100);
                BloodFXPolicy received = ReceivedV5(issued);
                const uint counter = 21u;

                foreach (BloodFXGibKind kind in VariantKinds)
                {
                    BloodFXGibResolution owner = BloodFXGibResolver.ResolveOwner(
                        received, Chainsaw, kind, Mauling, true, BloodFXGibMotion.None, RollSeed(counter), mask);
                    Assert(owner.Kind == kind && owner.Reason == BloodFXGibResolveReason.Selected && owner.SourceKey == Chainsaw && owner.SourceIndex == -1,
                        $"The owner resolved a {kind} request as {owner.Kind} ({owner.Reason}) under source {owner.SourceIndex} '{owner.SourceKey}'.");

                    BloodFXGibClaim claim = RoundTripClaim(OwnerClaim(received, Mauling, counter, owner));
                    Assert(BloodFXGibResolver.ExpectedKind(issued, claim, mask, AllKindsMask, ThisBuildFeatures, out uint seed) == kind
                           && seed == RollSeed(counter),
                        $"The host refused a genuine Bundy.Chainsaw {kind} claim, or rolled another seed.");
                }

                Assert(BloodFXGibResolver.ExpectedKind(issued, ChainsawClaim(BloodFXGibKind.Tear, counter), mask, AllKindsMask, ThisBuildFeatures, out _)
                       == BloodFXGibKind.None,
                    "The host would accept a Bundy.Chainsaw Tear claim; Tear is not in the allowance.");
                Assert(BloodFXGibResolver.ExpectedKind(ChainsawIssued(FullMask, 100), ChainsawClaim(BloodFXGibKind.Split, counter), mask, AllKindsMask,
                           ThisBuildFeatures, out _) == BloodFXGibKind.None,
                    "Under 'Full' the host would accept a Bundy.Chainsaw Split claim.");
                Assert(BloodFXGibResolver.ExpectedKind(issued, ChainsawClaim(BloodFXGibKind.Split, counter), mask, FullMask | PartialMask,
                           ThisBuildFeatures, out _) == BloodFXGibKind.None,
                    "The host would accept a Split claim from a victim that announced no Split handler.");
                Assert(BloodFXGibResolver.ExpectedKind(ChainsawIssued(0, 100), ChainsawClaim(BloodFXGibKind.Full, counter), mask, AllKindsMask,
                           ThisBuildFeatures, out _) == BloodFXGibKind.None,
                    "Under 'Off' the host would accept a Bundy.Chainsaw Full claim.");

                // BloodVFX 1.1.1 read only the Policy.v4 copy: its gate took the Creature Mod kind and
                // its owner decided by the Creature Mod rule, so the host judges that victim the same way.
                BloodFXPolicy oldView = ReceivedV4(issued);
                BloodFXGibResolution oldOwner = BloodFXGibResolver.ResolveOwner(
                    oldView, Chainsaw, BloodFXGibKind.None, Mauling, true, BloodFXGibMotion.None, RollSeed(counter), mask);
                Assert(oldOwner.Kind == BloodFXGibKind.Full && oldOwner.SourceIndex == BloodFXGibSourceTable.CreatureModIndex,
                    $"Setup: the old victim's view resolved {oldOwner.Kind} ({oldOwner.Reason}), not the Creature Mod Full.");
                BloodFXGibClaim oldClaim = RoundTripClaim(OwnerClaim(oldView, Mauling, counter, oldOwner));
                foreach (BloodFXFeatures old in new[] { BloodFXFeatures.None, BloodFXFeatures.GibImpactTear })
                {
                    Assert(BloodFXGibResolver.ExpectedKind(issued, oldClaim, mask, FullMask, old, out _) == BloodFXGibKind.Full,
                        $"The host refused a {old} victim's Creature Mod Full claim under a Policy.v5 with the chainsaw allowance.");
                    Assert(BloodFXGibResolver.ExpectedKind(issued, ChainsawClaim(BloodFXGibKind.Partial, counter), mask, AllKindsMask, old, out _)
                           == BloodFXGibKind.Full,
                        $"The host judged a {old} victim's claim by the allowance; it never read one.");
                }
            }, FullHandler, PartialHandler, SplitHandler, TearHandler);
        }

        private static void ChainsawChanceRollsOnTheSourceChannel()
        {
            WithHandlers(() =>
            {
                uint mask = SupportedMask();
                var living = new BloodFXGibApiVictim(true, true, Slot);

                BloodFXPolicy zeroIssued = ChainsawIssued(VariantMask, 0);
                BloodFXPolicy zero = ReceivedV5(zeroIssued);
                Assert(BloodFXGibApiGate.Evaluate(living, true, true, zero, Chainsaw, (int)BloodFXGibKind.Split, out _) == BloodFXGibApiVerdict.Accepted,
                    "A 0% allowance refused the request; the chance rolls at the death, not at the request.");
                for (uint counter = 1u; counter <= 200u; counter++)
                {
                    BloodFXGibResolution owner = BloodFXGibResolver.ResolveOwner(
                        zero, Chainsaw, BloodFXGibKind.Split, Mauling, true, BloodFXGibMotion.None, RollSeed(counter), mask);
                    Assert(owner.Kind == BloodFXGibKind.None && owner.Reason == BloodFXGibResolveReason.ChanceMissed,
                        $"Counter {counter}: a 0% allowance resolved {owner.Kind} ({owner.Reason}).");
                    Assert(BloodFXGibResolver.ExpectedKind(zeroIssued, ChainsawClaim(BloodFXGibKind.Split, counter), mask, AllKindsMask, ThisBuildFeatures, out _)
                           == BloodFXGibKind.None,
                        $"Counter {counter}: the host would accept a Split claim under a 0% allowance.");
                }

                BloodFXPolicy halfIssued = ChainsawIssued(VariantMask, 50);
                BloodFXPolicy half = ReceivedV5(halfIssued);
                int hits = 0;
                int misses = 0;
                for (uint counter = 1u; counter <= 64u; counter++)
                {
                    uint seed = RollSeed(counter);
                    BloodFXGibKind expected = BloodFXGibRoll.Passes(seed, BloodFXGibRollChannel.Source, 50) ? BloodFXGibKind.Split : BloodFXGibKind.None;
                    BloodFXGibKind owner = BloodFXGibResolver.ResolveOwner(
                        half, Chainsaw, BloodFXGibKind.Split, Mauling, true, BloodFXGibMotion.None, seed, mask).Kind;
                    BloodFXGibKind host = BloodFXGibResolver.ExpectedKind(
                        halfIssued, ChainsawClaim(BloodFXGibKind.Split, counter), mask, AllKindsMask, ThisBuildFeatures, out _);
                    Assert(owner == expected && host == expected,
                        $"Counter {counter}: the Source roll says {expected}, the owner resolved {owner}, the host expects {host}.");
                    if (expected == BloodFXGibKind.Split)
                        hits++;
                    else
                        misses++;
                }

                Assert(hits > 0 && misses > 0, $"A 50% allowance hit {hits} and missed {misses} of 64 deaths.");
            }, FullHandler, PartialHandler, SplitHandler);
        }

        private static void AuthorizedKindMaskFollowsTheConfig()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                WithHandlers(() =>
                {
                    MethodInfo authorized = typeof(BloodFXGibApi).GetMethod(
                        "AuthorizedKindMask", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                    Assert(authorized != null && authorized.ReturnType == typeof(int)
                           && typeof(BloodFXGibApi).GetMember("AuthorizedKindMask", BindingFlags.Public | BindingFlags.Static).Length == 1,
                        "AuthorizedKindMask(string) is not the one public static int method of that name.");
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 0, "AuthorizedKindMask is not 0 with no API host installed.");

                    var local = new PlayerControllerB();
                    var host = new FakeApiHost(default, local);
                    BloodFXGibApi.Host = host;

                    (string Choice, int Mask)[] choices =
                    {
                        ("Variant", 14), ("Full", 2), ("Partial", 4), ("Split", 8), ("Off", 0), ("Tear", 14), ("Spill", 14)
                    };
                    foreach ((string choice, int expected) in choices)
                    {
                        keys.StrangerChainsawKind.Value = choice;
                        host.Policy = ConfiguredPolicy(keys, AllKindsMask);
                        Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == expected && BloodFXGibApi.AuthorizedKindMask("BUNDY.chainsaw") == expected,
                            $"'{choice}' gave AuthorizedKindMask {BloodFXGibApi.AuthorizedKindMask(Chainsaw)}, expected {expected}.");
                    }

                    keys.StrangerChainsawKind.Value = "Variant";
                    keys.StrangerChainsawChance.Value = 0;
                    host.Policy = ConfiguredPolicy(keys, AllKindsMask);
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 14,
                        "A 0% chance changed AuthorizedKindMask; the chance rolls per death, the mask says what RequestGib accepts.");
                    keys.StrangerChainsawChance.Value = 100;

                    host.Policy = ConfiguredPolicy(keys, FullMask | PartialMask);
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 6, "A host that cannot show Split still authorised it.");
                    host.Policy = ConfiguredPolicy(keys, AllKindsMask);
                    BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Split);
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 6, "A machine without a Split handler still authorised it.");
                    BloodFXGibKindRegistry.Register(SplitHandler);

                    host.Policy = ReceivedV4(ConfiguredPolicy(keys, AllKindsMask));
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 2, "Without Policy.v5 Bundy.Chainsaw did not get the Creature Mod kind (Full) alone.");
                    host.Policy = RulesPolicy(GibRules(AllKindsMask, 100, 0u, 0, (BloodFXGibSourceTable.CreatureModIndex, BloodFXGibKind.None, 100)), Bits(Blast));
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 0, "An older host with Creature Mod Off authorised a kind.");

                    host.Policy = ConfiguredPolicy(keys, AllKindsMask);
                    Assert(BloodFXGibApi.AuthorizedKindMask("Jester") == FullMask && BloodFXGibApi.AuthorizedKindMask("MyMod.Wolf") == FullMask,
                        "A key without an allowance did not get its own rule's kind alone.");
                    foreach (string bad in new[] { null, "", "Bundy Chainsaw", new string('k', BloodFXGibSourceTable.MaxKeyBytes + 1) })
                        Assert(BloodFXGibApi.AuthorizedKindMask(bad) == 0, $"The invalid key '{bad}' authorised a kind.");

                    host.Policy = new BloodFXPolicy(RulesEpoch, true, false, Bits(Blast), 60f);
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 0, "A host without gib rules authorised a kind.");
                    host.Policy = new BloodFXPolicy(RulesEpoch, false, false, Bits(Blast), 60f, BloodFXGibRules.Defaults(Salt, AllKindsMask))
                        .WithAllowances(keys.ReadAllowances());
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 0, "A host that grants no gibs authorised a kind.");

                    host.Policy = ConfiguredPolicy(keys, AllKindsMask);
                    host.GibKitReady = false;
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 0, "A machine without the gib kit authorised a kind.");
                }, FullHandler, PartialHandler, SplitHandler, TearHandler, SpillHandler);
            });
        }

        private static void ChainsawOffHoldsTheDeathVanilla()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                keys.PartialVelocity.Value = 1f;
                keys.StrangerChainsawKind.Value = "Off";
                WithHandlers(() =>
                {
                    uint mask = SupportedMask();
                    var supported = BloodFXGibCauseList.SelectSupported(V81Causes());
                    BloodFXPolicy issued = RulesPolicy(keys.Read(Salt, AllKindsMask, supported, null, null), Bits(Blast))
                        .WithAllowances(keys.ReadAllowances());
                    BloodFXPolicy off = ReceivedV5(issued);
                    const int frame = 8300;

                    // The finisher throws the body at about 9 m/s; 'Limb Loss Speed' 1 would take a limb.
                    var thrown = new BloodFXGibVec3(9f, 0f, 0f);
                    BloodFXGibMotion motion = VelocityClaim(off, Mauling, 1u, thrown, sourceKey: Chainsaw).Motion;
                    BloodFXGibResolution untagged = BloodFXGibResolver.ResolveOwner(
                        off, "", BloodFXGibKind.None, Mauling, true, motion, RollSeed(1u), mask);
                    Assert(untagged.Kind == BloodFXGibKind.Partial && untagged.Reason == BloodFXGibResolveReason.Selected,
                        $"Setup: an untagged 9 m/s Mauling death at 'Limb Loss Speed' 1 resolved {untagged.Kind} ({untagged.Reason}), expected Partial.");

                    var local = new PlayerControllerB();
                    var host = new FakeApiHost(off, local) { Frame = frame };
                    BloodFXGibApi.Host = host;
                    Assert(BloodFXGibApi.AuthorizedKindMask(Chainsaw) == 0, "'Off' authorised a Bundy.Chainsaw kind.");

                    uint counter = 10u;
                    foreach (BloodFXGibKind asked in VariantKinds)
                    {
                        counter++;
                        Assert(!BloodFXGibApi.RequestGib(local, Chainsaw, (int)asked), $"'Off' accepted a Bundy.Chainsaw {asked} request.");
                        Assert(BloodFXGibPending.HasPendingFor(Slot),
                            $"'Off' refused the {asked} request without holding the death; the velocity rules would gib it.");
                        Assert(BloodFXGibPending.TryConsume(Slot, frame, out BloodFXGibPendingSource hold)
                               && hold.SourceKey == Chainsaw && hold.RequestedKind == BloodFXGibKind.None,
                            $"The finisher's KillPlayer did not take the {asked} hold as {Chainsaw} with no kind (got '{hold.SourceKey}', {hold.RequestedKind}).");

                        BloodFXGibResolution finisher = BloodFXGibResolver.ResolveOwner(
                            off, hold.SourceKey, hold.RequestedKind, Mauling, true, motion, RollSeed(counter), mask);
                        Assert(finisher.Kind == BloodFXGibKind.None && finisher.Reason == BloodFXGibResolveReason.SourceOff && finisher.SourceKey == Chainsaw,
                            $"The held {asked} finisher death resolved {finisher.Kind} ({finisher.Reason}, '{finisher.SourceKey}'), expected vanilla (SourceOff).");

                        // The vanilla death sends no claim; a forged one for the chainsaw is still refused.
                        BloodFXGibClaim forged = RoundTripClaimV3(VelocityClaim(issued, Mauling, counter, thrown, sourceKey: Chainsaw).WithDecision(asked, Chainsaw));
                        Assert(BloodFXGibResolver.ExpectedKind(issued, forged, mask, AllKindsMask, ThisBuildFeatures, out _) == BloodFXGibKind.None,
                            $"Under 'Off' the host would accept a Bundy.Chainsaw {asked} claim.");

                        // The player's next death, untagged, follows the velocity rules again.
                        Assert(!BloodFXGibPending.TryConsume(Slot, frame, out _) && !BloodFXGibPending.HasPending,
                            $"The {asked} hold survived the death that took it.");
                        Assert(BloodFXGibResolver.ResolveOwner(off, "", BloodFXGibKind.None, Mauling, true, motion, RollSeed(counter + 100u), mask).Kind
                               == BloodFXGibKind.Partial,
                            $"After the {asked} hold, the next untagged 9 m/s death did not take its limb.");
                    }

                    BloodFXGibClaim plain = RoundTripClaimV3(VelocityClaim(issued, Mauling, 1u, thrown).WithDecision(BloodFXGibKind.Partial, ""));
                    Assert(BloodFXGibResolver.ExpectedKind(issued, plain, mask, AllKindsMask, ThisBuildFeatures, out _) == BloodFXGibKind.Partial,
                        "Under 'Off' the host refused the untagged 9 m/s Partial claim; the hold must not change any other death.");

                    // A hold whose KillPlayer never came is stale for a later death and cleared by it.
                    Assert(!BloodFXGibApi.RequestGib(local, Chainsaw, (int)BloodFXGibKind.Full) && BloodFXGibPending.HasPendingFor(Slot),
                        "Setup: 'Off' did not hold the death.");
                    Assert(!BloodFXGibPending.TryConsume(Slot, frame + BloodFXGibPending.MaxFrameAge + 1, out _) && !BloodFXGibPending.HasPending,
                        "A hold two frames old was taken by a later death, or survived it.");

                    host.LocalAlive = false;
                    Assert(!BloodFXGibApi.RequestGib(local, Chainsaw, (int)BloodFXGibKind.Full) && !BloodFXGibPending.HasPending,
                        "'Off' held the death of a victim already dead.");
                    host.LocalAlive = true;
                    Assert(!BloodFXGibApi.RequestGib(new PlayerControllerB(), Chainsaw, (int)BloodFXGibKind.Full) && !BloodFXGibPending.HasPending,
                        "'Off' held the death of a victim this machine does not own.");
                    Assert(!BloodFXGibApi.RequestGib(local, Chainsaw, 0) && !BloodFXGibPending.HasPending, "'Off' held a death for kind 0.");

                    // Legacy rules hold nothing: an older host's Creature Mod Off, the Jester's Off, another mod's key.
                    keys.SourceKinds[BloodFXGibSourceTable.CreatureModIndex].Value = "Off";
                    keys.SourceKinds[BloodFXGibSourceTable.JesterIndex].Value = "Off";
                    BloodFXPolicy legacyOff = RulesPolicy(keys.Read(Salt, AllKindsMask, supported, null, null), Bits(Blast))
                        .WithAllowances(keys.ReadAllowances());
                    (BloodFXPolicy Policy, string Key, string What)[] legacy =
                    {
                        (ReceivedV4(legacyOff), Chainsaw, "an older host's Creature Mod Off for Bundy.Chainsaw"),
                        (ReceivedV5(legacyOff), "MyMod.Wolf", "Creature Mod Off for another mod's key"),
                        (ReceivedV5(legacyOff), "Jester", "the Jester's Off")
                    };
                    foreach ((BloodFXPolicy policy, string key, string what) in legacy)
                    {
                        host.Policy = policy;
                        Assert(!BloodFXGibApi.RequestGib(local, key, (int)BloodFXGibKind.Full) && !BloodFXGibPending.HasPending,
                            $"A request refused by {what} held the death; only a Policy.v5 allowance at 'Off' does.");
                    }

                    BloodFXGibResolution legacyUntagged = BloodFXGibResolver.ResolveOwner(
                        ReceivedV4(legacyOff), "", BloodFXGibKind.None, Mauling, true, motion, RollSeed(1u), mask);
                    Assert(legacyUntagged.Kind == BloodFXGibKind.Partial,
                        $"Under an older host's Creature Mod Off the refused finisher death resolved {legacyUntagged.Kind} ({legacyUntagged.Reason}), "
                        + "expected the velocity rules' Partial as before.");
                }, FullHandler, PartialHandler, SplitHandler);
            });
        }

        private static void HeadCrushGateFollowsTheSetting()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                S2WithPartialHandlers(S2RagdollNames, null, () =>
                {
                    uint mask = SupportedMask();
                    var living = new BloodFXGibApiVictim(true, true, Slot);
                    var local = new PlayerControllerB();
                    var host = new FakeApiHost(CrushConfigured(keys), local) { Frame = 8400 };
                    BloodFXGibApi.Host = host;
                    for (int kind = 1; kind <= BloodFXGibKinds.MaxKindValue; kind++)
                    {
                        BloodFXGibApiVerdict verdict = BloodFXGibApiGate.Evaluate(living, true, true, host.Policy, HeadCrush, kind, out string canonical);
                        Assert(kind == (int)BloodFXGibKind.Partial
                                ? verdict == BloodFXGibApiVerdict.Accepted && canonical == HeadCrush
                                : verdict == BloodFXGibApiVerdict.KindNotAllowed,
                            $"'Crush' gave the head crush kind {kind} {verdict}; only Partial may pass.");
                    }

                    Assert(BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush) == (int)BloodFXGibLimbs.Head
                           && BloodFXGibApi.AuthorizedFixedLimbMask("creature.HEADCRUSH") == (int)BloodFXGibLimbs.Head
                           && BloodFXGibApi.AuthorizedKindMask(HeadCrush) == PartialMask,
                        $"'Crush' gave limb mask {BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush)} and kind mask {BloodFXGibApi.AuthorizedKindMask(HeadCrush)}, expected 1 and 4.");
                    Assert(BloodFXGibApi.RequestGib(local, "creature.headcrush", (int)BloodFXGibKind.Partial)
                           && BloodFXGibPending.TryConsume(Slot, 8400, out BloodFXGibPendingSource tag)
                           && tag.SourceKey == HeadCrush && tag.RequestedKind == BloodFXGibKind.Partial,
                        "RequestGib did not tag the death as the head crush asking for Partial.");
                    foreach (BloodFXGibKind other in new[] { BloodFXGibKind.Full, BloodFXGibKind.Split, BloodFXGibKind.Tear, BloodFXGibKind.Spill })
                    {
                        Assert(!BloodFXGibApi.RequestGib(local, HeadCrush, (int)other) && !BloodFXGibPending.HasPending,
                            $"RequestGib accepted a head crush {other}, or left a tag.");
                    }

                    (string Kind, string Limbs, int Mask)[] settings =
                    {
                        ("Off", "head, arm, leg", 0), ("Spill", "head, arm, leg", 1), ("Crush", "arm, leg", 0), ("Crush", "head", 1)
                    };
                    foreach ((string kindSetting, string limbs, int expected) in settings)
                    {
                        keys.HeadCrushKind.Value = kindSetting;
                        keys.PartialLimbs.Value = limbs;
                        host.Policy = CrushConfigured(keys);
                        int limbMask = BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush);
                        bool accepted = BloodFXGibApi.RequestGib(local, HeadCrush, (int)BloodFXGibKind.Partial);
                        bool tagged = BloodFXGibPending.TryConsume(Slot, 8400, out BloodFXGibPendingSource taken);
                        Assert(limbMask == expected && accepted == (expected != 0) && tagged && taken.SourceKey == HeadCrush
                               && taken.RequestedKind == (accepted ? BloodFXGibKind.Partial : BloodFXGibKind.None),
                            $"'{kindSetting}' with limbs '{limbs}': limb mask {limbMask}, RequestGib {accepted}, tag '{taken.SourceKey}' {taken.RequestedKind}; "
                            + $"expected {expected}, and an Off head crush holds the death vanilla.");
                        if (expected == 0)
                        {
                            Assert(BloodFXGibResolver.ResolveOwner(
                                       host.Policy, HeadCrush, BloodFXGibKind.Partial, Unknown, true, BloodFXGibMotion.None, RollSeed(1u), mask).Kind
                                   == BloodFXGibKind.None
                                   && BloodFXGibResolver.ExpectedKind(host.Policy, CrushClaim(BloodFXGibKind.Partial, 1u), mask, AllKindsMask, ThisBuildFeatures, out _)
                                   == BloodFXGibKind.None,
                                $"'{kindSetting}' with limbs '{limbs}': the owner or the host would still take a limb.");
                        }
                    }
                });
            });
        }

        private static void HeadCrushChanceRollsOnTheSourceChannel()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                S2WithPartialHandlers(S2RagdollNames, null, () =>
                {
                    uint mask = SupportedMask();
                    var host = new FakeApiHost(default, new PlayerControllerB());
                    BloodFXGibApi.Host = host;
                    foreach (int chance in new[] { 0, 50, 100 })
                    {
                        keys.HeadCrushChance.Value = chance;
                        host.Policy = CrushConfigured(keys);
                        Assert(BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush) == 1, $"A {chance}% chance changed the limb mask; the chance rolls per death.");
                        int hits = 0;
                        for (uint counter = 1u; counter <= 64u; counter++)
                        {
                            uint seed = RollSeed(counter);
                            BloodFXGibKind expected = BloodFXGibRoll.Passes(seed, BloodFXGibRollChannel.Source, (byte)chance) ? BloodFXGibKind.Partial : BloodFXGibKind.None;
                            BloodFXGibKind owner = BloodFXGibResolver.ResolveOwner(
                                host.Policy, HeadCrush, BloodFXGibKind.Partial, Unknown, true, BloodFXGibMotion.None, seed, mask).Kind;
                            BloodFXGibKind hostKind = BloodFXGibResolver.ExpectedKind(
                                host.Policy, CrushClaim(BloodFXGibKind.Partial, counter), mask, AllKindsMask, ThisBuildFeatures, out _);
                            Assert(owner == expected && hostKind == expected,
                                $"{chance}%, counter {counter}: the Source roll says {expected}, the owner resolved {owner}, the host expects {hostKind}.");
                            if (expected == BloodFXGibKind.Partial)
                                hits++;
                        }

                        Assert(chance == 0 ? hits == 0 : chance == 100 ? hits == 64 : hits > 0 && hits < 64, $"A {chance}% head crush hit {hits} of 64 deaths.");
                    }
                });
            });
        }

        private static void HeadCrushFollowsEveryGoreMode()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                BloodFXGibImpactConfig impact = BloodFXGibImpactConfig.Bind(config);
                var supported = BloodFXGibCauseList.SelectSupported(V81Causes());
                BloodFXGoreInputs customOn = CustomRead(keys, impact, "Blast", true, true, supported);
                keys.HeadCrushKind.Value = "Off";
                BloodFXGoreInputs customOff = CustomRead(keys, impact, "Blast", true, true, supported);
                S2WithPartialHandlers(S2RagdollNames, null, () =>
                {
                    uint mask = SupportedMask();
                    var local = new PlayerControllerB();
                    var host = new FakeApiHost(default, local);
                    BloodFXGibApi.Host = host;
                    (string What, BloodFXGoreDeathsMode Mode, BloodFXGoreInputs Custom, bool Crushes)[] modes =
                    {
                        ("Standard", BloodFXGoreDeathsMode.Standard, default(BloodFXGoreInputs), true),
                        ("Explosions Only", BloodFXGoreDeathsMode.ExplosionsOnly, default(BloodFXGoreInputs), true),
                        ("Off", BloodFXGoreDeathsMode.Off, default(BloodFXGoreInputs), false),
                        ("Custom", BloodFXGoreDeathsMode.Custom, customOn, true),
                        ("Custom with the head crush 'Off'", BloodFXGoreDeathsMode.Custom, customOff, false)
                    };
                    const uint counter = 51u;
                    foreach ((string what, BloodFXGoreDeathsMode mode, BloodFXGoreInputs custom, bool crushes) in modes)
                    {
                        BloodFXPolicy issued = Decided(HostGore(mode, custom: custom), out _);
                        host.Policy = ReceivedV6(issued);
                        BloodFXGibKind expected = crushes ? BloodFXGibKind.Partial : BloodFXGibKind.None;
                        int limbMask = BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush);
                        BloodFXGibKind owner = BloodFXGibResolver.ResolveOwner(
                            host.Policy, HeadCrush, BloodFXGibKind.Partial, Unknown, true, BloodFXGibMotion.None, RollSeed(counter), mask).Kind;
                        BloodFXGibKind hostKind = BloodFXGibResolver.ExpectedKind(
                            issued, CrushClaim(BloodFXGibKind.Partial, counter), mask, AllKindsMask, ThisBuildFeatures, out _);
                        Assert(limbMask == (crushes ? 1 : 0) && owner == expected && hostKind == expected,
                            $"{what}: limb mask {limbMask}, the owner resolved {owner}, the host expects {hostKind}; expected {expected}.");
                        Assert(BloodFXGibApi.RequestGib(local, HeadCrush, (int)BloodFXGibKind.Partial) == crushes, $"{what}: RequestGib disagreed with the limb mask.");
                        BloodFXGibPending.Clear();
                    }
                });
            });
        }

        private static void HeadCrushNeedsKitHandlerAndHeadGone()
        {
            S2WithPartialHandlers(S2RagdollNames, null, () =>
            {
                MethodInfo authorized = typeof(BloodFXGibApi).GetMethod(
                    "AuthorizedFixedLimbMask", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                Assert(authorized != null && authorized.ReturnType == typeof(int)
                       && typeof(BloodFXGibApi).GetMember("AuthorizedFixedLimbMask", BindingFlags.Public | BindingFlags.Static).Length == 1,
                    "AuthorizedFixedLimbMask(string) is not the one public static int method of that name.");
                Assert(BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush) == 0, "AuthorizedFixedLimbMask is not 0 with no API host installed.");

                BloodFXPolicy crush = ReceivedV6(CrushIssued(AllKindsMask));
                var local = new PlayerControllerB();
                var host = new FakeApiHost(crush, local) { Frame = 8500 };
                BloodFXGibApi.Host = host;
                Func<BloodFXGibRagdollIndices> resolved = BloodFXGibPartialHandler.Indices;

                // The query and RequestGib are one predicate, and a refusal leaves no tag.
                void Case(string what, bool ready)
                {
                    int limbMask = BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush);
                    bool accepted = BloodFXGibApi.RequestGib(local, HeadCrush, (int)BloodFXGibKind.Partial);
                    Assert(limbMask == (ready ? 1 : 0) && accepted == ready && BloodFXGibPending.HasPending == ready,
                        $"{what}: limb mask {limbMask}, RequestGib {accepted}, tag {BloodFXGibPending.HasPending}; expected {(ready ? "1, accepted, a tag" : "0, refused, no tag")}.");
                    BloodFXGibPending.Clear();
                }

                Case("Ready", true);
                host.GibKitReady = false;
                Case("No gib kit", false);
                host.GibKitReady = true;
                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Partial);
                Case("No Partial handler here", false);
                BloodFXGibKindRegistry.Register(new BloodFXGibPartialHandler(BloodFXGibKind.Partial));
                host.Policy = ReceivedV6(CrushIssued(FullMask | SplitMask));
                Case("A host that cannot show Partial", false);
                host.Policy = crush;
                BloodFXGibPartialHandler.Indices = null;
                Case("No head-gone ragdoll", false);
                var headGoneAtNine = new BloodFXGibRagdollIndices(1, 8, 9, 6);
                BloodFXGibPartialHandler.Indices = () => headGoneAtNine;
                Case("The head-gone ragdoll at vanilla's 9", false);
                BloodFXGibPartialHandler.Indices = resolved;
                Case("Ready again", true);

                foreach (string other in new[] { Chainsaw, "MyMod.Wolf", "Jester", null, "", "Creature HeadCrush" })
                    Assert(BloodFXGibApi.AuthorizedFixedLimbMask(other) == 0, $"The key '{other}' has a fixed limb.");
            });
        }

        private static void HeadCrushIsOffWithoutPolicyV6()
        {
            S2WithPartialHandlers(S2RagdollNames, null, () =>
            {
                uint mask = SupportedMask();
                BloodFXPolicy issued = CrushIssued(AllKindsMask);
                var local = new PlayerControllerB();
                var host = new FakeApiHost(default, local) { Frame = 8600 };
                BloodFXGibApi.Host = host;
                (string What, BloodFXPolicy Policy)[] older =
                {
                    ("the Policy.v5 copy", ReceivedV5(issued)),
                    ("the Policy.v4 copy", ReceivedV4(issued)),
                    ("rules without allowances", RulesPolicy(BloodFXGibRules.Defaults(Salt, AllKindsMask), Bits(Blast)))
                };
                foreach ((string what, BloodFXPolicy policy) in older)
                {
                    host.Policy = policy;
                    Assert(!policy.HasHeadCrush && policy.TryGetAllowance(HeadCrush, out BloodFXGibSourceAllowance off) && off.KindMask == 0,
                        $"Under {what} the head crush is not Off.");
                    Assert(BloodFXGibApi.AuthorizedFixedLimbMask(HeadCrush) == 0 && BloodFXGibApi.AuthorizedKindMask(HeadCrush) == 0
                           && !BloodFXGibApi.RequestGib(local, HeadCrush, (int)BloodFXGibKind.Partial),
                        $"Under {what} the head crush was authorised.");
                    bool held = BloodFXGibPending.TryConsume(Slot, 8600, out BloodFXGibPendingSource hold);
                    Assert(held && hold.SourceKey == HeadCrush && hold.RequestedKind == BloodFXGibKind.None,
                        $"Under {what} the refused head crush did not hold the death vanilla (got '{hold.SourceKey}', {hold.RequestedKind}).");
                    BloodFXGibResolution resolution = BloodFXGibResolver.ResolveOwner(
                        policy, hold.SourceKey, hold.RequestedKind, Unknown, true, BloodFXGibMotion.None, RollSeed(1u), mask);
                    Assert(resolution.Kind == BloodFXGibKind.None && resolution.Reason == BloodFXGibResolveReason.SourceOff,
                        $"Under {what} the held death resolved {resolution.Kind} ({resolution.Reason}), expected vanilla (SourceOff).");
                }

                foreach (BloodFXFeatures features in new[]
                         {
                             BloodFXFeatures.None, BloodFXFeatures.GibImpactTear, BloodFXFeatures.GibSourceAllowances, ThisBuildFeatures
                         })
                {
                    BloodFXGibKind expected = (features & BloodFXFeatures.GibHeadCrush) != 0 ? BloodFXGibKind.Partial : BloodFXGibKind.None;
                    BloodFXGibKind hostKind = BloodFXGibResolver.ExpectedKind(issued, CrushClaim(BloodFXGibKind.Partial, 1u), mask, AllKindsMask, features, out _);
                    Assert(hostKind == expected, $"A victim announcing {features} had its head crush claim expected as {hostKind}, not {expected}.");
                }
            });
        }

        private static void HeadCrushIsNeverAnotherKind()
        {
            S2WithPartialHandlers(S2RagdollNames, null, () =>
            {
                uint mask = SupportedMask();
                BloodFXPolicy issued = CrushIssued(AllKindsMask);
                BloodFXPolicy received = ReceivedV6(issued);
                for (int value = 1; value <= BloodFXGibKinds.MaxKindValue; value++)
                {
                    var kind = (BloodFXGibKind)value;
                    BloodFXGibKind expected = kind == BloodFXGibKind.Partial ? kind : BloodFXGibKind.None;
                    BloodFXGibKind owner = BloodFXGibResolver.ResolveOwner(
                        received, HeadCrush, kind, Unknown, true, BloodFXGibMotion.None, RollSeed(7u), mask).Kind;
                    BloodFXGibKind hostKind = BloodFXGibResolver.ExpectedKind(issued, CrushClaim(kind, 7u), mask, AllKindsMask, ThisBuildFeatures, out _);
                    BloodFXGibLimbs limbs = BloodFXGibResolver.PartialLimbs(kind, HeadCrush, received, out bool crush);
                    Assert(owner == expected && hostKind == expected && crush == (kind == BloodFXGibKind.Partial) && (!crush || limbs == BloodFXGibLimbs.Head),
                        $"A head crush asking for {kind}: the owner resolved {owner}, the host expects {hostKind}, limbs {limbs} (crush {crush}); expected {expected}.");
                }

                foreach (string other in new[] { "", Chainsaw, "MyMod.Wolf" })
                {
                    BloodFXGibLimbs limbs = BloodFXGibResolver.PartialLimbs(BloodFXGibKind.Partial, other, received, out bool crush);
                    Assert(!crush && limbs == received.Rules.PartialLimbs, $"A '{other}' Partial took {limbs} (crush {crush}), not the policy's limbs.");
                }
            });
        }

        private static void RefusedHeadCrushKeepsTheDeathPlain()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                BloodFXGibImpactConfig impact = BloodFXGibImpactConfig.Bind(config);
                var supported = BloodFXGibCauseList.SelectSupported(V81Causes());
                BloodFXGoreInputs custom = CustomRead(keys, impact, "Blast", true, true, supported);

                // Every gore setting at its most violent: every cause bursts the body or takes a limb, at the least speeds.
                string everyCause = string.Join(", ", V81Causes().Keys);
                keys.DeathChance.Value = 100;
                keys.PartialCauses.Value = everyCause;
                keys.PartialChance.Value = 100;
                keys.FullVelocity.Value = 0.1f;
                keys.PartialVelocity.Value = 0.1f;
                BloodFXGoreInputs violent = CustomRead(keys, impact, everyCause, true, true, supported);

                S2WithPartialHandlers(S2RagdollNames, null, () =>
                {
                    Func<BloodFXGibRagdollIndices> resolved = BloodFXGibPartialHandler.Indices;
                    var local = new PlayerControllerB();
                    var host = new FakeApiHost(default, local) { Frame = 8700 };
                    BloodFXGibApi.Host = host;
                    (string What, BloodFXGoreDeathsMode Mode, BloodFXGoreInputs Custom)[] modes =
                    {
                        ("Standard", BloodFXGoreDeathsMode.Standard, default(BloodFXGoreInputs)),
                        ("Explosions Only", BloodFXGoreDeathsMode.ExplosionsOnly, default(BloodFXGoreInputs)),
                        ("Off", BloodFXGoreDeathsMode.Off, default(BloodFXGoreInputs)),
                        ("Custom", BloodFXGoreDeathsMode.Custom, custom),
                        ("an every-cause Custom", BloodFXGoreDeathsMode.Custom, violent)
                    };
                    foreach ((string what, BloodFXGoreDeathsMode mode, BloodFXGoreInputs gore) in modes)
                    {
                        BloodFXPolicy issued = Decided(HostGore(mode, custom: gore), out _);
                        (string How, BloodFXPolicy Policy, bool HeadGone)[] refusals =
                        {
                            ("no head-gone ragdoll", ReceivedV6(issued), false),
                            ("an older host's Policy.v5", ReceivedV5(issued), true)
                        };
                        foreach ((string how, BloodFXPolicy policy, bool headGone) in refusals)
                        {
                            BloodFXGibPartialHandler.Indices = headGone ? resolved : null;
                            host.Policy = policy;
                            Assert(!BloodFXGibApi.RequestGib(local, HeadCrush, (int)BloodFXGibKind.Partial), $"{what}, {how}: RequestGib accepted the head crush.");
                            string heldKey = BloodFXGibPending.TryConsume(Slot, 8700, out BloodFXGibPendingSource hold) ? hold.SourceKey : "";
                            AssertDecision($"{what}, {how}: the creature's Unknown 0 m/s kill", policy, heldKey, Unknown, Up(0f), BloodFXGibKind.None);
                        }
                    }

                    BloodFXGibPartialHandler.Indices = resolved;
                    AssertDecision("An every-cause Custom, an untagged Crushing 0 m/s death", ReceivedV6(Decided(violent, out _)), "", Crushing, Up(0f),
                        BloodFXGibKind.Full);
                });
            });
        }

        private static void RefusedHeadCrushLeavesNothing()
        {
            var sink = new S2RecordingSink();
            S2WithPartialHandlers(S2RagdollNames, sink, () =>
            {
                uint mask = SupportedMask();
                BloodFXPolicy policy = ReceivedV6(CrushIssued(AllKindsMask));
                var local = new PlayerControllerB();
                BloodFXGibApi.Host = new FakeApiHost(policy, local) { Frame = 8800 };

                // A kill that keeps no body cannot show the head-gone ragdoll: vanilla, so no claim.
                bool requested = BloodFXGibApi.RequestGib(local, HeadCrush, (int)BloodFXGibKind.Partial);
                bool tagged = BloodFXGibPending.TryConsume(Slot, 8800, out BloodFXGibPendingSource tag);
                Assert(requested && tagged && !BloodFXGibPending.HasPending, "Setup: the head crush request did not tag the death once.");
                BloodFXGibResolution bodiless = BloodFXGibResolver.ResolveOwner(
                    policy, tag.SourceKey, tag.RequestedKind, Unknown, false, BloodFXGibMotion.None, RollSeed(1u), mask);
                Assert(bodiless.Kind == BloodFXGibKind.None && bodiless.Reason == BloodFXGibResolveReason.NeedsBody,
                    $"A head crush kill that keeps no body resolved {bodiless.Kind} ({bodiless.Reason}), expected vanilla (NeedsBody).");

                // A kill on vanilla's deathAnimation 9 keeps it: the owner sends no claim for that crush.
                BloodFXGibResolver.PartialLimbs(BloodFXGibKind.Partial, HeadCrush, policy, out bool crush);
                Assert(crush && !BloodFXGibPartialVariants.TryCrushDeathAnimation(9, BloodFXGibPartialHandler.CurrentIndices, out int kept) && kept == 9,
                    "A head crush would swap vanilla's deathAnimation 9.");

                // No claim reached the host: nothing is stashed, so a certified Partial would publish nothing.
                Assert(!BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Partial, out _, out _, out _, out _), "A refused kill left a stash entry.");
                S2Handler(BloodFXGibKind.Partial).OnHostCertified(Slot, S2Outcome(900u, 1u, BloodFXGibKind.Partial));
                Assert(sink.Published.Count == 0 && sink.Skips.Count == 1, "A Partial without its claim's stash entry published a message.");
            });
        }

        private static void HeadCrushSettingsIssueANewEpoch()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                int raised = 0;
                keys.SubscribeSettingChanged((_, __) => raised++);
                var authority = new BloodFXPolicyAuthority();
                Assert(authority.Apply(CrushConfigured(keys)), "Setup: the first decision was not issued.");
                (string Key, Action Set)[] changes =
                {
                    (BloodFXGibRuleConfig.HeadCrushKindKey, () => keys.HeadCrushKind.Value = "Off"),
                    (BloodFXGibRuleConfig.HeadCrushChanceKey, () => keys.HeadCrushChance.Value = 40),
                    (BloodFXGibRuleConfig.HeadCrushKindKey, () => keys.HeadCrushKind.Value = "Crush")
                };
                foreach ((string key, Action set) in changes)
                {
                    uint epoch = authority.Current.Epoch;
                    int before = raised;
                    set();
                    Assert(raised == before + 1, $"Changing '{key}' raised the policy rebuild {raised - before} times, expected once.");
                    Assert(authority.Apply(CrushConfigured(keys)) && authority.Current.Epoch == epoch + 1u, $"Changing '{key}' issued no new epoch.");
                    Assert(!authority.Apply(CrushConfigured(keys)) && authority.Current.Epoch == epoch + 1u, $"The unchanged '{key}' issued another epoch.");
                }
            });
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// The host's issued policy at <see cref="RulesEpoch"/>: default rules at <see cref="Salt"/>
        /// (Creature Mod Full at 100%) and one Stranger chainsaw allowance.
        /// </summary>
        private static BloodFXPolicy ChainsawIssued(byte kindMask, byte chance, byte hostKindMask = AllKindsMask)
        {
            return RulesPolicy(BloodFXGibRules.Defaults(Salt, hostKindMask), Bits(Blast))
                .WithAllowances(BloodFXGibSourceAllowances.From(new BloodFXGibSourceAllowance(Chainsaw, kindMask, chance)));
        }

        /// <summary>The host's policy with the allowances the real config keys read.</summary>
        private static BloodFXPolicy ConfiguredPolicy(BloodFXGibRuleConfig keys, byte hostKindMask)
        {
            return RulesPolicy(BloodFXGibRules.Defaults(Salt, hostKindMask), Bits(Blast)).WithAllowances(keys.ReadAllowances());
        }

        /// <summary>What a client on this build holds: the Policy.v5 copy of <paramref name="issued"/>.</summary>
        private static BloodFXPolicy ReceivedV5(in BloodFXPolicy issued)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV5.MaxPayloadBytes);
            issued.WriteV5(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV5.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV5(ref reader, out BloodFXPolicy received) && received.HasAllowances,
                "A client rejected the host's Policy.v5.");
            return received;
        }

        /// <summary>What a BloodVFX 1.1.1 client holds, and what a 1.1.1 host sends: the Policy.v4 content.</summary>
        private static BloodFXPolicy ReceivedV4(in BloodFXPolicy issued)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV4.MaxPayloadBytes);
            issued.WriteV4(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV4.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV4(ref reader, out BloodFXPolicy received), "A client rejected the host's Policy.v4.");
            return received;
        }

        /// <summary>A Bundy.Chainsaw Mauling claim for <paramref name="kind"/> at <see cref="RulesEpoch"/>.</summary>
        private static BloodFXGibClaim ChainsawClaim(BloodFXGibKind kind, uint deathCounter)
        {
            return new BloodFXGibClaim(Slot, Mauling, RulesEpoch, Place(), 90f, default, 4, false, kind, deathCounter, Chainsaw);
        }

        private const string HeadCrush = BloodFXGibSourceAllowances.HeadCrushKey;

        /// <summary>The host's issued policy at <see cref="RulesEpoch"/>: default rules showing <paramref name="hostKindMask"/> and the default allowances.</summary>
        private static BloodFXPolicy CrushIssued(byte hostKindMask)
        {
            return RulesPolicy(BloodFXGibRules.Defaults(Salt, hostKindMask), Bits(Blast)).WithAllowances(BloodFXGibSourceAllowances.Defaults);
        }

        /// <summary>What a client on this build holds: the Policy.v6 copy of <paramref name="issued"/>.</summary>
        private static BloodFXPolicy ReceivedV6(in BloodFXPolicy issued)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV6.MaxPayloadBytes);
            issued.WriteV6(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV6.MaxPayloadBytes);
            Assert(BloodFXPolicy.TryReadV6(ref reader, out BloodFXPolicy received) && received.HasHeadCrush, "A client rejected the host's Policy.v6.");
            return received;
        }

        /// <summary>The Policy.v6 copy of the policy the host decides from <paramref name="keys"/> as Gore Deaths Custom reads them.</summary>
        private static BloodFXPolicy CrushConfigured(BloodFXGibRuleConfig keys)
        {
            var gore = new BloodFXGoreInputs(
                true, Bits(Blast), keys.Read(Salt, AllKindsMask, BloodFXGibCauseList.SelectSupported(V81Causes()), null, null),
                BloodFXGibImpactRules.Off, keys.ReadAllowances());
            return ReceivedV6(Decided(gore, out _));
        }

        /// <summary>A head crush claim for <paramref name="kind"/> at <see cref="RulesEpoch"/>, from the creature's kill: Unknown, no velocity.</summary>
        private static BloodFXGibClaim CrushClaim(BloodFXGibKind kind, uint deathCounter)
        {
            return new BloodFXGibClaim(Slot, Unknown, RulesEpoch, Place(), 90f, default, 4, false, kind, deathCounter, HeadCrush);
        }
    }
}
