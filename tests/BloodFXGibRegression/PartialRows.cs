using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXGibRegression
{
    /// <summary>
    /// #1414 S2 Partial outcomes: ragdoll variants by name, the head and split death animation,
    /// the tear chain and pin rule on a vanilla-shaped rig, the GibPartial.v1 codec, the host join
    /// records, the client wait queue, the dog tear plan and timeline, the generic limb pick and
    /// the per-peer action decision.
    /// </summary>
    internal static partial class Program
    {
        private const double S2Frame = 1.0 / 60.0;

        // Frame n of a 60 fps clock; n / 60.0 is exact at whole and half seconds, unlike n * (1/60).
        private static double S2Time(int frame)
        {
            return frame / 60.0;
        }

        private static void RunPartialRows()
        {
            // Ragdoll variants.
            Run("#1414 S2 ragdoll variants resolve by name wherever the list puts them", S2ResolveFindsVariantsByName);
            Run("#1414 S2 a missing head-gone ragdoll leaves only that sub-mode unavailable", S2ResolveMissingVariantIsolated);
            Run("#1414 S2 the first of duplicate ragdoll names wins and plain must match exactly", S2ResolveFirstDuplicateAndExactPlain);
            Run("#1414 S2 a spawned ragdoll classifies by its prefab name without (Clone), ordinal", S2ClassifyStripsClone);
            Run("#1414 S2 Split swaps to the sliced ragdoll only when it resolved", S2SplitDeathAnimation);
            Run("#1414 S2 a head Partial swaps only the plain ragdoll, only to a resolved head variant", S2HeadDeathAnimation);
            Run("#1414 S2 vanilla's deathAnimation 9 (no grab item) is never swapped from or to", S2DeathAnimationNineUntouched);
            Run("head crush: every death animation but vanilla's 9 swaps to the head-gone ragdoll, with no roll", S2CrushDeathAnimation);

            // Tear chain.
            Run("#1414 S2 tear chain is the limb subtree and never holds the pelvis pin", S2PlanTearLimbSubtrees);
            Run("#1414 S2 tear velocity falls back to the first chain body part when the root has none", S2PlanTearVelocityFallback);
            Run("#1414 S2 tear refuses a missing bone and a chain holding the pin or the attached limb", S2PlanTearRefusals);

            // GibPartial.v1, join records, wait queue.
            Run("#1414 S2 GibPartial.v1 round-trips every kind including Replay", S2MessageRoundTrip);
            Run("#1414 S2 GibPartial.v1 refuses every malformed payload", S2MessageRefusals);
            Run("#1414 S2 join records replay only announced kinds, newest death per slot", S2RecordsJoinFilter);
            Run("#1414 S2 a cancelled host tear shrinks its join record to the tears that happened", S2RecordsShrink);
            Run("#1414 S2 queue waits for the body, gives up at 10 s and hands each death out once", S2QueueWaitsAndExpires);
            Run("#1414 S2 queue: a newer death of a slot replaces the older pending one and restarts its wait", S2QueueNewerDeathReplaces);
            Run("#1414 S2 queue: a Replay of a death a dog timeline took is refused, and a waiting one leaves", S2QueueRefusesHandledTear);
            Run("partial queue: a replay of an earlier death of its slot keeps waiting after the slot dies again and applies once its body is ready",
                S2QueueKeepsReplayOfEarlierDeath);
            Run("partial queue: a live Partial, head crush, Split or Tear of death 1 still waiting when its slot dies again (no tick between) leaves "
                + "unapplied though the slot is dead with a ready body, is counted, and is never handed out or queued again, live or as a replay; "
                + "another slot's message keeps waiting, a Split replay of the slot beside it applies, and death 2's own message becomes ready",
                S2QueueDropsEarlierDeathLive);
            Run("partial queue: HasLivePending counts only a live message of the slot's current death, not an earlier death's still waiting",
                S2QueueLivePendingIsCurrentDeath);
            Run("head crush (A5): GibPartial.v2 round-trips a live crush and reads every v1 payload as v1 does; it refuses the crush on a Replay, a Tear, a Split "
                + "or an arm, an unknown flag bit, deathId 0, every truncation and a trailing byte; GibPartial.v1 still refuses bit 1 and never writes it",
                S2MessageV2CarriesTheCrush);
            Run("head crush (A5): a live crush goes on GibPartial.v2 to the peers that announced GibHeadCrush (the CollectCapable feature filter) and every "
                + "other message on GibPartial.v1 to every capable peer",
                S2CrushRouteNeedsTheFeature);
            Run("head crush: a crush's join replay is a GibPartial.v1 Replay without the crush that only hides the head where it is still there: no blood, "
                + "no piece", S2CrushJoinReplayIsSilent);
            Run("head crush: the round and session clears empty a crush's stash entry and join record; a live crush and its replay show one set of effects "
                + "in either order, and an older death of the slot does not apply while the crush waits", S2CrushResetAndShowOnce);

            // Dog tears.
            Run("#1414 S2 dog tear plans: 1-2 distinct limbs, head never first, offsets spaced inside the window", S2DogPlanInvariants);
            Run("#1414 S2 dog tears fire inside the rotate window on a 60 fps clock", S2DogTearsFireInWindow);
            Run("#1414 S2 a dog interrupted mid-window cancels the rest, fires nothing after and drops a later plan", S2DogInterruptCancels);
            Run("#1414 S2 a body leaving the jaw mid-window cancels the rest", S2DogUnpinCancels);
            Run("#1414 S2 a plan after the window hides every tear silently; one inside it tears loudly", S2DogLatePlanSilent);
            Run("#1414 S2 a plan with no pin cancels at 2.5 s; a pin with no plan finishes at 5.01 s", S2DogTimeouts);

            // Generic limb and actions.
            Run("#1414 S2 generic Partial picks one allowed limb and reaches every allowed side evenly", S2GenericLimbAllowedOnly);
            Run("#1414 S2 apply: replay hides only, head variants keep their own head, split throws chunks", S2DecideActions);
            Run("#1414 S2 apply: a silent dog tear hides only, a loud one tears", S2DecideTearActions);
            Run("head crush: the neck bleeds heavily, no head piece or other limb action, and the head hides only where it is still there", S2DecideCrushActions);
            Run("head crush (A4): a live GibPartial.v2 crush reaches DecideCrush on every ragdoll; an ordinary live head Partial keeps today's actions",
                S2LiveCrushReachesDecideCrush);

            // Kind handlers.
            Run("#1414 S2 Split swaps the sliced ragdoll's deathAnimation 7 to the sliced index found by name; vanilla replicates it",
                S2SplitOwnerSwapsBarberRagdoll);
            Run("#1571 a sliced death thrown at 14 m/s resolves to Split and a 'Limb Loss Deaths' death to Partial with the real handlers; "
                + "only a head Partial swaps the ragdoll", S2RegistryResolvesPartialKinds);
            Run("#1414 S2 the host publishes one GibPartial message per certified death, limbs as the owner drew them, and nothing else",
                S2HostPublishesOnePerDeath);
            Run("head crush (A3): over 200 seeds, four velocities above the limb-loss speed in different directions and three ship yaws, the owner and the "
                + "host (on the claim through the claim codec) take the head alone as a crush; the owner swaps to the head-gone ragdoll and the host "
                + "publishes one head crush", S2CrushTakesTheHeadOnBothSides);
        }

        // ------------------------------------------------------------------ #1414 S2 ragdoll variants

        // Sliced at 8 (not vanilla's 7), head-burst before head-gone, special ragdolls around plain.
        // Nothing resolves at 9: vanilla's no-grab-item index is never chosen (S2DeathAnimationNineUntouched).
        private static readonly string[] S2RagdollNames =
        {
            "PlayerRagdollBurnt",
            "PlayerRagdoll",
            "PlayerRagdollSpring",
            null,
            "",
            "PlayerRagdollElectrocuted",
            "PlayerRagdollHeadBurst Variant",
            "PlayerRagdollMasked",
            "PlayerRagdollSlicedInHalf Variant",
            "PlayerRagdollComedyMask",
            "PlayerRagdollHeadGone Variant"
        };

        private static void S2ResolveFindsVariantsByName()
        {
            BloodFXGibRagdollIndices indices = BloodFXGibRagdollIndices.Resolve(S2RagdollNames);
            S2AssertIndices(indices, 1, 8, 10, 6, "the shuffled list");
            Assert(indices.Missing == BloodFXGibRagdollMissing.None, $"Every variant is present but {indices.Missing} was reported missing.");

            BloodFXGibRagdollIndices none = BloodFXGibRagdollIndices.Resolve(null);
            S2AssertIndices(none, -1, -1, -1, -1, "a null list");
            Assert(none.Missing == (BloodFXGibRagdollMissing.Plain | BloodFXGibRagdollMissing.Sliced | BloodFXGibRagdollMissing.HeadGone | BloodFXGibRagdollMissing.HeadBurst),
                $"A null list reported missing {none.Missing}.");
        }

        private static void S2ResolveMissingVariantIsolated()
        {
            var names = new List<string>(S2RagdollNames);
            names.RemoveAt(names.Count - 1);
            BloodFXGibRagdollIndices indices = BloodFXGibRagdollIndices.Resolve(names);
            S2AssertIndices(indices, 1, 8, -1, 6, "the list without head-gone");
            Assert(indices.Missing == BloodFXGibRagdollMissing.HeadGone, $"Only head-gone is missing but {indices.Missing} was reported.");
        }

        private static void S2ResolveFirstDuplicateAndExactPlain()
        {
            string[] duplicates =
            {
                "PlayerRagdoll", "PlayerRagdollSlicedInHalf", "PlayerRagdoll", "PlayerRagdollSlicedInHalf Variant",
                "PlayerRagdollHeadGone", "PlayerRagdollHeadGone", "PlayerRagdollHeadBurst", "PlayerRagdollHeadBurst"
            };
            S2AssertIndices(BloodFXGibRagdollIndices.Resolve(duplicates), 0, 1, 4, 6, "duplicated names");

            string[] nearPlain = { "PlayerRagdoll ", "playerragdoll", "PlayerRagdoll(Clone)", "PlayerRagdollBurnt", "PlayerRagdoll2" };
            BloodFXGibRagdollIndices indices = BloodFXGibRagdollIndices.Resolve(nearPlain);
            Assert(indices.Plain == -1, $"Plain resolved to near-match '{(indices.Plain >= 0 ? nearPlain[indices.Plain] : "")}'.");

            string[] lowerCase = { "PlayerRagdoll", "playerragdollslicedinhalf", "playerRagdollHeadGone" };
            BloodFXGibRagdollIndices ordinal = BloodFXGibRagdollIndices.Resolve(lowerCase);
            Assert(ordinal.Sliced == -1 && ordinal.HeadGone == -1, "A prefix matched ignoring case.");
        }

        private static void S2ClassifyStripsClone()
        {
            S2AssertClassify("PlayerRagdoll(Clone)", BloodFXGibRagdollVariant.Plain);
            S2AssertClassify("PlayerRagdoll", BloodFXGibRagdollVariant.Plain);
            S2AssertClassify("PlayerRagdollHeadGone Variant(Clone)", BloodFXGibRagdollVariant.HeadGone);
            S2AssertClassify("PlayerRagdollHeadBurst(Clone)", BloodFXGibRagdollVariant.HeadBurst);
            S2AssertClassify("PlayerRagdollSlicedInHalf(Clone)(Clone)", BloodFXGibRagdollVariant.SlicedInHalf);
            S2AssertClassify("PlayerRagdollBurnt(Clone)", BloodFXGibRagdollVariant.Other);
            S2AssertClassify("playerragdoll(Clone)", BloodFXGibRagdollVariant.Other);
            S2AssertClassify("(Clone)", BloodFXGibRagdollVariant.Other);
            S2AssertClassify(null, BloodFXGibRagdollVariant.Other);
        }

        private static void S2SplitDeathAnimation()
        {
            BloodFXGibRagdollIndices indices = BloodFXGibRagdollIndices.Resolve(S2RagdollNames);
            int chosen = BloodFXGibPartialVariants.ChooseDeathAnimation(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, 7, indices, 1u);
            Assert(chosen == 8, $"Split with the sliced ragdoll at 8 chose {chosen}.");

            var noSliced = new BloodFXGibRagdollIndices(1, -1, 10, 6);
            chosen = BloodFXGibPartialVariants.ChooseDeathAnimation(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, 7, noSliced, 1u);
            Assert(chosen == 7, $"Split without a sliced ragdoll replaced the original 7 with {chosen}.");
        }

        private static void S2HeadDeathAnimation()
        {
            BloodFXGibRagdollIndices indices = BloodFXGibRagdollIndices.Resolve(S2RagdollNames);
            bool sawGone = false;
            bool sawBurst = false;
            for (uint seed = 0; seed < 200; seed++)
            {
                int chosen = BloodFXGibPartialVariants.ChooseDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, 1, indices, seed);
                Assert(chosen == 10 || chosen == 6, $"A head Partial on the plain ragdoll chose {chosen} for seed {seed}.");
                sawGone |= chosen == 10;
                sawBurst |= chosen == 6;

                int burnt = BloodFXGibPartialVariants.ChooseDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, 0, indices, seed);
                Assert(burnt == 0, $"A head Partial replaced the burnt ragdoll with {burnt} for seed {seed}.");
            }

            Assert(sawGone && sawBurst, $"Over 200 seeds the head pick never reached head-gone={sawGone} / head-burst={sawBurst}.");

            var burstOnly = new BloodFXGibRagdollIndices(1, 9, -1, 6);
            var noHead = new BloodFXGibRagdollIndices(1, 9, -1, -1);
            var noPlain = new BloodFXGibRagdollIndices(-1, 9, 10, 6);
            for (uint seed = 0; seed < 50; seed++)
            {
                S2AssertDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, 1, burstOnly, seed, 6, "only head-burst resolved");
                S2AssertDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, 1, noHead, seed, 1, "no head variant resolved");
                S2AssertDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, -1, noPlain, seed, -1, "a no-body death with plain unresolved");
                S2AssertDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, 1, indices, seed, 1, "an arm Partial");
                S2AssertDeathAnimation(BloodFXGibKind.Tear, BloodFXGibPartialLimb.Head, 1, indices, seed, 1, "a Tear");
                S2AssertDeathAnimation(BloodFXGibKind.Full, BloodFXGibPartialLimb.None, 1, indices, seed, 1, "a Full gib");
            }
        }

        // Vanilla spawns no grab item for deathAnimation 9 (PlayerControllerB.cs:6903) and parents
        // that ragdoll to mapPropsContainer (:6999): a body swapped to or from 9 could not be carried.
        private static void S2DeathAnimationNineUntouched()
        {
            var slicedAtNine = new BloodFXGibRagdollIndices(1, 9, 10, 6);
            S2AssertDeathAnimation(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, 7, slicedAtNine, 1u, 7, "Split with the sliced ragdoll at 9");

            var sliced = new BloodFXGibRagdollIndices(1, 4, 10, 6);
            S2AssertDeathAnimation(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, 9, sliced, 1u, 9, "Split from deathAnimation 9");

            var plainAtNine = new BloodFXGibRagdollIndices(9, 4, 10, 6);
            var headGoneAtNine = new BloodFXGibRagdollIndices(1, 4, 9, 6);
            var headBurstAtNine = new BloodFXGibRagdollIndices(1, 4, -1, 9);
            bool keptPlain = false;
            bool sawBurst = false;
            for (uint seed = 0; seed < 200; seed++)
            {
                S2AssertDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, 9, plainAtNine, seed, 9, "a head Partial from a plain ragdoll at 9");
                S2AssertDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, 1, headBurstAtNine, seed, 1, "a head Partial with only head-burst, at 9");

                int chosen = BloodFXGibPartialVariants.ChooseDeathAnimation(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, 1, headGoneAtNine, seed);
                Assert(chosen == 1 || chosen == 6, $"A head Partial with head-gone at 9 chose {chosen} for seed {seed}.");
                keptPlain |= chosen == 1;
                sawBurst |= chosen == 6;
            }

            Assert(keptPlain && sawBurst,
                $"Over 200 seeds with head-gone at 9 the pick never kept plain={keptPlain} / reached head-burst={sawBurst}.");
        }

        private static void S2CrushDeathAnimation()
        {
            BloodFXGibRagdollIndices indices = BloodFXGibRagdollIndices.Resolve(S2RagdollNames);
            foreach (int original in new[] { 1, 6, 8, 0, 5 })
            {
                bool swapped = BloodFXGibPartialVariants.TryCrushDeathAnimation(original, indices, out int chosen);
                Assert(swapped && chosen == 10, $"A crush from deathAnimation {original} gave {swapped}/{chosen}, expected the head-gone index 10.");
            }

            bool nine = BloodFXGibPartialVariants.TryCrushDeathAnimation(9, indices, out int keptNine);
            Assert(!nine && keptNine == 9, $"A crush from deathAnimation 9 gave {nine}/{keptNine}, expected false and 9.");

            var noHeadGone = new BloodFXGibRagdollIndices(1, 8, -1, 6);
            bool unresolved = BloodFXGibPartialVariants.TryCrushDeathAnimation(1, noHeadGone, out int kept);
            Assert(!unresolved && kept == 1, $"A crush with head-gone unresolved gave {unresolved}/{kept}, expected false and 1.");

            var headGoneAtNine = new BloodFXGibRagdollIndices(1, 8, 9, 6);
            bool toNine = BloodFXGibPartialVariants.TryCrushDeathAnimation(1, headGoneAtNine, out int keptOne);
            Assert(!toNine && keptOne == 1, $"A crush with head-gone at 9 gave {toNine}/{keptOne}, expected false and 1.");
        }

        private static void S2AssertIndices(in BloodFXGibRagdollIndices indices, int plain, int sliced, int headGone, int headBurst, string what)
        {
            Assert(indices.Plain == plain && indices.Sliced == sliced && indices.HeadGone == headGone && indices.HeadBurst == headBurst,
                $"{what} resolved plain={indices.Plain} sliced={indices.Sliced} headGone={indices.HeadGone} headBurst={indices.HeadBurst}, "
                + $"expected {plain}/{sliced}/{headGone}/{headBurst}.");
        }

        private static void S2AssertClassify(string name, BloodFXGibRagdollVariant expected)
        {
            BloodFXGibRagdollVariant actual = BloodFXGibPartialVariants.Classify(name);
            Assert(actual == expected, $"'{name ?? "null"}' classified as {actual}, expected {expected}.");
        }

        private static void S2AssertDeathAnimation(
            BloodFXGibKind kind, BloodFXGibPartialLimb limb, int original, in BloodFXGibRagdollIndices indices, uint seed, int expected, string what)
        {
            int chosen = BloodFXGibPartialVariants.ChooseDeathAnimation(kind, limb, original, indices, seed);
            Assert(chosen == expected, $"{what} chose {chosen} from {original} for seed {seed}, expected {expected}.");
        }

        // ------------------------------------------------------------------ #1414 S2 tear chain

        private const int S2ArmLeftUpper = 7;
        private const int S2ArmLeftLower = 8;
        private const int S2HandLeft = 9;
        private const int S2ThighLeft = 13;

        // Shaped like the vanilla ragdoll: arms hang under spine.003, legs under the pelvis bone
        // ("spine"), which carries bodyParts[5], the universal pin limb.
        private static List<BloodFXGibRigBone> S2VanillaRig(int pelvisPart = 5, int armUpperPart = 2, int armLowerPart = 3, string armRightName = "arm.R_upper")
        {
            return new List<BloodFXGibRigBone>
            {
                new BloodFXGibRigBone("metarig", -1, -1),            // 0
                new BloodFXGibRigBone("spine", 0, pelvisPart),       // 1 pelvis
                new BloodFXGibRigBone("spine.001", 1, 6),            // 2
                new BloodFXGibRigBone("spine.002", 2, -1),           // 3
                new BloodFXGibRigBone("spine.003", 3, 7),            // 4
                new BloodFXGibRigBone("spine.004", 4, 0),            // 5 head
                new BloodFXGibRigBone("arm.L_upper.001", 0, -1),     // 6 decoy name, not under spine.003
                new BloodFXGibRigBone("arm.L_upper", 4, armUpperPart), // 7
                new BloodFXGibRigBone("arm.L_lower", 7, armLowerPart), // 8
                new BloodFXGibRigBone("hand.L", 8, -1),              // 9
                new BloodFXGibRigBone(armRightName, 4, 4),           // 10
                new BloodFXGibRigBone("arm.R_lower", 10, 8),         // 11
                new BloodFXGibRigBone("hand.R", 11, -1),             // 12
                new BloodFXGibRigBone("thigh.L", 1, 9),              // 13
                new BloodFXGibRigBone("shin.L", 13, 10),             // 14
                new BloodFXGibRigBone("foot.L", 14, -1),             // 15
                new BloodFXGibRigBone("thigh.R", 1, 11),             // 16
                new BloodFXGibRigBone("shin.R", 16, 12),             // 17
                new BloodFXGibRigBone("foot.R", 17, -1)              // 18
            };
        }

        private static void S2PlanTearLimbSubtrees()
        {
            List<BloodFXGibRigBone> rig = S2VanillaRig();
            var bones = new List<int> { 99, 98 };
            var parts = new List<int> { 5 };

            BloodFXGibTearPlanResult result = BloodFXGibPartialRig.PlanTear(
                rig, BloodFXGibPartialLimb.ArmLeft, 5, -1, bones, parts, out int anchor, out int velocityPart);
            Assert(result == BloodFXGibTearPlanResult.Planned, $"The left arm gave {result}.");
            Assert(anchor == S2ArmLeftUpper, $"The left arm anchored on bone {anchor}, expected arm.L_upper ({S2ArmLeftUpper}).");
            AssertSequence(bones, new[] { S2ArmLeftUpper, S2ArmLeftLower, S2HandLeft }, "The left arm chain is not exactly the arm subtree.");
            AssertSequence(parts, new[] { 2, 3 }, "The left arm chain body parts are wrong.");
            Assert(!parts.Contains(5), "The left arm chain holds bodyParts[5].");
            Assert(velocityPart == 2, $"The left arm inherits body part {velocityPart}, expected arm.L_upper's 2.");

            // The legs hang under the pin bone itself: their chain must stop at the thigh.
            result = BloodFXGibPartialRig.PlanTear(rig, BloodFXGibPartialLimb.LegLeft, 5, -1, bones, parts, out anchor, out velocityPart);
            Assert(result == BloodFXGibTearPlanResult.Planned && anchor == S2ThighLeft, $"The left leg gave {result} at bone {anchor}.");
            AssertSequence(bones, new[] { 13, 14, 15 }, "The left leg chain is not exactly the leg subtree.");
            AssertSequence(parts, new[] { 9, 10 }, "The left leg chain body parts are wrong.");

            result = BloodFXGibPartialRig.PlanTear(rig, BloodFXGibPartialLimb.Head, 5, -1, bones, parts, out anchor, out velocityPart);
            Assert(result == BloodFXGibTearPlanResult.Planned && anchor == 5 && velocityPart == 0, $"The head gave {result} at bone {anchor}, part {velocityPart}.");
            AssertSequence(bones, new[] { 5 }, "The head chain is not exactly spine.004.");
        }

        private static void S2PlanTearVelocityFallback()
        {
            List<BloodFXGibRigBone> rig = S2VanillaRig(armUpperPart: -1);
            var bones = new List<int>();
            var parts = new List<int>();
            BloodFXGibTearPlanResult result = BloodFXGibPartialRig.PlanTear(
                rig, BloodFXGibPartialLimb.ArmLeft, 5, -1, bones, parts, out int anchor, out int velocityPart);
            Assert(result == BloodFXGibTearPlanResult.Planned && anchor == S2ArmLeftUpper, $"The left arm gave {result} at bone {anchor}.");
            Assert(velocityPart == 3, $"With no body part on arm.L_upper the arm inherits {velocityPart}, expected arm.L_lower's 3.");

            List<BloodFXGibRigBone> bare = S2VanillaRig(armUpperPart: -1, armLowerPart: -1);
            result = BloodFXGibPartialRig.PlanTear(bare, BloodFXGibPartialLimb.ArmLeft, 5, -1, bones, parts, out anchor, out velocityPart);
            Assert(result == BloodFXGibTearPlanResult.Planned && velocityPart == -1 && parts.Count == 0,
                $"An arm with no body part gave {result}, velocity part {velocityPart}, {parts.Count} parts.");
        }

        private static void S2PlanTearRefusals()
        {
            var bones = new List<int> { 1 };
            var parts = new List<int> { 1 };

            List<BloodFXGibRigBone> noRightArm = S2VanillaRig(armRightName: "upperarm.R");
            S2AssertTearRefused(noRightArm, BloodFXGibPartialLimb.ArmRight, 5, -1, BloodFXGibTearPlanResult.NoBone, bones, parts, "a rig without arm.R_upper");
            S2AssertTearRefused(S2VanillaRig(), BloodFXGibPartialLimb.ArmLeft | BloodFXGibPartialLimb.ArmRight, 5, -1,
                BloodFXGibTearPlanResult.NoBone, bones, parts, "two limbs at once");
            S2AssertTearRefused(S2VanillaRig(), BloodFXGibPartialLimb.None, 5, -1, BloodFXGibTearPlanResult.NoBone, bones, parts, "no limb");

            // bodyParts[5] on the forearm (a modded ragdoll ordering): the arm holds the pin.
            List<BloodFXGibRigBone> pinInArm = S2VanillaRig(pelvisPart: 13, armLowerPart: 5);
            S2AssertTearRefused(pinInArm, BloodFXGibPartialLimb.ArmLeft, 5, -1, BloodFXGibTearPlanResult.ChainHoldsPin, bones, parts, "bodyParts[5] inside the arm");

            // A grab or a spike holding the forearm.
            S2AssertTearRefused(S2VanillaRig(), BloodFXGibPartialLimb.ArmLeft, 5, 3, BloodFXGibTearPlanResult.ChainHoldsPin, bones, parts, "the attached limb inside the arm");

            BloodFXGibTearPlanResult other = BloodFXGibPartialRig.PlanTear(
                S2VanillaRig(), BloodFXGibPartialLimb.ArmLeft, 5, 9, bones, parts, out _, out _);
            Assert(other == BloodFXGibTearPlanResult.Planned, $"An attached thigh refused the left arm: {other}.");
        }

        private static void S2AssertTearRefused(
            List<BloodFXGibRigBone> rig, BloodFXGibPartialLimb limb, int pin, int attached, BloodFXGibTearPlanResult expected,
            List<int> bones, List<int> parts, string what)
        {
            bones.Add(42);
            parts.Add(42);
            BloodFXGibTearPlanResult result = BloodFXGibPartialRig.PlanTear(rig, limb, pin, attached, bones, parts, out int anchor, out int velocityPart);
            Assert(result == expected, $"{what} gave {result}, expected {expected}.");
            Assert(bones.Count == 0 && parts.Count == 0, $"{what} left {bones.Count} bones and {parts.Count} parts in the chain.");
            Assert(anchor == -1 && velocityPart == -1, $"{what} reported anchor {anchor}, velocity part {velocityPart}.");
        }

        // ------------------------------------------------------------------ #1414 S2 GibPartial.v1

        private static BloodFXGibPartialMessage S2Message(
            BloodFXGibKind kind, BloodFXGibPartialLimb limbs, uint deathId = 7u, int slot = 3, bool replay = false, uint seed = 0xDEADBEEFu)
        {
            return new BloodFXGibPartialMessage(deathId, slot, kind, limbs, replay, seed, new BloodFXGibVec3(1.5f, -2f, 3.25f), 4, 60f);
        }

        private static byte[] S2Encode(in BloodFXGibPartialMessage message)
        {
            var writer = new BloodFXWireWriter(64);
            message.Write(writer);
            Assert(!writer.Overflowed, "A GibPartial message overflowed 64 bytes.");
            var bytes = new byte[writer.Length];
            Array.Copy(writer.Buffer, bytes, writer.Length);
            return bytes;
        }

        private static bool S2Decode(byte[] bytes, int length, out BloodFXGibPartialMessage message)
        {
            message = default;
            if (!BloodFXWireReader.TryOpen(bytes, length, 64, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXGibPartialMessage.TryRead(ref reader, out message);
        }

        // A live head crush: a Partial of the head alone with the crush flag.
        private static BloodFXGibPartialMessage S2Crush(uint deathId = 7u, int slot = 3)
        {
            return new BloodFXGibPartialMessage(
                deathId, slot, BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, false, 0xDEADBEEFu, new BloodFXGibVec3(1.5f, -2f, 3.25f), 4, 60f, crush: true);
        }

        private static byte[] S2EncodeV2(in BloodFXGibPartialMessage message)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibPartialV2.MaxPayloadBytes);
            message.WriteV2(writer);
            Assert(!writer.Overflowed, "A GibPartial.v2 message overflowed its wire kind.");
            var bytes = new byte[writer.Length];
            Array.Copy(writer.Buffer, bytes, writer.Length);
            return bytes;
        }

        private static bool S2DecodeV2(byte[] bytes, int length, out BloodFXGibPartialMessage message)
        {
            message = default;
            if (!BloodFXWireReader.TryOpen(bytes, length, 64, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXGibPartialMessage.TryReadV2(ref reader, out message);
        }

        private static byte[] S2Patched(byte[] bytes, int offset, byte value)
        {
            var copy = (byte[])bytes.Clone();
            copy[offset] = value;
            return copy;
        }

        private static void S2MessageRoundTrip()
        {
            BloodFXGibPartialMessage[] messages =
            {
                S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.LegRight, deathId: uint.MaxValue, slot: ushort.MaxValue),
                S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, slot: 0),
                S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.ArmLeft | BloodFXGibPartialLimb.Head, replay: true),
                S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head).WithReplay()
            };

            for (int i = 0; i < messages.Length; i++)
            {
                BloodFXGibPartialMessage sent = messages[i];
                byte[] bytes = S2Encode(sent);
                Assert(bytes.Length == BloodFXGibPartialMessage.PayloadBytes, $"Message {i} wrote {bytes.Length} bytes, expected {BloodFXGibPartialMessage.PayloadBytes}.");
                Assert(S2Decode(bytes, bytes.Length, out BloodFXGibPartialMessage got), $"Message {i} did not decode.");
                Assert(got.DeathId == sent.DeathId && got.Slot == sent.Slot && got.Kind == sent.Kind && got.Limbs == sent.Limbs
                       && got.Replay == sent.Replay && got.Seed == sent.Seed && got.SuitId == sent.SuitId
                       && got.LifetimeSeconds == sent.LifetimeSeconds,
                    $"Message {i} came back as death {got.DeathId} slot {got.Slot} {got.Kind} {got.Limbs} replay={got.Replay} seed {got.Seed}.");
                AssertClose(got.Velocity, sent.Velocity, $"Message {i} velocity changed.");
            }

            Assert(!messages[0].Replay && messages[3].Replay && messages[3].Limbs == BloodFXGibPartialLimb.Head,
                "WithReplay did not mark only the replay or lost the limbs.");

            byte[] zeroLifetime = S2Encode(new BloodFXGibPartialMessage(
                1u, 0, BloodFXGibKind.Split, BloodFXGibPartialLimb.None, false, 0u, default, 0, 0f));
            Assert(S2Decode(zeroLifetime, zeroLifetime.Length, out _), "A lifetime of exactly 0 was refused.");
        }

        private static void S2MessageRefusals()
        {
            byte[] good = S2Encode(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft));
            Assert(S2Decode(good, good.Length, out _), "The baseline message did not decode.");

            Assert(!S2Decode(good, good.Length - 1, out _), "A truncated message decoded.");
            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!S2Decode(trailing, trailing.Length, out _), "A message with a trailing byte decoded.");

            S2AssertPatchRefused(good, b => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(1), 0u), "deathId 0");
            S2AssertPatchRefused(good, b => b[0] = 2, "schema 2");

            // Kind byte 7, limbs byte 8, flags byte 9.
            S2AssertPatchRefused(good, b => b[7] = (byte)BloodFXGibKind.None, "kind None");
            S2AssertPatchRefused(good, b => b[7] = (byte)BloodFXGibKind.Full, "kind Full");
            S2AssertPatchRefused(good, b => b[7] = (byte)BloodFXGibKind.Spill, "kind Spill");
            S2AssertPatchRefused(good, b => b[7] = 6, "an undefined kind");
            S2AssertPatchRefused(good, b => b[8] = 0x22, "a limb bit past 0x1F");
            S2AssertPatchRefused(good, b => b[8] = 0, "Partial with no limb");
            S2AssertPatchRefused(good, b => b[8] = 0x03, "Partial with two limbs");
            S2AssertPatchRefused(good, b => { b[7] = (byte)BloodFXGibKind.Tear; b[8] = 0; }, "Tear with no limb");
            S2AssertPatchRefused(good, b => { b[7] = (byte)BloodFXGibKind.Tear; b[8] = 0x0B; }, "Tear with three limbs");
            S2AssertPatchRefused(good, b => b[7] = (byte)BloodFXGibKind.Split, "Split with a limb");
            S2AssertPatchRefused(good, b => b[9] = 0x02, "an unknown flag bit");
            S2AssertPatchRefused(good, b => b[9] = 0x81, "Replay with an unknown flag bit");

            // Velocity at 14..25, lifetime at 30..33.
            S2AssertPatchRefused(good, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(18), float.NaN), "a NaN velocity");
            S2AssertPatchRefused(good, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(22), float.PositiveInfinity), "an infinite velocity");
            S2AssertPatchRefused(good, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(30), float.NaN), "a NaN lifetime");
            S2AssertPatchRefused(good, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(30), float.PositiveInfinity), "an infinite lifetime");
            S2AssertPatchRefused(good, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(30), -0.5f), "a negative lifetime");

            // The same bytes are accepted once each patch is a legal shape, so the refusals above are the field's own.
            S2AssertPatchAccepted(good, b => { b[7] = (byte)BloodFXGibKind.Tear; b[8] = 0x0A; }, "Tear with two limbs");
            S2AssertPatchAccepted(good, b => { b[7] = (byte)BloodFXGibKind.Split; b[8] = 0; }, "Split with no limb");
            S2AssertPatchAccepted(good, b => b[9] = BloodFXGibPartialMessage.ReplayFlag, "the Replay flag");
        }

        private static void S2AssertPatchRefused(byte[] good, Action<byte[]> patch, string what)
        {
            byte[] bytes = (byte[])good.Clone();
            patch(bytes);
            Assert(!S2Decode(bytes, bytes.Length, out _), $"A message with {what} decoded.");
        }

        private static void S2AssertPatchAccepted(byte[] good, Action<byte[]> patch, string what)
        {
            byte[] bytes = (byte[])good.Clone();
            patch(bytes);
            Assert(S2Decode(bytes, bytes.Length, out _), $"A message with {what} was refused.");
        }

        // ------------------------------------------------------------------ #1414 S2 join records and queue

        private static void S2RecordsJoinFilter()
        {
            var records = new BloodFXGibPartialRecords();
            records.Put(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 1u, slot: 0));
            records.Put(S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, deathId: 2u, slot: 1));
            records.Put(S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.ArmRight | BloodFXGibPartialLimb.LegLeft, deathId: 3u, slot: 2));
            records.Put(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, deathId: 4u, slot: 0));
            Assert(records.Count == 3, $"Four deaths on three slots left {records.Count} records.");
            Assert(records.TryGet(0, out BloodFXGibPartialMessage slot0) && slot0.DeathId == 4u && slot0.Limbs == BloodFXGibPartialLimb.Head,
                $"Slot 0 kept death {slot0.DeathId}, not the newest 4.");

            var into = new List<BloodFXGibPartialMessage>();
            records.CollectForJoin((byte)(BloodFXGibKinds.Bit(BloodFXGibKind.Partial) | BloodFXGibKinds.Bit(BloodFXGibKind.Tear)), into);
            Assert(into.Count == 2, $"A Partial+Tear joiner got {into.Count} records, expected 2.");
            for (int i = 0; i < into.Count; i++)
            {
                Assert(into[i].Replay, $"Join record {i} (death {into[i].DeathId}) is not marked Replay.");
                Assert(into[i].Kind != BloodFXGibKind.Split, "A joiner that never announced Split got a Split record.");
            }

            into.Clear();
            records.CollectForJoin((byte)(BloodFXGibKinds.Bit(BloodFXGibKind.Full) | BloodFXGibKinds.Bit(BloodFXGibKind.Split)), into);
            Assert(into.Count == 1 && into[0].DeathId == 2u && into[0].Replay, $"A Full+Split joiner got {into.Count} records.");

            into.Clear();
            records.CollectForJoin(BloodFXGibKinds.Bit(BloodFXGibKind.Full), into);
            Assert(into.Count == 0, $"A Full-only joiner got {into.Count} Partial records.");

            Assert(records.TryGet(2, out BloodFXGibPartialMessage stored) && !stored.Replay, "Collecting for a join marked the stored record Replay.");

            Assert(records.RemoveSlot(1) && !records.RemoveSlot(1) && records.Count == 2, "Removing slot 1 twice did not drop exactly one record.");
            records.Clear();
            Assert(records.Count == 0, "Clear left records.");
        }

        private static void S2RecordsShrink()
        {
            var records = new BloodFXGibPartialRecords();
            records.Put(S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.ArmRight | BloodFXGibPartialLimb.LegLeft, deathId: 3u, slot: 2));

            Assert(!records.ShrinkLimbs(2, 99u, BloodFXGibPartialLimb.ArmRight), "Shrinking another death's record changed it.");
            Assert(!records.ShrinkLimbs(5, 3u, BloodFXGibPartialLimb.ArmRight), "Shrinking an empty slot reported a change.");
            Assert(records.TryGet(2, out BloodFXGibPartialMessage record) && record.Limbs == (BloodFXGibPartialLimb.ArmRight | BloodFXGibPartialLimb.LegLeft),
                "A refused shrink changed the record.");

            Assert(records.ShrinkLimbs(2, 3u, BloodFXGibPartialLimb.ArmRight), "Shrinking to the torn arm reported no change.");
            Assert(records.TryGet(2, out record) && record.Limbs == BloodFXGibPartialLimb.ArmRight && record.DeathId == 3u,
                $"The shrunk record holds {record.Limbs}, expected ArmRight.");
            Assert(!records.ShrinkLimbs(2, 3u, BloodFXGibPartialLimb.ArmRight | BloodFXGibPartialLimb.Head), "Shrinking to a superset reported a change.");

            Assert(records.ShrinkLimbs(2, 3u, BloodFXGibPartialLimb.None) && records.Count == 0, "A record shrunk to no limb was kept.");
        }

        private static void S2QueueWaitsAndExpires()
        {
            var queue = new BloodFXGibPartialQueue();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            bool bodyUp = false;
            Func<int, bool> body = slot => bodyUp && slot == 3;

            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 7u, slot: 3), 0.0), "The first message was refused.");
            Assert(!queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 7u, slot: 3, replay: true), 0.1),
                "The same death was queued twice.");

            queue.Drain(5.0, body, ready, expired);
            Assert(ready.Count == 0 && expired.Count == 0 && queue.Count == 1, "A message left the queue before its body was ready.");

            bodyUp = true;
            queue.Drain(6.0, body, ready, expired);
            Assert(ready.Count == 1 && ready[0].DeathId == 7u && expired.Count == 0 && queue.Count == 0, "A ready body did not take its message.");
            Assert(!queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 7u, slot: 3), 6.5),
                "An applied death was queued again.");

            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, deathId: 8u, slot: 4), 10.0), "A second death was refused.");
            queue.Drain(19.999, body, ready, expired);
            Assert(ready.Count == 0 && expired.Count == 0 && queue.Count == 1, "A message gave up before 10 s.");
            queue.Drain(20.0, body, ready, expired);
            Assert(expired.Count == 1 && expired[0].Message.DeathId == 8u && ready.Count == 0 && queue.Count == 0, "A message still waited after 10 s.");
            Assert(!queue.Enqueue(S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, deathId: 8u, slot: 4), 20.1),
                "A given-up death was queued again.");

            queue.Clear();
            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 7u, slot: 3), 30.0),
                "After a session reset a new host's death 7 was refused.");
        }

        private static void S2QueueNewerDeathReplaces()
        {
            var queue = new BloodFXGibPartialQueue();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            bool bodyUp = false;
            Func<int, bool> body = slot => bodyUp;

            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 5u, slot: 2), 0.0), "Death 5 was refused.");
            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.LegLeft, deathId: 9u, slot: 2), 1.0), "The newer death 9 was refused.");
            Assert(queue.Count == 1, $"One slot holds {queue.Count} pending messages.");
            Assert(!queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, deathId: 6u, slot: 2), 2.0),
                "An older death replaced the newer pending one.");

            queue.Drain(10.5, body, ready, expired);
            Assert(expired.Count == 0 && queue.Count == 1, "The replacing death kept the replaced one's wait and gave up early.");

            bodyUp = true;
            queue.Drain(10.6, body, ready, expired);
            Assert(ready.Count == 1 && ready[0].DeathId == 9u && ready[0].Limbs == BloodFXGibPartialLimb.LegLeft,
                $"The slot applied death {(ready.Count > 0 ? ready[0].DeathId : 0u)}, expected 9.");
        }

        // A dog timeline that takes a live Tear plan tears the limbs itself, outside the queue. A
        // Replay of that death (ClientReady again inside the tear window) must not hide them at once.
        private static void S2QueueRefusesHandledTear()
        {
            var queue = new BloodFXGibPartialQueue();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            Func<int, bool> body = slot => true;

            queue.MarkHandled(7u);
            Assert(!queue.Enqueue(S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.ArmLeft | BloodFXGibPartialLimb.Head, deathId: 7u, slot: 3, replay: true), 0.5),
                "A Replay of a death the dog timeline took was queued.");
            Assert(queue.Count == 0, $"The queue holds {queue.Count} message(s) after the handled death's Replay.");
            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.ArmLeft, deathId: 8u, slot: 4, replay: true), 0.6),
                "Another death's Replay was refused once death 7 was handled.");

            // A Replay already waiting for its body leaves when the death's live plan is timed.
            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.LegRight, deathId: 9u, slot: 2, replay: true), 0.7),
                "Death 9's Replay was refused.");
            queue.MarkHandled(9u);
            queue.Drain(1.0, body, ready, expired);
            Assert(ready.Count == 1 && ready[0].DeathId == 8u && expired.Count == 0 && queue.Count == 0,
                $"The drain handed out {ready.Count} ready / {expired.Count} expired, {queue.Count} left; expected death 8 alone.");
        }

        private static void S2QueueKeepsReplayOfEarlierDeath()
        {
            var queue = new BloodFXGibPartialQueue();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            bool bodyUp = false;
            Func<int, bool> body = slot => bodyUp;

            queue.NoteDeath(2);
            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 5u, slot: 2, replay: true), 0.0),
                "Setup: the replay was refused.");
            queue.NoteDeath(2);
            int dropped = queue.Drain(1.0, body, ready, expired);
            Assert(dropped == 0 && ready.Count == 0 && expired.Count == 0 && queue.Count == 1, $"A replay left the queue once its slot died again ({dropped} dropped).");

            bodyUp = true;
            dropped = queue.Drain(2.0, body, ready, expired);
            Assert(dropped == 0 && ready.Count == 1 && ready[0].Replay && ready[0].DeathId == 5u, "The waiting replay was not handed out once its body was ready.");
        }

        // A revive and a new death of the slot between two ticks: the slot reads dead with a ready
        // body again, so only the death count tells death 1's message from death 2's.
        private static void S2QueueDropsEarlierDeathLive()
        {
            BloodFXGibPartialMessage[] lives =
            {
                S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 5u, slot: 2),
                S2Crush(5u, slot: 2),
                S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, deathId: 5u, slot: 2),
                S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.LegRight, deathId: 5u, slot: 2),
            };

            foreach (BloodFXGibPartialMessage old in lives)
            {
                string what = old.Crush ? "head crush" : old.Kind.ToString();
                var queue = new BloodFXGibPartialQueue();
                var ready = new List<BloodFXGibPartialMessage>();
                var expired = new List<BloodFXGibPartialPending>();
                bool bodyUp = false;
                Func<int, bool> body = slot => bodyUp && slot == 2;

                queue.NoteDeath(2);
                queue.NoteDeath(4);
                BloodFXGibPartialMessage split = S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, deathId: 4u, slot: 2, replay: true);
                Assert(queue.Enqueue(old, 0.0) && queue.Enqueue(split, 0.0)
                    && queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmRight, deathId: 6u, slot: 4), 0.0) && queue.Count == 3,
                    $"Setup: death 1's {what}, the Split replay beside it or slot 4's message was refused.");
                Assert(queue.Drain(0.5, body, ready, expired) == 0 && queue.Count == 3,
                    $"Death 1's {what} left the queue before its slot died again.");

                queue.NoteDeath(2);
                bodyUp = true;
                int dropped = queue.Drain(1.0, body, ready, expired);
                Assert(dropped == 1 && expired.Count == 0 && queue.Count == 1,
                    $"Death 1's {what} once its slot died again: {dropped} dropped, {expired.Count} expired, {queue.Count} left; expected one dropped and slot 4's waiting.");
                Assert(ready.Count == 1 && ready[0].DeathId == 4u && ready[0].Replay,
                    $"The drain handed out {ready.Count} message(s); expected the Split replay alone, not death 1's {what} on death 2's corpse.");
                Assert(!queue.Enqueue(old, 1.1) && !queue.Enqueue(old.WithReplay(), 1.1), $"Death 1's dropped {what} was queued again live or as a replay.");

                Assert(queue.Enqueue(S2Crush(9u, slot: 2), 1.2), $"Death 2's own message was refused after death 1's {what}.");
                dropped = queue.Drain(1.3, body, ready, expired);
                Assert(dropped == 0 && ready.Count == 1 && ready[0].DeathId == 9u && queue.Count == 1,
                    $"Death 2's own message: {dropped} dropped, {ready.Count} ready, {queue.Count} left; expected it handed out and slot 4's waiting.");
            }
        }

        private static void S2QueueLivePendingIsCurrentDeath()
        {
            var queue = new BloodFXGibPartialQueue();
            queue.NoteDeath(2);
            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 5u, slot: 2), 0.0), "Setup: death 1's message was refused.");
            Assert(queue.HasLivePending(2) && !queue.HasLivePending(3), "HasLivePending missed the current death's message, or counted another slot's.");

            queue.NoteDeath(2);
            Assert(!queue.HasLivePending(2), "An earlier death's message still waiting counted as the slot's current death's.");
            Assert(queue.Enqueue(S2Crush(9u, slot: 2), 0.1) && queue.HasLivePending(2), "The current death's message did not count once queued.");
        }

        // ------------------------------------------------------------------ #1414 S2 dog tears

        private static void S2DogPlanInvariants()
        {
            bool sawOne = false;
            bool sawTwo = false;
            bool sawHeadSecond = false;
            BloodFXGibPartialLimb firsts = BloodFXGibPartialLimb.None;
            for (uint seed = 0; seed < 10000; seed++)
            {
                BloodFXGibDogTearPlan plan = BloodFXGibPartialPlan.DogTears(seed);
                Assert(plan.Count == 1 || plan.Count == 2, $"Seed {seed} planned {plan.Count} tears.");
                Assert(plan.Limb(0) != BloodFXGibPartialLimb.Head, $"Seed {seed} tears the head first.");
                firsts |= plan.Limb(0);

                BloodFXGibPartialLimb union = BloodFXGibPartialLimb.None;
                for (int i = 0; i < plan.Count; i++)
                {
                    BloodFXGibPartialLimb limb = plan.Limb(i);
                    int ms = plan.OffsetMilliseconds(i);
                    Assert(BloodFXGibPartialLimbs.IsSingle(limb), $"Seed {seed} tear {i} is {limb}, not one limb.");
                    Assert((union & limb) == 0, $"Seed {seed} tears {limb} twice.");
                    Assert(ms >= 250 && ms <= 1850, $"Seed {seed} tear {i} at {ms} ms is outside [250, 1850].");
                    Assert(Math.Abs(plan.Offset(i) - ms / 1000f) < 1e-6f, $"Seed {seed} tear {i} seconds disagree with its ms.");
                    if (i > 0)
                        Assert(ms - plan.OffsetMilliseconds(i - 1) >= 300, $"Seed {seed} tears {ms - plan.OffsetMilliseconds(i - 1)} ms apart.");
                    union |= limb;
                }

                Assert(plan.Mask == union && BloodFXGibPartialLimbs.Count(plan.Mask) == plan.Count, $"Seed {seed} mask {plan.Mask} disagrees with its tears.");
                sawOne |= plan.Count == 1;
                sawTwo |= plan.Count == 2;
                sawHeadSecond |= plan.Count == 2 && plan.Limb(1) == BloodFXGibPartialLimb.Head;
            }

            Assert(sawOne && sawTwo, $"Over 10000 seeds one tear={sawOne}, two tears={sawTwo}.");
            Assert(firsts == (BloodFXGibPartialLimb.ArmLeft | BloodFXGibPartialLimb.ArmRight | BloodFXGibPartialLimb.LegLeft | BloodFXGibPartialLimb.LegRight),
                $"Over 10000 seeds the first tear only reached {firsts}.");
            Assert(sawHeadSecond, "Over 10000 seeds the head was never the second tear.");
        }

        private static void S2DogTearsFireInWindow()
        {
            const int pinFrame = 30;
            for (uint seed = 0; seed < 2000; seed++)
            {
                BloodFXGibDogTearPlan plan = BloodFXGibPartialPlan.DogTears(seed);
                var timeline = new BloodFXGibPartialDogTimeline();
                var fired = new List<BloodFXGibDogTearEvent>();
                double pin = S2Time(pinFrame);
                Assert(timeline.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: seed), 0.0) == BloodFXGibDogPlanAdmission.Timed,
                    $"Seed {seed}: an early plan was not timed.");

                for (int frame = 1; frame <= 600; frame++)
                {
                    double now = S2Time(frame);
                    if (frame == pinFrame)
                        timeline.OnPinned(now);

                    int before = fired.Count;
                    timeline.Tick(now, frame >= pinFrame && frame < pinFrame + 301, fired);
                    for (int i = before; i < fired.Count; i++)
                    {
                        BloodFXGibDogTearEvent tear = fired[i];
                        double due = pin + plan.OffsetMilliseconds(i) / 1000.0;
                        Assert(!tear.Silent && tear.Limb == plan.Limb(i), $"Seed {seed}: tear {i} fired {tear.Limb} silent={tear.Silent}.");
                        Assert(now >= pin && now <= pin + 2.0, $"Seed {seed}: tear {i} fired at {now - pin:F3} s after the pin.");
                        Assert(now >= due && now < due + S2Frame + 1e-9, $"Seed {seed}: tear {i} due {due - pin:F3} s fired at {now - pin:F3} s.");
                    }
                }

                Assert(fired.Count == plan.Count && timeline.TornMask == plan.Mask && timeline.CancelledMask == BloodFXGibPartialLimb.None,
                    $"Seed {seed}: {fired.Count} of {plan.Count} tears fired, torn {timeline.TornMask}, cancelled {timeline.CancelledMask}.");
                Assert(timeline.IsFinished, $"Seed {seed}: the timeline never finished.");
            }
        }

        private static void S2DogInterruptCancels()
        {
            uint seed = S2DogSeed(p => p.Count == 2);
            BloodFXGibDogTearPlan plan = BloodFXGibPartialPlan.DogTears(seed);
            var timeline = new BloodFXGibPartialDogTimeline();
            var fired = new List<BloodFXGibDogTearEvent>();
            timeline.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: seed), 0.0);
            timeline.OnPinned(0.0);

            int frame = 1;
            for (; fired.Count == 0 && frame < 600; frame++)
                timeline.Tick(S2Time(frame), true, fired);
            Assert(fired.Count == 1 && fired[0].Limb == plan.Limb(0), "The first tear never fired.");

            timeline.Interrupt();
            for (; frame < 600; frame++)
                timeline.Tick(S2Time(frame), true, fired);
            Assert(fired.Count == 1, $"{fired.Count - 1} tears fired after the dog was interrupted.");
            Assert(timeline.TornMask == plan.Limb(0) && timeline.CancelledMask == plan.Limb(1) && timeline.IsFinished && timeline.Interrupted,
                $"After the interrupt torn={timeline.TornMask}, cancelled={timeline.CancelledMask}, finished={timeline.IsFinished}.");

            // Interrupted after the pin but before the plan came: the plan shows nothing.
            var early = new BloodFXGibPartialDogTimeline();
            early.OnPinned(0.0);
            early.Interrupt();
            BloodFXGibDogPlanAdmission admission = early.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: seed), 0.5);
            Assert(admission == BloodFXGibDogPlanAdmission.Dropped, $"A plan after the interrupt was {admission}.");
            var none = new List<BloodFXGibDogTearEvent>();
            for (int f = 31; f < 600; f++)
                early.Tick(S2Time(f), true, none);
            Assert(none.Count == 0 && early.TornMask == BloodFXGibPartialLimb.None, "An interrupted dog tore a limb.");
        }

        private static void S2DogUnpinCancels()
        {
            uint seed = S2DogSeed(p => p.Count == 2);
            BloodFXGibDogTearPlan plan = BloodFXGibPartialPlan.DogTears(seed);
            var timeline = new BloodFXGibPartialDogTimeline();
            var fired = new List<BloodFXGibDogTearEvent>();
            timeline.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: seed), 0.0);
            timeline.OnPinned(0.0);

            int frame = 1;
            for (; fired.Count == 0 && frame < 600; frame++)
                timeline.Tick(S2Time(frame), true, fired);
            Assert(fired.Count == 1, "The first tear never fired.");
            Assert(S2Time(frame) < plan.OffsetMilliseconds(1) / 1000.0, "The fixture seed leaves no frame between the two tears.");

            for (; frame < 600; frame++)
                timeline.Tick(S2Time(frame), false, fired);
            Assert(fired.Count == 1 && timeline.CancelledMask == plan.Limb(1) && timeline.IsFinished,
                $"After the body left the jaw {fired.Count} tears fired, cancelled {timeline.CancelledMask}.");
        }

        private static void S2DogLatePlanSilent()
        {
            uint seed = S2DogSeed(p => p.Count == 2);
            BloodFXGibDogTearPlan plan = BloodFXGibPartialPlan.DogTears(seed);
            var timeline = new BloodFXGibPartialDogTimeline();
            var fired = new List<BloodFXGibDogTearEvent>();
            timeline.OnPinned(0.0);
            for (int frame = 1; frame <= 150; frame++)
                timeline.Tick(S2Time(frame), true, fired);
            Assert(fired.Count == 0 && !timeline.IsFinished, "A pin with no plan tore or finished inside 2.5 s.");

            Assert(timeline.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: seed), 2.5) == BloodFXGibDogPlanAdmission.Timed,
                "A plan during the hold was not taken.");
            // The body may already be out of the jaw; a late plan still hides what the host tore.
            timeline.Tick(S2Time(151), false, fired);
            Assert(fired.Count == 2 && fired[0].Silent && fired[1].Silent && (fired[0].Limb | fired[1].Limb) == plan.Mask,
                $"A late plan fired {fired.Count} tears, silent={fired.Count > 0 && fired[0].Silent}.");
            Assert(timeline.IsFinished && timeline.TornMask == plan.Mask, "A late plan did not finish with every limb torn.");

            // A plan that arrives mid-window, after its first tear's moment, still tears loudly at once.
            uint midSeed = S2DogSeed(p => p.OffsetMilliseconds(0) < 1000);
            BloodFXGibDogTearPlan midPlan = BloodFXGibPartialPlan.DogTears(midSeed);
            var mid = new BloodFXGibPartialDogTimeline();
            var midFired = new List<BloodFXGibDogTearEvent>();
            mid.OnPinned(0.0);
            for (int frame = 1; frame <= 60; frame++)
                mid.Tick(S2Time(frame), true, midFired);
            mid.OnPlan(S2Message(BloodFXGibKind.Tear, midPlan.Mask, seed: midSeed), 1.0);
            mid.Tick(S2Time(61), true, midFired);
            Assert(midFired.Count >= 1 && !midFired[0].Silent && midFired[0].Limb == midPlan.Limb(0),
                "A plan inside the window did not tear its overdue limb loudly on the next tick.");

            // The host's resend after a join is a Replay: silent even with no pin at all.
            var replay = new BloodFXGibPartialDogTimeline();
            var replayFired = new List<BloodFXGibDogTearEvent>();
            replay.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: seed, replay: true), 0.0);
            replay.Tick(S2Frame, false, replayFired);
            Assert(replayFired.Count == 2 && replayFired[0].Silent && replayFired[1].Silent, "A replayed Tear did not hide silently on the next tick.");
        }

        private static void S2DogTimeouts()
        {
            BloodFXGibDogTearPlan plan = BloodFXGibPartialPlan.DogTears(11u);
            var unpinned = new BloodFXGibPartialDogTimeline();
            var fired = new List<BloodFXGibDogTearEvent>();
            unpinned.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: 11u), 0.0);
            for (int frame = 1; frame < 150; frame++)
                unpinned.Tick(S2Time(frame), false, fired);
            Assert(fired.Count == 0 && !unpinned.IsFinished, "A plan with no pin fired or gave up before 2.5 s.");
            unpinned.Tick(S2Time(150), false, fired);
            Assert(fired.Count == 0 && unpinned.IsFinished && unpinned.CancelledMask == plan.Mask,
                $"At 2.5 s a plan with no pin: finished={unpinned.IsFinished}, cancelled={unpinned.CancelledMask}.");
            unpinned.OnPinned(3.0);
            for (int frame = 181; frame < 600; frame++)
                unpinned.Tick(S2Time(frame), true, fired);
            Assert(fired.Count == 0, "A pin after the plan gave up still tore.");

            var planless = new BloodFXGibPartialDogTimeline();
            planless.OnPinned(0.0);
            for (int frame = 1; frame <= 300; frame++)
                planless.Tick(S2Time(frame), true, fired);
            Assert(!planless.IsFinished, "A pin with no plan finished before the 3.01 s hold ended.");
            planless.Tick(S2Time(301), true, fired);
            Assert(planless.IsFinished && fired.Count == 0, "A pin with no plan did not finish after the hold.");
            BloodFXGibDogPlanAdmission admission = planless.OnPlan(S2Message(BloodFXGibKind.Tear, plan.Mask, seed: 11u), 6.0);
            Assert(admission == BloodFXGibDogPlanAdmission.HideNow, $"A plan after an undisturbed kill animation was {admission}, expected HideNow.");
        }

        private static uint S2DogSeed(Func<BloodFXGibDogTearPlan, bool> wanted)
        {
            for (uint seed = 0; seed < 10000; seed++)
            {
                if (wanted(BloodFXGibPartialPlan.DogTears(seed)))
                    return seed;
            }

            throw new InvalidOperationException("No seed below 10000 gives the wanted dog plan.");
        }

        // ------------------------------------------------------------------ #1414 S2 generic limb and actions

        private static void S2GenericLimbAllowedOnly()
        {
            const int seeds = 4000;
            for (int allowedValue = 0; allowedValue <= (int)BloodFXGibLimbs.All; allowedValue++)
            {
                var allowed = (BloodFXGibLimbs)allowedValue;
                BloodFXGibPartialLimb expanded = BloodFXGibPartialLimbs.Expand(allowed);
                int sides = BloodFXGibPartialLimbs.Count(expanded);
                var hits = new int[BloodFXGibPartialLimbs.LimbCount];
                for (uint seed = 0; seed < seeds; seed++)
                {
                    BloodFXGibPartialLimb limb = BloodFXGibPartialPlan.GenericLimb(seed, allowed);
                    if (sides == 0)
                    {
                        Assert(limb == BloodFXGibPartialLimb.None, $"With nothing allowed seed {seed} took {limb}.");
                        continue;
                    }

                    Assert(BloodFXGibPartialLimbs.IsSingle(limb) && (expanded & limb) == limb,
                        $"With {allowed} allowed seed {seed} took {limb}.");
                    for (int bit = 0; bit < BloodFXGibPartialLimbs.LimbCount; bit++)
                    {
                        if ((int)limb == 1 << bit)
                            hits[bit]++;
                    }
                }

                for (int bit = 0; bit < BloodFXGibPartialLimbs.LimbCount; bit++)
                {
                    bool allowedSide = ((int)expanded & (1 << bit)) != 0;
                    int expected = allowedSide ? seeds / sides : 0;
                    Assert(allowedSide ? Math.Abs(hits[bit] - expected) < expected / 5 : hits[bit] == 0,
                        $"With {allowed} allowed {(BloodFXGibPartialLimb)(1 << bit)} was taken {hits[bit]} times of {seeds}, expected about {expected}.");
                }
            }
        }

        private static void S2DecideActions()
        {
            S2AssertActions(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, replay: true), BloodFXGibRagdollVariant.Plain),
                BloodFXGibPartialLimb.ArmLeft, BloodFXGibPartialLimb.None, 0, false, false, "a replayed arm");
            Assert(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head, replay: true), BloodFXGibRagdollVariant.HeadGone).IsNone,
                "A replayed head on a head-gone ragdoll did something.");
            S2AssertActions(BloodFXGibPartialApply.Decide(
                    S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.Head | BloodFXGibPartialLimb.ArmLeft, replay: true), BloodFXGibRagdollVariant.HeadBurst),
                BloodFXGibPartialLimb.ArmLeft, BloodFXGibPartialLimb.None, 0, false, false, "a replayed head+arm Tear on a head-burst ragdoll");
            Assert(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, replay: true), BloodFXGibRagdollVariant.SlicedInHalf).IsNone,
                "A replayed split did something.");

            S2AssertActions(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head), BloodFXGibRagdollVariant.HeadGone),
                BloodFXGibPartialLimb.None, BloodFXGibPartialLimb.Head, 0, true, false, "a head on a head-gone ragdoll");
            S2AssertActions(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head), BloodFXGibRagdollVariant.HeadBurst),
                BloodFXGibPartialLimb.None, BloodFXGibPartialLimb.None, 0, true, false, "a head on a head-burst ragdoll");
            S2AssertActions(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head), BloodFXGibRagdollVariant.Plain),
                BloodFXGibPartialLimb.Head, BloodFXGibPartialLimb.Head, 0, true, false, "a head on a plain ragdoll");
            S2AssertActions(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head), BloodFXGibRagdollVariant.Other),
                BloodFXGibPartialLimb.Head, BloodFXGibPartialLimb.Head, 0, true, false, "a head on a special ragdoll");
            S2AssertActions(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.LegRight), BloodFXGibRagdollVariant.HeadGone),
                BloodFXGibPartialLimb.LegRight, BloodFXGibPartialLimb.LegRight, 0, true, false, "a leg on a head-gone ragdoll");

            Assert(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.ArmLeft), BloodFXGibRagdollVariant.Plain).IsNone,
                "A live Tear acted outside its timeline.");

            var chunkCounts = new bool[5];
            for (uint seed = 0; seed < 300; seed++)
            {
                BloodFXGibPartialActions split = BloodFXGibPartialApply.Decide(
                    S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None, seed: seed), BloodFXGibRagdollVariant.SlicedInHalf);
                Assert(split.ChunkCount >= 2 && split.ChunkCount <= 4, $"Split seed {seed} threw {split.ChunkCount} chunks.");
                S2AssertActions(split, BloodFXGibPartialLimb.None, BloodFXGibPartialLimb.None, split.ChunkCount, true, true, $"split seed {seed}");
                chunkCounts[split.ChunkCount] = true;
            }

            Assert(chunkCounts[2] && chunkCounts[3] && chunkCounts[4], "Over 300 seeds a split never threw some count of 2..4 chunks.");
        }

        private static void S2DecideTearActions()
        {
            S2AssertActions(BloodFXGibPartialApply.DecideTear(new BloodFXGibDogTearEvent(BloodFXGibPartialLimb.ArmLeft, true), BloodFXGibRagdollVariant.Plain),
                BloodFXGibPartialLimb.ArmLeft, BloodFXGibPartialLimb.None, 0, false, false, "a silent arm tear");
            Assert(BloodFXGibPartialApply.DecideTear(new BloodFXGibDogTearEvent(BloodFXGibPartialLimb.Head, true), BloodFXGibRagdollVariant.HeadGone).IsNone,
                "A silent head tear on a head-gone ragdoll did something.");
            S2AssertActions(BloodFXGibPartialApply.DecideTear(new BloodFXGibDogTearEvent(BloodFXGibPartialLimb.LegLeft, false), BloodFXGibRagdollVariant.Plain),
                BloodFXGibPartialLimb.LegLeft, BloodFXGibPartialLimb.LegLeft, 0, true, false, "a loud leg tear");
            S2AssertActions(BloodFXGibPartialApply.DecideTear(new BloodFXGibDogTearEvent(BloodFXGibPartialLimb.Head, false), BloodFXGibRagdollVariant.HeadBurst),
                BloodFXGibPartialLimb.None, BloodFXGibPartialLimb.None, 0, true, false, "a loud head tear on a head-burst ragdoll");
        }

        private static void S2DecideCrushActions()
        {
            const BloodFXGibPartialLimb None = BloodFXGibPartialLimb.None;
            const BloodFXGibPartialLimb Head = BloodFXGibPartialLimb.Head;
            S2AssertActions(BloodFXGibPartialApply.DecideCrush(BloodFXGibRagdollVariant.HeadGone), None, None, 0, true, false, "a crush on a head-gone ragdoll", headBurst: true);
            S2AssertActions(BloodFXGibPartialApply.DecideCrush(BloodFXGibRagdollVariant.HeadBurst), None, None, 0, true, false, "a crush on a head-burst ragdoll", headBurst: true);
            S2AssertActions(BloodFXGibPartialApply.DecideCrush(BloodFXGibRagdollVariant.Plain), Head, None, 0, true, false, "a crush on a plain ragdoll", headBurst: true);
            S2AssertActions(BloodFXGibPartialApply.DecideCrush(BloodFXGibRagdollVariant.Other), Head, None, 0, true, false, "a crush on a special ragdoll", headBurst: true);
            S2AssertActions(BloodFXGibPartialApply.DecideCrush(BloodFXGibRagdollVariant.SlicedInHalf), Head, None, 0, true, false, "a crush on a sliced ragdoll", headBurst: true);

            S2AssertActions(BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Partial, Head), BloodFXGibRagdollVariant.HeadGone),
                None, Head, 0, true, false, "an ordinary head Partial on a head-gone ragdoll");
        }

        private static void S2LiveCrushReachesDecideCrush()
        {
            const BloodFXGibPartialLimb None = BloodFXGibPartialLimb.None;
            const BloodFXGibPartialLimb Head = BloodFXGibPartialLimb.Head;
            byte[] bytes = S2EncodeV2(S2Crush());
            Assert(S2DecodeV2(bytes, bytes.Length, out BloodFXGibPartialMessage live) && live.Crush, "Setup: the live crush did not read back from GibPartial.v2.");
            (BloodFXGibRagdollVariant Variant, BloodFXGibPartialLimb Hide)[] variants =
            {
                (BloodFXGibRagdollVariant.Plain, Head), (BloodFXGibRagdollVariant.Other, Head), (BloodFXGibRagdollVariant.SlicedInHalf, Head),
                (BloodFXGibRagdollVariant.HeadGone, None), (BloodFXGibRagdollVariant.HeadBurst, None)
            };
            foreach ((BloodFXGibRagdollVariant variant, BloodFXGibPartialLimb hide) in variants)
            {
                S2AssertActions(BloodFXGibPartialApply.Decide(live, variant), hide, None, 0, true, false, $"a live GibPartial.v2 crush on a {variant} ragdoll",
                    headBurst: true);
            }

            bytes = S2EncodeV2(S2Message(BloodFXGibKind.Partial, Head));
            Assert(S2DecodeV2(bytes, bytes.Length, out BloodFXGibPartialMessage ordinary) && !ordinary.Crush, "Setup: an ordinary head Partial did not read back.");
            S2AssertActions(BloodFXGibPartialApply.Decide(ordinary, BloodFXGibRagdollVariant.Plain), Head, Head, 0, true, false, "an ordinary head on a plain ragdoll");
            S2AssertActions(BloodFXGibPartialApply.Decide(ordinary, BloodFXGibRagdollVariant.Other), Head, Head, 0, true, false, "an ordinary head on a special ragdoll");
            S2AssertActions(BloodFXGibPartialApply.Decide(ordinary, BloodFXGibRagdollVariant.HeadGone), None, Head, 0, true, false, "an ordinary head on a head-gone ragdoll");
            S2AssertActions(BloodFXGibPartialApply.Decide(ordinary, BloodFXGibRagdollVariant.HeadBurst), None, None, 0, true, false, "an ordinary head on a head-burst ragdoll");
        }

        private static void S2MessageV2CarriesTheCrush()
        {
            BloodFXGibPartialMessage live = S2Crush();
            byte[] bytes = S2EncodeV2(live);
            Assert(bytes.Length == BloodFXGibPartialMessage.PayloadBytes && bytes[9] == BloodFXGibPartialMessage.CrushFlag
                   && BloodFXWire.IsSendable(BloodFXWire.GibPartialV2, bytes, bytes.Length),
                $"A live crush wrote {bytes.Length} bytes that are not a sendable GibPartial.v2 with only the crush flag.");
            bool decoded = S2DecodeV2(bytes, bytes.Length, out BloodFXGibPartialMessage back);
            Assert(decoded && back.Crush && !back.Replay && back.Kind == BloodFXGibKind.Partial && back.Limbs == BloodFXGibPartialLimb.Head
                   && back.DeathId == live.DeathId && back.Slot == live.Slot && back.Seed == live.Seed && back.SuitId == live.SuitId
                   && back.LifetimeSeconds == live.LifetimeSeconds && back.Velocity.X == live.Velocity.X && back.Velocity.Y == live.Velocity.Y
                   && back.Velocity.Z == live.Velocity.Z,
                "A live crush did not round-trip through GibPartial.v2.");

            // GibPartial.v1 keeps refusing bit 1, and its writer never writes it.
            Assert(!S2Decode(bytes, bytes.Length, out _), "GibPartial.v1 accepted the crush flag.");
            byte[] v1 = S2Encode(live);
            bool v1Read = S2Decode(v1, v1.Length, out BloodFXGibPartialMessage plain);
            Assert(v1[9] == 0 && v1Read && !plain.Crush && plain.Limbs == BloodFXGibPartialLimb.Head, $"GibPartial.v1 wrote flags {v1[9]} for a crush.");
            byte[] v1Replay = S2Encode(live.WithReplay());
            Assert(v1Replay[9] == BloodFXGibPartialMessage.ReplayFlag, $"GibPartial.v1 wrote flags {v1Replay[9]} for a crush's replay.");

            foreach (BloodFXGibPartialMessage ordinary in new[]
                     {
                         S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head),
                         S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, replay: true),
                         S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.Head | BloodFXGibPartialLimb.LegRight),
                         S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None)
                     })
            {
                byte[] payload = S2Encode(ordinary);
                bool read = S2DecodeV2(payload, payload.Length, out BloodFXGibPartialMessage again);
                Assert(read && !again.Crush && again.Kind == ordinary.Kind && again.Limbs == ordinary.Limbs && again.Replay == ordinary.Replay,
                    $"GibPartial.v2 read a v1 {ordinary.Kind} ({ordinary.Limbs}) differently.");
                Assert(Convert.ToBase64String(S2EncodeV2(ordinary)) == Convert.ToBase64String(payload), $"GibPartial.v2 wrote a {ordinary.Kind} unlike v1.");
            }

            (string What, byte[] Bytes)[] refused =
            {
                ("the crush with Replay", S2Patched(bytes, 9, (byte)(BloodFXGibPartialMessage.CrushFlag | BloodFXGibPartialMessage.ReplayFlag))),
                ("an unknown flag bit beside the crush", S2Patched(bytes, 9, 0x06)),
                ("an unknown high flag bit beside the crush", S2Patched(bytes, 9, 0x82)),
                ("the crush on an arm", S2Patched(bytes, 8, (byte)BloodFXGibPartialLimb.ArmLeft)),
                ("the crush on two limbs", S2Patched(bytes, 8, (byte)(BloodFXGibPartialLimb.Head | BloodFXGibPartialLimb.ArmLeft))),
                ("the crush on a Tear", S2Patched(bytes, 7, (byte)BloodFXGibKind.Tear)),
                ("the crush on a Split", S2Patched(S2Patched(bytes, 7, (byte)BloodFXGibKind.Split), 8, 0)),
                ("the crush on a Full", S2Patched(bytes, 7, (byte)BloodFXGibKind.Full))
            };
            foreach ((string what, byte[] payload) in refused)
                Assert(!S2DecodeV2(payload, payload.Length, out _), $"GibPartial.v2 accepted {what}.");

            byte[] noDeath = (byte[])bytes.Clone();
            Array.Clear(noDeath, 1, 4);
            Assert(!S2DecodeV2(noDeath, noDeath.Length, out _), "GibPartial.v2 accepted deathId 0.");
            for (int length = 1; length < bytes.Length; length++)
                Assert(!S2DecodeV2(bytes, length, out _), $"GibPartial.v2 accepted a crush cut to {length} bytes.");
            var longer = new byte[bytes.Length + 1];
            Array.Copy(bytes, longer, bytes.Length);
            Assert(!S2DecodeV2(longer, longer.Length, out _), "GibPartial.v2 accepted a trailing byte.");
        }

        private static void S2CrushRouteNeedsTheFeature()
        {
            BloodFXGibPartialMessage live = S2Crush();
            (string What, BloodFXGibPartialMessage Message, string Wire, BloodFXFeatures Feature)[] routes =
            {
                ("a live crush", live, BloodFXWire.GibPartialV2Name, BloodFXFeatures.GibHeadCrush),
                ("a crush's join replay", live.WithReplay(), BloodFXWire.GibPartialName, BloodFXFeatures.None),
                ("an ordinary head Partial", S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.Head), BloodFXWire.GibPartialName, BloodFXFeatures.None),
                ("a Tear", S2Message(BloodFXGibKind.Tear, BloodFXGibPartialLimb.ArmLeft), BloodFXWire.GibPartialName, BloodFXFeatures.None)
            };
            foreach ((string what, BloodFXGibPartialMessage message, string wire, BloodFXFeatures feature) in routes)
            {
                string name = message.LiveWireName(out BloodFXFeatures needed);
                Assert(name == wire && needed == feature, $"{what} goes on {name} to peers with {needed}; expected {wire} to peers with {feature}.");
            }

            // The host's send filters the capable clients by the route's feature (BloodFXCapabilityRegistry.CollectCapable).
            BloodFXCapabilities required = BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules
                                           | BloodFXKindCapabilities.ForKindMask(BloodFXGibKinds.Bit(BloodFXGibKind.Partial));
            var peers = new BloodFXCapabilityRegistry();
            peers.Reset(0ul);
            BloodFXFeatures[] announced =
            {
                BloodFXFeatures.GibSourceAllowances | BloodFXFeatures.GibHeadCrush, BloodFXFeatures.GibSourceAllowances, BloodFXFeatures.None
            };
            for (int i = 0; i < announced.Length; i++)
            {
                var client = (ulong)(i + 1);
                peers.Announce(client, new BloodFXHello(BloodFXHello.ProtocolV1, required, "1.0.0"));
                if (announced[i] != BloodFXFeatures.None)
                    peers.AnnounceFeatures(client, announced[i]);
            }

            var crushTo = new List<ulong>();
            live.LiveWireName(out BloodFXFeatures crushFeature);
            peers.CollectCapable(required, crushFeature, null, crushTo);
            Assert(crushTo.Count == 1 && crushTo[0] == 1ul, $"A live crush went to clients [{string.Join(", ", crushTo)}]; only client 1 announced GibHeadCrush.");
            var replayTo = new List<ulong>();
            live.WithReplay().LiveWireName(out BloodFXFeatures replayFeature);
            peers.CollectCapable(required, replayFeature, null, replayTo);
            Assert(replayTo.Count == 3, $"A GibPartial.v1 message went to {replayTo.Count} of the 3 capable clients.");
        }

        private static void S2CrushJoinReplayIsSilent()
        {
            var records = new BloodFXGibPartialRecords();
            records.Put(S2Crush());
            var into = new List<BloodFXGibPartialMessage>();
            records.CollectForJoin(BloodFXGibKinds.Bit(BloodFXGibKind.Partial), into);
            Assert(into.Count == 1 && into[0].Replay && !into[0].Crush && into[0].Limbs == BloodFXGibPartialLimb.Head,
                "A crush's join record is not a Replay of the head without the crush.");
            string wire = into[0].LiveWireName(out BloodFXFeatures feature);
            byte[] bytes = S2Encode(into[0]);
            bool decoded = S2Decode(bytes, bytes.Length, out BloodFXGibPartialMessage joined);
            Assert(wire == BloodFXWire.GibPartialName && feature == BloodFXFeatures.None && bytes[9] == BloodFXGibPartialMessage.ReplayFlag
                   && BloodFXWire.IsSendable(BloodFXWire.GibPartial, bytes, bytes.Length) && decoded && joined.Replay && !joined.Crush,
                "A crush's join replay is not a GibPartial.v1 Replay.");
            (BloodFXGibRagdollVariant Variant, BloodFXGibPartialLimb Hide)[] variants =
            {
                (BloodFXGibRagdollVariant.Plain, BloodFXGibPartialLimb.Head), (BloodFXGibRagdollVariant.Other, BloodFXGibPartialLimb.Head),
                (BloodFXGibRagdollVariant.SlicedInHalf, BloodFXGibPartialLimb.Head), (BloodFXGibRagdollVariant.HeadGone, BloodFXGibPartialLimb.None),
                (BloodFXGibRagdollVariant.HeadBurst, BloodFXGibPartialLimb.None)
            };
            foreach ((BloodFXGibRagdollVariant variant, BloodFXGibPartialLimb hide) in variants)
            {
                S2AssertActions(BloodFXGibPartialApply.Decide(joined, variant), hide, BloodFXGibPartialLimb.None, 0, false, false,
                    $"a crush's join replay on a {variant} ragdoll");
            }

            Assert(records.TryGet(3, out BloodFXGibPartialMessage stored) && stored.Crush, "Collecting for a join changed the stored live crush.");
        }

        private static void S2CrushResetAndShowOnce()
        {
            // The round clear and session reset clear the join records, the wait queue and the claim stash.
            var records = new BloodFXGibPartialRecords();
            records.Put(S2Crush());
            records.Clear();
            Assert(records.Count == 0 && !records.TryGet(3, out _), "Clear left the crush's join record.");

            BloodFXGibPartialClaimStash.Clear();
            try
            {
                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Partial, 5u, BloodFXGibLimbs.Head, default, crush: true);
                BloodFXGibPartialClaimStash.Clear();
                Assert(!BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Partial, out _, out _, out _, out _), "Clear left the crush's stash entry.");
                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Partial, 6u, BloodFXGibLimbs.Head, default, crush: true);
                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Partial, 7u, BloodFXGibLimbs.All, default);
                bool taken = BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Partial, out _, out _, out _, out bool crush);
                Assert(taken && !crush, "A newer ordinary claim kept the older claim's crush.");
            }
            finally
            {
                BloodFXGibPartialClaimStash.Clear();
            }

            var queue = new BloodFXGibPartialQueue();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            Func<int, bool> body = slot => true;
            BloodFXGibPartialMessage live = S2Crush(9u);
            Assert(queue.Enqueue(live, 0.0) && !queue.Enqueue(live.WithReplay(), 0.1), "A crush's replay was queued beside its pending live crush.");
            Assert(!queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 8u), 0.1),
                "An older death of the slot was queued while the crush waited.");
            queue.Drain(0.2, body, ready, expired);
            Assert(ready.Count == 1 && ready[0].Crush && ready[0].DeathId == 9u && expired.Count == 0, $"The live crush was handed out {ready.Count} time(s).");
            Assert(!queue.Enqueue(live.WithReplay(), 0.3) && !queue.Enqueue(live, 0.3), "A shown crush was queued again.");

            BloodFXGibPartialMessage later = S2Crush(11u);
            Assert(queue.Enqueue(later.WithReplay(), 1.0) && !queue.Enqueue(later, 1.1), "A live crush was queued beside its pending replay.");
            queue.Drain(1.2, body, ready, expired);
            Assert(ready.Count == 1 && ready[0].Replay && !ready[0].Crush && ready[0].DeathId == 11u, "A replay ahead of its live crush did not show alone and silent.");
            Assert(!queue.Enqueue(later, 1.3), "A live crush arriving after its shown replay was queued.");

            Assert(queue.Enqueue(S2Crush(12u), 2.0), "Setup: a new crush was refused.");
            queue.Clear();
            Assert(queue.Count == 0, "Clear left a waiting crush.");
        }

        private static void S2AssertActions(
            in BloodFXGibPartialActions actions, BloodFXGibPartialLimb hide, BloodFXGibPartialLimb pieces, int chunks, bool blood, bool waist, string what,
            bool headBurst = false)
        {
            Assert(actions.HideLimbs == hide && actions.PieceLimbs == pieces && actions.ChunkCount == chunks
                   && actions.Blood == blood && actions.BloodAtWaist == waist && actions.HeadBurst == headBurst,
                $"{what}: hide {actions.HideLimbs}, pieces {actions.PieceLimbs}, chunks {actions.ChunkCount}, blood {actions.Blood}, waist {actions.BloodAtWaist}, head burst {actions.HeadBurst}; "
                + $"expected hide {hide}, pieces {pieces}, chunks {chunks}, blood {blood}, waist {waist}, head burst {headBurst}.");
        }

        // ------------------------------------------------------------------ #1414 S2 kind handlers

        // Burnt at 0, plain at 1 and every variant away from vanilla's own indices: the sliced
        // ragdoll sits at 4, not at the Barber's 7.
        private static readonly string[] S2HandlerRagdollNames =
        {
            "PlayerRagdollBurnt",
            "PlayerRagdoll",
            "PlayerRagdollHeadGone Variant",
            "PlayerRagdollHeadBurst Variant",
            "PlayerRagdollSlicedInHalf Variant",
            "PlayerRagdollSpring",
            "PlayerRagdollElectrocuted",
            "PlayerRagdollMasked"
        };

        private const int S2HandlerPlain = 1;
        private const int S2HandlerHeadGone = 2;
        private const int S2HandlerHeadBurst = 3;
        private const int S2HandlerSliced = 4;
        private const int S2BarberDeathAnimation = 7;

        // Vanilla carries the owner's deathAnimation to every peer, so the owner's swap is the
        // ragdoll everyone spawns: KillPlayer hands it to KillPlayerServerRpc
        // (PlayerControllerB.cs:6823), the server passes it to KillPlayerClientRpc (:6909), every
        // other peer spawns its corpse with it (:6965) and SpawnDeadBody instantiates
        // playerRagdolls[deathAnimation] (:7010).
        private static void S2SplitOwnerSwapsBarberRagdoll()
        {
            S2WithPartialHandlers(S2HandlerRagdollNames, null, () =>
            {
                IBloodFXGibKindHandler split = S2Handler(BloodFXGibKind.Split);
                Assert(split.RequiresBody, "The Split handler does not need the body.");
                for (uint counter = 1u; counter <= 20u; counter++)
                {
                    bool dropOverride = counter % 2 == 0;
                    BloodFXGibKillArgs args = S2KillArgs(S2BarberDeathAnimation, RollSeed(counter), BloodFXGibLimbs.All, dropOverride);
                    split.ApplyOwner(ref args);
                    Assert(args.DeathAnimation == S2HandlerSliced,
                        $"Counter {counter}: the Barber's {S2BarberDeathAnimation} became {args.DeathAnimation}, expected the sliced {S2HandlerSliced}.");
                    Assert(args.SpawnBody && args.SetOverrideDropItems == dropOverride,
                        $"Counter {counter}: Split changed spawnBody to {args.SpawnBody} or the drop override to {args.SetOverrideDropItems}.");
                }

                // Nothing resolved on this machine: the Barber's own ragdoll stays.
                BloodFXGibPartialHandler.Indices = null;
                BloodFXGibKillArgs unresolved = S2KillArgs(S2BarberDeathAnimation, RollSeed(1u), BloodFXGibLimbs.All, false);
                split.ApplyOwner(ref unresolved);
                Assert(unresolved.DeathAnimation == S2BarberDeathAnimation && unresolved.SpawnBody,
                    $"Split without ragdoll indices chose {unresolved.DeathAnimation} (spawnBody {unresolved.SpawnBody}).");
            });

            var noSliced = new List<string>(S2HandlerRagdollNames);
            noSliced.RemoveAt(S2HandlerSliced);
            S2WithPartialHandlers(noSliced.ToArray(), null, () =>
            {
                BloodFXGibKillArgs args = S2KillArgs(S2BarberDeathAnimation, RollSeed(1u), BloodFXGibLimbs.All, false);
                S2Handler(BloodFXGibKind.Split).ApplyOwner(ref args);
                Assert(args.DeathAnimation == S2BarberDeathAnimation && args.SpawnBody,
                    $"Split without a sliced ragdoll chose {args.DeathAnimation} (spawnBody {args.SpawnBody}).");
            });
        }

        private static void S2RegistryResolvesPartialKinds()
        {
            S2WithPartialHandlers(S2HandlerRagdollNames, null, () =>
            {
                byte registered = BloodFXGibKindRegistry.RegisteredMask;
                byte expectedKinds = (byte)(FullMask | PartialMask | SplitMask | BloodFXGibKinds.Bit(BloodFXGibKind.Tear));
                Assert(registered == expectedKinds, $"The registry holds kinds 0x{registered:X2}, expected 0x{expectedKinds:X2}.");

                // Gunshots is no death cause, so only the partial rule can take it.
                uint mask = SupportedMask();
                BloodFXPolicy policy = RulesPolicy(GibRules(AllKindsMask, 100, Bits(Gunshots), 100), Bits(Blast));
                var barberThrow = new BloodFXGibVec3(0f, 14f, 0f);
                for (uint counter = 1u; counter <= 10u; counter++)
                {
                    // The Barber's death: Snipping, the sliced ragdoll, a body thrown up at 14 m/s.
                    BloodFXGibClaim asked = VelocityClaim(policy, Snipping, counter, barberThrow, sliced: true);
                    BloodFXGibResolution sliced = BloodFXGibResolver.ResolveOwner(
                        policy, "", BloodFXGibKind.None, Snipping, true, asked.Motion, RollSeed(counter), mask);
                    Assert(sliced.Kind == BloodFXGibKind.Split && sliced.Reason == BloodFXGibResolveReason.Selected && sliced.SourceIndex == -1,
                        $"Counter {counter}: a sliced 14 m/s Snipping death resolved {sliced.Kind} ({sliced.Reason}), expected Split.");
                    S2AssertHostAgrees(policy, Snipping, sliced, counter, mask, registered, barberThrow.Y, sliced: true);

                    // Without a body the velocity rules do not judge the death; the cause rules leave Snipping vanilla.
                    BloodFXGibClaim bodilessAsked = VelocityClaim(policy, Snipping, counter, barberThrow, sliced: true, bodyKept: false);
                    BloodFXGibResolution bodiless = BloodFXGibResolver.ResolveOwner(
                        policy, "", BloodFXGibKind.None, Snipping, false, bodilessAsked.Motion, RollSeed(counter), mask);
                    Assert(bodiless.Kind == BloodFXGibKind.None && bodiless.Reason == BloodFXGibResolveReason.CauseNotSelected,
                        $"Counter {counter}: a bodiless sliced death resolved {bodiless.Kind} ({bodiless.Reason}); Split needs the body.");

                    BloodFXGibResolution cause = BloodFXGibResolver.ResolveOwner(
                        policy, "", BloodFXGibKind.None, Gunshots, true, BloodFXGibMotion.None, RollSeed(counter), mask);
                    Assert(cause.Kind == BloodFXGibKind.Partial && cause.Reason == BloodFXGibResolveReason.Selected,
                        $"Counter {counter}: an untagged Gunshots death resolved {cause.Kind} ({cause.Reason}), expected Partial at 100%.");
                    S2AssertHostAgrees(policy, Gunshots, cause, counter, mask, registered);
                }

                IBloodFXGibKindHandler partial = S2Handler(BloodFXGibKind.Partial);
                IBloodFXGibKindHandler tear = S2Handler(BloodFXGibKind.Tear);
                bool sawHead = false;
                bool sawOther = false;
                for (uint counter = 1u; counter <= 200u; counter++)
                {
                    uint seed = RollSeed(counter);
                    BloodFXGibPartialLimb limb = BloodFXGibPartialPlan.GenericLimb(seed, BloodFXGibLimbs.All);
                    BloodFXGibKillArgs plain = S2KillArgs(S2HandlerPlain, seed, BloodFXGibLimbs.All, false);
                    partial.ApplyOwner(ref plain);
                    Assert(plain.SpawnBody && !plain.SetOverrideDropItems, $"Counter {counter}: Partial changed spawnBody or the drop override.");
                    if (limb == BloodFXGibPartialLimb.Head)
                    {
                        sawHead = true;
                        Assert(plain.DeathAnimation == S2HandlerHeadGone || plain.DeathAnimation == S2HandlerHeadBurst,
                            $"Counter {counter}: a head Partial on the plain ragdoll chose {plain.DeathAnimation}.");
                    }
                    else
                    {
                        sawOther = true;
                        Assert(plain.DeathAnimation == S2HandlerPlain,
                            $"Counter {counter}: a {limb} Partial swapped the plain ragdoll for {plain.DeathAnimation}.");
                    }

                    BloodFXGibKillArgs burnt = S2KillArgs(0, seed, BloodFXGibLimbs.All, false);
                    partial.ApplyOwner(ref burnt);
                    Assert(burnt.DeathAnimation == 0, $"Counter {counter}: a Partial replaced the burnt ragdoll with {burnt.DeathAnimation}.");

                    BloodFXGibKillArgs headless = S2KillArgs(S2HandlerPlain, seed, BloodFXGibLimbs.Arm | BloodFXGibLimbs.Leg, false);
                    partial.ApplyOwner(ref headless);
                    Assert(headless.DeathAnimation == S2HandlerPlain,
                        $"Counter {counter}: with the head not allowed a Partial chose ragdoll {headless.DeathAnimation}.");

                    BloodFXGibKillArgs dog = S2KillArgs(S2HandlerPlain, seed, BloodFXGibLimbs.All, false);
                    tear.ApplyOwner(ref dog);
                    Assert(dog.DeathAnimation == S2HandlerPlain && dog.SpawnBody,
                        $"Counter {counter}: a Tear chose ragdoll {dog.DeathAnimation} (spawnBody {dog.SpawnBody}).");
                }

                Assert(sawHead && sawOther, $"Over 200 roll seeds the generic limb never reached head={sawHead} / another limb={sawOther}.");
            });
        }

        // The handlers reach the rest of the game only through IBloodFXGibPartialSink, and this
        // suite links BloodFXGibPartialHandlers.cs without BloodFXHeadBodyHost, so no Partial, Split
        // or Tear death can spawn a head body (D-i).
        private static void S2HostPublishesOnePerDeath()
        {
            var sink = new S2RecordingSink();
            S2WithPartialHandlers(S2HandlerRagdollNames, sink, () =>
            {
                IBloodFXGibKindHandler partial = S2Handler(BloodFXGibKind.Partial);
                IBloodFXGibKindHandler split = S2Handler(BloodFXGibKind.Split);
                IBloodFXGibKindHandler tear = S2Handler(BloodFXGibKind.Tear);
                const int slot = 3;
                uint deathId = 100u;
                bool sawOwnSeedMatter = false;
                for (uint counter = 1u; counter <= 64u; counter++)
                {
                    uint rollSeed = RollSeed(counter);
                    uint outcomeSeed = BloodFXGibRoll.Mix(counter ^ 0xA5A5A5A5u);
                    BloodFXGibLimbs allowed = counter % 4 == 0 ? BloodFXGibLimbs.Arm : BloodFXGibLimbs.All;
                    BloodFXGibPartialLimb ownerLimb = BloodFXGibPartialPlan.GenericLimb(rollSeed, allowed);
                    sawOwnSeedMatter |= ownerLimb != BloodFXGibPartialPlan.GenericLimb(outcomeSeed, allowed);

                    sink.Clear();
                    BloodFXGibPartialClaimStash.Note(slot, BloodFXGibKind.Partial, rollSeed, allowed, default);
                    BloodFXGibOutcome outcome = S2Outcome(++deathId, outcomeSeed, BloodFXGibKind.Partial);
                    partial.OnHostCertified(slot, outcome);
                    BloodFXGibPartialMessage message = S2SinglePublish(sink, slot, outcome, BloodFXGibKind.Partial, $"Counter {counter} Partial");
                    Assert(message.Limbs == ownerLimb,
                        $"Counter {counter}: the host published limb {message.Limbs}, the owner drew {ownerLimb} from the same roll seed.");

                    // The victim's ragdoll agrees: a head variant exactly when the host tears the head.
                    BloodFXGibKillArgs args = S2KillArgs(S2HandlerPlain, rollSeed, allowed, false);
                    partial.ApplyOwner(ref args);
                    Assert((args.DeathAnimation != S2HandlerPlain) == (message.Limbs == BloodFXGibPartialLimb.Head),
                        $"Counter {counter}: the owner chose ragdoll {args.DeathAnimation} for the host's {message.Limbs}.");

                    // The stash entry went with the certified claim: the same death again plans nothing.
                    sink.Clear();
                    partial.OnHostCertified(slot, outcome);
                    Assert(sink.Published.Count == 0 && sink.Skips.Count == 1,
                        $"Counter {counter}: a second certify published {sink.Published.Count} and skipped {sink.Skips.Count}.");

                    // Tear needs no stash entry: the dog's plan comes from the outcome seed.
                    sink.Clear();
                    if (counter % 2 == 0)
                        BloodFXGibPartialClaimStash.Note(slot, BloodFXGibKind.Tear, rollSeed, allowed, default);
                    outcome = S2Outcome(++deathId, outcomeSeed, BloodFXGibKind.Tear);
                    tear.OnHostCertified(slot, outcome);
                    message = S2SinglePublish(sink, slot, outcome, BloodFXGibKind.Tear, $"Counter {counter} Tear");
                    BloodFXGibPartialLimb planned = BloodFXGibPartialPlan.DogTears(outcomeSeed).Mask;
                    Assert(message.Limbs == planned, $"Counter {counter}: the host published tears {message.Limbs}, the dog's plan is {planned}.");

                    sink.Clear();
                    if (counter % 2 == 1)
                        BloodFXGibPartialClaimStash.Note(slot, BloodFXGibKind.Split, rollSeed, allowed, default);
                    outcome = S2Outcome(++deathId, outcomeSeed, BloodFXGibKind.Split);
                    split.OnHostCertified(slot, outcome);
                    message = S2SinglePublish(sink, slot, outcome, BloodFXGibKind.Split, $"Counter {counter} Split");
                    Assert(message.Limbs == BloodFXGibPartialLimb.None, $"Counter {counter}: a Split published limbs {message.Limbs}.");
                }

                Assert(sawOwnSeedMatter, "No counter told the roll seed's limb from the outcome seed's; the limb row proves nothing.");

                // No stash entry, or one of another kind: a Partial has no limb to plan.
                sink.Clear();
                partial.OnHostCertified(slot, S2Outcome(++deathId, 1u, BloodFXGibKind.Partial));
                BloodFXGibPartialClaimStash.Note(slot, BloodFXGibKind.Split, RollSeed(1u), BloodFXGibLimbs.All, default);
                partial.OnHostCertified(slot, S2Outcome(++deathId, 1u, BloodFXGibKind.Partial));
                Assert(sink.Published.Count == 0 && sink.Skips.Count == 2,
                    $"Partials without their stash entry published {sink.Published.Count} and skipped {sink.Skips.Count}, expected 0 and 2.");

                // An empty 'Limbs That Can Come Off' parses to no limb (no warning: nothing unknown was
                // listed); the death keeps its body and its ragdoll and shows nothing.
                var ignored = new List<string>();
                BloodFXGibLimbs empty = BloodFXGibLimbList.Parse(" , ", ignored);
                Assert(empty == BloodFXGibLimbs.None && ignored.Count == 0, $"An empty limb list parsed to {empty} with {ignored.Count} ignored.");
                sink.Clear();
                BloodFXGibPartialClaimStash.Note(slot, BloodFXGibKind.Partial, RollSeed(2u), empty, default);
                partial.OnHostCertified(slot, S2Outcome(++deathId, 2u, BloodFXGibKind.Partial));
                Assert(sink.Published.Count == 0 && sink.Skips.Count == 1,
                    $"A Partial with no allowed limb published {sink.Published.Count} and skipped {sink.Skips.Count}, expected 0 and 1.");
                BloodFXGibKillArgs emptyArgs = S2KillArgs(S2HandlerPlain, RollSeed(2u), empty, false);
                partial.ApplyOwner(ref emptyArgs);
                Assert(emptyArgs.DeathAnimation == S2HandlerPlain && emptyArgs.SpawnBody,
                    $"A Partial with no allowed limb chose ragdoll {emptyArgs.DeathAnimation} (spawnBody {emptyArgs.SpawnBody}).");

                // These kinds travel on GibPartial.v1: ShowOutcome reaches nothing.
                sink.Clear();
                BloodFXGibOutcome shown = S2Outcome(++deathId, 3u, BloodFXGibKind.Partial);
                partial.ShowOutcome(shown);
                split.ShowOutcome(shown);
                tear.ShowOutcome(shown);
                Assert(sink.Published.Count == 0 && sink.Skips.Count == 0, "ShowOutcome of a partial kind reached the sink.");
            });
        }

        private static void S2CrushTakesTheHeadOnBothSides()
        {
            var sink = new S2RecordingSink();
            S2WithPartialHandlers(S2HandlerRagdollNames, sink, () =>
            {
                uint mask = SupportedMask();
                byte victimKinds = BloodFXGibKindRegistry.RegisteredMask;
                BloodFXPolicy issued = CrushIssued(AllKindsMask);
                BloodFXPolicy received = ReceivedV6(issued);
                IBloodFXGibKindHandler partial = S2Handler(BloodFXGibKind.Partial);
                BloodFXGibVec3[] velocities =
                {
                    new BloodFXGibVec3(13f, 0f, 0f), new BloodFXGibVec3(0f, 20f, 0f), new BloodFXGibVec3(0f, -4f, -31f), new BloodFXGibVec3(-10f, 10f, 10f)
                };
                float[] yaws = { 0f, 90f, 217.5f };
                uint deathId = 1000u;
                for (uint counter = 0u; counter < 200u; counter++)
                {
                    bool inShip = counter % 2u == 0u;
                    uint seed = RollSeed(counter);
                    foreach (BloodFXGibVec3 velocity in velocities)
                    {
                        foreach (float yaw in yaws)
                        {
                            string what = $"Counter {counter}, velocity ({velocity.X}, {velocity.Y}, {velocity.Z}), yaw {yaw}, in ship {inShip}";
                            var asked = new BloodFXGibClaim(
                                Slot, Unknown, received.Epoch, Place(), yaw, velocity, 4, inShip, BloodFXGibKind.Full, counter, HeadCrush, DeathFlags(true, false));
                            BloodFXGibResolution owner = BloodFXGibResolver.ResolveOwner(
                                received, HeadCrush, BloodFXGibKind.Partial, Unknown, true, asked.Motion, seed, mask);
                            BloodFXGibLimbs ownerLimbs = BloodFXGibResolver.PartialLimbs(owner.Kind, owner.SourceKey, received, out bool ownerCrush);
                            BloodFXGibClaim claim = RoundTripClaimV3(asked.WithDecision(owner.Kind, owner.SourceKey));
                            BloodFXGibKind host = BloodFXGibResolver.ExpectedKind(issued, claim, mask, victimKinds, ThisBuildFeatures, out uint hostSeed);
                            BloodFXGibLimbs hostLimbs = BloodFXGibResolver.PartialLimbs(host, claim.SourceKey, issued, out bool hostCrush);
                            Assert(owner.Kind == BloodFXGibKind.Partial && host == BloodFXGibKind.Partial && hostSeed == seed && claim.InShip == inShip,
                                $"{what}: the owner resolved {owner.Kind} ({owner.Reason}), the host expects {host}; both must be Partial.");
                            Assert(ownerCrush && hostCrush && ownerLimbs == BloodFXGibLimbs.Head && hostLimbs == BloodFXGibLimbs.Head,
                                $"{what}: the owner may take {ownerLimbs} (crush {ownerCrush}), the host {hostLimbs} (crush {hostCrush}); both must be the head alone.");

                            BloodFXGibKillArgs args = S2KillArgs(S2HandlerPlain, seed, ownerLimbs, false);
                            args.Crush = ownerCrush;
                            partial.ApplyOwner(ref args);
                            Assert(args.DeathAnimation == S2HandlerHeadGone, $"{what}: the owner's ragdoll is {args.DeathAnimation}, not the head-gone {S2HandlerHeadGone}.");

                            sink.Clear();
                            BloodFXGibPartialClaimStash.Note(
                                Slot, host, hostSeed, hostLimbs, BloodFXGibResolver.PartialLimbAim(issued.Rules, claim.Motion), hostCrush);
                            BloodFXGibOutcome outcome = S2Outcome(++deathId, BloodFXGibRoll.Mix(counter), BloodFXGibKind.Partial);
                            partial.OnHostCertified(Slot, outcome);
                            Assert(sink.Published.Count == 1 && sink.Skips.Count == 0 && sink.Published[0].Crush
                                   && sink.Published[0].Limbs == BloodFXGibPartialLimb.Head && sink.Published[0].DeathId == outcome.DeathId,
                                $"{what}: the host published {sink.Published.Count} message(s), not one head crush.");
                        }
                    }
                }
            });
        }

        /// <summary>
        /// Runs <paramref name="body"/> with the real Partial, Split and Tear handlers registered
        /// beside the test Full handler, <paramref name="ragdollNames"/> as this machine's
        /// <c>playerRagdolls</c> and <paramref name="sink"/> as the host's sink; the handlers'
        /// statics and the claim stash are cleared after.
        /// </summary>
        private static void S2WithPartialHandlers(string[] ragdollNames, IBloodFXGibPartialSink sink, Action body)
        {
            BloodFXGibRagdollIndices indices = BloodFXGibRagdollIndices.Resolve(ragdollNames);
            BloodFXGibPartialClaimStash.Clear();
            BloodFXGibPartialHandler.Indices = () => indices;
            BloodFXGibPartialHandler.Sink = sink;
            try
            {
                WithHandlers(
                    body,
                    FullHandler,
                    new BloodFXGibPartialHandler(BloodFXGibKind.Partial),
                    new BloodFXGibPartialHandler(BloodFXGibKind.Split),
                    new BloodFXGibPartialHandler(BloodFXGibKind.Tear));
            }
            finally
            {
                BloodFXGibPartialHandler.Indices = null;
                BloodFXGibPartialHandler.Sink = null;
                BloodFXGibPartialClaimStash.Clear();
            }
        }

        private static IBloodFXGibKindHandler S2Handler(BloodFXGibKind kind)
        {
            Assert(BloodFXGibKindRegistry.TryGet(kind, out IBloodFXGibKindHandler handler) && handler is BloodFXGibPartialHandler,
                $"The registry holds no real {kind} handler.");
            return handler;
        }

        private static BloodFXGibKillArgs S2KillArgs(int deathAnimation, uint rollSeed, BloodFXGibLimbs partialLimbs, bool setOverrideDropItems)
        {
            return new BloodFXGibKillArgs
            {
                SpawnBody = true,
                DeathAnimation = deathAnimation,
                SetOverrideDropItems = setOverrideDropItems,
                RollSeed = rollSeed,
                PartialLimbs = partialLimbs
            };
        }

        /// <summary>
        /// The host recomputes the kind <paramref name="owner"/> claimed, from the same roll seed:
        /// from a GibClaim.v3 of a kept body moving at <paramref name="speed"/> m/s upward when it
        /// has one (or <paramref name="sliced"/>), otherwise from a GibClaim.v2.
        /// </summary>
        private static void S2AssertHostAgrees(
            in BloodFXPolicy policy, int cause, in BloodFXGibResolution owner, uint counter, uint mask, byte victimKinds,
            float speed = 0f, bool sliced = false)
        {
            BloodFXGibClaim claim = speed > 0f || sliced
                ? VelocityClaim(policy, cause, counter, new BloodFXGibVec3(0f, speed, 0f), sliced).WithDecision(owner.Kind, owner.SourceKey)
                : new BloodFXGibClaim(Slot, cause, policy.Epoch, Place(), 90f, default, 4, false, owner.Kind, counter, owner.SourceKey);
            BloodFXGibKind hostKind = BloodFXGibResolver.ExpectedKind(policy, claim, mask, victimKinds, ThisBuildFeatures, out uint hostSeed);
            Assert(hostKind == owner.Kind && hostSeed == RollSeed(counter),
                $"Counter {counter}: the host expects {hostKind} (seed 0x{hostSeed:X8}) for the owner's {owner.Kind} claim.");
        }

        private static BloodFXGibOutcome S2Outcome(uint deathId, uint seed, BloodFXGibKind kind)
        {
            return new BloodFXGibOutcome(
                deathId, seed, new BloodFXGibVec3(4f, 0.5f, -3f), 30f, new BloodFXGibVec3(1.5f, -2f, 3.25f), 4, false, 60f, 12.5f, 6, 12,
                kind, string.Empty);
        }

        /// <summary>Exactly one publish and no skip; the message carries the outcome and is sendable as GibPartial.v1.</summary>
        private static BloodFXGibPartialMessage S2SinglePublish(
            S2RecordingSink sink, int slot, in BloodFXGibOutcome outcome, BloodFXGibKind kind, string what)
        {
            Assert(sink.Published.Count == 1 && sink.Skips.Count == 0,
                $"{what}: the sink saw {sink.Published.Count} publish(es) and {sink.Skips.Count} skip(s) ({string.Join("; ", sink.Skips)}).");
            BloodFXGibPartialMessage message = sink.Published[0];
            Assert(sink.PublishedSlots[0] == slot && message.Slot == slot && message.Kind == kind && !message.Replay
                   && message.DeathId == outcome.DeathId && message.Seed == outcome.Seed && message.SuitId == outcome.SuitId
                   && message.LifetimeSeconds == outcome.LifetimeSeconds && message.Velocity.X == outcome.Velocity.X
                   && message.Velocity.Y == outcome.Velocity.Y && message.Velocity.Z == outcome.Velocity.Z,
                $"{what}: the message (death #{message.DeathId}, slot {message.Slot}, {message.Kind}, replay {message.Replay}, seed 0x{message.Seed:X8}) "
                + "does not carry the certified outcome.");

            byte[] bytes = S2Encode(message);
            Assert(BloodFXWire.IsSendable(BloodFXWire.GibPartial, bytes, bytes.Length), $"{what}: the message is not sendable as GibPartial.v1.");
            Assert(S2Decode(bytes, bytes.Length, out BloodFXGibPartialMessage back) && back.Limbs == message.Limbs && back.Kind == kind,
                $"{what}: the message ({message.Limbs}) did not read back.");
            return message;
        }

        private sealed class S2RecordingSink : IBloodFXGibPartialSink
        {
            internal readonly List<BloodFXGibPartialMessage> Published = new List<BloodFXGibPartialMessage>();
            internal readonly List<int> PublishedSlots = new List<int>();
            internal readonly List<string> Skips = new List<string>();

            public void Publish(int slot, in BloodFXGibPartialMessage message)
            {
                PublishedSlots.Add(slot);
                Published.Add(message);
            }

            public void Skip(int slot, BloodFXGibKind kind, string reason)
            {
                Skips.Add($"slot {slot} {kind}: {reason}");
            }

            internal void Clear()
            {
                Published.Clear();
                PublishedSlots.Clear();
                Skips.Clear();
            }
        }
    }
}
