using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using BepInEx.Configuration;
using GameNetcodeStuff;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXGibRegression
{
    /// <summary>
    /// #1301 gib deaths: the cause allow-list, the host claim ledger, deathIds, the client dedupe,
    /// the seeded piece layout, the join snapshot and the claim/outcome/snapshot codecs, executed
    /// against the production sources linked by the csproj.
    /// </summary>
    internal static partial class Program
    {
        private const int Blast = 3;
        private const int Gunshots = 7;
        private const ulong Owner = 5;
        private const ulong Other = 7;
        private const int Slot = 1;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            // Allow-list.
            Run("every vetted cause selects its v81 bit", VettedCausesSelectTheirBits);
            Run("refused causes select nothing and give their reason", RefusedCausesExplained);
            Run("unknown names select nothing and are named as such", UnknownNamesExplained);
            Run("a game cause the list never vetted is ignored as unvetted", UnvettedGameCauseIgnored);
            Run("a vetted name the game does not define is left out", VettedNameMissingFromGameLeftOut);

            // Claim validation.
            Run("claim from a client that does not own the slot is refused", ClaimFromNonOwnerRefused);
            Run("claim with no death record is held, never accepted alone", ClaimWithoutRecordOnlyHeld);
            Run("duplicate claim is refused once the death has its outcome", DuplicateClaimRefused);
            Run("a repeated death record for a claimed death does not reopen it", RepeatedRecordKeepsClaim);
            Run("claim before its death is held, then accepted by the record", HeldClaimAcceptedByRecord);
            Run("held claim expires after 2 s", HeldClaimExpires);
            Run("a second claim cannot replace a held one", SecondHoldRefused);
            Run("claim past the 10 s window is refused", WindowExpiryRefused);
            Run("revived slot refuses the claim", RevivedSlotRefused);
            Run("disconnect voids the slot's record", DisconnectVoidsRecord);
            Run("reassigned slot honours neither the old nor the new owner", ReassignedSlotRefused);
            Run("stale epoch claim is honoured and flagged", StaleEpochHonoured);
            Run("cause mismatch keeps the record for the right claim", CauseMismatchKeepsRecord);
            Run("outcome takes the claim pose unless it strays over 10 m", OutcomePositionRule);

            // Y4NGZUpgrades#701: host-certified body state for Inspire.
            Run("Y4NGZUpgrades#701 Full, Partial, Split and Tear stay gibbed after outcome expiry", BodyGibbedClaimedKinds);
            Run("Y4NGZUpgrades#701 unknown slots, ordinary deaths, refused claims and Spill are not gibbed", BodyGibbedExcludesOrdinaryAndSpill);
            Run("Y4NGZUpgrades#701 slot invalidation, ordinary re-death and round clear forget gibs", BodyGibbedInvalidationAndFreshDeath);
            Run("Y4NGZUpgrades#701 owner invalidation forgets only that owner's gibs", BodyGibbedOwnerInvalidation);
            Run("Y4NGZUpgrades#701 a fresh death past the claim window replaces the claimed kind", BodyGibbedFreshRecordReplacesKind);
            Run("Y4NGZUpgrades#701 a held claim is gibbed only after host certification", BodyGibbedHeldClaimCertification);

            // deathIds and active outcomes.
            Run("deathIds rise across slots and round clears", DeathIdsMonotonic);
            Run("active outcomes keep the newest eight", ActiveOutcomesBounded);

            // Client dedupe.
            Run("dedupe shows each deathId once until cleared", DedupeShowsOnce);
            Run("dedupe forgets the oldest past its capacity", DedupeIsBounded);

            // Layout.
            Run("same seed and maxima lay out the same pieces", LayoutIsDeterministic);
            Run("layout stays within survivor, chunk and launch bounds", LayoutStaysInBounds);
            Run("categories without prefabs are never drawn", LayoutSkipsMissingCategories);
            Run("pieces inherit a clamped share of the body velocity", InheritedVelocityIsClamped);
            Run("the head is never drawn as a loose piece", HeadNeverDrawn);
            Run("survivors come only from the six survivor categories with prefabs, never twice", SurvivorsFromAllowedCategories);
            Run("survivor and chunk counts stay in [ceil(max/2), max] for every maximum, clamped at the caps", CountsFollowMaxima);
            Run("torso and pelvis are drawn only when the bundle has them", TorsoAndPelvisFollowPrefabs);
            Run("chunk variants spread over every available variant", ChunkVariantsSpread);
            Run("a blast lays out every survivor kind the maximum allows and chunks from the top half", BlastCountsTakeTheTop);
            Run("a non-blast draw stays in [ceil(max/2), max] and reaches every count in it", NonBlastDrawStaysInRange);

            // Blast launch.
            Run("blast pieces fly out of the explosion origin and upward", BlastFliesAwayFromOrigin);
            Run("a mine underfoot puts the origin at the feet, below the pelvis", MineUnderfootOriginAtFeet);
            Run("a mine underfoot flings pieces in every direction", MineUnderfootSpreadsHeadings);
            Run("a side blast puts the origin on the mine's side and flies every piece away from it", SideBlastFliesAwayFromMine);
            Run("trunk pieces fly less far than limbs, limbs less far than chunks", BlastSpeedBandsByCategory);
            Run("below the blast speed the layout is left exactly as drawn", SlowBodyKeepsLayout);
            Run("a blast keeps the layout's pieces, variants, spawn points and spin", BlastKeepsLayoutPieces);
            Run("one outcome blasts the same way on every peer, neighbouring seeds differently", BlastIsDeterministic);
            Run("blast launches stay finite, upward and within their bound, harder blasts faster", BlastStaysInBounds);
            Run("the body frame is Unity's inverse yaw rotation", BodyFrameMatchesUnity);

            // Snapshot.
            Run("snapshot keeps only outcomes with time left", SnapshotFiltersExpired);
            Run("full snapshot fits its fragmented ceiling and round-trips", FullSnapshotFitsAndRoundTrips);
            Run("snapshot drops entries without pieces", SnapshotDropsEmptyEntries);
            Run("snapshot rejects bad counts, ids, times, categories and rotations", SnapshotRejectsMalformed);
            Run("snapshot carries torso and pelvis pieces and rejects category 8", SnapshotCarriesTrunkPieces);

            // Codecs.
            Run("#1414 claim v2 round-trips every field, kind, death counter and source key", ClaimRoundTrips);
            Run("claim rejects truncation, trailing bytes, a cause past the mask and NaN", ClaimRejectsMalformed);
            Run("#1414 claim v2 rejects kind 0 and 6, an invalid or 33-byte key and a byte after the key", ClaimV2RejectsBadKindAndKey);
            Run("#1414 outcome v2 round-trips every field, kind and source key", OutcomeRoundTrips);
            Run("outcome rejects deathId 0, a bad lifetime, truncation and NaN", OutcomeRejectsMalformed);
            Run("#1414 outcome v2 rejects kind 0 and 6, an invalid or 33-byte key, a 52-byte v1 shape and a byte after the key",
                OutcomeV2RejectsBadKindAndKey);
            Run("outcome counts past the caps are clamped", OutcomeCountsClamped);
            Run("#1414 claim and outcome payloads, with the longest source key, fit one packet", PayloadsFitTheirKinds);

            // #1414 gib rules. (a) each vanilla killer and a creature mod name their source.
            Run("#1414 (a) Jester: tagged Mauling death resolves Full and the claim carries Jester",
                () => SourceIdentity(BloodFXGibSourceTable.JesterIndex, Mauling, true, BloodFXGibKind.Full, FullHandler));
            Run("#1414 (a) Ghost Girl: tagged Unknown death resolves Full and the claim carries GhostGirl",
                () => SourceIdentity(BloodFXGibSourceTable.GhostGirlIndex, Unknown, true, BloodFXGibKind.Full, FullHandler));
            Run("#1414 (a) Eyeless Dog: tagged Mauling death resolves Tear and the claim carries EyelessDog",
                () => SourceIdentity(BloodFXGibSourceTable.EyelessDogIndex, Mauling, true, BloodFXGibKind.Tear, TearHandler));
            Run("#1414 (a) Forest Giant: tagged no-body Crushing death resolves Spill and the claim carries ForestGiant",
                () => SourceIdentity(BloodFXGibSourceTable.ForestGiantIndex, Crushing, false, BloodFXGibKind.Spill, SpillHandler));
            Run("#1414 (a) Cadaver Bloom: tagged no-body Suffocation death resolves Spill and the claim carries CadaverBloom",
                () => SourceIdentity(BloodFXGibSourceTable.CadaverBloomIndex, Suffocation, false, BloodFXGibKind.Spill, SpillHandler));
            Run("#1414 (a) Creature Mod: an API tag follows the Creature Mod rule and the claim carries the mod's key", CreatureModSourceThroughApi);

            // (b) pending tag timing.
            Run("#1414 (b) a tag is valid at frames N and N+1, stale at N+2; consume always clears; ClearIf clears only its own; a later tag replaces",
                PendingTagLivesOneFrame);

            // (c) config.
            Run("#1414 (c) config: every rule key, default, 0-100 range and source choice list in '2 - Gore Deaths' and '3 - Gore By Killer', the two #1571 velocity keys (0-100 m/s) in '9 - Advanced', the two #1702 Stranger chainsaw keys and the two head crush keys",
                RuleConfigKeysAndDefaults);
            Run("#1414 (c) config: default keys read as the default rules", RuleConfigDefaultsReadAsDefaultRules);
            Run("#1414 (c) config: edited keys read into the rules and Policy.v3 carries every rule field, the velocity thresholds included", RuleConfigReadsEditedValues);
            Run("#1414 (c) config: a change to any rule key raises the policy rebuild", RuleConfigChangesRaiseRebuild);
            Run("#1414 (c) a client with other local rule values decides every death as the host's policy says", ClientDecidesByHostRules);

            // (d) resolution order.
            Run("#1414 (d) a source rule beats the cause list and 'Burst Chance'", SourceRuleBeatsCause);
            Run("#1414 (d) a source rule Off keeps a death vanilla even when its cause is selected", SourceOffIsVanilla);
            Run("#1414 (d) refused causes stay refused on the cause path", RefusedCausesStayRefused);
            Run("#1414 (d) a source kind without a handler on both sides follows the cause rules and names the missing kind", SourceKindWithoutHandlerFollowsCauses);
            Run("#1414 (d) Partial without a handler on the cause path stays vanilla with no claim", PartialWithoutHandlerStaysVanilla);
            Run("#1414 a Forest Giant with Crushing in Deaths That Burst The Body and no Spill handler stays vanilla (NeedsBody)", ForestGiantWithoutSpillNeedsBody);
            Run("#1414 (d) the missing-kind notice shows once per kind per round", MissingKindNoticeOncePerRound);
            Run("#1414 (d) a Full source on a no-body death stays vanilla (NeedsBody)", FullSourceNeedsBody);

            // (e) roll.
            Run("#1414 (e) the roll is a function of epoch, slot, counter and salt; 50% selects about half", RollIsDeterministic);
            Run("#1414 (e) the host recomputes the roll: a genuine claim matches, a tampered or re-rolled one does not", HostRecomputesTheRoll);

            // (f) creature API.
            Run("#1414 (f) BloodFXGibApi binds by reflection and accepts only a living local victim under a matching rule", ApiBindsByReflection);
            Run("Y4NGZUpgrades#701 IsBodyGibbed binds by reflection and safely follows the ledger", ApiBodyGibbedQuery);
            Run("Y4NGZPerformance#48 (f) the API victim rule: the local player, or on the host only a controlled debug-dummy slot",
                ApiVictimRuleAcceptsHostDummy);
            Run("Y4NGZPerformance#48 (f) a vanilla source tags its victim's slot: the local player, or on the host only a living debug dummy",
                VanillaSourceTagsOwnedVictimSlot);
            Run("Y4NGZPerformance#48 (f) pending tags are per victim slot: a dummy's tag never gibs the host, two tags give two correct deaths",
                PendingTagsArePerVictimSlot);

            // (g) defaults.
            Run("#1414 (g) default rules: an untagged Blast death still bursts with the v1 outcome fields, Gravity stays vanilla", DefaultRulesKeepBlastGibs);

            // #1414 S3 Spill.
            Run("#1414 S3 (a) Forest Giant: a certified Spill with its anchor publishes once, Mouth, 7 chunks for 14, with the anchor and the outcome's id, seed, lifetime and place",
                SpillGiantPublishesAnchoredOnce);
            Run("#1414 S3 (b) Forest Giant without an anchor: nothing at once or at 0.5 s, one anchorless spill from the place of death at AnchorWaitSeconds, nothing after",
                SpillWithoutAnchorPublishesAnchorlessOnce);
            Run("#1414 S3 (c) an anchor that resolves on a later tick publishes once, anchored", SpillAnchorResolvingLaterPublishesOnce);
            Run("#1414 S3 (d) origin: the anchor within 6 m of the place of death, else the place of death (missing, strayed, bloom on standby)",
                SpillOriginPrefersNearAnchor);
            Run("#1414 S3 (e) Cadaver Bloom live path: a CadaverBloom outcome publishes Burst anchored to the bloom, not the giant",
                SpillCadaverLivePathBurstsFromBloom);
            Run("#1414 S3 (f) Cadaver Bloom dying-infected path: a no-body Gravity death resolves Spill, round-trips, the host expects Spill, the ledger certifies it and the bloom bursts",
                SpillCadaverDyingInfectedPathCertifies);
            Run("#1414 S3 (g) Spill keeps both vanilla no-body calls as they are, needs no body, and a certified death gives exactly one publish",
                SpillNeverTouchesHeadBodyOrItems);
            Run("#1414 S3 (h) layout: one spill lays out the same chunks twice and after the wire, another seed differs, variants in range, velocity inherited exactly, Mouth down and Burst up all round",
                SpillLayoutIsDeterministic);
            Run("#1414 S3 (i) chunk count: 14 gives 7, 0 gives 3, 7 gives 4, 16 gives 8, 99 gives 8", SpillChunkCountTable);
            Run("#1414 S3 (j) GibSpill.v1 round-trips every field and rejects style 0/3, count 2/9, deathId 0, NaN/Inf, lifetime out of range, truncation and a trailing byte",
                SpillWireRoundTripsAndRejectsMalformed);
            Run("#1414 S3 (k) a round clear drops a queued spill and nothing publishes on later ticks", SpillClearDropsQueue);
            Run("#1414 S3 (l) Spill outcomes count toward the eight live outcomes like Full; the join snapshot gives them only to a joiner that announced Spill; a spill's chunks fit a piece entry",
                SpillOutcomesCountAsLiveOutcomes);
            Run("#1414 S3 (m) anchor track: velocity over the last three intervals, a new slot restarts it, a teleport gives zero, speed clamps to 6",
                SpillTrackVelocity);
            Run("#1414 S3 (n) a full queue publishes its oldest death anchorless first; every death publishes once", SpillQueueBoundPublishesOldestFirst);

            // #1414 S2 kind gating, the ledger body rule and the host claim stash.
            Run("#1414 S2 Hello without the Split/Tear bits: the victim and the host agree on a sliced death or an Eyeless Dog death, never Split or Tear",
                HelloWithoutSplitTearBitsAgree);
            Run("#1414 S2 mixed lobby: one host gives peer A's sliced and dog deaths Split and Tear, peer B's the cause rules",
                MixedLobbyKindGating);
            Run("#1414 S2 ledger body rule: Partial, Split and Tear need the body kept, Full gone, Spill either; a mismatch keeps the record",
                LedgerBodyRule);
            Run("#1414 S2 claim stash: newest claim per slot, another kind is not taken, a take consumes, clear empties",
                PartialClaimStashRules);
            Run("#1414 S2 join snapshot: CollectLive gives a joiner only its announced kinds, an S1 joiner Full alone, and forgets none it left out",
                CollectLiveFiltersByKind);

            // Manifest.
            Run("phase-1 manifest: complete kit, each optional category absent with one info line", PhaseOneManifestPlan);
            Run("live runtime-assets manifest: complete kit, the 1.1.5 wound set listed, optional categories reported consistently", LiveManifestPlan);
            Run("manifest naming every optional category reports none absent", FullManifestPlan);
            Run("optional category with only blank names counts as absent", BlankOptionalCategoryAbsent);
            Run("mist prefab without particles or with scripts is rejected", MistContract);

            // Blood cloud.
            Run("cloud adds 2-3 bursts at 1.3-1.8x and mist only when present", CloudPlanShape);
            Run("second cloud inside 0.25 s is suppressed, later one plays", CloudPlanRateGate);
            Run("out-of-range burst plays no cloud and keeps the window open", CloudPlanOutOfRange);

            // Gib sound.
            Run("no sound for an empty category, zero volume or out of range", AudioPlanGates);
            Run("clip choice covers every clip and never leaves the array", AudioPlanPicksEveryClip);
            Run("landing sounds cap at 6 per second and admit again after the window", LandGateSlidingWindow);
            Run("burst layers keep -3 dB under the cap and never sum past it", BurstLayerGainsCapped);
            Run("second burst layer is a different, valid clip", BurstSecondClipDiffers);
            Run("chunk landing plays 6 dB under a piece's landing", ChunkLandQuieter);
            Run("chunk landings take at most 4 of the 6 slots in any second", LandGateChunkLimit);
            Run("a piece lands audibly at most once per launch", LaunchLatchOncePerLaunch);

            // Wall splatter.
            Run("wall pass rays stay within 15 degrees of level and reach a wall 1.5 m from the feet all round", WallPassReachesNearWalls);
            Run("wall pass casts every azimuth from the blast origin at a low and a high height above the feet", WallPassHeights);
            Run("a sideways blast puts at least 5 of 8 wall azimuths within 67.5 degrees of it, no gap over 90", WallPassOutwardWeighting);
            Run("a vertical or missing blast spreads the wall azimuths evenly", WallPassEvenWhenVertical);
            Run("the first eight wall rays cover every azimuth at both heights", WallPassFirstEightCoverAll);
            Run("one outcome plans the same wall pass on every peer, neighbouring seeds differently", WallPassIsDeterministic);
            Run("wall, floor and ceiling thresholds sit on their boundaries", WallSplatterNormalBoundaries);
            Run("burst decals go first, floor spots stop at the wall reserve, smears take it", DecalShareKeepsWallReserve);
            Run("wall smears may use a whole share, floor spots never its reserve", DecalShareWallSmearsUseWholeShare);
            Run("each gib death keeps its own share and a ninth forgets the oldest", DecalSharePerDeath);
            Run("share is half the world decal cap rounded down, none at cap 0", DecalShareFollowsCap);
            Run("opening a death again never refills its share", DecalShareReopenKeepsBooks);

            // Prewarm.
            Run("prewarm bank covers every per-variant draw at every piece-count setting and matches a full-cap blast", PrewarmBankCoversEveryDraw);
            Run("prewarm top-up adds exactly what is missing and nothing on a full bank", PrewarmTopUpAddsOnlyMissing);
            Run("plume off banks no plume and leaves it out of the warm draw", PrewarmPlumeFollowsSetting);
            Run("gib deaths off or no kit banks nothing", PrewarmDisabledBanksNothing);
            Run("creature prewarm: a cold machine warms the wound set, every slash slot and a body mark, in that order", CreaturePrewarmOrder);
            Run("creature prewarm: no frame takes more than 2 activations, the gush never leaves its drip, and a new frame opens only when the last is full", CreaturePrewarmBudget);
            Run("creature prewarm: an open bundle is not opened again, warm parts are skipped, a fully warm machine plans nothing", CreaturePrewarmSkipsWarm);
            Run("creature prewarm: blood off plans and opens nothing, wounds off leaves only the body mark, cap 0 or no body prefab drops it", CreaturePrewarmFollowsSwitches);
            Run("creature prewarm: a bundle without drip, splash, slash or gush warms what it has", CreaturePrewarmMissingParts);

            // Decal bank.
            Run("decal bank: a returned decal is rented again without the factory", DecalBankRentsReturnedInstance);
            Run("decal bank: a warm bank serves its target with no factory call, one more rent calls it once", DecalBankWarmServesTarget);
            Run("decal bank: a round clear banks each prefab back to its target and discards the rest", DecalBankRoundClearKeepsTargets);
            Run("decal bank: fill is idempotent and refills only what a destroyed instance cost", DecalBankFillRefillsOnlyLost);
            Run("decal bank: a destroyed banked decal is never rented or banked again", DecalBankSkipsDestroyed);
            Run("decal bank: default targets sum to 32 and give every prefab its share of a full gib", DecalBankTargetsCoverFullGib);
            Run("decal bank: an empty pool hands its quota to the other, 'Max Wall And Floor Blood' 0 banks nothing", DecalBankPlanFollowsPools);

            RunPartialRows();
            RunVelocityRows();
            RunAllowanceRows();
            RunGoreSignalRows();
            RunGoreDeathsRows();
            RunHeadBurstRows();

            if (_failed == 0)
            {
                Console.WriteLine($"BloodFX gib regression passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"BloodFX gib regression failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------------ allow-list

        private static void VettedCausesSelectTheirBits()
        {
            var ignored = new List<string>();
            uint mask = BloodFXCauseMask.Parse(
                "Blast, Bludgeoning, Gravity, Gunshots, Crushing, Drowning, Electrocution, Kicking, Burning, Inertia, Snipping, Scratching",
                BloodFXGibCauseList.SelectSupported(V81Causes()),
                ignored);

            uint expected = Bits(3, 1, 2, 7, 8, 9, 11, 12, 13, 16, 17, 18);
            Assert(mask == expected, $"Vetted causes selected 0x{mask:X}, expected 0x{expected:X}.");
            Assert(ignored.Count == 0, $"A vetted cause was ignored: {string.Join(", ", ignored)}.");
            Assert(BloodFXGibCauseList.SelectSupported(V81Causes()).Count == 12, "The v81 allow-list is not exactly twelve causes.");
        }

        private static void RefusedCausesExplained()
        {
            string[] refused = { "Unknown", "Strangulation", "Suffocation", "Mauling", "Stabbing", "Abandoned", "Fan" };
            var ignored = new List<string>();
            uint mask = BloodFXCauseMask.Parse(string.Join(",", refused), BloodFXGibCauseList.SelectSupported(V81Causes()), ignored);

            Assert(mask == 0u, $"A refused cause selected a bit: 0x{mask:X}.");
            AssertSequence(ignored, refused, "Refused causes were not all reported.");

            string explained = BloodFXGibCauseList.ExplainIgnored(ignored, V81Causes());
            foreach (string name in refused)
            {
                string reason = BloodFXGibCauseList.RejectionReason(name);
                Assert(!string.IsNullOrEmpty(reason), $"{name} has no refusal reason.");
                Assert(explained.Contains($"{name} ({reason})"), $"The warning does not give {name}'s reason: '{explained}'.");
                Assert(!BloodFXGibCauseList.IsSupported(name), $"{name} is both refused and supported.");
            }
        }

        private static void UnknownNamesExplained()
        {
            var ignored = new List<string>();
            uint mask = BloodFXCauseMask.Parse("blast , Explosion,,", BloodFXGibCauseList.SelectSupported(V81Causes()), ignored);

            Assert(mask == Bits(Blast), $"'blast , Explosion' selected 0x{mask:X}, expected only Blast.");
            AssertSequence(ignored, new[] { "Explosion" }, "The unknown name was not reported.");
            string explained = BloodFXGibCauseList.ExplainIgnored(ignored, V81Causes());
            Assert(explained == "Explosion (not a cause of death)", $"Unknown name explained as '{explained}'.");
        }

        private static void UnvettedGameCauseIgnored()
        {
            Dictionary<string, int> game = V81Causes();
            game["Lasering"] = 19;
            var ignored = new List<string>();
            uint mask = BloodFXCauseMask.Parse("Lasering", BloodFXGibCauseList.SelectSupported(game), ignored);

            Assert(mask == 0u, "A cause the list never vetted was selected.");
            string explained = BloodFXGibCauseList.ExplainIgnored(ignored, game);
            Assert(explained == "Lasering (not vetted for gib deaths)", $"Unvetted cause explained as '{explained}'.");
        }

        private static void VettedNameMissingFromGameLeftOut()
        {
            Dictionary<string, int> game = V81Causes();
            game.Remove("Snipping");
            Dictionary<string, int> supported = BloodFXGibCauseList.SelectSupported(game);

            Assert(!supported.ContainsKey("Snipping"), "A cause the game does not define was selectable.");
            Assert(supported.Count == 11, $"Expected the other eleven causes, got {supported.Count}.");
        }

        // ------------------------------------------------------------------ claims

        private static void ClaimFromNonOwnerRefused()
        {
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 100.0, Place(), bodyKept: false);

            AssertVerdict(ledger.Submit(Owner, Claim(), Check(100.1, ownsSlot: false)), BloodFXGibClaimVerdict.NotSlotOwner,
                "A sender that does not own the slot");
            AssertVerdict(ledger.Submit(Other, Claim(), Check(100.2)), BloodFXGibClaimVerdict.NotSlotOwner,
                "A sender other than the slot's owner at death");
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(100.3)), BloodFXGibClaimVerdict.Accepted,
                "The real owner after refused claims");
        }

        private static void ClaimWithoutRecordOnlyHeld()
        {
            var ledger = new BloodFXGibLedger();
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(50.0)), BloodFXGibClaimVerdict.Held, "A claim with no record");
            Assert(ledger.LastDeathId == 0u, "A claim with no record produced a deathId.");

            Assert(ledger.ExpireHeld(52.5, null) == 1, "The held claim did not expire.");
            Assert(!ledger.TryGetHeldSender(Slot, out _), "An expired claim is still held.");
            Assert(ledger.LastDeathId == 0u, "An expired claim produced a deathId.");
        }

        private static void DuplicateClaimRefused()
        {
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 10.0, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(10.1)), BloodFXGibClaimVerdict.Accepted, "The first claim");
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(10.2)), BloodFXGibClaimVerdict.AlreadyClaimed, "The duplicate claim");
            Assert(ledger.LastDeathId == 1u, $"A duplicate claim issued a deathId (last {ledger.LastDeathId}).");
        }

        private static void BodyGibbedClaimedKinds()
        {
            foreach (BloodFXGibKind kind in new[] { BloodFXGibKind.Full, BloodFXGibKind.Partial, BloodFXGibKind.Split, BloodFXGibKind.Tear })
            {
                var ledger = new BloodFXGibLedger();
                bool bodyKept = kind != BloodFXGibKind.Full;
                ledger.RecordDeath(Slot, Blast, Owner, 10.0, Place(), bodyKept);
                Assert(!ledger.IsBodyGibbed(Slot), $"An unclaimed {kind} death was already gibbed.");
                AssertVerdict(ledger.Submit(Owner, KindClaimAt(kind), Check(10.1)), BloodFXGibClaimVerdict.Accepted, $"The {kind} claim");
                Assert(ledger.IsBodyGibbed(Slot), $"The certified {kind} death was not gibbed.");
                Assert(!ledger.IsBodyGibbed(Slot + 1), $"The {kind} claim marked another slot gibbed.");

                ledger.RecordDeath(Slot, Blast, Owner, 10.2, Place(), bodyKept);
                Assert(ledger.IsBodyGibbed(Slot), $"A duplicate death record forgot the certified {kind}.");
                ledger.ExpireRecords(100.0);
                var snapshot = new BloodFXGibSnapshot();
                ledger.CollectLive(100.0, snapshot);
                Assert(snapshot.Count == 0 && ledger.ActiveCount == 0, "The outcome did not expire.");
                Assert(ledger.IsBodyGibbed(Slot), $"Outcome expiry forgot the certified {kind}.");
            }
        }

        private static void BodyGibbedExcludesOrdinaryAndSpill()
        {
            var ledger = new BloodFXGibLedger();
            Assert(!ledger.IsBodyGibbed(Slot), "An unknown slot was gibbed.");
            Assert(!ledger.IsBodyGibbed(-1) && !ledger.IsBodyGibbed(ledger.SlotCapacity)
                && !ledger.IsBodyGibbed(BloodFXGibLedger.MaxSlots), "An out-of-range slot was gibbed.");
            ledger.RecordDeath(Slot, Blast, Owner, 10.0, Place(), bodyKept: true);
            Assert(!ledger.IsBodyGibbed(Slot), "An ordinary death was gibbed.");
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(10.1)), BloodFXGibClaimVerdict.BodyMismatch, "A mismatched Full claim");
            Assert(!ledger.IsBodyGibbed(Slot), "A refused claim marked the body gibbed.");

            foreach (bool bodyKept in new[] { true, false })
            {
                ledger.InvalidateSlot(Slot);
                ledger.RecordDeath(Slot, Blast, Owner, 20.0, Place(), bodyKept);
                AssertVerdict(ledger.Submit(Owner, KindClaimAt(BloodFXGibKind.Spill), Check(20.1)),
                    BloodFXGibClaimVerdict.Accepted, "The Spill claim");
                Assert(!ledger.IsBodyGibbed(Slot), $"Spill marked the body gibbed (body kept: {bodyKept}).");
            }
        }

        private static void BodyGibbedInvalidationAndFreshDeath()
        {
            var ledger = new BloodFXGibLedger();
            AcceptAt(ledger, Slot, 10.0, 60f);
            AcceptAt(ledger, Slot + 1, 10.0, 60f);
            Assert(ledger.IsBodyGibbed(Slot) && ledger.IsBodyGibbed(Slot + 1), "The certified deaths were not gibbed.");

            ledger.InvalidateSlot(Slot);
            Assert(!ledger.IsBodyGibbed(Slot), "The revived slot kept its gib.");
            Assert(ledger.IsBodyGibbed(Slot + 1), "Reviving one slot forgot another slot's gib.");
            ledger.RecordDeath(Slot, Blast, Owner, 10.2, Place(), bodyKept: true);
            Assert(!ledger.IsBodyGibbed(Slot), "An ordinary death after revival inherited the old gib.");
            Assert(ledger.IsBodyGibbed(Slot + 1), "Recording another death forgot the other slot's gib.");

            ledger.Clear();
            Assert(!ledger.IsBodyGibbed(Slot) && !ledger.IsBodyGibbed(Slot + 1), "Round clear retained a gib.");
            ledger.RecordDeath(Slot + 1, Blast, Owner, 10.3, Place(), bodyKept: true);
            Assert(!ledger.IsBodyGibbed(Slot + 1), "An ordinary death in the next round inherited a gib.");
        }

        private static void BodyGibbedOwnerInvalidation()
        {
            var ledger = new BloodFXGibLedger();
            AcceptAt(ledger, Slot, 10.0, 60f);
            ledger.RecordDeath(Slot + 1, Blast, Other, 10.0, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Other, Claim(slot: Slot + 1), Check(10.1)), BloodFXGibClaimVerdict.Accepted, "The other owner's claim");
            Assert(ledger.IsBodyGibbed(Slot) && ledger.IsBodyGibbed(Slot + 1), "The owners' certified deaths were not gibbed.");

            ledger.InvalidateOwner(Owner);
            Assert(!ledger.IsBodyGibbed(Slot), "A disconnected owner's gib survived invalidation.");
            Assert(ledger.IsBodyGibbed(Slot + 1), "Invalidating one owner forgot another owner's gib.");
            ledger.RecordDeath(Slot, Blast, Other, 10.2, Place(), bodyKept: true);
            Assert(!ledger.IsBodyGibbed(Slot), "A reassigned slot inherited its previous owner's gib.");
        }

        private static void BodyGibbedFreshRecordReplacesKind()
        {
            var ledger = new BloodFXGibLedger();
            AcceptAt(ledger, Slot, 10.0, 60f);
            Assert(ledger.IsBodyGibbed(Slot), "The certified death was not gibbed.");

            ledger.RecordDeath(Slot, Blast, Owner, 10.1 + BloodFXGibLedger.ClaimWindowSeconds, Place(), bodyKept: true);
            Assert(!ledger.IsBodyGibbed(Slot), "A fresh ordinary death inherited the previous claimed kind.");
            AssertVerdict(ledger.Submit(Owner, KindClaimAt(BloodFXGibKind.Spill), Check(10.2 + BloodFXGibLedger.ClaimWindowSeconds)),
                BloodFXGibClaimVerdict.Accepted, "The new death's Spill claim");
            Assert(!ledger.IsBodyGibbed(Slot), "The new Spill inherited the old Full gib.");
        }

        private static void BodyGibbedHeldClaimCertification()
        {
            var ledger = new BloodFXGibLedger();
            AssertVerdict(ledger.Submit(Owner, KindClaimAt(BloodFXGibKind.Tear), Check(10.0)), BloodFXGibClaimVerdict.Held, "The early Tear claim");
            Assert(!ledger.IsBodyGibbed(Slot), "An uncertified held claim marked the slot gibbed.");
            ledger.RecordDeath(Slot, Blast, Owner, 10.1, Place(), bodyKept: true);
            Assert(!ledger.IsBodyGibbed(Slot), "A pending death marked the slot gibbed before resolving the claim.");
            AssertVerdict(ledger.ResolveHeld(Slot, Check(10.2)), BloodFXGibClaimVerdict.Accepted, "The held Tear claim");
            Assert(ledger.IsBodyGibbed(Slot), "The certified held Tear claim did not mark the slot gibbed.");
        }

        private static void RepeatedRecordKeepsClaim()
        {
            // The same death recorded twice (send and execute stage with the stage unreadable): the
            // second record must not turn the claimed death back into a pending one.
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 10.0, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(10.1)), BloodFXGibClaimVerdict.Accepted, "The first claim");

            ledger.RecordDeath(Slot, Blast, Owner, 10.2, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(10.3)), BloodFXGibClaimVerdict.AlreadyClaimed,
                "A duplicate claim after the death was recorded again");
            Assert(ledger.LastDeathId == 1u, $"A re-recorded death issued a second deathId (last {ledger.LastDeathId}).");

            // Past the claim window it is a new death of the slot, and its claim is honoured.
            ledger.RecordDeath(Slot, Blast, Owner, 20.5, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(20.6)), BloodFXGibClaimVerdict.Accepted,
                "The claim for a death recorded after the window");
        }

        private static void HeldClaimAcceptedByRecord()
        {
            var ledger = new BloodFXGibLedger();
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(20.0)), BloodFXGibClaimVerdict.Held, "The early claim");

            ledger.RecordDeath(Slot, Blast, Owner, 20.4, Place(), bodyKept: false);
            Assert(ledger.TryGetHeldSender(Slot, out ulong sender) && sender == Owner, "The held claim lost its sender.");
            BloodFXGibClaimResult result = ledger.ResolveHeld(Slot, Check(20.4));
            AssertVerdict(result, BloodFXGibClaimVerdict.Accepted, "The held claim once its death arrived");
            Assert(result.Outcome.DeathId == 1u, "The held claim's outcome has no deathId.");
            Assert(!ledger.TryGetHeldSender(Slot, out _), "The resolved claim is still held.");
        }

        private static void HeldClaimExpires()
        {
            var ledger = new BloodFXGibLedger();
            ledger.Submit(Owner, Claim(), Check(30.0));
            Assert(ledger.ExpireHeld(31.9, null) == 0, "A claim expired before 2 s.");

            var expired = new List<int>();
            Assert(ledger.ExpireHeld(32.1, expired) == 1, "A claim held past 2 s did not expire.");
            AssertSequence(expired, new[] { Slot }, "The expired slot was not reported.");

            ledger.RecordDeath(Slot, Blast, Owner, 32.2, Place(), bodyKept: false);
            Assert(!ledger.TryGetHeldSender(Slot, out _), "A late death found the expired claim.");

            // The record arrives late and the tick has not run yet: the hold still lapses.
            var late = new BloodFXGibLedger();
            late.Submit(Owner, Claim(), Check(40.0));
            late.RecordDeath(Slot, Blast, Owner, 42.5, Place(), bodyKept: false);
            AssertVerdict(late.ResolveHeld(Slot, Check(42.5)), BloodFXGibClaimVerdict.HoldExpired, "A claim held 2.5 s");
            Assert(late.LastDeathId == 0u, "A lapsed hold produced an outcome.");
        }

        private static void SecondHoldRefused()
        {
            var ledger = new BloodFXGibLedger();
            ledger.Submit(Owner, Claim(), Check(60.0));
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(60.5)), BloodFXGibClaimVerdict.HoldOccupied, "A second early claim");
            Assert(ledger.TryGetHeldSender(Slot, out ulong sender) && sender == Owner, "The first held claim was replaced.");
        }

        private static void WindowExpiryRefused()
        {
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 0.0, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(10.01)), BloodFXGibClaimVerdict.WindowExpired, "A claim 10.01 s after the death");

            ledger.RecordDeath(2, Blast, Owner, 0.0, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(slot: 2), Check(9.9)), BloodFXGibClaimVerdict.Accepted, "A claim 9.9 s after the death");

            ledger.RecordDeath(3, Blast, Owner, 0.0, Place(), bodyKept: false);
            ledger.ExpireRecords(10.5);
            Assert(!ledger.HasRecord(3), "A record past the window survived the expiry sweep.");
        }

        private static void RevivedSlotRefused()
        {
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 5.0, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(5.2, slotIsDead: false)), BloodFXGibClaimVerdict.SlotAlive,
                "A claim for a slot alive again");
            Assert(!ledger.HasRecord(Slot), "An alive slot kept its record.");

            // ReviveDeadPlayers reaches the ledger as a round clear.
            var revived = new BloodFXGibLedger();
            revived.RecordDeath(Slot, Blast, Owner, 5.0, Place(), bodyKept: false);
            revived.Clear();
            AssertVerdict(revived.Submit(Owner, Claim(), Check(5.2)), BloodFXGibClaimVerdict.Held, "A claim after the revive");
            revived.ExpireHeld(7.5, null);
            Assert(revived.LastDeathId == 0u, "A claim after the revive produced an outcome.");
        }

        private static void DisconnectVoidsRecord()
        {
            var byClient = new BloodFXGibLedger();
            byClient.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: false);
            byClient.InvalidateOwner(Owner);
            Assert(!byClient.HasRecord(Slot), "ClientLeft kept the leaver's record.");
            AssertVerdict(byClient.Submit(Owner, Claim(), Check(1.2)), BloodFXGibClaimVerdict.Held, "A claim after ClientLeft");
            byClient.InvalidateOwner(Owner);
            Assert(!byClient.TryGetHeldSender(Slot, out _), "ClientLeft kept the leaver's held claim.");

            var bySlot = new BloodFXGibLedger();
            bySlot.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: false);
            bySlot.Submit(Owner, Claim(slot: 2), Check(1.1));
            bySlot.InvalidateSlot(Slot);
            Assert(!bySlot.HasRecord(Slot), "OnPlayerDC kept the slot's record.");
            Assert(bySlot.TryGetHeldSender(2, out _), "OnPlayerDC for one slot dropped another slot's claim.");
        }

        private static void ReassignedSlotRefused()
        {
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: false);

            // The slot was handed to client 7 before its claim: the death was not 7's.
            AssertVerdict(ledger.Submit(Other, Claim(), Check(1.5)), BloodFXGibClaimVerdict.NotSlotOwner, "The new occupant's claim");

            // OnClientConnect voids the slot, so even the old owner's late claim finds nothing.
            ledger.InvalidateSlot(Slot);
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(1.6)), BloodFXGibClaimVerdict.Held, "The old owner's claim after reassignment");
            ledger.ExpireHeld(4.0, null);
            Assert(ledger.LastDeathId == 0u, "A reassigned slot produced an outcome.");
        }

        private static void StaleEpochHonoured()
        {
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: false);
            BloodFXGibClaimResult stale = ledger.Submit(Owner, Claim(epoch: 3), Check(1.1, epoch: 5));
            AssertVerdict(stale, BloodFXGibClaimVerdict.Accepted, "A claim under an older epoch");
            Assert(stale.StaleEpoch, "A claim under an older epoch was not flagged.");

            ledger.RecordDeath(2, Blast, Owner, 1.0, Place(), bodyKept: false);
            BloodFXGibClaimResult current = ledger.Submit(Owner, Claim(slot: 2, epoch: 5), Check(1.2, epoch: 5));
            Assert(current.Accepted && !current.StaleEpoch, "A claim under the current epoch was flagged stale.");
        }

        private static void CauseMismatchKeepsRecord()
        {
            var ledger = new BloodFXGibLedger();
            ledger.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: false);
            AssertVerdict(ledger.Submit(Owner, Claim(cause: Gunshots), Check(1.1)), BloodFXGibClaimVerdict.CauseMismatch,
                "A claim naming another cause");
            AssertVerdict(ledger.Submit(Owner, Claim(), Check(1.2)), BloodFXGibClaimVerdict.Accepted, "The matching claim after a mismatch");
        }

        private static void OutcomePositionRule()
        {
            var place = new BloodFXGibVec3(10f, 0f, 10f);
            var near = new BloodFXGibVec3(16f, 0f, 16f);
            var far = new BloodFXGibVec3(18f, 0f, 18f);
            var ledger = new BloodFXGibLedger();

            ledger.RecordDeath(Slot, Blast, Owner, 1.0, place, bodyKept: false);
            BloodFXGibOutcome kept = ledger.Submit(
                Owner, Claim(position: near, velocity: new BloodFXGibVec3(0f, 0f, 160f)), Check(1.1, survivorMax: 5, chunkMax: 9)).Outcome;
            AssertClose(kept.Position, near, "A claim 8.5 m from the place of death lost its position.");
            Assert(Math.Abs(kept.Velocity.Magnitude - BloodFXGibClaim.MaxBodySpeed) < 0.001f,
                $"A 160 m/s body velocity reached the outcome as {kept.Velocity.Magnitude} m/s.");
            Assert(kept.Yaw == 90f && kept.SuitId == 4 && kept.LifetimeSeconds == 60f && kept.Seed == 7u
                   && kept.SurvivorMax == 5 && kept.ChunkMax == 9,
                "The outcome did not carry the claim's yaw and suit and the check's lifetime, seed and piece maxima.");

            ledger.RecordDeath(2, Blast, Owner, 1.0, place, bodyKept: false);
            BloodFXGibOutcome replaced = ledger.Submit(Owner, Claim(slot: 2, position: far), Check(1.2)).Outcome;
            AssertClose(replaced.Position, place, "A claim 11.3 m from the place of death kept its position.");
        }

        // ------------------------------------------------------------------ deathIds

        private static void DeathIdsMonotonic()
        {
            var ledger = new BloodFXGibLedger();
            uint previous = 0u;
            for (int round = 0; round < 3; round++)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    ledger.RecordDeath(slot, Blast, Owner, 1.0, Place(), bodyKept: false);
                    BloodFXGibClaimResult result = ledger.Submit(Owner, Claim(slot: slot), Check(1.1));
                    Assert(result.Accepted, $"Round {round} slot {slot} was not accepted.");
                    Assert(result.Outcome.DeathId > previous, $"deathId {result.Outcome.DeathId} did not rise past {previous}.");
                    previous = result.Outcome.DeathId;
                }

                ledger.Clear();
            }

            Assert(previous == 12u, $"Twelve deaths ended on deathId {previous}.");
        }

        private static void ActiveOutcomesBounded()
        {
            var ledger = new BloodFXGibLedger();
            for (int i = 0; i < 10; i++)
            {
                ledger.RecordDeath(i, Blast, Owner, i, Place(), bodyKept: false);
                ledger.Submit(Owner, Claim(slot: i), Check(i));
            }

            Assert(ledger.ActiveCount == BloodFXGibLedger.MaxActiveOutcomes, $"{ledger.ActiveCount} outcomes are active, expected 8.");
            var snapshot = new BloodFXGibSnapshot();
            ledger.CollectLive(10.0, snapshot);
            Assert(snapshot.Count == 8 && snapshot[0].DeathId == 3u && snapshot[7].DeathId == 10u,
                "The active list did not keep the newest eight, oldest first.");
        }

        // ------------------------------------------------------------------ dedupe

        private static void DedupeShowsOnce()
        {
            var seen = new BloodFXGibDedupe();
            Assert(seen.TryAdd(4u), "A new deathId was refused.");
            Assert(!seen.TryAdd(4u), "A repeated deathId was shown twice.");
            Assert(!seen.TryAdd(0u), "deathId 0 was accepted.");

            seen.Clear();
            Assert(seen.TryAdd(4u), "A deathId was still remembered after a clear (a new host session reuses ids).");
        }

        private static void DedupeIsBounded()
        {
            var seen = new BloodFXGibDedupe();
            for (uint id = 1u; id <= BloodFXGibDedupe.Capacity + 1; id++)
                seen.TryAdd(id);

            Assert(seen.Count == BloodFXGibDedupe.Capacity, $"The dedupe grew to {seen.Count}.");
            Assert(!seen.Contains(1u), "The oldest deathId was kept past capacity.");
            Assert(seen.Contains(2u) && seen.Contains(BloodFXGibDedupe.Capacity + 1), "A recent deathId was forgotten.");
        }

        // ------------------------------------------------------------------ layout

        private static void LayoutIsDeterministic()
        {
            int[] counts = { 1, 2, 1, 1, 1, 3, 2, 1 };
            int[][] maxima = { new[] { 4, 12 }, new[] { 1, 1 }, new[] { 6, 7 }, new[] { 0, 12 } };
            var first = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            var second = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            foreach (int[] max in maxima)
            {
                for (uint seed = 0u; seed < 200u; seed++)
                {
                    int a = BloodFXGibLayout.Select(seed, counts, max[0], max[1], first);
                    int b = BloodFXGibLayout.Select(seed, counts, max[0], max[1], second);
                    Assert(a == b, $"Seed {seed} at {max[0]}/{max[1]} laid out {a} then {b} pieces.");
                    for (int i = 0; i < a; i++)
                        Assert(SameSpec(first[i], second[i]), $"Seed {seed} at {max[0]}/{max[1]} piece {i} differed between two layouts.");
                }
            }

            int distinct = 0;
            BloodFXGibLayout.Select(1u, counts, 4, 12, first);
            BloodFXGibLayout.Select(2u, counts, 4, 12, second);
            for (int i = 0; i < BloodFXGibCounts.MinFor(4); i++)
            {
                if (!SameSpec(first[i], second[i]))
                    distinct++;
            }

            Assert(distinct > 0, "Neighbouring seeds laid out identical pieces.");
        }

        private static void LayoutStaysInBounds()
        {
            int[] counts = { 2, 1, 1, 3, 1, 4, 2, 1 };
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            for (uint seed = 0u; seed < 2000u; seed++)
            {
                int count = BloodFXGibLayout.Select(
                    seed * 2654435761u, counts, BloodFXGibCounts.DefaultMaxSurvivors, BloodFXGibCounts.DefaultMaxChunks, pieces);
                int survivors = 0;
                int chunks = 0;
                var drawn = new HashSet<BloodFXGibCategory>();
                for (int i = 0; i < count; i++)
                {
                    BloodFXGibPieceSpec piece = pieces[i];
                    Assert(piece.Variant >= 0 && piece.Variant < counts[(int)piece.Category],
                        $"Seed {seed}: variant {piece.Variant} of {piece.Category} has no prefab.");
                    Assert(piece.Velocity.Y > 0f, $"Seed {seed}: a piece was not launched upward.");
                    Assert(piece.Velocity.Magnitude <= BloodFXGibLayout.MaxLaunchSpeed + 0.001f,
                        $"Seed {seed}: launch speed {piece.Velocity.Magnitude} is past the bound.");

                    BloodFXGibVec3 anchor = BloodFXGibLayout.AnchorOf(piece.Category);
                    if (piece.Category == BloodFXGibCategory.Chunk)
                    {
                        chunks++;
                        Assert(Math.Abs(piece.Offset.Y - BloodFXGibLayout.ChunkHeight) <= BloodFXGibLayout.ChunkVerticalSpread + 0.001f,
                            $"Seed {seed}: a chunk spawned at {piece.Offset.Y} m.");
                    }
                    else
                    {
                        survivors++;
                        Assert(drawn.Add(piece.Category), $"Seed {seed}: {piece.Category} was drawn twice.");
                        Assert(BloodFXGibVec3.Distance(piece.Offset, anchor) <= BloodFXGibLayout.AnchorJitter * 1.8f,
                            $"Seed {seed}: {piece.Category} spawned {piece.Offset}, far from its anchor {anchor}.");
                        Assert(anchor.X == 0f || Math.Sign(piece.Velocity.X) == Math.Sign(anchor.X),
                            $"Seed {seed}: {piece.Category} flew to the other side.");
                        Assert(chunks == 0, $"Seed {seed}: a survivor came after a chunk.");
                    }
                }

                Assert(survivors >= 3 && survivors <= 6, $"Seed {seed}: {survivors} survivors at the default maximum 6.");
                Assert(chunks >= 7 && chunks <= 14, $"Seed {seed}: {chunks} chunks at the default maximum 14.");
            }

            // The trunk anchors sit on the body between the legs and the head: pelvis at the top of
            // the legs, torso above it and below the head.
            float pelvis = BloodFXGibLayout.AnchorOf(BloodFXGibCategory.Pelvis).Y;
            float torso = BloodFXGibLayout.AnchorOf(BloodFXGibCategory.Torso).Y;
            Assert(pelvis > BloodFXGibLayout.LegHeight && pelvis < torso && torso < BloodFXGibLayout.HeadHeight,
                $"Trunk anchors out of body order: pelvis {pelvis} m, torso {torso} m.");
        }

        private static void LayoutSkipsMissingCategories()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            for (uint seed = 0u; seed < 300u; seed++)
            {
                int count = BloodFXGibLayout.Select(seed, new[] { 1, 1, 0, 1, 1, 1, 0, 1 }, 6, 12, pieces);
                Assert(CountOf(pieces, count, BloodFXGibCategory.ArmRight) == 0 && CountOf(pieces, count, BloodFXGibCategory.Torso) == 0,
                    $"Seed {seed}: a category without prefabs was drawn.");

                count = BloodFXGibLayout.Select(seed, new[] { 1, 0, 0, 1, 0, 2, 0, 0 }, 4, 12, pieces);
                Assert(CountOf(pieces, count, BloodFXGibCategory.LegLeft) == 1 && Survivors(pieces, count) == 1,
                    $"Seed {seed}: one available limb did not give exactly that one survivor.");

                count = BloodFXGibLayout.Select(seed, new[] { 1, 1, 1, 1, 1, 0, 1, 1 }, 4, 12, pieces);
                Assert(CountOf(pieces, count, BloodFXGibCategory.Chunk) == 0, $"Seed {seed}: a chunk was drawn without chunk prefabs.");

                Assert(BloodFXGibLayout.Select(seed, new int[BloodFXGibLayout.CategoryCount], 6, 12, pieces) == 0,
                    $"Seed {seed}: an empty kit laid out pieces.");
            }
        }

        private static void InheritedVelocityIsClamped()
        {
            BloodFXGibVec3 slow = BloodFXGibLayout.InheritedVelocity(new BloodFXGibVec3(0f, 0f, 10f));
            AssertClose(slow, new BloodFXGibVec3(0f, 0f, 3.5f), "A 10 m/s body did not pass on 35%.");

            BloodFXGibVec3 fast = BloodFXGibLayout.InheritedVelocity(new BloodFXGibVec3(0f, 160f, 0f));
            Assert(Math.Abs(fast.Magnitude - BloodFXGibLayout.MaxInheritedSpeed) < 0.001f, $"A 160 m/s body passed on {fast.Magnitude} m/s.");

            BloodFXGibVec3 broken = BloodFXGibLayout.InheritedVelocity(new BloodFXGibVec3(float.NaN, 0f, 0f));
            AssertClose(broken, default, "A NaN body velocity was passed on.");
        }

        private static readonly BloodFXGibCategory[] AllowedSurvivors =
        {
            BloodFXGibCategory.ArmLeft, BloodFXGibCategory.ArmRight, BloodFXGibCategory.LegLeft,
            BloodFXGibCategory.LegRight, BloodFXGibCategory.Torso, BloodFXGibCategory.Pelvis
        };

        private static void HeadNeverDrawn()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            int[][] kits = { new[] { 3, 1, 1, 1, 1, 2, 1, 1 }, new[] { 2, 0, 0, 0, 0, 1, 0, 0 }, new[] { 1, 1, 0, 0, 0, 0, 0, 0 } };
            foreach (int[] kit in kits)
            {
                for (uint seed = 0u; seed < 3000u; seed++)
                {
                    int count = BloodFXGibLayout.Select(seed * 2246822519u, kit, 6, 12, pieces);
                    Assert(CountOf(pieces, count, BloodFXGibCategory.Head) == 0, $"Seed {seed}: the head was drawn as a loose piece.");
                }
            }
        }

        private static void SurvivorsFromAllowedCategories()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            var kitRandom = new Random(1301);
            var counts = new int[BloodFXGibLayout.CategoryCount];
            for (uint seed = 0u; seed < 3000u; seed++)
            {
                for (int c = 0; c < counts.Length; c++)
                    counts[c] = kitRandom.Next(0, 3);

                int count = BloodFXGibLayout.Select(seed, counts, 6, 12, pieces);
                var drawn = new HashSet<BloodFXGibCategory>();
                for (int i = 0; i < count; i++)
                {
                    BloodFXGibPieceSpec piece = pieces[i];
                    if (piece.Category == BloodFXGibCategory.Chunk)
                        continue;

                    Assert(Array.IndexOf(AllowedSurvivors, piece.Category) >= 0, $"Seed {seed}: {piece.Category} was drawn as a survivor.");
                    Assert(counts[(int)piece.Category] > 0, $"Seed {seed}: {piece.Category} was drawn without prefabs.");
                    Assert(piece.Variant < counts[(int)piece.Category], $"Seed {seed}: {piece.Category} variant {piece.Variant} has no prefab.");
                    Assert(drawn.Add(piece.Category), $"Seed {seed}: {piece.Category} was drawn twice.");
                }
            }
        }

        private static void CountsFollowMaxima()
        {
            // A kit with every survivor category and chunks, so only the maxima bound the draw.
            int[] kit = { 1, 1, 1, 1, 1, 3, 1, 1 };
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];

            // (requested maximum, fewest expected, most expected): boundaries, defaults, past the caps.
            (int Max, int Low, int High)[] survivorCases = { (0, 0, 0), (1, 1, 1), (2, 1, 2), (3, 2, 3), (4, 2, 4), (5, 3, 5), (6, 3, 6), (7, 3, 6), (200, 3, 6), (-2, 0, 0) };
            (int Max, int Low, int High)[] chunkCases = { (0, 0, 0), (1, 1, 1), (6, 3, 6), (11, 6, 11), (12, 6, 12), (14, 7, 14), (16, 8, 16), (17, 8, 16), (255, 8, 16), (-1, 0, 0) };
            foreach ((int sMax, int sLow, int sHigh) in survivorCases)
            {
                foreach ((int cMax, int cLow, int cHigh) in chunkCases)
                {
                    var survivorsSeen = new HashSet<int>();
                    var chunksSeen = new HashSet<int>();
                    for (uint seed = 0u; seed < 600u; seed++)
                    {
                        int count = BloodFXGibLayout.Select(seed, kit, sMax, cMax, pieces);
                        int chunks = CountOf(pieces, count, BloodFXGibCategory.Chunk);
                        int survivors = count - chunks;
                        Assert(survivors >= sLow && survivors <= sHigh,
                            $"Seed {seed} at maxima {sMax}/{cMax}: {survivors} survivors, expected {sLow}-{sHigh}.");
                        Assert(chunks >= cLow && chunks <= cHigh,
                            $"Seed {seed} at maxima {sMax}/{cMax}: {chunks} chunks, expected {cLow}-{cHigh}.");
                        survivorsSeen.Add(survivors);
                        chunksSeen.Add(chunks);
                    }

                    Assert(survivorsSeen.Count == sHigh - sLow + 1, $"Maxima {sMax}/{cMax} never drew some survivor counts in {sLow}-{sHigh}.");
                    Assert(chunksSeen.Count == cHigh - cLow + 1, $"Maxima {sMax}/{cMax} never drew some chunk counts in {cLow}-{cHigh}.");
                }
            }

            // Fewer survivor categories than the draw gives fewer survivors, never a repeat.
            int[] twoLimbs = { 1, 1, 0, 0, 1, 1, 0, 0 };
            for (uint seed = 0u; seed < 300u; seed++)
            {
                int count = BloodFXGibLayout.Select(seed, twoLimbs, 6, 0, pieces);
                Assert(count == 2, $"Seed {seed}: two available categories at maximum 6 laid out {count} survivors.");
            }
        }

        private static void TorsoAndPelvisFollowPrefabs()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            int[] without = { 1, 1, 1, 1, 1, 2, 0, 0 };
            int[] with = { 1, 1, 1, 1, 1, 2, 2, 1 };
            int torso = 0;
            int pelvis = 0;
            int neither = 0;
            for (uint seed = 0u; seed < 1000u; seed++)
            {
                int count = BloodFXGibLayout.Select(seed, without, 6, 12, pieces);
                Assert(CountOf(pieces, count, BloodFXGibCategory.Torso) == 0 && CountOf(pieces, count, BloodFXGibCategory.Pelvis) == 0,
                    $"Seed {seed}: a trunk piece was drawn from a bundle without torso or pelvis prefabs.");

                count = BloodFXGibLayout.Select(seed, with, BloodFXGibCounts.DefaultMaxSurvivors, BloodFXGibCounts.DefaultMaxChunks, pieces);
                int t = CountOf(pieces, count, BloodFXGibCategory.Torso);
                int p = CountOf(pieces, count, BloodFXGibCategory.Pelvis);
                torso += t;
                pelvis += p;
                if (t == 0 && p == 0)
                    neither++;
            }

            Assert(torso > 100 && pelvis > 100, $"Torso drawn {torso} and pelvis {pelvis} times in 1000 deaths with their prefabs.");
            Assert(neither > 0, "Torso or pelvis was drawn in every death: the trunk pieces are not part of the random draw.");
        }

        private static void ChunkVariantsSpread()
        {
            const int variants = 8;
            int[] kit = { 1, 1, 1, 1, 1, variants, 1, 1 };
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            var hits = new int[variants];
            int total = 0;
            for (uint seed = 0u; seed < 1000u; seed++)
            {
                int count = BloodFXGibLayout.Select(seed, kit, BloodFXGibCounts.DefaultMaxSurvivors, BloodFXGibCounts.DefaultMaxChunks, pieces);
                for (int i = 0; i < count; i++)
                {
                    if (pieces[i].Category != BloodFXGibCategory.Chunk)
                        continue;

                    hits[pieces[i].Variant]++;
                    total++;
                }
            }

            double fair = (double)total / variants;
            for (int v = 0; v < variants; v++)
                Assert(hits[v] > fair * 0.7 && hits[v] < fair * 1.3, $"Chunk variant {v} drawn {hits[v]} times, fair share {fair:F0}.");
        }

        private static void BlastCountsTakeTheTop()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];

            // (kit, survivor kinds it has): every kind, and only left arm, left leg and torso.
            (int[] Kit, int Kinds)[] kits = { (new[] { 1, 1, 1, 1, 1, 3, 1, 1 }, 6), (new[] { 1, 1, 0, 1, 0, 2, 1, 0 }, 3) };

            // (survivor maximum, chunk maximum, fewest blast chunks, most blast chunks).
            (int S, int C, int Low, int High)[] maxima = { (4, 12, 9, 12), (5, 14, 11, 14), (6, 16, 12, 16), (6, 1, 1, 1), (0, 0, 0, 0) };
            foreach ((int[] kit, int kinds) in kits)
            {
                foreach ((int sMax, int cMax, int low, int high) in maxima)
                {
                    int expected = Math.Min(kinds, sMax);
                    var chunksSeen = new HashSet<int>();
                    for (uint seed = 0u; seed < 600u; seed++)
                    {
                        int count = BloodFXGibLayout.Select(seed * 2654435761u, kit, sMax, cMax, pieces, blast: true);
                        int chunks = CountOf(pieces, count, BloodFXGibCategory.Chunk);
                        int survivors = count - chunks;
                        Assert(survivors == expected,
                            $"Seed {seed}, {kinds} survivor kinds at maxima {sMax}/{cMax}: a blast laid out {survivors} survivors, expected {expected}.");
                        Assert(chunks >= low && chunks <= high,
                            $"Seed {seed}, {kinds} survivor kinds at maxima {sMax}/{cMax}: a blast laid out {chunks} chunks, expected {low}-{high}.");

                        var drawn = new HashSet<BloodFXGibCategory>();
                        for (int i = 0; i < survivors; i++)
                        {
                            Assert(kit[(int)pieces[i].Category] > 0 && drawn.Add(pieces[i].Category),
                                $"Seed {seed}: a blast drew {pieces[i].Category} without prefabs or twice.");
                        }

                        chunksSeen.Add(chunks);
                    }

                    Assert(chunksSeen.Count == high - low + 1,
                        $"{kinds} survivor kinds at maxima {sMax}/{cMax}: a blast never drew some chunk counts in {low}-{high}, the top included.");
                }
            }
        }

        private static void NonBlastDrawStaysInRange()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];

            // (kit, survivor kinds it has): every kind, and only left arm, left leg and torso.
            (int[] Kit, int Kinds)[] kits = { (new[] { 1, 1, 1, 1, 1, 3, 1, 1 }, 6), (new[] { 1, 1, 0, 1, 0, 2, 1, 0 }, 3) };

            // (survivor maximum, chunk maximum, survivor range, chunk range) of a non-blast death.
            (int S, int C, int SLow, int SHigh, int CLow, int CHigh)[] maxima =
            {
                (4, 12, 2, 4, 6, 12), (5, 14, 3, 5, 7, 14), (6, 16, 3, 6, 8, 16), (6, 1, 3, 6, 1, 1), (0, 0, 0, 0, 0, 0)
            };
            foreach ((int[] kit, int kinds) in kits)
            {
                foreach ((int sMax, int cMax, int sLow, int sHigh, int cLow, int cHigh) in maxima)
                {
                    int fewest = Math.Min(kinds, sLow);
                    int most = Math.Min(kinds, sHigh);
                    var survivorsSeen = new HashSet<int>();
                    var chunksSeen = new HashSet<int>();
                    for (uint seed = 0u; seed < 600u; seed++)
                    {
                        int count = BloodFXGibLayout.Select(seed, kit, sMax, cMax, pieces, blast: false);
                        int chunks = CountOf(pieces, count, BloodFXGibCategory.Chunk);
                        int survivors = count - chunks;
                        Assert(survivors >= fewest && survivors <= most,
                            $"Seed {seed}, {kinds} survivor kinds at {sMax}/{cMax}: a non-blast death laid out {survivors} survivors, expected {fewest}-{most}.");
                        Assert(chunks >= cLow && chunks <= cHigh,
                            $"Seed {seed}, {kinds} survivor kinds at {sMax}/{cMax}: a non-blast death laid out {chunks} chunks, expected {cLow}-{cHigh}.");
                        survivorsSeen.Add(survivors);
                        chunksSeen.Add(chunks);
                    }

                    Assert(survivorsSeen.Count == most - fewest + 1 && chunksSeen.Count == cHigh - cLow + 1,
                        $"{kinds} survivor kinds at {sMax}/{cMax}: a non-blast death no longer draws every count between half the maximum and the maximum.");
                }
            }
        }

        // ------------------------------------------------------------------ blast launch

        /// <summary>Every survivor category and three chunk variants: only the maxima bound the draw.</summary>
        private static readonly int[] BlastKit = { 1, 1, 1, 1, 1, 3, 1, 1 };

        /// <summary>A mine right under the feet: KillPlayer's body velocity points straight up.</summary>
        private static readonly BloodFXGibVec3 Underfoot = new BloodFXGibVec3(0f, BloodFXGibClaim.MaxBodySpeed, 0f);

        private static readonly BloodFXGibVec3[] BlastDirections =
        {
            new BloodFXGibVec3(0f, 20f, 0f),
            new BloodFXGibVec3(-15f, 8f, 0f),
            new BloodFXGibVec3(0f, 12f, -12f),
            new BloodFXGibVec3(6f, 6f, 9f),
            new BloodFXGibVec3(-3f, 18f, 4f)
        };

        private static readonly float[] BlastYaws = { 0f, 37.5f, 90f, 211f };

        private static int LayOutBlast(
            uint seed, float yaw, in BloodFXGibVec3 velocity, int maxSurvivors, BloodFXGibPieceSpec[] pieces, out BloodFXGibVec3 origin)
        {
            int count = BloodFXGibLayout.Select(seed, BlastKit, maxSurvivors, BloodFXGibCounts.DefaultMaxChunks, pieces, blast: true);
            Assert(BloodFXGibBlast.Apply(seed, yaw, velocity, pieces, count, out origin), $"Body velocity {velocity} did not blast.");
            return count;
        }

        private static float Horizontal(in BloodFXGibVec3 value)
        {
            return (float)Math.Sqrt(value.X * value.X + value.Z * value.Z);
        }

        private static void BlastFliesAwayFromOrigin()
        {
            float minCos = (float)Math.Cos(BloodFXGibBlast.MaxScatterDegrees * Math.PI / 180.0) - 0.001f;
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            int radial = 0;
            foreach (BloodFXGibVec3 velocity in BlastDirections)
            {
                foreach (float yaw in BlastYaws)
                {
                    for (uint seed = 0u; seed < 300u; seed++)
                    {
                        int count = LayOutBlast(seed, yaw, velocity, 6, pieces, out BloodFXGibVec3 origin);
                        for (int i = 0; i < count; i++)
                        {
                            BloodFXGibPieceSpec piece = pieces[i];
                            Assert(piece.Velocity.Y > 0f, $"Seed {seed}, blast {velocity}: {piece.Category} was not launched upward.");

                            float dx = piece.Offset.X - origin.X;
                            float dz = piece.Offset.Z - origin.Z;
                            float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                            if (distance < BloodFXGibBlast.MinHeadingRadius)
                                continue;

                            radial++;
                            float speed = Horizontal(piece.Velocity);
                            float cos = (piece.Velocity.X * dx + piece.Velocity.Z * dz) / (speed * distance);
                            Assert(speed > 0f && cos >= minCos,
                                $"Seed {seed}, blast {velocity}, yaw {yaw}: {piece.Category} at {piece.Offset} flew {piece.Velocity}, "
                                + $"not out of the origin {origin} (cos {cos}).");
                        }
                    }
                }
            }

            Assert(radial > 50000, $"Only {radial} pieces sat off the vertical through the origin.");
        }

        private static void MineUnderfootOriginAtFeet()
        {
            foreach (float yaw in BlastYaws)
            {
                BloodFXGibVec3 origin = BloodFXGibBlast.Origin(BloodFXGibBlast.ToBodyFrame(Underfoot, yaw));
                Assert(Math.Abs(origin.X) < 0.001f && Math.Abs(origin.Y) < 0.05f && Math.Abs(origin.Z) < 0.001f,
                    $"A mine straight under the feet put the origin at {origin} (yaw {yaw}), not at the feet.");
                Assert(origin.Y < BloodFXGibLayout.PelvisHeight, $"A mine underfoot put the origin at {origin.Y} m, above the pelvis.");

                // The mine a little in front of the feet: the blast goes up and back, the origin
                // stays low and moves forward, to the mine.
                BloodFXGibVec3 world = BloodFXGibBlast.FromBodyFrame(new BloodFXGibVec3(0f, 18f, -5f), yaw);
                BloodFXGibVec3 front = BloodFXGibBlast.Origin(BloodFXGibBlast.ToBodyFrame(world, yaw));
                Assert(front.Y < BloodFXGibLayout.PelvisHeight && front.Z > 0.1f && Math.Abs(front.X) < 0.001f,
                    $"A mine just in front of the feet put the origin at {front} (yaw {yaw}).");
            }
        }

        private static void MineUnderfootSpreadsHeadings()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            foreach (float yaw in new[] { 0f, 133f })
            {
                for (uint seed = 0u; seed < 500u; seed++)
                {
                    int count = LayOutBlast(seed, yaw, Underfoot, BloodFXGibCounts.DefaultMaxSurvivors, pieces, out _);
                    double widest = 0.0;
                    for (int a = 0; a < count; a++)
                    {
                        for (int b = a + 1; b < count; b++)
                        {
                            double ha = Math.Atan2(pieces[a].Velocity.X, pieces[a].Velocity.Z);
                            double hb = Math.Atan2(pieces[b].Velocity.X, pieces[b].Velocity.Z);
                            double gap = Math.Abs(ha - hb) * 180.0 / Math.PI;
                            widest = Math.Max(widest, gap > 180.0 ? 360.0 - gap : gap);
                        }
                    }

                    Assert(widest >= 90.0, $"Seed {seed}, yaw {yaw}: a mine underfoot spread {count} pieces over only {widest:F0} degrees.");
                }
            }
        }

        private static void SideBlastFliesAwayFromMine()
        {
            // The mine lies to world +X of the feet, so the blast travels to world -X (and up).
            var blast = new BloodFXGibVec3(-16f, 10f, 0f);
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            foreach (float yaw in new[] { 0f, 90f, 180f, 300f })
            {
                for (uint seed = 0u; seed < 500u; seed++)
                {
                    int count = LayOutBlast(seed, yaw, blast, 6, pieces, out BloodFXGibVec3 origin);
                    BloodFXGibVec3 worldOrigin = BloodFXGibBlast.FromBodyFrame(origin, yaw);
                    Assert(worldOrigin.X > 0.5f && Math.Abs(worldOrigin.Z) < 0.001f,
                        $"Seed {seed}, yaw {yaw}: the origin of a blast from world +X sits at {worldOrigin} from the feet.");

                    for (int i = 0; i < count; i++)
                    {
                        BloodFXGibVec3 world = BloodFXGibBlast.FromBodyFrame(pieces[i].Velocity, yaw);
                        Assert(world.X < 0f,
                            $"Seed {seed}, yaw {yaw}: {pieces[i].Category} flew {world} in the world, toward the mine at +X.");
                    }
                }
            }
        }

        private static void BlastSpeedBandsByCategory()
        {
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            double trunk = 0.0;
            double limbs = 0.0;
            double chunks = 0.0;
            int trunkCount = 0;
            int limbCount = 0;
            int chunkCount = 0;
            for (uint seed = 0u; seed < 2000u; seed++)
            {
                int count = LayOutBlast(seed, 0f, Underfoot, 6, pieces, out _);
                for (int i = 0; i < count; i++)
                {
                    float speed = Horizontal(pieces[i].Velocity);
                    switch (pieces[i].Category)
                    {
                        case BloodFXGibCategory.Torso:
                        case BloodFXGibCategory.Pelvis:
                            trunk += speed;
                            trunkCount++;
                            break;
                        case BloodFXGibCategory.Chunk:
                            chunks += speed;
                            chunkCount++;
                            break;
                        default:
                            limbs += speed;
                            limbCount++;
                            break;
                    }
                }
            }

            Assert(trunkCount > 0 && limbCount > 0 && chunkCount > 0, "A category group was never drawn.");
            double trunkMean = trunk / trunkCount;
            double limbMean = limbs / limbCount;
            double chunkMean = chunks / chunkCount;
            Assert(trunkMean < limbMean * 0.8 && limbMean < chunkMean * 0.9,
                $"Mean horizontal launch: trunk {trunkMean:F2}, limbs {limbMean:F2}, chunks {chunkMean:F2} m/s; expected trunk < limbs < chunks.");
        }

        private static void SlowBodyKeepsLayout()
        {
            BloodFXGibVec3[] slow =
            {
                default,
                new BloodFXGibVec3(0f, 4f, 0f),
                new BloodFXGibVec3(2.4f, 0f, -3.2f),
                new BloodFXGibVec3(0f, 4.99f, 0f),
                new BloodFXGibVec3(float.NaN, 30f, 0f)
            };
            var drawn = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            foreach (BloodFXGibVec3 velocity in slow)
            {
                foreach (float yaw in new[] { 0f, 77f })
                {
                    for (uint seed = 0u; seed < 300u; seed++)
                    {
                        int count = BloodFXGibLayout.Select(seed, BlastKit, 6, 12, drawn);
                        Assert(BloodFXGibLayout.Select(seed, BlastKit, 6, 12, pieces) == count, "The layout changed between two draws.");
                        Assert(!BloodFXGibBlast.Apply(seed, yaw, velocity, pieces, count, out _),
                            $"A body at {velocity} ({velocity.Magnitude:F2} m/s) blasted below {BloodFXGibBlast.BlastMinSpeed} m/s.");
                        for (int i = 0; i < count; i++)
                            Assert(SameSpec(pieces[i], drawn[i]), $"Seed {seed}, body {velocity}: piece {i} changed without a blast.");
                    }
                }
            }

            // The threshold itself is a blast.
            int threshold = BloodFXGibLayout.Select(1u, BlastKit, 6, 12, pieces);
            Assert(BloodFXGibBlast.Apply(1u, 0f, new BloodFXGibVec3(0f, BloodFXGibBlast.BlastMinSpeed, 0f), pieces, threshold, out _),
                $"A body at exactly {BloodFXGibBlast.BlastMinSpeed} m/s did not blast.");
        }

        private static void BlastKeepsLayoutPieces()
        {
            var drawn = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            foreach (BloodFXGibVec3 velocity in BlastDirections)
            {
                for (uint seed = 0u; seed < 300u; seed++)
                {
                    int count = BloodFXGibLayout.Select(seed, BlastKit, 6, BloodFXGibCounts.DefaultMaxChunks, drawn, blast: true);
                    Assert(LayOutBlast(seed, 211f, velocity, 6, pieces, out _) == count, $"Seed {seed}: the blast changed the piece count.");
                    int relaunched = 0;
                    for (int i = 0; i < count; i++)
                    {
                        Assert(pieces[i].Category == drawn[i].Category && pieces[i].Variant == drawn[i].Variant
                               && Same(pieces[i].Offset, drawn[i].Offset) && Same(pieces[i].Spin, drawn[i].Spin),
                            $"Seed {seed}, blast {velocity}: piece {i} lost its layout ({drawn[i].Category} v{drawn[i].Variant} at {drawn[i].Offset}).");
                        if (!Same(pieces[i].Velocity, drawn[i].Velocity))
                            relaunched++;
                    }

                    Assert(relaunched == count, $"Seed {seed}, blast {velocity}: {count - relaunched} piece(s) kept the layout's launch.");
                }
            }
        }

        private static void BlastIsDeterministic()
        {
            var first = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            var second = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            int differing = 0;
            for (uint seed = 0u; seed < 300u; seed++)
            {
                int a = LayOutBlast(seed, 37.5f, BlastDirections[4], 6, first, out BloodFXGibVec3 originA);
                int b = LayOutBlast(seed, 37.5f, BlastDirections[4], 6, second, out BloodFXGibVec3 originB);
                Assert(a == b && Same(originA, originB), $"Seed {seed}: two peers placed the blast differently.");
                for (int i = 0; i < a; i++)
                    Assert(SameSpec(first[i], second[i]), $"Seed {seed}: piece {i} launched differently on two peers.");

                // The next seed's draw, laid over this seed's layout: only the blast stream differs.
                int c = BloodFXGibLayout.Select(seed, BlastKit, 6, 12, second);
                BloodFXGibBlast.Apply(seed + 1u, 37.5f, BlastDirections[4], second, c, out _);
                for (int i = 0; i < c; i++)
                {
                    if (!Same(first[i].Velocity, second[i].Velocity))
                    {
                        differing++;
                        break;
                    }
                }
            }

            Assert(differing == 300, $"Only {differing} of 300 neighbouring seeds launched differently.");
        }

        private static void BlastStaysInBounds()
        {
            float bound = BloodFXGibBlast.MaxBlastLaunchSpeed + 0.001f;
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            float[] speeds = { BloodFXGibBlast.BlastMinSpeed, 9f, BloodFXGibBlast.FullStrengthSpeed, 200f };
            var means = new double[speeds.Length];
            for (int s = 0; s < speeds.Length; s++)
            {
                double total = 0.0;
                int launched = 0;
                foreach (BloodFXGibVec3 direction in BlastDirections)
                {
                    BloodFXGibVec3 velocity = direction.Scale(speeds[s] / direction.Magnitude);
                    for (uint seed = 0u; seed < 500u; seed++)
                    {
                        int count = LayOutBlast(seed * 2654435761u, 300f, velocity, 6, pieces, out BloodFXGibVec3 origin);
                        Assert(origin.IsFinite, $"Blast {velocity}: the origin {origin} is not finite.");
                        for (int i = 0; i < count; i++)
                        {
                            BloodFXGibVec3 launch = pieces[i].Velocity;
                            Assert(launch.IsFinite && launch.Y > 0f && launch.Magnitude <= bound,
                                $"Seed {seed}, body {speeds[s]} m/s: {pieces[i].Category} launched at {launch} ({launch.Magnitude:F2} m/s, bound {bound:F2}).");
                            total += launch.Magnitude;
                            launched++;
                        }
                    }
                }

                means[s] = total / launched;
            }

            Assert(means[2] > means[0] * 1.4, $"A 20 m/s blast launched at {means[2]:F2} m/s on average, a 5 m/s one at {means[0]:F2}.");
            Assert(means[1] > means[0] && means[2] > means[1], $"Launch speed did not grow with the blast: {means[0]:F2}, {means[1]:F2}, {means[2]:F2}.");
            Assert(Math.Abs(means[3] - means[2]) < 0.001, $"A 200 m/s body launched at {means[3]:F2} m/s, past full strength {means[2]:F2}.");
        }

        private static void BodyFrameMatchesUnity()
        {
            // Quaternion.Euler(0, 90, 0) turns body +Z (facing) to world +X and body +X (right) to world -Z.
            AssertClose(BloodFXGibBlast.ToBodyFrame(new BloodFXGibVec3(1f, 0f, 0f), 90f), new BloodFXGibVec3(0f, 0f, 1f),
                "World +X at yaw 90 is not the way the victim faced.");
            AssertClose(BloodFXGibBlast.ToBodyFrame(new BloodFXGibVec3(0f, 0f, -1f), 90f), new BloodFXGibVec3(1f, 0f, 0f),
                "World -Z at yaw 90 is not the victim's right.");
            AssertClose(BloodFXGibBlast.ToBodyFrame(new BloodFXGibVec3(0f, 0f, 1f), 180f), new BloodFXGibVec3(0f, 0f, -1f),
                "World +Z at yaw 180 is not behind the victim.");
            AssertClose(BloodFXGibBlast.ToBodyFrame(new BloodFXGibVec3(2f, 3f, -4f), 0f), new BloodFXGibVec3(2f, 3f, -4f),
                "Yaw 0 changed a vector.");
            AssertClose(BloodFXGibBlast.FromBodyFrame(new BloodFXGibVec3(0f, 0f, 1f), 30f), new BloodFXGibVec3(0.5f, 0f, 0.8660254f),
                "Facing at yaw 30 is not Unity's forward.");

            var random = new Random(1301);
            for (int i = 0; i < 1000; i++)
            {
                var world = new BloodFXGibVec3(
                    (float)(random.NextDouble() * 40.0 - 20.0), (float)(random.NextDouble() * 40.0 - 20.0), (float)(random.NextDouble() * 40.0 - 20.0));
                float yaw = (float)(random.NextDouble() * 720.0 - 360.0);
                BloodFXGibVec3 body = BloodFXGibBlast.ToBodyFrame(world, yaw);
                Assert(body.Y == world.Y && Math.Abs(body.Magnitude - world.Magnitude) < 0.001f,
                    $"Yaw {yaw} changed the height or length of {world}: {body}.");
                AssertClose(BloodFXGibBlast.FromBodyFrame(body, yaw), world, $"Yaw {yaw} did not round-trip {world}.");
            }
        }

        // ------------------------------------------------------------------ snapshot

        private static void SnapshotFiltersExpired()
        {
            var ledger = new BloodFXGibLedger();
            AcceptAt(ledger, 0, 0.0, lifetime: 10f);
            AcceptAt(ledger, 1, 5.0, lifetime: 60f);
            AcceptAt(ledger, 2, 8.0, lifetime: 10f);

            var snapshot = new BloodFXGibSnapshot();
            ledger.CollectLive(12.0, snapshot);
            Assert(snapshot.Count == 2, $"{snapshot.Count} outcomes collected at 12 s, expected the two with time left.");
            Assert(snapshot[0].DeathId == 2u && Math.Abs(snapshot[0].RemainingSeconds - 53f) < 0.001f,
                "The 60 s outcome did not report 53 s left.");
            Assert(snapshot[1].DeathId == 3u && Math.Abs(snapshot[1].RemainingSeconds - 6f) < 0.001f,
                "The late 10 s outcome did not report 6 s left.");
            Assert(ledger.ActiveCount == 2, "The expired outcome stayed active.");
        }

        private static void FullSnapshotFitsAndRoundTrips()
        {
            var snapshot = new BloodFXGibSnapshot();
            for (int e = 0; e < BloodFXGibSnapshot.MaxEntries; e++)
            {
                BloodFXGibSnapshot.Entry entry = snapshot.TryAdd((uint)(e + 1), e, 30f + e);
                for (int p = 0; p < BloodFXGibSnapshot.MaxPiecesPerEntry; p++)
                {
                    Assert(entry.TryAddPiece(Pose((BloodFXGibCategory)(p % BloodFXGibLayout.CategoryCount), (byte)p, p % 2 == 0, e, p)),
                        "A piece did not fit an entry below its bound.");
                }

                Assert(!entry.TryAddPiece(Pose(BloodFXGibCategory.Chunk, 0, false, e, 99)), "An entry took a piece past its bound.");
            }

            Assert(snapshot.TryAdd(99u, 0, 1f) == null, "The snapshot took an entry past its bound.");

            var writer = new BloodFXWireWriter(BloodFXWire.GibSnapshot.MaxPayloadBytes);
            snapshot.Write(writer);
            Assert(!writer.Overflowed && writer.Length == BloodFXGibSnapshot.MaxPayloadBytes,
                $"A full snapshot wrote {writer.Length} bytes, expected {BloodFXGibSnapshot.MaxPayloadBytes}.");
            Assert(BloodFXGibSnapshot.MaxPayloadBytes <= BloodFXWire.GibSnapshot.MaxPayloadBytes && BloodFXWire.GibSnapshot.Fragmented,
                "The largest snapshot does not fit its fragmented wire kind.");

            var back = new BloodFXGibSnapshot();
            BloodFXWireReader reader = Open(writer, BloodFXWire.GibSnapshot.MaxPayloadBytes);
            Assert(back.TryRead(ref reader), "A full snapshot was rejected.");
            Assert(back.Count == snapshot.Count, "The snapshot lost entries.");
            for (int e = 0; e < back.Count; e++)
            {
                Assert(back[e].DeathId == snapshot[e].DeathId && back[e].SuitId == snapshot[e].SuitId
                       && back[e].RemainingSeconds == snapshot[e].RemainingSeconds && back[e].PieceCount == snapshot[e].PieceCount,
                    $"Entry {e} did not round-trip.");
                for (int p = 0; p < back[e].PieceCount; p++)
                    Assert(SamePose(back[e].PieceAt(p), snapshot[e].PieceAt(p)), $"Entry {e} piece {p} did not round-trip.");
            }
        }

        private static void SnapshotDropsEmptyEntries()
        {
            var snapshot = new BloodFXGibSnapshot();
            snapshot.TryAdd(1u, 0, 10f);
            snapshot.TryAdd(2u, 0, 10f).TryAddPiece(Pose(BloodFXGibCategory.Head, 0, false, 0, 0));
            snapshot.TryAdd(3u, 0, 10f);
            snapshot.TryAdd(4u, 0, 10f).TryAddPiece(Pose(BloodFXGibCategory.Chunk, 1, true, 0, 1));
            snapshot.RemoveEmpty();

            Assert(snapshot.Count == 2 && snapshot[0].DeathId == 2u && snapshot[1].DeathId == 4u,
                "Entries without pieces were kept, or the others lost their order.");

            // The entries swapped out stay usable: refilling must not alias a kept one.
            snapshot.TryAdd(5u, 0, 10f);
            Assert(snapshot[0].DeathId == 2u && snapshot[1].DeathId == 4u && snapshot[2].DeathId == 5u && snapshot[2].PieceCount == 0,
                "A refilled entry overwrote a kept one.");
        }

        private static void SnapshotRejectsMalformed()
        {
            Assert(!DecodeSnapshot(SnapshotBytes(w => w.WriteByte(BloodFXGibSnapshot.MaxEntries + 1))), "Too many entries were accepted.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => Entry(w, 0u, 10f, 0))), "deathId 0 was accepted.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => Entry(w, 1u, 0f, 0))), "A snapshot entry with no time left was accepted.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => Entry(w, 1u, 301f, 0))), "A remaining time past the lifetime bound was accepted.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => Entry(w, 1u, 10f, (byte)(BloodFXGibSnapshot.MaxPiecesPerEntry + 1)))),
                "Too many pieces were accepted.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => PieceEntry(w, category: BloodFXGibLayout.CategoryCount))), "An unknown category was accepted.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => PieceEntry(w, rotationW: 0f))), "A zero rotation was accepted.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => PieceEntry(w, x: float.NaN))), "A NaN position was accepted.");

            byte[] good = SnapshotBytes(w => PieceEntry(w));
            Assert(DecodeSnapshot(good), "A well-formed one-piece snapshot was rejected.");
            Assert(!DecodeSnapshot(good, good.Length - 1), "A truncated snapshot was accepted.");
            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!DecodeSnapshot(trailing), "A snapshot with trailing bytes was accepted.");

            var target = new BloodFXGibSnapshot();
            target.TryAdd(9u, 0, 5f);
            BloodFXWireReader reader = OpenRaw(trailing, trailing.Length, BloodFXWire.GibSnapshot.MaxPayloadBytes);
            Assert(!target.TryRead(ref reader) && target.Count == 0, "A rejected snapshot left entries behind.");
        }

        private static void SnapshotCarriesTrunkPieces()
        {
            var snapshot = new BloodFXGibSnapshot();
            BloodFXGibSnapshot.Entry entry = snapshot.TryAdd(42u, 3, 20f);
            for (int p = 0; p < BloodFXGibLayout.MaxPieces; p++)
            {
                BloodFXGibCategory category = p % 2 == 0 ? BloodFXGibCategory.Torso : BloodFXGibCategory.Pelvis;
                Assert(entry.TryAddPiece(Pose(category, (byte)p, p % 3 == 0, 0, p)), $"Trunk piece {p} of {BloodFXGibLayout.MaxPieces} did not fit.");
            }

            var writer = new BloodFXWireWriter(BloodFXWire.GibSnapshot.MaxPayloadBytes);
            snapshot.Write(writer);
            var back = new BloodFXGibSnapshot();
            BloodFXWireReader reader = Open(writer, BloodFXWire.GibSnapshot.MaxPayloadBytes);
            Assert(back.TryRead(ref reader) && back.Count == 1 && back[0].PieceCount == BloodFXGibLayout.MaxPieces,
                "A snapshot of torso and pelvis pieces did not round-trip whole.");
            for (int p = 0; p < back[0].PieceCount; p++)
                Assert(SamePose(back[0].PieceAt(p), snapshot[0].PieceAt(p)), $"Trunk piece {p} did not round-trip.");

            Assert(DecodeSnapshot(SnapshotBytes(w => PieceEntry(w, category: 7))), "A pelvis piece (category 7) was rejected.");
            Assert(!DecodeSnapshot(SnapshotBytes(w => PieceEntry(w, category: 8))), "Category 8 was accepted.");
            Assert(BloodFXGibSnapshot.MaxPayloadBytes <= 6000, $"The largest snapshot is {BloodFXGibSnapshot.MaxPayloadBytes} bytes, past 6000.");
        }

        // ------------------------------------------------------------------ codecs

        private static void ClaimRoundTrips()
        {
            var claim = new BloodFXGibClaim(
                513, 18, 0xDEADBEEF, new BloodFXGibVec3(-1.5f, 2.25f, 300.125f), 271.5f, new BloodFXGibVec3(0f, -9f, 4f), -3, true,
                BloodFXGibKind.Split, 0xFEEDF00Du, "MyMod.Wolf-2_x");
            var writer = new BloodFXWireWriter(BloodFXWire.GibClaim.MaxPayloadBytes);
            claim.Write(writer);

            BloodFXWireReader reader = Open(writer, BloodFXWire.GibClaim.MaxPayloadBytes);
            Assert(BloodFXGibClaim.TryRead(ref reader, out BloodFXGibClaim back), "A valid claim was rejected.");
            Assert(back.Slot == 513 && back.Cause == 18 && back.Epoch == 0xDEADBEEF && back.Yaw == 271.5f && back.SuitId == -3 && back.InShip,
                "A claim scalar did not round-trip.");
            AssertClose(back.Position, claim.Position, "The claim position did not round-trip.");
            AssertClose(back.Velocity, claim.Velocity, "The claim velocity did not round-trip.");
            Assert(back.Kind == BloodFXGibKind.Split && back.DeathCounter == 0xFEEDF00Du && back.SourceKey == "MyMod.Wolf-2_x",
                $"The claim's kind, counter or key came back {back.Kind}, {back.DeathCounter:X8}, '{back.SourceKey}'.");

            BloodFXGibClaim untagged = RoundTripClaim(Claim());
            Assert(untagged.SourceKey == string.Empty && untagged.Kind == BloodFXGibKind.Full, "An untagged claim did not come back untagged and Full.");
        }

        private static void ClaimRejectsMalformed()
        {
            byte[] good = ClaimBytes(Claim());
            Assert(DecodeClaim(good, good.Length), "A valid claim was rejected.");
            Assert(!DecodeClaim(good, good.Length - 1), "A truncated claim was accepted.");

            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!DecodeClaim(trailing, trailing.Length), "A claim with a trailing byte was accepted.");

            byte[] cause = (byte[])good.Clone();
            cause[3] = BloodFXCauseMask.MaxCauseValue + 1;
            Assert(!DecodeClaim(cause, cause.Length), "A cause past the mask was accepted.");

            Assert(!DecodeClaim(ClaimBytes(Claim(position: new BloodFXGibVec3(float.NaN, 0f, 0f))), BloodFXGibClaim.PayloadBytes),
                "A NaN position was accepted.");
            // The constructor quantises a non-finite velocity to zero (#1571), so corrupt the wire bytes
            // instead: velocity sits at 24, after the kind byte, slot, cause, epoch, position and yaw.
            byte[] velocity = (byte[])good.Clone();
            BitConverter.GetBytes(float.PositiveInfinity).CopyTo(velocity, 28);
            Assert(!DecodeClaim(velocity, velocity.Length), "An infinite velocity was accepted.");

            // inShip sits at 40, after slot, cause, epoch, position, yaw, velocity and suit.
            byte[] flag = (byte[])good.Clone();
            flag[40] = 2;
            Assert(!DecodeClaim(flag, flag.Length), "An inShip byte other than 0 or 1 was accepted.");
        }

        private static void ClaimV2RejectsBadKindAndKey()
        {
            // Layout after the 41 v1 bytes: kind 41, death counter 42-45, key length 46-47, key bytes.
            byte[] good = ClaimBytes(Claim());
            Assert(good.Length == BloodFXGibClaim.PayloadBytes && DecodeClaim(good, good.Length), "Setup: an untagged claim did not decode.");

            Assert(!DecodeClaim(WithByte(good, 41, 0), good.Length), "A claim of kind None was accepted.");
            Assert(!DecodeClaim(WithByte(good, 41, BloodFXGibKinds.MaxKindValue + 1), good.Length), "A claim of kind 6 was accepted.");
            Assert(DecodeClaim(WithByte(good, 41, (byte)BloodFXGibKind.Spill), good.Length), "A claim of kind 5 (Spill) was rejected.");

            AssertClaimKey(good, "MyMod.Wolf", true, "a valid mod key");
            AssertClaimKey(good, new string('k', BloodFXGibSourceTable.MaxKeyBytes), true, "a 32-byte key");
            AssertClaimKey(good, new string('k', BloodFXGibSourceTable.MaxKeyBytes + 1), false, "a 33-byte key");
            AssertClaimKey(good, "My Mod", false, "a key with a space");
            AssertClaimKey(good, "Wolf!", false, "a key with '!'");

            byte[] keyed = WithRawKey(good, "Jester");
            byte[] trailing = new byte[keyed.Length + 1];
            Array.Copy(keyed, trailing, keyed.Length);
            Assert(!DecodeClaim(trailing, trailing.Length), "A claim with a byte after its source key was accepted.");

            BloodFXGibClaim none = new BloodFXGibClaim(Slot, Blast, 1u, Place(), 0f, default, 0, false, BloodFXGibKind.None, 1u, "");
            BloodFXGibClaim badKey = new BloodFXGibClaim(Slot, Blast, 1u, Place(), 0f, default, 0, false, BloodFXGibKind.Full, 1u, "My Mod");
            Assert(!none.IsEncodable && !badKey.IsEncodable && Claim().IsEncodable,
                "IsEncodable let the owner send a claim the host would drop (kind None or an invalid key), or refused a valid one.");
        }

        private static void OutcomeRoundTrips()
        {
            var outcome = new BloodFXGibOutcome(
                77u, 0xCAFEF00D, new BloodFXGibVec3(4f, -2f, 8.5f), 12.5f, new BloodFXGibVec3(1f, 2f, 3f), 9, true, 45f, 1234.5f, 5, 7,
                BloodFXGibKind.Tear, "EyelessDog");
            var writer = new BloodFXWireWriter(BloodFXWire.GibOutcome.MaxPayloadBytes);
            outcome.Write(writer);

            BloodFXWireReader reader = Open(writer, BloodFXWire.GibOutcome.MaxPayloadBytes);
            Assert(BloodFXGibOutcome.TryRead(ref reader, out BloodFXGibOutcome back), "A valid outcome was rejected.");
            Assert(back.DeathId == 77u && back.Seed == 0xCAFEF00D && back.Yaw == 12.5f && back.SuitId == 9 && back.InShip
                   && back.LifetimeSeconds == 45f && back.HostTime == 1234.5f,
                "An outcome scalar did not round-trip.");
            Assert(back.SurvivorMax == 5 && back.ChunkMax == 7, $"The piece maxima came back {back.SurvivorMax}/{back.ChunkMax}, sent 5/7.");
            AssertClose(back.Position, outcome.Position, "The outcome position did not round-trip.");
            AssertClose(back.Velocity, outcome.Velocity, "The outcome velocity did not round-trip.");
            Assert(back.Kind == BloodFXGibKind.Tear && back.SourceKey == "EyelessDog",
                $"The outcome's kind or key came back {back.Kind}, '{back.SourceKey}'.");
        }

        private static void OutcomeRejectsMalformed()
        {
            Assert(DecodeOutcome(OutcomeBytes(1u, 60f, 0f)), "A valid outcome was rejected.");
            Assert(!DecodeOutcome(OutcomeBytes(0u, 60f, 0f)), "deathId 0 was accepted.");
            Assert(!DecodeOutcome(OutcomeBytes(1u, 0f, 0f)), "A zero lifetime was accepted.");
            Assert(!DecodeOutcome(OutcomeBytes(1u, 300.5f, 0f)), "A lifetime past 300 s was accepted.");
            Assert(!DecodeOutcome(OutcomeBytes(1u, float.NaN, 0f)), "A NaN lifetime was accepted.");
            Assert(!DecodeOutcome(OutcomeBytes(1u, 60f, float.NaN)), "A NaN yaw was accepted.");

            byte[] good = OutcomeBytes(1u, 60f, 0f);
            Assert(!DecodeOutcome(good, good.Length - 1), "A truncated outcome was accepted.");
            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!DecodeOutcome(trailing), "An outcome with a trailing byte was accepted.");
        }

        private static void OutcomeV2RejectsBadKindAndKey()
        {
            // Layout after the 52 v1 bytes: kind 52, key length 53-54, key bytes.
            byte[] good = OutcomeBytes(1u, 60f, 0f);
            Assert(good.Length == BloodFXGibOutcome.PayloadBytes && DecodeOutcome(good), "Setup: an untagged outcome did not decode.");

            Assert(!DecodeOutcome(WithByte(good, 52, 0)), "An outcome of kind None was accepted.");
            Assert(!DecodeOutcome(WithByte(good, 52, BloodFXGibKinds.MaxKindValue + 1)), "An outcome of kind 6 was accepted.");
            Assert(!DecodeOutcome(good, 52), "A 52-byte outcome in the v1 shape (no kind, no key) was accepted.");
            Assert(!DecodeOutcome(good, 53), "An outcome with a kind but no key length was accepted.");

            Assert(DecodeOutcome(WithRawKey(good, "CadaverBloom")), "An outcome with a valid key was rejected.");
            Assert(DecodeOutcome(WithRawKey(good, new string('k', BloodFXGibSourceTable.MaxKeyBytes))), "An outcome with a 32-byte key was rejected.");
            Assert(!DecodeOutcome(WithRawKey(good, new string('k', BloodFXGibSourceTable.MaxKeyBytes + 1))), "An outcome with a 33-byte key was accepted.");
            Assert(!DecodeOutcome(WithRawKey(good, "My Mod")), "An outcome with a space in its key was accepted.");

            byte[] keyed = WithRawKey(good, "Barber");
            byte[] trailing = new byte[keyed.Length + 1];
            Array.Copy(keyed, trailing, keyed.Length);
            Assert(!DecodeOutcome(trailing), "An outcome with a byte after its source key was accepted.");
        }

        private static void PayloadsFitTheirKinds()
        {
            var claimWriter = new BloodFXWireWriter(BloodFXWire.GibClaim.MaxPayloadBytes);
            Claim().Write(claimWriter);
            Assert(!claimWriter.Overflowed && claimWriter.Length == BloodFXGibClaim.PayloadBytes,
                $"An untagged claim is {claimWriter.Length} bytes, documented {BloodFXGibClaim.PayloadBytes}.");
            Assert(BloodFXWire.IsSendable(BloodFXWire.GibClaim, claimWriter.Buffer, claimWriter.Length), "A claim is not sendable as GibClaim.");

            string longest = new string('k', BloodFXGibSourceTable.MaxKeyBytes);
            Claim(sourceKey: longest).Write(claimWriter);
            Assert(!claimWriter.Overflowed && claimWriter.Length == BloodFXGibClaim.MaxPayloadBytesWithKey,
                $"A claim with a 32-byte key is {claimWriter.Length} bytes, documented {BloodFXGibClaim.MaxPayloadBytesWithKey}.");
            Assert(BloodFXGibClaim.MaxPayloadBytesWithKey <= BloodFXWire.GibClaim.MaxPayloadBytes
                   && BloodFXWire.IsSendable(BloodFXWire.GibClaim, claimWriter.Buffer, claimWriter.Length),
                "A claim with the longest key does not fit the GibClaim ceiling.");

            var outcomeWriter = new BloodFXWireWriter(BloodFXWire.GibOutcome.MaxPayloadBytes);
            new BloodFXGibOutcome(1u, 2u, default, 0f, default, 0, false, 60f, 0f, 6, 12, BloodFXGibKind.Full, string.Empty).Write(outcomeWriter);
            Assert(!outcomeWriter.Overflowed && outcomeWriter.Length == BloodFXGibOutcome.PayloadBytes,
                $"An untagged outcome is {outcomeWriter.Length} bytes, documented {BloodFXGibOutcome.PayloadBytes}.");
            Assert(BloodFXWire.IsSendable(BloodFXWire.GibOutcome, outcomeWriter.Buffer, outcomeWriter.Length) && !BloodFXWire.GibOutcome.Fragmented,
                "An outcome is not sendable as one GibOutcome packet.");

            new BloodFXGibOutcome(1u, 2u, default, 0f, default, 0, false, 60f, 0f, 6, 12, BloodFXGibKind.Full, longest).Write(outcomeWriter);
            Assert(!outcomeWriter.Overflowed && outcomeWriter.Length == BloodFXGibOutcome.MaxPayloadBytesWithKey,
                $"An outcome with a 32-byte key is {outcomeWriter.Length} bytes, documented {BloodFXGibOutcome.MaxPayloadBytesWithKey}.");
            Assert(BloodFXGibOutcome.MaxPayloadBytesWithKey <= BloodFXWire.GibOutcome.MaxPayloadBytes
                   && BloodFXWire.IsSendable(BloodFXWire.GibOutcome, outcomeWriter.Buffer, outcomeWriter.Length),
                "An outcome with the longest key does not fit the GibOutcome ceiling.");
        }

        private static void OutcomeCountsClamped()
        {
            // The survivor and chunk maxima are the last two of the 52 v1 bytes.
            byte[] bytes = OutcomeBytes(1u, 60f, 0f);
            bytes[50] = 200;
            bytes[51] = 255;
            BloodFXWireReader reader = OpenRaw(bytes, bytes.Length, BloodFXWire.GibOutcome.MaxPayloadBytes);
            Assert(BloodFXGibOutcome.TryRead(ref reader, out BloodFXGibOutcome back), "An outcome with large counts was rejected.");
            Assert(back.SurvivorMax == 6 && back.ChunkMax == 16,
                $"Counts 200/255 read as {back.SurvivorMax}/{back.ChunkMax}, expected the caps 6/16.");

            var negative = new BloodFXGibOutcome(1u, 1u, default, 0f, default, 0, false, 60f, 0f, -4, -1, BloodFXGibKind.Full, string.Empty);
            Assert(negative.SurvivorMax == 0 && negative.ChunkMax == 0, "Negative maxima were not clamped to 0.");
        }

        // ------------------------------------------------------------------ #1414 gib rules

        // CauseOfDeath values (v81) the rule rows use besides Blast and Gunshots.
        private const int Unknown = 0;
        private const int Gravity = 2;
        private const int Suffocation = 5;
        private const int Mauling = 6;
        private const int Crushing = 8;
        private const int Snipping = 17;

        private const uint Salt = 0x5A17C0DEu;
        private const uint RulesEpoch = 12u;

        private const byte FullMask = 1 << (int)BloodFXGibKind.Full;
        private const byte PartialMask = 1 << (int)BloodFXGibKind.Partial;
        private const byte SplitMask = 1 << (int)BloodFXGibKind.Split;
        private const byte TearMask = 1 << (int)BloodFXGibKind.Tear;
        private const byte AllKindsMask = FullMask | PartialMask | SplitMask
                                          | (1 << (int)BloodFXGibKind.Tear) | (1 << (int)BloodFXGibKind.Spill);

        // The feature bits a victim on this build announces for the host's ExpectedKind (#1702);
        // under a policy without source allowances they leave every legacy decision unchanged.
        private const BloodFXFeatures ThisBuildFeatures = BloodFXFeatures.GibSourceAllowances | BloodFXFeatures.GibHeadCrush;

        // Test-only handlers with the RequiresBody the design gives each kind; production registers
        // all five (BloodFXGibFullHandler, BloodFXGibPartialHandler for Partial, Split and Tear,
        // BloodFXGibSpillHandler).
        private static readonly FakeKindHandler FullHandler = new FakeKindHandler(BloodFXGibKind.Full, true);
        private static readonly FakeKindHandler PartialHandler = new FakeKindHandler(BloodFXGibKind.Partial, true);
        private static readonly FakeKindHandler SplitHandler = new FakeKindHandler(BloodFXGibKind.Split, true);
        private static readonly FakeKindHandler TearHandler = new FakeKindHandler(BloodFXGibKind.Tear, true);
        private static readonly FakeKindHandler SpillHandler = new FakeKindHandler(BloodFXGibKind.Spill, false);

        private static void SourceIdentity(int index, int cause, bool spawnBody, BloodFXGibKind expected, IBloodFXGibKindHandler handler)
        {
            WithHandlers(() =>
            {
                string key = BloodFXGibSourceTable.Key(index);
                const int frame = 7000;
                var killer = new object();

                // As BloodFXGibSources.TagVictim tags an owned victim's slot in the killer's prefix;
                // the victim's KillPlayer prefix consumes its own slot's tag inside the same patched call.
                int token = BloodFXGibPending.Set(Slot, key, BloodFXGibKind.None, frame, killer);
                Assert(token != 0 && BloodFXGibPending.HasPendingFor(Slot), $"{key}: the tag was not set.");
                Assert(BloodFXGibPending.TryConsume(Slot, frame, out BloodFXGibPendingSource pending), $"{key}: the tag was not valid in its own frame.");
                Assert(pending.SourceKey == key && ReferenceEquals(pending.Killer, killer) && !BloodFXGibPending.HasPending,
                    $"{key}: the consumed tag named '{pending.SourceKey}', lost its killer, or stayed pending.");

                BloodFXPolicy policy = RulesPolicy(BloodFXGibRules.Defaults(Salt, AllKindsMask), Bits(Blast));
                const uint counter = 3u;
                BloodFXGibResolution resolution = BloodFXGibResolver.ResolveOwner(
                    policy, pending.SourceKey, BloodFXGibKind.None, cause, spawnBody, BloodFXGibMotion.None, RollSeed(counter), SupportedMask());
                Assert(resolution.Reason == BloodFXGibResolveReason.Selected && resolution.Kind == expected
                       && resolution.SourceIndex == index && resolution.SourceKey == key,
                    $"{key}: resolved {resolution.Kind} ({resolution.Reason}, source {resolution.SourceIndex} '{resolution.SourceKey}'), expected {expected}.");

                BloodFXGibClaim back = RoundTripClaim(OwnerClaim(policy, cause, counter, resolution));
                Assert(back.SourceKey == key && back.Kind == expected && back.DeathCounter == counter && back.Cause == cause,
                    $"{key}: the claim arrived as '{back.SourceKey}' {back.Kind}, counter {back.DeathCounter}, cause {back.Cause}.");
                Assert(BloodFXGibResolver.ExpectedKind(policy, back, SupportedMask(), BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == expected,
                    $"{key}: the host would refuse the victim's own {expected} claim.");

                // The killer's finalizer after the call: the tag is already gone and stays gone.
                BloodFXGibPending.ClearIf(token);
                Assert(!BloodFXGibPending.HasPending, $"{key}: a tag survived its finalizer.");
            }, handler);
        }

        private static void CreatureModSourceThroughApi()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy policy = RulesPolicy(BloodFXGibRules.Defaults(Salt, AllKindsMask), Bits(Blast));
                var local = new PlayerControllerB();
                BloodFXGibApi.Host = new FakeApiHost(policy, local) { Frame = 8100 };

                Assert(BloodFXGibApi.RequestGib(local, "MyMod.Wolf", (int)BloodFXGibKind.Full), "A creature mod's Full request was refused.");
                Assert(BloodFXGibPending.TryConsume(Slot, 8101, out BloodFXGibPendingSource pending) && pending.SourceKey == "MyMod.Wolf",
                    "The mod's tag did not reach the KillPlayer of the next frame under its key.");

                const uint counter = 4u;
                BloodFXGibResolution resolution = BloodFXGibResolver.ResolveOwner(
                    policy, pending.SourceKey, BloodFXGibKind.None, Mauling, true, BloodFXGibMotion.None, RollSeed(counter), SupportedMask());
                Assert(resolution.Kind == BloodFXGibKind.Full && resolution.SourceIndex == BloodFXGibSourceTable.CreatureModIndex
                       && resolution.SourceKey == "MyMod.Wolf",
                    $"A mod's Mauling kill resolved {resolution.Kind} ({resolution.Reason}) under source {resolution.SourceIndex} '{resolution.SourceKey}'.");

                BloodFXGibClaim back = RoundTripClaim(OwnerClaim(policy, Mauling, counter, resolution));
                Assert(back.SourceKey == "MyMod.Wolf" && back.Kind == BloodFXGibKind.Full, "The claim lost the mod's key or kind.");
                Assert(BloodFXGibResolver.ExpectedKind(policy, back, SupportedMask(), BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == BloodFXGibKind.Full,
                    "The host would refuse the mod's Full claim.");
            }, FullHandler);
        }

        private static void PendingTagLivesOneFrame()
        {
            WithHandlers(() =>
            {
                BloodFXGibPending.Set(Slot, "Jester", BloodFXGibKind.None, 100, null);
                Assert(BloodFXGibPending.TryConsume(Slot, 100, out BloodFXGibPendingSource same) && same.Frame == 100,
                    "A tag set this frame was not valid this frame.");
                Assert(!BloodFXGibPending.HasPending && !BloodFXGibPending.TryConsume(Slot, 100, out _), "A consumed tag could be consumed again.");

                BloodFXGibPending.Set(Slot, "Jester", BloodFXGibKind.None, 100, null);
                Assert(BloodFXGibPending.TryConsume(Slot, 100 + BloodFXGibPending.MaxFrameAge, out _), "A tag set the frame before was stale.");

                BloodFXGibPending.Set(Slot, "Jester", BloodFXGibKind.None, 100, null);
                Assert(!BloodFXGibPending.TryConsume(Slot, 102, out BloodFXGibPendingSource stale) && string.IsNullOrEmpty(stale.SourceKey),
                    "A tag two frames old was taken.");
                Assert(!BloodFXGibPending.HasPending, "A stale tag survived the consume that refused it; it could tag a later death.");

                BloodFXGibPending.Set(Slot, "Jester", BloodFXGibKind.None, 100, null);
                Assert(!BloodFXGibPending.TryConsume(Slot, 99, out _) && !BloodFXGibPending.HasPending,
                    "A tag from a later frame was taken, or survived the refusal.");

                int first = BloodFXGibPending.Set(Slot, "EyelessDog", BloodFXGibKind.None, 200, null);
                int second = BloodFXGibPending.Set(Slot, "GhostGirl", BloodFXGibKind.None, 200, null);
                Assert(first != 0 && second != 0 && first != second, $"Tokens {first} and {second} are zero or equal.");
                BloodFXGibPending.ClearIf(first);
                Assert(BloodFXGibPending.HasPending, "A finalizer cleared a newer tag that was not its own.");
                Assert(BloodFXGibPending.TryConsume(Slot, 200, out BloodFXGibPendingSource latest) && latest.SourceKey == "GhostGirl" && latest.Token == second,
                    $"A later tag did not replace the earlier one: got '{latest.SourceKey}'.");

                int third = BloodFXGibPending.Set(Slot, "Jester", BloodFXGibKind.None, 300, null);
                BloodFXGibPending.ClearIf(0);
                Assert(BloodFXGibPending.HasPending, "ClearIf(0), a prefix that tagged nothing, cleared a tag.");
                BloodFXGibPending.ClearIf(third);
                Assert(!BloodFXGibPending.HasPending && !BloodFXGibPending.TryConsume(Slot, 300, out _), "A finalizer did not clear its own tag.");
            });
        }

        private static void RuleConfigKeysAndDefaults()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig rules = BloodFXGibRuleConfig.Bind(config);
                AssertChanceKey(rules.DeathChance, BloodFXConfigSections.GoreDeaths, "Burst Chance", 100);
                AssertTextKey(rules.PartialCauses, BloodFXConfigSections.GoreDeaths, "Limb Loss Deaths", "");
                AssertChanceKey(rules.PartialChance, BloodFXConfigSections.GoreDeaths, "Limb Loss Chance", 0);
                AssertTextKey(rules.PartialLimbs, BloodFXConfigSections.GoreDeaths, "Limbs That Can Come Off", "head,arm,leg");

                string[] names = { "Jester", "Ghost Girl", "Eyeless Dog", "Forest Giant", "Cadaver Bloom", "Modded Creature" };
                string[] defaults = { "Full", "Full", "Tear", "Spill", "Spill", "Full" };
                // The default first: BepInEx reads an unlisted or wrong-case value as the first entry.
                string[][] choices =
                {
                    new[] { "Full", "Off" },
                    new[] { "Full", "Off" },
                    new[] { "Tear", "Off" },
                    new[] { "Spill", "Off" },
                    new[] { "Spill", "Off" },
                    new[] { "Full", "Off" }
                };
                Assert(rules.SourceKinds.Length == names.Length && rules.SourceChances.Length == names.Length,
                    $"Bound {rules.SourceKinds.Length} source kinds and {rules.SourceChances.Length} chances, expected {names.Length}.");
                for (int i = 0; i < names.Length; i++)
                {
                    AssertChoiceKey(rules.SourceKinds[i], BloodFXConfigSections.GoreByKiller, names[i] + " Death Effect", defaults[i], choices[i]);
                    AssertChanceKey(rules.SourceChances[i], BloodFXConfigSections.GoreByKiller, names[i] + " Death Chance", 100);
                }

                AssertVelocityKey(rules.FullVelocity, BloodFXConfigSections.Advanced, "Burst Speed", 30f);
                AssertVelocityKey(rules.PartialVelocity, BloodFXConfigSections.Advanced, "Limb Loss Speed", 12f);

                // #1702: the Stranger chainsaw's allowance keys, Variant (the finisher picks) first.
                AssertChoiceKey(rules.StrangerChainsawKind, BloodFXConfigSections.GoreByKiller, "Stranger Chainsaw Effect", "Variant",
                    new[] { "Variant", "Full", "Partial", "Split", "Off" });
                AssertChanceKey(rules.StrangerChainsawChance, BloodFXConfigSections.GoreByKiller, "Stranger Chainsaw Chance", 100);
                AssertChoiceKey(rules.HeadCrushKind, BloodFXConfigSections.GoreByKiller, "Creature Head Crush Effect", "Crush", new[] { "Crush", "Off" });
                AssertChanceKey(rules.HeadCrushChance, BloodFXConfigSections.GoreByKiller, "Creature Head Crush Chance", 100);
                Assert(config.Count == 10 + 2 * names.Length, $"The rule config bound {config.Count} keys, expected {10 + 2 * names.Length}.");
            });
        }

        private static void RuleConfigDefaultsReadAsDefaultRules()
        {
            WithConfig(config =>
            {
                var ignoredCauses = new List<string>();
                var ignoredLimbs = new List<string>();
                BloodFXGibRules read = BloodFXGibRuleConfig.Bind(config)
                    .Read(Salt, FullMask, BloodFXGibCauseList.SelectSupported(V81Causes()), ignoredCauses, ignoredLimbs);
                AssertSameRules(read, BloodFXGibRules.Defaults(Salt, FullMask), "The default keys");
                Assert(read.SameContentAs(BloodFXGibRules.Defaults(Salt, FullMask)), "The default keys are not SameContentAs the default rules.");
                Assert(ignoredCauses.Count == 0 && ignoredLimbs.Count == 0,
                    $"The defaults ignored causes [{string.Join(", ", ignoredCauses)}] or limbs [{string.Join(", ", ignoredLimbs)}].");
            });
        }

        private static void RuleConfigReadsEditedValues()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                keys.DeathChance.Value = 37;
                keys.PartialCauses.Value = "Gunshots, Mauling, Explosion";
                keys.PartialChance.Value = 12;
                keys.PartialLimbs.Value = "Head, leg, tail";
                keys.SourceKinds[BloodFXGibSourceTable.JesterIndex].Value = "Off";
                keys.SourceKinds[BloodFXGibSourceTable.GhostGirlIndex].Value = "Off";
                keys.SourceChances[BloodFXGibSourceTable.EyelessDogIndex].Value = 10;
                keys.SourceChances[BloodFXGibSourceTable.CreatureModIndex].Value = 0;
                keys.FullVelocity.Value = 45.5f;
                keys.PartialVelocity.Value = 7.25f;

                var ignoredCauses = new List<string>();
                var ignoredLimbs = new List<string>();
                BloodFXGibRules rules = keys.Read(Salt, AllKindsMask, BloodFXGibCauseList.SelectSupported(V81Causes()), ignoredCauses, ignoredLimbs);

                var sources = DefaultSources();
                sources[BloodFXGibSourceTable.JesterIndex] = new BloodFXGibSourceRule(BloodFXGibKind.None, 100);
                sources[BloodFXGibSourceTable.GhostGirlIndex] = new BloodFXGibSourceRule(BloodFXGibKind.None, 100);
                sources[BloodFXGibSourceTable.EyelessDogIndex] = new BloodFXGibSourceRule(BloodFXGibKind.Tear, 10);
                sources[BloodFXGibSourceTable.CreatureModIndex] = new BloodFXGibSourceRule(BloodFXGibKind.Full, 0);
                var expected = new BloodFXGibRules(
                    Salt, 37, Bits(Gunshots), 12, BloodFXGibLimbs.Head | BloodFXGibLimbs.Leg, AllKindsMask, 45.5f, 7.25f, sources);
                AssertSameRules(rules, expected, "The edited keys");
                AssertSequence(ignoredCauses, new[] { "Mauling", "Explosion" }, "A refused or unknown partial cause was not reported.");
                AssertSequence(ignoredLimbs, new[] { "tail" }, "An unknown limb was not reported.");

                var policy = new BloodFXPolicy(RulesEpoch, true, true, Bits(Blast), 60f, rules);
                var writer = new BloodFXWireWriter(BloodFXWire.PolicyV3.MaxPayloadBytes);
                policy.WriteV3(writer);
                BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV3.MaxPayloadBytes);
                Assert(BloodFXPolicy.TryReadV3(ref reader, out BloodFXPolicy received) && received.HasRules,
                    "The host's Policy.v3 was rejected by a client.");
                AssertSameRules(received.Rules, rules, "Policy.v3");
            });
        }

        private static void RuleConfigChangesRaiseRebuild()
        {
            WithConfig(config =>
            {
                BloodFXGibRuleConfig keys = BloodFXGibRuleConfig.Bind(config);
                int raised = 0;
                keys.SubscribeSettingChanged((_, __) => raised++);

                void Change(string key, Action set)
                {
                    int before = raised;
                    set();
                    Assert(raised == before + 1, $"Changing '{key}' raised the policy rebuild {raised - before} times, expected once.");
                }

                Change(BloodFXGibRuleConfig.DeathChanceKey, () => keys.DeathChance.Value = 40);
                Change(BloodFXGibRuleConfig.PartialCausesKey, () => keys.PartialCauses.Value = "Gunshots");
                Change(BloodFXGibRuleConfig.PartialChanceKey, () => keys.PartialChance.Value = 5);
                Change(BloodFXGibRuleConfig.PartialLimbsKey, () => keys.PartialLimbs.Value = "head");
                Change(BloodFXGibRuleConfig.FullVelocityKey, () => keys.FullVelocity.Value = 50f);
                Change(BloodFXGibRuleConfig.PartialVelocityKey, () => keys.PartialVelocity.Value = 6f);
                for (int i = 0; i < BloodFXGibSourceTable.Count; i++)
                {
                    int index = i;
                    Change(BloodFXGibRuleConfig.SourceKindKey(index), () => keys.SourceKinds[index].Value = "Off");
                    Change(BloodFXGibRuleConfig.SourceChanceKey(index), () => keys.SourceChances[index].Value = 10);
                }

                Change(BloodFXGibRuleConfig.StrangerChainsawKindKey, () => keys.StrangerChainsawKind.Value = "Off");
                Change(BloodFXGibRuleConfig.StrangerChainsawChanceKey, () => keys.StrangerChainsawChance.Value = 10);
            });
        }

        private static void ClientDecidesByHostRules()
        {
            WithHandlers(() => WithConfig(hostConfig => WithConfig(clientConfig =>
            {
                Dictionary<string, int> supported = BloodFXGibCauseList.SelectSupported(V81Causes());
                uint mask = SupportedMask();

                BloodFXGibRuleConfig host = BloodFXGibRuleConfig.Bind(hostConfig);
                host.DeathChance.Value = 50;
                host.SourceChances[BloodFXGibSourceTable.JesterIndex].Value = 50;

                // The client's own keys say the opposite of the host's everywhere, the velocity rules included.
                BloodFXGibRuleConfig client = BloodFXGibRuleConfig.Bind(clientConfig);
                client.DeathChance.Value = 0;
                client.PartialCauses.Value = "Gunshots";
                client.PartialChance.Value = 100;
                client.FullVelocity.Value = 0f;
                client.PartialVelocity.Value = 0f;
                for (int i = 0; i < BloodFXGibSourceTable.Count; i++)
                {
                    client.SourceKinds[i].Value = "Off";
                    client.SourceChances[i].Value = 0;
                }

                var hostPolicy = new BloodFXPolicy(RulesEpoch, true, false, Bits(Blast), 60f, host.Read(Salt, AllKindsMask, supported, null, null));
                var writer = new BloodFXWireWriter(BloodFXWire.PolicyV3.MaxPayloadBytes);
                hostPolicy.WriteV3(writer);
                BloodFXWireReader reader = Open(writer, BloodFXWire.PolicyV3.MaxPayloadBytes);
                Assert(BloodFXPolicy.TryReadV3(ref reader, out BloodFXPolicy received), "The client rejected the host's Policy.v3.");
                var clientOwn = new BloodFXPolicy(RulesEpoch, true, false, Bits(Blast), 60f, client.Read(Salt, AllKindsMask, supported, null, null));

                (string Key, int Cause, bool SpawnBody, float Speed, bool Sliced)[] deaths =
                {
                    ("Jester", Mauling, true, 0f, false), ("GhostGirl", Unknown, true, 0f, false),
                    ("EyelessDog", Mauling, true, 0f, false), ("ForestGiant", Crushing, false, 0f, false),
                    ("CadaverBloom", Suffocation, false, 0f, false), ("MyMod.Wolf", Mauling, true, 0f, false),
                    ("", Blast, true, 0f, false), ("", Gunshots, true, 0f, false),
                    ("", Gunshots, true, 31f, false), ("", Crushing, true, 15f, false), ("", Snipping, true, 14f, true)
                };

                int gibs = 0;
                int clientOwnGibs = 0;
                for (uint counter = 1u; counter <= 40u; counter++)
                {
                    foreach ((string key, int cause, bool spawnBody, float speed, bool sliced) in deaths)
                    {
                        uint seed = BloodFXGibRoll.Seed(received.Epoch, Slot, counter, received.Rules.RoundSalt);
                        var asked = new BloodFXGibClaim(
                            Slot, cause, received.Epoch, Place(), 90f, new BloodFXGibVec3(0f, speed, 0f), 4, false, BloodFXGibKind.Full, counter, key,
                            DeathFlags(spawnBody, sliced));
                        BloodFXGibResolution owner = BloodFXGibResolver.ResolveOwner(received, key, BloodFXGibKind.None, cause, spawnBody, asked.Motion, seed, mask);
                        BloodFXGibClaim claim = asked.WithDecision(owner.Kind, owner.SourceKey);
                        BloodFXGibKind hostKind = BloodFXGibResolver.ExpectedKind(hostPolicy, claim, mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _);
                        Assert(owner.Kind == hostKind,
                            $"Death '{key}' cause {cause} at {speed} m/s counter {counter}: the client decided {owner.Kind}, the host {hostKind}.");
                        if (owner.Kind != BloodFXGibKind.None)
                            gibs++;

                        if (BloodFXGibResolver.Resolve(clientOwn, key, cause, asked.Motion, seed, mask, BloodFXGibKindRegistry.RegisteredMask).Kind
                            != BloodFXGibKind.None)
                        {
                            clientOwnGibs++;
                        }
                    }
                }

                Assert(gibs > 0 && clientOwnGibs == 0,
                    $"Setup: the host's rules gave {gibs} gibs and the client's own {clientOwnGibs}; the two must disagree for the row to mean anything.");
            })), FullHandler, SplitHandler, TearHandler, SpillHandler);
        }

        private static void SourceRuleBeatsCause()
        {
            WithHandlers(() =>
            {
                uint mask = SupportedMask();

                // Crushing is not in 'Deaths That Burst The Body'; the Jester's own rule decides.
                BloodFXPolicy blastOnly = RulesPolicy(BloodFXGibRules.Defaults(Salt, FullMask), Bits(Blast));
                BloodFXGibResolution jesterCrushed = BloodFXGibResolver.Resolve(
                    blastOnly, "Jester", Crushing, BloodFXGibMotion.None, RollSeed(1u), mask, BloodFXGibKindRegistry.RegisteredMask);
                Assert(jesterCrushed.Kind == BloodFXGibKind.Full && jesterCrushed.Reason == BloodFXGibResolveReason.Selected
                       && jesterCrushed.SourceIndex == BloodFXGibSourceTable.JesterIndex,
                    $"A Jester Crushing death resolved {jesterCrushed.Kind} ({jesterCrushed.Reason}).");
                Assert(BloodFXGibResolver.Resolve(blastOnly, "", Crushing, BloodFXGibMotion.None, RollSeed(1u), mask, BloodFXGibKindRegistry.RegisteredMask).Kind
                       == BloodFXGibKind.None,
                    "An untagged Crushing death gibbed although Crushing is not in 'Deaths That Burst The Body'.");

                // Blast is selected but 'Burst Chance' is 0: a tagged Blast death still follows its source.
                BloodFXPolicy noCauseGibs = RulesPolicy(GibRules(FullMask, 0, 0u, 0), Bits(Blast));
                for (uint counter = 1u; counter <= 20u; counter++)
                {
                    BloodFXGibResolution jester = BloodFXGibResolver.Resolve(
                        noCauseGibs, "Jester", Blast, BloodFXGibMotion.None, RollSeed(counter), mask, BloodFXGibKindRegistry.RegisteredMask);
                    Assert(jester.Kind == BloodFXGibKind.Full, $"Counter {counter}: a Jester Blast death took {jester.Kind} ({jester.Reason}) with its rule at Full 100.");
                    BloodFXGibResolution untagged = BloodFXGibResolver.Resolve(
                        noCauseGibs, "", Blast, BloodFXGibMotion.None, RollSeed(counter), mask, BloodFXGibKindRegistry.RegisteredMask);
                    Assert(untagged.Kind == BloodFXGibKind.None && untagged.Reason == BloodFXGibResolveReason.ChanceMissed,
                        $"Counter {counter}: an untagged Blast death took {untagged.Kind} ({untagged.Reason}) at 'Burst Chance' 0.");
                }
            }, FullHandler);
        }

        private static void SourceOffIsVanilla()
        {
            WithHandlers(() =>
            {
                uint mask = SupportedMask();
                BloodFXPolicy policy = RulesPolicy(
                    GibRules(FullMask, 100, 0u, 0, (BloodFXGibSourceTable.JesterIndex, BloodFXGibKind.None, 100)), Bits(Blast));

                BloodFXGibResolution off = BloodFXGibResolver.Resolve(
                    policy, "Jester", Blast, BloodFXGibMotion.None, RollSeed(1u), mask, BloodFXGibKindRegistry.RegisteredMask);
                Assert(off.Kind == BloodFXGibKind.None && off.Reason == BloodFXGibResolveReason.SourceOff
                       && off.SourceIndex == BloodFXGibSourceTable.JesterIndex,
                    $"A Jester Blast death with the Jester Off took {off.Kind} ({off.Reason}).");
                Assert(BloodFXGibResolver.Resolve(policy, "jester", Blast, BloodFXGibMotion.None, RollSeed(1u), mask, BloodFXGibKindRegistry.RegisteredMask).Reason
                       == BloodFXGibResolveReason.SourceOff,
                    "A key in another case escaped the Jester's Off rule.");
                Assert(BloodFXGibResolver.Resolve(policy, "", Blast, BloodFXGibMotion.None, RollSeed(1u), mask, BloodFXGibKindRegistry.RegisteredMask).Kind
                       == BloodFXGibKind.Full,
                    "Setup: an untagged Blast death should burst under these rules.");
            }, FullHandler);
        }

        private static void RefusedCausesStayRefused()
        {
            WithHandlers(() =>
            {
                uint mask = SupportedMask();
                var ignored = new List<string>();
                uint causes = BloodFXCauseMask.Parse("Blast, Mauling, Unknown", BloodFXGibCauseList.SelectSupported(V81Causes()), ignored);
                Assert(causes == Bits(Blast), $"'Blast, Mauling, Unknown' selected 0x{causes:X}, expected only Blast.");
                AssertSequence(ignored, new[] { "Mauling", "Unknown" }, "The refused causes were not reported.");

                BloodFXPolicy policy = RulesPolicy(BloodFXGibRules.Defaults(Salt, FullMask), causes);
                BloodFXGibResolution mauling = BloodFXGibResolver.ResolveOwner(policy, "", BloodFXGibKind.None, Mauling, true, BloodFXGibMotion.None, RollSeed(1u), mask);
                Assert(mauling.Kind == BloodFXGibKind.None && mauling.Reason == BloodFXGibResolveReason.CauseNotSelected,
                    $"An untagged Mauling death took {mauling.Kind} ({mauling.Reason}).");

                // A policy whose masks name refused causes (an older or hostile host) still cannot
                // gib them without a source, on the death path or the partial path.
                BloodFXGibKindRegistry.Register(PartialHandler);
                BloodFXPolicy forged = RulesPolicy(GibRules((byte)(FullMask | PartialMask), 100, Bits(Mauling, Unknown), 100), Bits(Blast, Mauling, Unknown));
                foreach (int cause in new[] { Mauling, Unknown })
                {
                    BloodFXGibResolution refused = BloodFXGibResolver.ResolveOwner(forged, "", BloodFXGibKind.None, cause, true, BloodFXGibMotion.None, RollSeed(1u), mask);
                    Assert(refused.Kind == BloodFXGibKind.None && refused.Reason == BloodFXGibResolveReason.CauseNotSelected,
                        $"Cause {cause}, refused by the vetted list, took {refused.Kind} ({refused.Reason}) from a policy naming it.");
                }
            }, FullHandler);
        }

        private static void SourceKindWithoutHandlerFollowsCauses()
        {
            WithHandlers(() =>
            {
                // An S1 host and client: only Full has a handler on either side, and no cause rule
                // selects these deaths, so they stay vanilla exactly as an untagged one would.
                BloodFXPolicy s1 = RulesPolicy(GibRules(FullMask, 100, Bits(Gunshots), 100), Bits(Blast));
                AssertFollowsCauses(s1, "EyelessDog", Mauling, true, BloodFXGibKind.Tear, BloodFXGibKind.None, BloodFXGibResolveReason.CauseNotSelected);
                AssertFollowsCauses(s1, "ForestGiant", Crushing, false, BloodFXGibKind.Spill, BloodFXGibKind.None, BloodFXGibResolveReason.CauseNotSelected);
                AssertFollowsCauses(s1, "CadaverBloom", Suffocation, false, BloodFXGibKind.Spill, BloodFXGibKind.None, BloodFXGibResolveReason.CauseNotSelected);

                // A tagged Blast death whose source kind is missing bursts like an untagged one.
                AssertFollowsCauses(s1, "EyelessDog", Blast, true, BloodFXGibKind.Tear, BloodFXGibKind.Full, BloodFXGibResolveReason.Selected);

                // A handler on one side only is not enough.
                BloodFXGibKindRegistry.Register(TearHandler);
                AssertFollowsCauses(s1, "EyelessDog", Mauling, true, BloodFXGibKind.Tear, BloodFXGibKind.None, BloodFXGibResolveReason.CauseNotSelected);
                BloodFXPolicy tearHost = RulesPolicy(GibRules((byte)(FullMask | TearMask), 100, 0u, 0), Bits(Blast));
                BloodFXGibResolution both = BloodFXGibResolver.ResolveOwner(
                    tearHost, "EyelessDog", BloodFXGibKind.None, Mauling, true, BloodFXGibMotion.None, RollSeed(1u), SupportedMask());
                Assert(both.Kind == BloodFXGibKind.Tear && both.MissingKind == BloodFXGibKind.None,
                    $"With Tear on the host and here, the Eyeless Dog rule resolved {both.Kind} (missing {both.MissingKind}).");
                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Tear);
                AssertFollowsCauses(tearHost, "EyelessDog", Mauling, true, BloodFXGibKind.Tear, BloodFXGibKind.None, BloodFXGibResolveReason.CauseNotSelected);

                // Off is still vanilla, whatever the cause rules say.
                BloodFXPolicy jesterOff = RulesPolicy(GibRules(FullMask, 100, 0u, 0, (BloodFXGibSourceTable.JesterIndex, BloodFXGibKind.None, 100)), Bits(Snipping));
                BloodFXGibResolution off = BloodFXGibResolver.ResolveOwner(
                    jesterOff, "Jester", BloodFXGibKind.None, Snipping, true, BloodFXGibMotion.None, RollSeed(1u), SupportedMask());
                Assert(off.Kind == BloodFXGibKind.None && off.Reason == BloodFXGibResolveReason.SourceOff && off.MissingKind == BloodFXGibKind.None,
                    $"A Jester Snipping death with the Jester Off took {off.Kind} ({off.Reason}, missing {off.MissingKind}).");
            }, FullHandler);
        }

        private static void AssertFollowsCauses(
            in BloodFXPolicy policy, string key, int cause, bool spawnBody, BloodFXGibKind missingKind,
            BloodFXGibKind expectedKind, BloodFXGibResolveReason expectedReason)
        {
            for (uint counter = 1u; counter <= 10u; counter++)
            {
                BloodFXGibResolution resolution = BloodFXGibResolver.ResolveOwner(
                    policy, key, BloodFXGibKind.None, cause, spawnBody, BloodFXGibMotion.None, RollSeed(counter), SupportedMask());
                Assert(resolution.Kind == expectedKind && resolution.Reason == expectedReason && resolution.MissingKind == missingKind
                       && resolution.SourceIndex == -1 && resolution.SourceKey == key,
                    $"'{key}' cause {cause}: resolved {resolution.Kind} ({resolution.Reason}, missing {resolution.MissingKind}, source "
                    + $"{resolution.SourceIndex} '{resolution.SourceKey}'); expected {expectedKind} ({expectedReason}) from the cause rules, "
                    + $"missing {missingKind}.");

                // A claim forged for the missing kind would be refused.
                var forged = new BloodFXGibClaim(Slot, cause, policy.Epoch, Place(), 90f, default, 4, false, missingKind, counter, key);
                Assert(BloodFXGibResolver.ExpectedKind(policy, forged, SupportedMask(), BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == expectedKind,
                    $"'{key}': the host expects another kind than the cause rules give, or would accept a {missingKind} claim nobody can show.");
            }
        }

        private static void PartialWithoutHandlerStaysVanilla()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy s1 = RulesPolicy(GibRules(FullMask, 100, Bits(Gunshots), 100), Bits(Blast));
                for (uint counter = 1u; counter <= 10u; counter++)
                {
                    BloodFXGibResolution resolution = BloodFXGibResolver.ResolveOwner(
                        s1, "", BloodFXGibKind.None, Gunshots, true, BloodFXGibMotion.None, RollSeed(counter), SupportedMask());
                    Assert(resolution.Kind == BloodFXGibKind.None && resolution.Reason == BloodFXGibResolveReason.NoHandler
                           && resolution.RuleKind == BloodFXGibKind.Partial && resolution.MissingKind == BloodFXGibKind.None,
                        $"An untagged Gunshots death resolved {resolution.Kind} ({resolution.Reason}, rule {resolution.RuleKind}); "
                        + "expected vanilla for want of a Partial handler.");

                    // The owner sends no claim; one forged for Partial would be refused.
                    var forged = new BloodFXGibClaim(Slot, Gunshots, s1.Epoch, Place(), 90f, default, 4, false, BloodFXGibKind.Partial, counter, "");
                    Assert(BloodFXGibResolver.ExpectedKind(s1, forged, SupportedMask(), BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == BloodFXGibKind.None,
                        "The host would accept a Partial claim nobody can show.");
                }
            }, FullHandler);
        }

        private static void ForestGiantWithoutSpillNeedsBody()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy policy = RulesPolicy(GibRules(FullMask, 100, 0u, 0), Bits(Crushing));
                BloodFXGibResolution eaten = BloodFXGibResolver.ResolveOwner(
                    policy, "ForestGiant", BloodFXGibKind.None, Crushing, false, BloodFXGibMotion.None, RollSeed(1u), SupportedMask());
                Assert(eaten.Kind == BloodFXGibKind.None && eaten.Reason == BloodFXGibResolveReason.NeedsBody
                       && eaten.RuleKind == BloodFXGibKind.Full && eaten.MissingKind == BloodFXGibKind.Spill && eaten.SourceKey == "ForestGiant",
                    $"A giant's Crushing death without a body took {eaten.Kind} ({eaten.Reason}, rule {eaten.RuleKind}, missing "
                    + $"{eaten.MissingKind}); Full removes a body that never exists.");
                Assert(BloodFXGibResolver.ResolveOwner(policy, "ForestGiant", BloodFXGibKind.None, Crushing, true, BloodFXGibMotion.None, RollSeed(1u), SupportedMask()).Kind == BloodFXGibKind.Full,
                    "Setup: the same death with a body should burst through the cause rules.");
            }, FullHandler);
        }

        private static void MissingKindNoticeOncePerRound()
        {
            WithHandlers(() =>
            {
                Assert(BloodFXGibKindNotice.ShouldLog(BloodFXGibKind.Split), "The first Split notice of a round was suppressed.");
                Assert(!BloodFXGibKindNotice.ShouldLog(BloodFXGibKind.Split), "The Split notice repeated within a round.");
                Assert(BloodFXGibKindNotice.ShouldLog(BloodFXGibKind.Spill) && !BloodFXGibKindNotice.ShouldLog(BloodFXGibKind.Spill),
                    "One kind's notice silenced another's, or the Spill notice repeated.");
                Assert(!BloodFXGibKindNotice.ShouldLog(BloodFXGibKind.None), "A notice was offered for None.");

                BloodFXGibKindNotice.Reset();
                Assert(BloodFXGibKindNotice.ShouldLog(BloodFXGibKind.Split) && BloodFXGibKindNotice.ShouldLog(BloodFXGibKind.Spill),
                    "A round clear did not re-arm the notices.");
            });
        }

        private static void FullSourceNeedsBody()
        {
            WithHandlers(() =>
            {
                BloodFXPolicy policy = RulesPolicy(BloodFXGibRules.Defaults(Salt, FullMask), Bits(Blast));
                BloodFXGibResolution noBody = BloodFXGibResolver.ResolveOwner(
                    policy, "Jester", BloodFXGibKind.None, Mauling, false, BloodFXGibMotion.None, RollSeed(1u), SupportedMask());
                Assert(noBody.Kind == BloodFXGibKind.None && noBody.Reason == BloodFXGibResolveReason.NeedsBody && noBody.RuleKind == BloodFXGibKind.Full,
                    $"A Full source on a no-body death took {noBody.Kind} ({noBody.Reason}); Full removes a body that never exists.");
                Assert(BloodFXGibResolver.ResolveOwner(policy, "Jester", BloodFXGibKind.None, Mauling, true, BloodFXGibMotion.None, RollSeed(1u), SupportedMask()).Kind == BloodFXGibKind.Full,
                    "Setup: the same death with a body should burst.");
            }, FullHandler);
        }

        private static void RollIsDeterministic()
        {
            WithHandlers(() =>
            {
                uint seed = BloodFXGibRoll.Seed(5u, 2, 17u, Salt);
                Assert(BloodFXGibRoll.Seed(5u, 2, 17u, Salt) == seed, "The same roll inputs gave two seeds.");
                Assert(BloodFXGibRoll.Seed(5u, 2, 18u, Salt) != seed && BloodFXGibRoll.Seed(6u, 2, 17u, Salt) != seed
                       && BloodFXGibRoll.Seed(5u, 3, 17u, Salt) != seed && BloodFXGibRoll.Seed(5u, 2, 17u, Salt + 1u) != seed,
                    "A roll input (counter, epoch, slot or salt) did not change the seed.");

                uint mask = SupportedMask();
                BloodFXPolicy policy = RulesPolicy(GibRules(FullMask, 50, 0u, 0, (BloodFXGibSourceTable.JesterIndex, BloodFXGibKind.Full, 50)), Bits(Blast));
                const int deaths = 4000;
                int jesterGibs = 0;
                int blastGibs = 0;
                for (uint counter = 1u; counter <= deaths; counter++)
                {
                    uint s = RollSeed(counter);
                    BloodFXGibKind first = BloodFXGibResolver.Resolve(
                        policy, "Jester", Mauling, BloodFXGibMotion.None, s, mask, BloodFXGibKindRegistry.RegisteredMask).Kind;
                    BloodFXGibKind again = BloodFXGibResolver.Resolve(
                        policy, "Jester", Mauling, BloodFXGibMotion.None, RollSeed(counter), mask, BloodFXGibKindRegistry.RegisteredMask).Kind;
                    Assert(first == again, $"Counter {counter}: the same death resolved {first}, then {again}.");
                    if (first == BloodFXGibKind.Full)
                        jesterGibs++;
                    if (BloodFXGibResolver.Resolve(policy, "", Blast, BloodFXGibMotion.None, s, mask, BloodFXGibKindRegistry.RegisteredMask).Kind == BloodFXGibKind.Full)
                        blastGibs++;

                    int percent = BloodFXGibRoll.Percent(s, BloodFXGibRollChannel.Source);
                    Assert(percent >= 0 && percent < 100, $"Counter {counter}: the roll drew {percent}%.");
                    Assert(BloodFXGibRoll.Passes(s, BloodFXGibRollChannel.Source, 100) && !BloodFXGibRoll.Passes(s, BloodFXGibRollChannel.Source, 0),
                        $"Counter {counter}: chance 100 missed or chance 0 passed.");
                }

                Assert(jesterGibs > deaths * 4 / 10 && jesterGibs < deaths * 6 / 10,
                    $"A 50% source rule gibbed {jesterGibs} of {deaths} deaths.");
                Assert(blastGibs > deaths * 4 / 10 && blastGibs < deaths * 6 / 10,
                    $"A 50% 'Burst Chance' gibbed {blastGibs} of {deaths} deaths.");
            }, FullHandler);
        }

        private static void HostRecomputesTheRoll()
        {
            WithHandlers(() =>
            {
                uint mask = SupportedMask();
                BloodFXPolicy policy = RulesPolicy(GibRules(FullMask, 100, 0u, 0, (BloodFXGibSourceTable.JesterIndex, BloodFXGibKind.Full, 50)), Bits(Blast));

                uint hit = 0u;
                uint miss = 0u;
                for (uint counter = 1u; counter < 1000u && (hit == 0u || miss == 0u); counter++)
                {
                    BloodFXGibKind kind = BloodFXGibResolver.ResolveOwner(policy, "Jester", BloodFXGibKind.None, Mauling, true, BloodFXGibMotion.None, RollSeed(counter), mask).Kind;
                    if (kind == BloodFXGibKind.Full && hit == 0u)
                        hit = counter;
                    else if (kind == BloodFXGibKind.None && miss == 0u)
                        miss = counter;
                }

                Assert(hit != 0u && miss != 0u, "Setup: a 50% rule never both hit and missed.");

                BloodFXGibResolution won = BloodFXGibResolver.ResolveOwner(policy, "Jester", BloodFXGibKind.None, Mauling, true, BloodFXGibMotion.None, RollSeed(hit), mask);
                BloodFXGibClaim genuine = RoundTripClaim(OwnerClaim(policy, Mauling, hit, won));
                Assert(BloodFXGibResolver.ExpectedKind(policy, genuine, mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == genuine.Kind,
                    "The host refused a genuine Jester claim.");

                var tampered = new BloodFXGibClaim(Slot, Mauling, policy.Epoch, Place(), 90f, default, 4, false, BloodFXGibKind.Split, hit, "Jester");
                Assert(BloodFXGibResolver.ExpectedKind(policy, tampered, mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) != tampered.Kind,
                    "The host would accept a claim whose kind the rules never selected.");

                var reRolled = new BloodFXGibClaim(Slot, Mauling, policy.Epoch, Place(), 90f, default, 4, false, BloodFXGibKind.Full, miss, "Jester");
                Assert(BloodFXGibResolver.ExpectedKind(policy, reRolled, mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) != reRolled.Kind,
                    "The host would accept a Full claim for a death whose roll missed.");

                var untagged = new BloodFXGibClaim(Slot, Mauling, policy.Epoch, Place(), 90f, default, 4, false, BloodFXGibKind.Full, hit, "");
                Assert(BloodFXGibResolver.ExpectedKind(policy, untagged, mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) != untagged.Kind,
                    "The host would accept a Full claim for an untagged Mauling death.");
            }, FullHandler);
        }

        private static void ApiBindsByReflection()
        {
            WithHandlers(() =>
            {
                Type api = typeof(BloodFXGibRules).Assembly.GetType("Y4NGZCompany.Experience.BloodFX.BloodFXGibApi");
                Assert(api != null && api.IsPublic && api.IsAbstract && api.IsSealed,
                    "Y4NGZCompany.Experience.BloodFX.BloodFXGibApi is not a public static class.");
                PropertyInfo isAvailable = api.GetProperty("IsAvailable", BindingFlags.Public | BindingFlags.Static);
                MethodInfo requestGib = api.GetMethod(
                    "RequestGib", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(PlayerControllerB), typeof(string), typeof(int) }, null);
                Assert(isAvailable != null && isAvailable.PropertyType == typeof(bool) && isAvailable.CanRead,
                    "IsAvailable is not a public static bool property.");
                Assert(requestGib != null && requestGib.ReturnType == typeof(bool),
                    "RequestGib(PlayerControllerB, string, int) is not a public static bool method.");
                Assert(api.GetMember("RequestGib", BindingFlags.Public | BindingFlags.Static).Length == 1,
                    "RequestGib has overloads; a caller binding it by name alone would be ambiguous.");

                var local = new PlayerControllerB();
                Assert(!(bool)isAvailable.GetValue(null), "IsAvailable with no API host installed.");
                Assert(!Request(requestGib, local, "SimonSays", 1), "RequestGib accepted with no API host installed.");

                BloodFXPolicy policy = RulesPolicy(BloodFXGibRules.Defaults(Salt, FullMask), Bits(Blast));
                var host = new FakeApiHost(policy, local) { Frame = 9000 };
                BloodFXGibApi.Host = host;
                Assert((bool)isAvailable.GetValue(null), "IsAvailable is false with a ready kit and a policy with rules.");

                Assert(Request(requestGib, local, "SimonSays", (int)BloodFXGibKind.Full),
                    "A living local victim with the Creature Mod rule at Full was refused.");
                Assert(BloodFXGibPending.TryConsume(Slot, 9000, out BloodFXGibPendingSource tag) && tag.SourceKey == "SimonSays"
                       && tag.Frame == 9000 && tag.Killer == null,
                    $"The accepted request tagged '{tag.SourceKey}' at frame {tag.Frame}.");

                Assert(Request(requestGib, local, "jester", (int)BloodFXGibKind.Full)
                       && BloodFXGibPending.TryConsume(Slot, 9000, out BloodFXGibPendingSource canonical) && canonical.SourceKey == "Jester",
                    "A BloodVFX source key in another case was not tagged in its canonical spelling.");

                string longest = new string('k', BloodFXGibSourceTable.MaxKeyBytes);
                Assert(Request(requestGib, local, longest, 1) && BloodFXGibPending.TryConsume(Slot, 9000, out _), "A 32-character key was refused.");

                AssertRefused(requestGib, new PlayerControllerB(), "SimonSays", 1, "a remote victim");
                AssertRefused(requestGib, null, "SimonSays", 1, "a null victim");
                host.LocalAlive = false;
                AssertRefused(requestGib, local, "SimonSays", 1, "a dead victim");
                host.LocalAlive = true;
                AssertRefused(requestGib, local, "SimonSays", 0, "kind 0");
                AssertRefused(requestGib, local, "SimonSays", 9, "kind 9");
                AssertRefused(requestGib, local, "SimonSays", (int)BloodFXGibKind.Split, "a kind the Creature Mod rule does not name");
                AssertRefused(requestGib, local, "Simon Says", 1, "a key with a space");
                AssertRefused(requestGib, local, "", 1, "an empty key");
                AssertRefused(requestGib, local, null, 1, "a null key");
                AssertRefused(requestGib, local, longest + "k", 1, "a 33-character key");

                host.Policy = RulesPolicy(GibRules(FullMask, 100, 0u, 0, (BloodFXGibSourceTable.CreatureModIndex, BloodFXGibKind.None, 100)), Bits(Blast));
                AssertRefused(requestGib, local, "SimonSays", 1, "a key under Creature Mod Off");
                host.Policy = policy;

                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Full);
                AssertRefused(requestGib, local, "SimonSays", 1, "Full with no Full handler on this machine");
                BloodFXGibKindRegistry.Register(FullHandler);

                host.Policy = new BloodFXPolicy(RulesEpoch, true, false, Bits(Blast), 60f);
                Assert(!(bool)isAvailable.GetValue(null), "IsAvailable under a host that sends no gib rules.");
                AssertRefused(requestGib, local, "SimonSays", 1, "a host without gib rules");
                host.Policy = policy;

                host.GibKitReady = false;
                Assert(!(bool)isAvailable.GetValue(null), "IsAvailable without the gib kit.");
                AssertRefused(requestGib, local, "SimonSays", 1, "a machine without the gib kit");

                BloodFXGibApi.Host = null;
                Assert(!(bool)isAvailable.GetValue(null), "IsAvailable after the API host was removed.");
            }, FullHandler);
        }

        private static void ApiBodyGibbedQuery()
        {
            try
            {
                Type api = typeof(BloodFXGibRules).Assembly.GetType("Y4NGZCompany.Experience.BloodFX.BloodFXGibApi");
                MethodInfo method = api.GetMethod(
                    "IsBodyGibbed", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(int) }, null);
                Assert(method != null && method.ReturnType == typeof(bool), "IsBodyGibbed(int) is not a public static bool method.");
                var query = (Func<int, bool>)Delegate.CreateDelegate(typeof(Func<int, bool>), method);

                BloodFXGibApi.BodyGibbedQuery = null;
                Assert(!BloodFXGibApi.IsBodyGibbed(0) && !query(Slot), "The API reported a gib before installation.");
                var ledger = new BloodFXGibLedger();
                BloodFXGibApi.BodyGibbedQuery = slot => ledger.IsBodyGibbed(slot);
                ledger.RecordDeath(Slot, Blast, Owner, 10.0, Place(), bodyKept: true);
                Assert(!query(Slot), "The API reported an ordinary death as gibbed.");
                AssertVerdict(ledger.Submit(Owner, KindClaimAt(BloodFXGibKind.Partial), Check(10.1)),
                    BloodFXGibClaimVerdict.Accepted, "The API's ledger-backed Partial claim");
                Assert(query(Slot) && !query(Slot + 1), "The reflected API did not identify only the certified slot.");
                ledger.InvalidateSlot(Slot);
                Assert(!query(Slot), "The reflected API retained an invalidated gib.");

                BloodFXGibApi.BodyGibbedQuery = _ => throw new InvalidOperationException("Query unavailable");
                Assert(!query(Slot), "A failed API query did not return false.");
            }
            finally
            {
                BloodFXGibApi.BodyGibbedQuery = null;
            }
        }

        private static bool Request(MethodInfo requestGib, PlayerControllerB victim, string sourceKey, int kind)
        {
            return (bool)requestGib.Invoke(null, new object[] { victim, sourceKey, kind });
        }

        private static void AssertRefused(MethodInfo requestGib, PlayerControllerB victim, string sourceKey, int kind, string what)
        {
            Assert(!Request(requestGib, victim, sourceKey, kind), $"RequestGib accepted {what}.");
            Assert(!BloodFXGibPending.HasPending, $"RequestGib refused {what} but left a tag.");
        }

        private static void ApiVictimRuleAcceptsHostDummy()
        {
            // y4ngz313/Y4NGZPerformance#48: host 0 at slot 0, client 1 at slot 1. A DebugTools dummy
            // takes a slot above them with the host's actualClientId, owned by the host and unlisted.
            const ulong host = 0;
            const ulong client = 1;
            var clients = new Dictionary<ulong, int> { { host, 0 }, { client, 1 } };

            Assert(BloodFXGibApiGate.OwnsVictim(false, true, host, host, 2, host, host, clients),
                "The host was refused its own controlled debug dummy at slot 2.");
            Assert(!BloodFXGibApiGate.OwnsVictim(false, true, host, host, 1, client, client, clients),
                "The host was allowed to tag client 1's real player at slot 1.");
            Assert(!BloodFXGibApiGate.OwnsVictim(false, true, client, host, 2, host, host, clients),
                "Client 1 was allowed to tag the host's debug dummy at slot 2.");
            Assert(!BloodFXGibApiGate.OwnsVictim(false, false, host, host, 3, host, host, clients),
                "The host was allowed to tag the uncontrolled spare slot 3, which the claim rule alone accepts.");
            Assert(!BloodFXGibApiGate.OwnsVictim(false, false, host, host, 1, 5, host, clients),
                "The host was allowed to tag disconnected client 5's uncontrolled slot 1; isPlayerControlled is the only guard, since the claim rule alone accepts it.");
            Assert(BloodFXGibApiGate.OwnsVictim(true, true, client, host, 1, client, client, clients),
                "Client 1 was refused its own local player.");
        }

        private static void VanillaSourceTagsOwnedVictimSlot()
        {
            // The facts of ApiVictimRuleAcceptsHostDummy: host 0 at slot 0, client 1 at slot 1, and a
            // DebugTools dummy at slot 2 with the host's actualClientId, owned by the host and unlisted.
            const ulong host = 0;
            const ulong client = 1;
            var clients = new Dictionary<ulong, int> { { host, 0 }, { client, 1 } };
            var killer = new object();
            string ghostGirl = BloodFXGibSourceTable.Key(BloodFXGibSourceTable.GhostGirlIndex);

            WithHandlers(() =>
            {
                BloodFXGibApiVictim own = VictimAsSeen(true, client, host, 1, client, client, clients, alive: true);
                int token = BloodFXGibApiGate.TagSource(own, "Jester", 500, killer);
                Assert(token != 0 && BloodFXGibPending.HasPendingFor(1) && !BloodFXGibPending.HasPendingFor(0) && !BloodFXGibPending.HasPendingFor(2),
                    "Client 1's own living local player was not tagged under its slot 1, or the tag went to another slot.");
                Assert(BloodFXGibPending.TryConsume(1, 500, out BloodFXGibPendingSource ownTag) && ownTag.SourceKey == "Jester"
                       && ReferenceEquals(ownTag.Killer, killer) && ownTag.Token == token,
                    $"Client 1's own death took '{ownTag.SourceKey}', expected its Jester tag with its killer.");
                BloodFXGibPending.Clear();

                BloodFXGibApiVictim dummy = VictimAsSeen(false, host, host, 2, host, host, clients, alive: true);
                token = BloodFXGibApiGate.TagSource(dummy, ghostGirl, 500, killer);
                Assert(token != 0 && BloodFXGibPending.HasPendingFor(2) && !BloodFXGibPending.HasPendingFor(0),
                    "The host's living debug dummy was not tagged under its slot 2, or the tag went to the host player's slot 0.");
                Assert(BloodFXGibPending.TryConsume(2, 500, out BloodFXGibPendingSource dummyTag) && dummyTag.SourceKey == "GhostGirl",
                    $"The debug dummy's death took '{dummyTag.SourceKey}', expected GhostGirl.");
                BloodFXGibPending.Clear();

                BloodFXGibApiVictim dummyFromClient = VictimAsSeen(false, client, host, 2, host, host, clients, alive: true);
                Assert(BloodFXGibApiGate.TagSource(dummyFromClient, ghostGirl, 500, killer) == 0 && !BloodFXGibPending.HasPending,
                    "Client 1 tagged the host's debug dummy at slot 2; only the host owns that death.");
                BloodFXGibPending.Clear();

                BloodFXGibApiVictim remote = VictimAsSeen(false, host, host, 1, client, client, clients, alive: true);
                Assert(BloodFXGibApiGate.TagSource(remote, "Jester", 500, killer) == 0 && !BloodFXGibPending.HasPending,
                    "The host tagged client 1's real player at slot 1; client 1's own machine owns that death.");
                BloodFXGibPending.Clear();

                Assert(BloodFXGibApiGate.TagSource(new BloodFXGibApiVictim(false, true, 1), "Jester", 500, killer) == 0
                       && !BloodFXGibPending.HasPending,
                    "A living victim this machine does not own was tagged.");
                BloodFXGibPending.Clear();

                BloodFXGibApiVictim deadDummy = VictimAsSeen(false, host, host, 2, host, host, clients, alive: false);
                Assert(BloodFXGibApiGate.TagSource(deadDummy, ghostGirl, 500, killer) == 0 && !BloodFXGibPending.HasPending,
                    "The host tagged its debug dummy after it died.");
                BloodFXGibPending.Clear();

                BloodFXGibApiVictim deadOwn = VictimAsSeen(true, client, host, 1, client, client, clients, alive: false);
                Assert(BloodFXGibApiGate.TagSource(deadOwn, "Jester", 500, killer) == 0 && !BloodFXGibPending.HasPending,
                    "Client 1 tagged its own local player after it died.");
            });
        }

        /// <summary>
        /// The victim as BloodFXGibApiHost.DescribeVictim builds it from a controlled slot's facts:
        /// owned (BloodFXGibApiGate.OwnsVictim) gives a local victim with its slot, anything else default.
        /// </summary>
        private static BloodFXGibApiVictim VictimAsSeen(
            bool isLocalPlayer,
            ulong localClientId,
            ulong serverClientId,
            int slot,
            ulong slotActualClientId,
            ulong slotOwnerClientId,
            IReadOnlyDictionary<ulong, int> clients,
            bool alive)
        {
            bool owns = BloodFXGibApiGate.OwnsVictim(
                isLocalPlayer, true, localClientId, serverClientId, slot, slotActualClientId, slotOwnerClientId, clients);
            return owns ? new BloodFXGibApiVictim(true, alive, slot) : default;
        }

        private static void PendingTagsArePerVictimSlot()
        {
            // y4ngz313/Y4NGZPerformance#48: the host player at slot 0 and a debug dummy at slot 2,
            // both owned by the host, can be tagged and killed in the same frame.
            const int hostSlot = 0;
            const int dummySlot = 2;
            WithHandlers(() =>
            {
                int dummyToken = BloodFXGibPending.Set(dummySlot, "EyelessDog", BloodFXGibKind.None, 300, null);
                Assert(!BloodFXGibPending.TryConsume(hostSlot, 300, out BloodFXGibPendingSource stolen) && string.IsNullOrEmpty(stolen.SourceKey),
                    $"The host player's death took the debug dummy's '{stolen.SourceKey}' tag.");
                Assert(BloodFXGibPending.HasPendingFor(dummySlot), "The host player's death cleared the debug dummy's tag.");
                Assert(BloodFXGibPending.TryConsume(dummySlot, 300, out BloodFXGibPendingSource spike)
                       && spike.SourceKey == "EyelessDog" && spike.Token == dummyToken,
                    $"The debug dummy's death took '{spike.SourceKey}', expected its own EyelessDog tag.");
                Assert(!BloodFXGibPending.HasPending, "The debug dummy's consumed tag stayed pending.");

                BloodFXGibPending.Set(hostSlot, "Jester", BloodFXGibKind.None, 300, null);
                BloodFXGibPending.Set(dummySlot, "EyelessDog", BloodFXGibKind.None, 300, null);
                Assert(BloodFXGibPending.TryConsume(dummySlot, 300, out BloodFXGibPendingSource dog) && dog.SourceKey == "EyelessDog",
                    $"With both victims tagged in one frame, the debug dummy's death took '{dog.SourceKey}', expected EyelessDog.");
                Assert(BloodFXGibPending.TryConsume(hostSlot, 300, out BloodFXGibPendingSource jester) && jester.SourceKey == "Jester",
                    $"With both victims tagged in one frame, the host player's death took '{jester.SourceKey}', expected Jester.");
                Assert(!BloodFXGibPending.HasPending, "Two deaths that took their own tags left a tag pending.");

                int hostToken = BloodFXGibPending.Set(hostSlot, "Jester", BloodFXGibKind.None, 400, null);
                dummyToken = BloodFXGibPending.Set(dummySlot, "EyelessDog", BloodFXGibKind.None, 400, null);
                BloodFXGibPending.ClearIf(hostToken);
                Assert(!BloodFXGibPending.HasPendingFor(hostSlot) && BloodFXGibPending.HasPendingFor(dummySlot),
                    "The host player's killer's finalizer did not clear its own tag, or also cleared the debug dummy's.");
                BloodFXGibPending.ClearIf(dummyToken);
                Assert(!BloodFXGibPending.HasPending, "The debug dummy's killer's finalizer did not clear its own tag.");

                BloodFXGibPending.Set(dummySlot, "EyelessDog", BloodFXGibKind.None, 500, null);
                BloodFXGibPending.Set(hostSlot, "Jester", BloodFXGibKind.None, 502, null);
                Assert(!BloodFXGibPending.TryConsume(dummySlot, 502, out _) && !BloodFXGibPending.HasPendingFor(dummySlot),
                    "The debug dummy's two-frame-old tag was taken, or survived the consume that refused it.");
                Assert(BloodFXGibPending.TryConsume(hostSlot, 502, out BloodFXGibPendingSource fresh) && fresh.SourceKey == "Jester",
                    "Refusing the debug dummy's stale tag also lost the host player's fresh one.");

                BloodFXGibPending.Set(hostSlot, "Jester", BloodFXGibKind.None, 600, null);
                int first = BloodFXGibPending.Set(dummySlot, "EyelessDog", BloodFXGibKind.None, 600, null);
                int second = BloodFXGibPending.Set(dummySlot, "GhostGirl", BloodFXGibKind.None, 600, null);
                Assert(first != 0 && second != 0 && first != second, $"Tokens {first} and {second} are zero or equal.");
                Assert(BloodFXGibPending.TryConsume(dummySlot, 600, out BloodFXGibPendingSource latest) && latest.SourceKey == "GhostGirl" && latest.Token == second,
                    $"A second tag on the debug dummy's slot did not replace the first: got '{latest.SourceKey}'.");
                Assert(BloodFXGibPending.TryConsume(hostSlot, 600, out BloodFXGibPendingSource kept) && kept.SourceKey == "Jester",
                    $"A second tag on the debug dummy's slot replaced the host player's tag: got '{kept.SourceKey}'.");
            });
        }

        private static void DefaultRulesKeepBlastGibs()
        {
            WithHandlers(() => WithConfig(config =>
            {
                // Every new key at its default, 'Deaths That Burst The Body' = Blast, a host showing Full only.
                Dictionary<string, int> supported = BloodFXGibCauseList.SelectSupported(V81Causes());
                BloodFXGibRules rules = BloodFXGibRuleConfig.Bind(config).Read(Salt, FullMask, supported, null, null);
                var policy = new BloodFXPolicy(1u, true, false, BloodFXCauseMask.Parse("Blast", supported, null), 60f, rules);
                uint mask = SupportedMask();

                const uint counter = 1u;
                BloodFXGibResolution blast = BloodFXGibResolver.ResolveOwner(
                    policy, "", BloodFXGibKind.None, Blast, true, BloodFXGibMotion.None, BloodFXGibRoll.Seed(policy.Epoch, Slot, counter, rules.RoundSalt), mask);
                Assert(blast.Kind == BloodFXGibKind.Full && blast.Reason == BloodFXGibResolveReason.Selected
                       && blast.SourceKey.Length == 0 && blast.SourceIndex == -1,
                    $"An untagged Blast death under the defaults took {blast.Kind} ({blast.Reason}).");

                var velocity = new BloodFXGibVec3(0f, 6f, 160f);
                BloodFXGibClaim claim = RoundTripClaim(
                    new BloodFXGibClaim(Slot, Blast, policy.Epoch, Place(), 90f, velocity, 4, false, blast.Kind, counter, blast.SourceKey));
                Assert(BloodFXGibResolver.ExpectedKind(policy, claim, mask, BloodFXGibKindRegistry.RegisteredMask, ThisBuildFeatures, out _) == BloodFXGibKind.Full,
                    "The host would refuse a default Blast claim.");

                var ledger = new BloodFXGibLedger();
                ledger.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: false);
                BloodFXGibClaimResult result = ledger.Submit(Owner, claim, Check(1.25, epoch: policy.Epoch, survivorMax: 5, chunkMax: 9));
                AssertVerdict(result, BloodFXGibClaimVerdict.Accepted, "A default Blast claim");
                AssertV1OutcomeFields(result.Outcome, "The ledger's outcome");
                Assert(!result.StaleEpoch, "A claim under the current epoch was flagged stale.");
                AssertV1OutcomeFields(RoundTripOutcome(result.Outcome), "The outcome on the wire");

                BloodFXGibResolution gravity = BloodFXGibResolver.ResolveOwner(
                    policy, "", BloodFXGibKind.None, Gravity, true, BloodFXGibMotion.None, BloodFXGibRoll.Seed(policy.Epoch, Slot, counter + 1u, rules.RoundSalt), mask);
                Assert(gravity.Kind == BloodFXGibKind.None && gravity.Reason == BloodFXGibResolveReason.CauseNotSelected,
                    $"An untagged Gravity death under the defaults took {gravity.Kind} ({gravity.Reason}).");
            }), FullHandler);
        }

        private static void AssertV1OutcomeFields(in BloodFXGibOutcome outcome, string what)
        {
            Assert(outcome.DeathId == 1u && outcome.Seed == 7u && outcome.Yaw == 90f && outcome.SuitId == 4 && !outcome.InShip
                   && outcome.LifetimeSeconds == 60f && outcome.HostTime == 1.25f && outcome.SurvivorMax == 5 && outcome.ChunkMax == 9,
                $"{what} lost a v1 field: deathId {outcome.DeathId}, seed {outcome.Seed}, yaw {outcome.Yaw}, suit {outcome.SuitId}, "
                + $"inShip {outcome.InShip}, lifetime {outcome.LifetimeSeconds}, host time {outcome.HostTime}, maxima {outcome.SurvivorMax}/{outcome.ChunkMax}.");
            AssertClose(outcome.Position, Place(), $"{what} moved the claim position.");
            Assert(Math.Abs(outcome.Velocity.Magnitude - BloodFXGibClaim.MaxBodySpeed) < 2f * BloodFXGibClaim.VelocityStep,
                $"{what} carried a {outcome.Velocity.Magnitude} m/s body velocity, expected the {BloodFXGibClaim.MaxBodySpeed} m/s clamp to within the 1/64 m/s velocity grid.");
            Assert(outcome.Kind == BloodFXGibKind.Full && outcome.SourceKey.Length == 0,
                $"{what} carried kind {outcome.Kind} and key '{outcome.SourceKey}', expected Full and none.");
        }

        // ------------------------------------------------------------------ #1414 S3 spill

        private static readonly BloodFXGibVec3 SpillPlace = new BloodFXGibVec3(12f, 3.5f, -7f);

        // A giant holding its victim at the mouth and a bloom burst out of its host: distinct ids,
        // offsets and velocities, so a spill shows which creature it was anchored on.
        private static readonly BloodFXGibSpillAnchor GiantAnchor =
            new BloodFXGibSpillAnchor(4242UL, new BloodFXGibVec3(0.1f, 9.2f, 1.4f), new BloodFXGibVec3(1.5f, 0f, -2f));
        private static readonly BloodFXGibSpillAnchor BloomAnchor =
            new BloodFXGibSpillAnchor(5151UL, new BloodFXGibVec3(0f, 1.1f, 0.2f), new BloodFXGibVec3(0f, 0.5f, 0f));

        private static string GiantKey => BloodFXGibSourceTable.Key(BloodFXGibSourceTable.ForestGiantIndex);

        private static string BloomKey => BloodFXGibSourceTable.Key(BloodFXGibSourceTable.CadaverBloomIndex);

        private static void SpillGiantPublishesAnchoredOnce()
        {
            var scene = new FakeSpillScene { Now = 30.0 };
            scene.SetAnchor(BloodFXGibSpillStyle.Mouth, Slot, GiantAnchor);
            scene.SetAnchor(BloodFXGibSpillStyle.Burst, Slot, BloomAnchor);
            var handler = new BloodFXGibSpillHandler(scene);

            BloodFXGibOutcome outcome = SpillOutcome(41u, GiantKey, chunkMax: 14, inShip: true);
            handler.OnHostCertified(Slot, outcome);

            Assert(scene.Published.Count == 1 && handler.PendingCount == 0,
                $"A giant's death with its anchor published {scene.Published.Count} spill(s) and left {handler.PendingCount} waiting, expected one and none.");
            BloodFXGibSpill spill = scene.Published[0];
            Assert(spill.Style == BloodFXGibSpillStyle.Mouth, $"A giant's spill has style {spill.Style}, expected Mouth.");
            AssertAnchoredOn(spill, GiantAnchor, "A giant's spill");
            Assert(spill.ChunkCount == 7, $"A chunk maximum of 14 gave a giant's spill {spill.ChunkCount} chunks, expected 7.");
            AssertFromOutcome(spill, outcome, "A giant's spill");
            AssertAskedAt(scene, Slot, outcome.Position, "A giant's death");

            handler.Tick(30.5);
            handler.Tick(35.0);
            Assert(scene.Published.Count == 1, $"A giant's death published again on later ticks: {scene.Published.Count} spills.");
        }

        private static void SpillWithoutAnchorPublishesAnchorlessOnce()
        {
            var scene = new FakeSpillScene { Now = 50.0 };
            var handler = new BloodFXGibSpillHandler(scene);
            BloodFXGibOutcome outcome = SpillOutcome(42u, GiantKey);

            handler.OnHostCertified(Slot, outcome);
            Assert(scene.Published.Count == 0 && handler.PendingCount == 1,
                $"A giant's death without its anchor published {scene.Published.Count} at once and queued {handler.PendingCount}, expected none and one.");
            handler.Tick(50.0);
            handler.Tick(50.5);
            Assert(scene.Published.Count == 0, "A giant's death published before it waited AnchorWaitSeconds for its anchor.");

            handler.Tick(50.0 + BloodFXGibSpillHandler.AnchorWaitSeconds);
            Assert(scene.Published.Count == 1 && handler.PendingCount == 0,
                $"After AnchorWaitSeconds the death published {scene.Published.Count} spill(s) and left {handler.PendingCount} waiting, expected one and none.");
            BloodFXGibSpill spill = scene.Published[0];
            AssertAnchorless(spill, "The giant's spill without an anchor");
            Assert(spill.Style == BloodFXGibSpillStyle.Mouth, $"The anchorless giant's spill has style {spill.Style}, expected Mouth.");
            AssertFromOutcome(spill, outcome, "The anchorless giant's spill");
            AssertAskedAt(scene, Slot, outcome.Position, "The giant's death without an anchor");

            // The giant turning up later changes nothing: the death has had its spill.
            scene.SetAnchor(BloodFXGibSpillStyle.Mouth, Slot, GiantAnchor);
            handler.Tick(51.5);
            handler.Tick(60.0);
            Assert(scene.Published.Count == 1, $"A published death published again once its anchor appeared: {scene.Published.Count} spills.");
        }

        private static void SpillAnchorResolvingLaterPublishesOnce()
        {
            var scene = new FakeSpillScene { Now = 70.0 };
            var handler = new BloodFXGibSpillHandler(scene);
            BloodFXGibOutcome outcome = SpillOutcome(43u, GiantKey);

            handler.OnHostCertified(Slot, outcome);
            handler.Tick(70.4);
            Assert(scene.Published.Count == 0, "A death published before its anchor resolved or its wait ran out.");

            scene.SetAnchor(BloodFXGibSpillStyle.Mouth, Slot, GiantAnchor);
            handler.Tick(70.6);
            Assert(scene.Published.Count == 1 && handler.PendingCount == 0,
                $"The tick that resolved the anchor published {scene.Published.Count} spill(s) and left {handler.PendingCount} waiting, expected one and none.");
            AssertAnchoredOn(scene.Published[0], GiantAnchor, "The spill whose anchor resolved late");
            AssertFromOutcome(scene.Published[0], outcome, "The spill whose anchor resolved late");
            AssertAskedAt(scene, Slot, outcome.Position, "The death whose anchor resolved late");

            handler.Tick(70.0 + BloodFXGibSpillHandler.AnchorWaitSeconds);
            handler.Tick(80.0);
            Assert(scene.Published.Count == 1, $"A death published on its anchor published again: {scene.Published.Count} spills.");
        }

        private static void SpillOriginPrefersNearAnchor()
        {
            var near = new BloodFXGibVec3(SpillPlace.X + 2f, SpillPlace.Y + 5f, SpillPlace.Z - 1f);
            BloodFXGibVec3 origin = BloodFXGibSpillLayout.Origin(true, near, SpillPlace, out bool used);
            Assert(used && Same(origin, near), $"An anchor 5.5 m from the place of death gave origin {origin} (anchor used {used}), expected the anchor.");

            origin = BloodFXGibSpillLayout.Origin(false, near, SpillPlace, out used);
            Assert(!used && Same(origin, SpillPlace), $"A missing anchor gave origin {origin} (anchor used {used}), expected the place of death.");

            var strayed = new BloodFXGibVec3(SpillPlace.X, SpillPlace.Y + BloodFXGibSpillLayout.MaxAnchorDriftMetres + 0.1f, SpillPlace.Z);
            origin = BloodFXGibSpillLayout.Origin(true, strayed, SpillPlace, out used);
            Assert(!used && Same(origin, SpillPlace), $"An anchor past MaxAnchorDriftMetres gave origin {origin} (anchor used {used}), expected the place of death.");

            // A bloom this peer has not yet moved off its standby point.
            origin = BloodFXGibSpillLayout.Origin(true, new BloodFXGibVec3(1200f, -300f, 0f), SpillPlace, out used);
            Assert(!used && Same(origin, SpillPlace), $"A bloom still on standby gave origin {origin}, expected the place of death.");
        }

        private static void SpillCadaverLivePathBurstsFromBloom()
        {
            var scene = new FakeSpillScene { Now = 80.0 };
            scene.SetAnchor(BloodFXGibSpillStyle.Mouth, Slot, GiantAnchor);
            scene.SetAnchor(BloodFXGibSpillStyle.Burst, Slot, BloomAnchor);
            var handler = new BloodFXGibSpillHandler(scene);

            BloodFXGibOutcome outcome = SpillOutcome(44u, BloomKey, chunkMax: 9);
            handler.OnHostCertified(Slot, outcome);

            Assert(scene.Published.Count == 1, $"A bloom's death with its anchor published {scene.Published.Count} spills, expected one.");
            BloodFXGibSpill spill = scene.Published[0];
            Assert(spill.Style == BloodFXGibSpillStyle.Burst, $"A bloom's spill has style {spill.Style}, expected Burst.");
            AssertAnchoredOn(spill, BloomAnchor, "A bloom's spill");
            Assert(spill.ChunkCount == 5, $"A chunk maximum of 9 gave a bloom's spill {spill.ChunkCount} chunks, expected 5.");
            AssertFromOutcome(spill, outcome, "A bloom's spill");
            AssertAskedAt(scene, Slot, outcome.Position, "A bloom's death");
        }

        private static void SpillCadaverDyingInfectedPathCertifies()
        {
            var scene = new FakeSpillScene { Now = 90.0 };
            scene.SetAnchor(BloodFXGibSpillStyle.Mouth, Slot, GiantAnchor);
            scene.SetAnchor(BloodFXGibSpillStyle.Burst, Slot, BloomAnchor);
            var spillHandler = new BloodFXGibSpillHandler(scene);
            uint deathId = 0u;
            BloodFXGibVec3 certifiedPlace = default;

            WithHandlers(() =>
            {
                // The infected victim already died of something else (here Gravity) when the bloom
                // burst out of it; the owner's hook resolves that death with the bloom's key and no body.
                BloodFXPolicy policy = RulesPolicy(BloodFXGibRules.Defaults(Salt, AllKindsMask), Bits(Blast));
                const uint counter = 6u;
                BloodFXGibResolution resolution = BloodFXGibResolver.ResolveOwner(
                    policy, BloomKey, BloodFXGibKind.None, Gravity, false, BloodFXGibMotion.None, RollSeed(counter), SupportedMask());
                Assert(resolution.Reason == BloodFXGibResolveReason.Selected && resolution.Kind == BloodFXGibKind.Spill
                       && resolution.SourceKey == BloomKey,
                    $"A no-body Gravity death under the bloom resolved {resolution.Kind} ({resolution.Reason}, key '{resolution.SourceKey}'), expected Spill.");

                BloodFXGibClaim claim = RoundTripClaim(OwnerClaim(policy, Gravity, counter, resolution));
                Assert(claim.Kind == BloodFXGibKind.Spill && claim.SourceKey == BloomKey && claim.Cause == Gravity,
                    $"The claim arrived as {claim.Kind} '{claim.SourceKey}' cause {claim.Cause}.");
                // The host checks the claim against the kinds the victim announced: its Hello carries
                // the kind bits of its registered handlers (BloodFXNet.LocalCapabilities), Spill among them.
                byte victimKinds = BloodFXKindCapabilities.KindMaskOf(
                    BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules
                    | BloodFXKindCapabilities.ForKindMask(BloodFXGibKindRegistry.RegisteredMask));
                Assert((victimKinds & (1 << (int)BloodFXGibKind.Spill)) != 0, "The victim's Hello does not announce Spill.");
                BloodFXGibKind expected = BloodFXGibResolver.ExpectedKind(policy, claim, SupportedMask(), victimKinds, ThisBuildFeatures, out _);
                Assert(expected == BloodFXGibKind.Spill, $"The host expects {expected} for the bloom's dying-infected claim, so it would refuse it.");

                // The host recorded the same no-body Gravity death in its KillPlayerClientRpc.
                var ledger = new BloodFXGibLedger();
                ledger.RecordDeath(Slot, Gravity, Owner, 90.0, Place(), bodyKept: false);
                BloodFXGibClaimResult result = ledger.Submit(Owner, claim, Check(90.1, epoch: policy.Epoch));
                AssertVerdict(result, BloodFXGibClaimVerdict.Accepted, "The bloom's dying-infected claim");
                Assert(result.Outcome.Kind == BloodFXGibKind.Spill && result.Outcome.SourceKey == BloomKey,
                    $"The ledger certified {result.Outcome.Kind} '{result.Outcome.SourceKey}', expected Spill from the bloom.");
                deathId = result.Outcome.DeathId;
                certifiedPlace = result.Outcome.Position;

                // As BloodFXGibNetwork.Certify does: the outcome's kind picks the registered handler.
                Assert(BloodFXGibKindRegistry.TryGet(result.Outcome.Kind, out IBloodFXGibKindHandler handler) && ReferenceEquals(handler, spillHandler),
                    "Setup: the Spill handler is not the one registered for Spill.");
                handler.OnHostCertified(claim.Slot, result.Outcome);
            }, spillHandler);

            Assert(scene.Published.Count == 1, $"The certified dying-infected death published {scene.Published.Count} spills, expected one.");
            BloodFXGibSpill spill = scene.Published[0];
            Assert(spill.Style == BloodFXGibSpillStyle.Burst, $"The dying-infected spill has style {spill.Style}, expected Burst.");
            AssertAnchoredOn(spill, BloomAnchor, "The dying-infected spill");
            Assert(spill.DeathId == deathId && deathId != 0u && spill.Seed == 7u && Same(spill.Fallback, Place()) && spill.ChunkCount == 7,
                $"The dying-infected spill carried death {spill.DeathId} (certified {deathId}), seed {spill.Seed}, place {spill.Fallback}, "
                + $"{spill.ChunkCount} chunks; expected the ledger's outcome and 7 chunks.");
            AssertAskedAt(scene, Slot, certifiedPlace, "The dying-infected death");
        }

        private static void SpillNeverTouchesHeadBodyOrItems()
        {
            var scene = new FakeSpillScene { Now = 100.0 };
            scene.SetAnchor(BloodFXGibSpillStyle.Mouth, Slot, GiantAnchor);
            var handler = new BloodFXGibSpillHandler(scene);
            Assert(!handler.RequiresBody, "Spill requires a body, so a giant's or a bloom's no-body death could never take it.");

            // ForestGiantAI.cs:908 and CadaverBloomAI.cs:279 as the KillPlayer prefix receives them
            // (deathAnimation 0), and with vanilla's own no-body coercion to -1 (PlayerControllerB.cs:6764-6767).
            AssertOwnerArgsKept(handler, false, 0, false, "the giant's KillPlayer");
            AssertOwnerArgsKept(handler, false, -1, false, "the giant's no-body KillPlayer");
            AssertOwnerArgsKept(handler, false, 0, true, "the bloom's KillPlayer");
            AssertOwnerArgsKept(handler, false, -1, true, "the bloom's no-body KillPlayer");

            BloodFXGibOutcome outcome = SpillOutcome(45u, GiantKey);
            handler.OnHostCertified(Slot, outcome);
            handler.ShowOutcome(outcome);
            handler.Tick(100.0 + 2 * BloodFXGibSpillHandler.AnchorWaitSeconds);
            Assert(scene.Published.Count == 1 && handler.PendingCount == 0,
                $"One certified death gave {scene.Published.Count} publishes and left {handler.PendingCount} waiting; expected exactly one and none.");
        }

        private static void SpillLayoutIsDeterministic()
        {
            const int variants = 3;
            var velocity = new BloodFXGibVec3(2f, 1f, -3f);
            BloodFXGibSpill spill = LayoutSpill(0x5EEDu, BloodFXGibSpillStyle.Burst, velocity);
            var first = new BloodFXGibSpillChunk[BloodFXGibSpillLayout.MaxChunks];
            var again = new BloodFXGibSpillChunk[BloodFXGibSpillLayout.MaxChunks];

            int count = BloodFXGibSpillLayout.Select(spill, variants, first);
            Assert(count == spill.ChunkCount && count == 7, $"A 7-chunk spill laid out {count} chunks.");
            Assert(BloodFXGibSpillLayout.Select(spill, variants, again) == count && SameChunks(first, again, count),
                "The same spill laid out different chunks twice.");
            Assert(BloodFXGibSpillLayout.Select(RoundTripSpill(spill), variants, again) == count && SameChunks(first, again, count),
                "A client laid the host's spill out differently after the wire.");
            Assert(BloodFXGibSpillLayout.Select(LayoutSpill(0x5EEDu + 1u, BloodFXGibSpillStyle.Burst, velocity), variants, again) == count
                   && !SameChunks(first, again, count),
                "A neighbouring seed laid out the same chunks.");

            Assert(BloodFXGibSpillLayout.Select(LayoutSpill(0x5EEDu, BloodFXGibSpillStyle.Burst, default), variants, again) == count,
                "A spill without inherited velocity laid out another count.");
            for (int i = 0; i < count; i++)
            {
                BloodFXGibSpillChunk moving = first[i];
                BloodFXGibSpillChunk resting = again[i];
                Assert(moving.Variant >= 0 && moving.Variant < variants, $"Chunk {i} drew variant {moving.Variant} of {variants}.");
                Assert(moving.Variant == resting.Variant && Same(moving.Offset, resting.Offset) && Same(moving.Spin, resting.Spin)
                       && Same(moving.Euler, resting.Euler),
                    $"The spill's velocity changed chunk {i}'s draw.");
                var inherited = new BloodFXGibVec3(
                    moving.Velocity.X - resting.Velocity.X, moving.Velocity.Y - resting.Velocity.Y, moving.Velocity.Z - resting.Velocity.Z);
                AssertClose(inherited, velocity, $"Chunk {i} did not inherit exactly the spill's velocity.");
            }

            Assert(BloodFXGibSpillLayout.Select(spill, 0, again) == 0, "A spill without chunk prefabs laid out chunks.");
            AssertSpillHeadings(BloodFXGibSpillStyle.Mouth, false);
            AssertSpillHeadings(BloodFXGibSpillStyle.Burst, true);
        }

        private static void SpillChunkCountTable()
        {
            int[,] table = { { 14, 7 }, { 0, 3 }, { 7, 4 }, { 16, 8 }, { 99, 8 }, { -3, 3 }, { 5, 3 }, { 12, 6 } };
            for (int i = 0; i < table.GetLength(0); i++)
            {
                int count = BloodFXGibSpillLayout.ChunkCount(table[i, 0]);
                Assert(count == table[i, 1], $"A chunk maximum of {table[i, 0]} gave {count} spill chunks, expected {table[i, 1]}.");
            }
        }

        private static void SpillWireRoundTripsAndRejectsMalformed()
        {
            var spill = new BloodFXGibSpill(
                0xDEADBEEFu, 0x01020304u, BloodFXGibSpillStyle.Mouth, 0x0102030405060708UL, new BloodFXGibVec3(0.25f, 9.5f, -1.75f),
                new BloodFXGibVec3(-40.5f, -219.53f, 124.59f), true, new BloodFXGibVec3(3f, -1f, 2f), 5, 123.5f);
            byte[] good = SpillBytes(spill);
            Assert(good.Length == BloodFXGibSpill.PayloadBytes && BloodFXGibSpill.MaxPayloadBytes <= 96
                   && BloodFXGibSpill.MaxPayloadBytes <= BloodFXWire.GibSpill.MaxPayloadBytes
                   && BloodFXWire.IsSendable(BloodFXWire.GibSpill, good, good.Length),
                $"A spill is {good.Length} bytes, documented {BloodFXGibSpill.PayloadBytes}, and must fit the {BloodFXWire.GibSpill.MaxPayloadBytes}-byte GibSpill ceiling.");

            BloodFXGibSpill back = RoundTripSpill(spill);
            Assert(back.DeathId == spill.DeathId && back.Seed == spill.Seed && back.Style == BloodFXGibSpillStyle.Mouth
                   && back.AnchorId == spill.AnchorId && Same(back.AnchorOffset, spill.AnchorOffset) && Same(back.Fallback, spill.Fallback)
                   && back.InShip && Same(back.Velocity, spill.Velocity) && back.ChunkCount == 5 && back.LifetimeSeconds == 123.5f,
                $"A spill lost a field on the wire: death {back.DeathId:X}, seed {back.Seed:X}, {back.Style}, anchor {back.AnchorId:X} at "
                + $"{back.AnchorOffset}, fallback {back.Fallback}, inShip {back.InShip}, velocity {back.Velocity}, {back.ChunkCount} chunks, {back.LifetimeSeconds} s.");
            BloodFXGibSpill burst = RoundTripSpill(new BloodFXGibSpill(1u, 2u, BloodFXGibSpillStyle.Burst, 0UL, default, default, false, default, 3, 10f));
            Assert(burst.Style == BloodFXGibSpillStyle.Burst && burst.AnchorId == 0UL && !burst.InShip && burst.ChunkCount == 3 && burst.LifetimeSeconds == 10f,
                "An anchorless Burst spill at the lower bounds lost a field on the wire.");

            // Layout: schema 0 | deathId 1-4 | seed 5-8 | style 9 | anchor id 10-17 | anchor offset 18-29 |
            // fallback 30-41 | inShip 42 | velocity 43-54 | chunk count 55 | lifetime 56-59.
            Assert(!DecodeSpill(WithByte(good, 9, 0)) && !DecodeSpill(WithByte(good, 9, 3)), "A spill of style 0 or 3 was accepted.");
            Assert(!DecodeSpill(WithByte(good, 55, 2)) && !DecodeSpill(WithByte(good, 55, 9)), "A spill of 2 or 9 chunks was accepted.");
            Assert(DecodeSpill(WithByte(good, 55, 3)) && DecodeSpill(WithByte(good, 55, 8)), "A spill of 3 or 8 chunks was rejected.");
            Assert(!DecodeSpill(SpillBytes(new BloodFXGibSpill(0u, 2u, BloodFXGibSpillStyle.Mouth, 0UL, default, default, false, default, 3, 60f))),
                "A spill with deathId 0 was accepted.");
            Assert(!DecodeSpill(WithSingle(good, 18, float.NaN)), "A spill with a NaN anchor offset was accepted.");
            Assert(!DecodeSpill(WithSingle(good, 34, float.PositiveInfinity)), "A spill with an infinite fallback was accepted.");
            Assert(!DecodeSpill(WithSingle(good, 51, float.NaN)), "A spill with a NaN velocity was accepted.");
            Assert(!DecodeSpill(WithSingle(good, 56, float.NaN)) && !DecodeSpill(WithSingle(good, 56, float.PositiveInfinity)),
                "A spill with a non-finite lifetime was accepted.");
            Assert(!DecodeSpill(WithSingle(good, 56, 9.5f)) && !DecodeSpill(WithSingle(good, 56, 300.5f)), "A spill lifetime outside 10-300 s was accepted.");
            Assert(DecodeSpill(WithSingle(good, 56, 10f)) && DecodeSpill(WithSingle(good, 56, 300f)), "A spill lifetime of 10 or 300 s was rejected.");
            Assert(!DecodeSpill(good, good.Length - 1), "A truncated spill was accepted.");
            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            Assert(!DecodeSpill(trailing), "A spill with a trailing byte was accepted.");

            // What the host builds always decodes: the constructor clamps what a reader refuses.
            var low = new BloodFXGibSpill(3u, 4u, BloodFXGibSpillStyle.Mouth, 9UL, default, default, false, new BloodFXGibVec3(30f, 0f, 40f), 1, 5f);
            Assert(Math.Abs(low.Velocity.Magnitude - BloodFXGibSpillLayout.MaxInheritedSpeed) < 0.001f
                   && low.ChunkCount == BloodFXGibSpillLayout.MinChunks && low.LifetimeSeconds == BloodFXGibOutcome.MinLifetimeSeconds,
                $"A 50 m/s, 1-chunk, 5 s spill became {low.Velocity.Magnitude} m/s, {low.ChunkCount} chunks, {low.LifetimeSeconds} s.");
            var high = new BloodFXGibSpill(3u, 4u, BloodFXGibSpillStyle.Burst, 9UL, default, default, false, default, 20, 1000f);
            Assert(high.ChunkCount == BloodFXGibSpillLayout.MaxChunks && high.LifetimeSeconds == BloodFXGibOutcome.MaxLifetimeSeconds,
                $"A 20-chunk, 1000 s spill became {high.ChunkCount} chunks, {high.LifetimeSeconds} s.");
            RoundTripSpill(low);
            RoundTripSpill(high);
        }

        private static void SpillClearDropsQueue()
        {
            var scene = new FakeSpillScene { Now = 10.0 };
            var handler = new BloodFXGibSpillHandler(scene);
            handler.OnHostCertified(Slot, SpillOutcome(51u, GiantKey));
            handler.OnHostCertified(Slot + 1, SpillOutcome(52u, BloomKey));
            Assert(scene.Published.Count == 0 && handler.PendingCount == 2, "Setup: two deaths without anchors did not both wait.");

            // ShipHasLeft, ReviveDeadPlayers, Disconnect and the session reset all clear the handler.
            handler.Clear();
            Assert(handler.PendingCount == 0, $"A clear left {handler.PendingCount} spills waiting.");
            scene.SetAnchor(BloodFXGibSpillStyle.Mouth, Slot, GiantAnchor);
            scene.SetAnchor(BloodFXGibSpillStyle.Burst, Slot + 1, BloomAnchor);
            handler.Tick(10.5);
            handler.Tick(10.0 + 2 * BloodFXGibSpillHandler.AnchorWaitSeconds);
            Assert(scene.Published.Count == 0, $"{scene.Published.Count} spill(s) from before the clear published into the next round.");

            scene.Now = 40.0;
            handler.OnHostCertified(Slot, SpillOutcome(53u, GiantKey));
            Assert(scene.Published.Count == 1 && scene.Published[0].DeathId == 53u, "A death after the clear did not publish on its anchor.");
        }

        private static void SpillOutcomesCountAsLiveOutcomes()
        {
            var ledger = new BloodFXGibLedger();
            for (int slot = 0; slot < 10; slot++)
            {
                // Four Full deaths, then six giant Spill deaths, none with a body.
                bool spill = slot >= 4;
                ledger.RecordDeath(slot, Crushing, Owner, slot, Place(), bodyKept: false);
                var claim = new BloodFXGibClaim(
                    slot, Crushing, 1u, Place(), 90f, default, 4, false,
                    spill ? BloodFXGibKind.Spill : BloodFXGibKind.Full, 1u, spill ? GiantKey : string.Empty);
                BloodFXGibClaimResult result = ledger.Submit(Owner, claim, Check(slot));
                AssertVerdict(result, BloodFXGibClaimVerdict.Accepted, $"Claim {slot + 1}");
                Assert(result.Outcome.Kind == claim.Kind, $"Claim {slot + 1} was certified as {result.Outcome.Kind}, not {claim.Kind}.");
            }

            Assert(ledger.ActiveCount == BloodFXGibLedger.MaxActiveOutcomes,
                $"{ledger.ActiveCount} outcomes are live, expected the {BloodFXGibLedger.MaxActiveOutcomes} bound with spills counted.");

            // A joiner gets only the kinds it announced (#1414 S2): without Spill, the live Full
            // deaths #3 and #4 alone; with Spill, the newest eight, spills included.
            var withoutSpill = new BloodFXGibSnapshot();
            ledger.CollectLive(10.0, withoutSpill, BloodFXKindCapabilities.KindMaskOf(BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules));
            Assert(withoutSpill.Count == 2 && withoutSpill[0].DeathId == 3u && withoutSpill[1].DeathId == 4u,
                $"A joiner without Spill was given {withoutSpill.Count} death(s), expected the live Full deaths #3 and #4 alone.");

            var snapshot = new BloodFXGibSnapshot();
            ledger.CollectLive(10.0, snapshot, BloodFXKindCapabilities.KindMaskOf(
                BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules | BloodFXCapabilities.KindSpill));
            Assert(snapshot.Count == 8 && snapshot[0].DeathId == 3u && snapshot[7].DeathId == 10u,
                "A Spill joiner's snapshot did not list the newest eight deaths, spills included, oldest first.");

            // Every chunk of a spill fits the pieces one outcome may keep live and one snapshot entry.
            Assert(BloodFXGibSpillLayout.MaxChunks <= BloodFXGibLayout.MaxPieces
                   && BloodFXGibSpillLayout.MaxChunks <= BloodFXGibSnapshot.MaxPiecesPerEntry,
                $"A spill throws up to {BloodFXGibSpillLayout.MaxChunks} chunks, past the {BloodFXGibLayout.MaxPieces} pieces one outcome may keep live.");
            for (int entry = 0; entry < snapshot.Count; entry++)
            {
                for (int piece = 0; piece < BloodFXGibSpillLayout.MaxChunks; piece++)
                    Assert(snapshot[entry].TryAddPiece(Pose(BloodFXGibCategory.Chunk, 0, false, entry, piece)), $"Entry {entry} refused chunk {piece}.");
            }

            var writer = new BloodFXWireWriter(BloodFXWire.GibSnapshot.MaxPayloadBytes);
            snapshot.Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.GibSnapshot.MaxPayloadBytes);
            var joined = new BloodFXGibSnapshot();
            Assert(joined.TryRead(ref reader) && joined.Count == 8 && joined[7].DeathId == 10u
                   && joined[7].PieceCount == BloodFXGibSpillLayout.MaxChunks,
                "A joiner could not read a snapshot of eight live deaths with every spill chunk.");
        }

        private static void SpillTrackVelocity()
        {
            var track = new BloodFXGibSpillTrack();
            Assert(!track.TryGetVelocity(out _) && track.Count == 0 && track.Slot == -1, "An empty track gave a velocity.");

            track.Record(Slot, 1.0, new BloodFXGibVec3(0f, 10f, 0f));
            Assert(track.TryGetVelocity(out BloodFXGibVec3 velocity) && Same(velocity, default),
                $"One sample gave velocity {velocity}, expected none.");

            // Five samples 0.1 s apart; the track keeps the last four. Over their three intervals the
            // anchor moved 0.9 m in 0.3 s (3 m/s); the dropped first interval (10 m/s), the last one
            // alone (5 m/s) and all five samples (4.75 m/s) give other answers.
            float[] xs = { 1f, 1.1f, 1.4f, 1.9f };
            for (int i = 0; i < xs.Length; i++)
                track.Record(Slot, 1.1 + 0.1 * i, new BloodFXGibVec3(xs[i], 10f, 0f));
            Assert(track.Count == BloodFXGibSpillTrack.Capacity && track.Slot == Slot && Math.Abs(track.LastTime - 1.4) < 1e-9,
                $"After five samples the track holds {track.Count} for slot {track.Slot}, newest at {track.LastTime}.");
            Assert(track.TryGetVelocity(out velocity), "A full track gave no velocity.");
            AssertClose(velocity, new BloodFXGibVec3(3f, 0f, 0f), "The anchor velocity is not taken over the last three intervals.");

            // The next victim's samples start over: no velocity from the last one's motion.
            track.Record(Slot + 1, 1.5, new BloodFXGibVec3(5f, 10f, 0f));
            Assert(track.Count == 1 && track.Slot == Slot + 1 && track.TryGetVelocity(out velocity) && Same(velocity, default),
                $"A sample for another slot kept {track.Count} samples and velocity {velocity}.");

            track.Clear();
            Assert(track.Count == 0 && track.Slot == -1 && !track.TryGetVelocity(out _), "Clear left samples.");

            // A bloom moved off its standby point is a teleport, not a launch.
            track.Record(Slot, 2.0, new BloodFXGibVec3(1200f, -300f, 0f));
            track.Record(Slot, 2.1, new BloodFXGibVec3(10f, 0f, 5f));
            Assert(track.TryGetVelocity(out velocity) && Same(velocity, default), $"A teleport gave velocity {velocity}, expected none.");

            var fast = new BloodFXGibSpillTrack();
            fast.Record(Slot, 3.0, new BloodFXGibVec3(0f, 0f, 0f));
            fast.Record(Slot, 3.1, new BloodFXGibVec3(0f, 0f, 1.5f));
            Assert(fast.TryGetVelocity(out velocity), "A two-sample track gave no velocity.");
            AssertClose(velocity, new BloodFXGibVec3(0f, 0f, BloodFXGibSpillLayout.MaxInheritedSpeed),
                "A 15 m/s anchor was not clamped to MaxInheritedSpeed along its motion.");

            var still = new BloodFXGibSpillTrack();
            still.Record(Slot, 4.0, new BloodFXGibVec3(0f, 0f, 0f));
            still.Record(Slot, 4.0, new BloodFXGibVec3(1f, 0f, 0f));
            Assert(still.TryGetVelocity(out velocity) && Same(velocity, default), $"Two samples at one time gave velocity {velocity}.");
        }

        private static void SpillQueueBoundPublishesOldestFirst()
        {
            var scene = new FakeSpillScene { Now = 5.0 };
            var handler = new BloodFXGibSpillHandler(scene);
            const int capacity = BloodFXGibSpillHandler.QueueCapacity;
            for (int slot = 0; slot < capacity; slot++)
                handler.OnHostCertified(slot, SpillOutcome((uint)slot + 1u, GiantKey, place: QueuePlace(slot)));
            Assert(scene.Published.Count == 0 && handler.PendingCount == capacity, $"Setup: {handler.PendingCount} of {capacity} deaths wait.");

            handler.OnHostCertified(capacity, SpillOutcome((uint)capacity + 1u, GiantKey, place: QueuePlace(capacity)));
            Assert(scene.Published.Count == 1 && scene.Published[0].DeathId == 1u && handler.PendingCount == capacity,
                $"A death at a full queue published {scene.Published.Count} spill(s), first death {(scene.Published.Count > 0 ? scene.Published[0].DeathId : 0u)}, "
                + $"and left {handler.PendingCount} waiting; expected the oldest out and {capacity} waiting.");
            AssertAnchorless(scene.Published[0], "The death pushed out of a full queue");

            // Every anchor shows up now, the first victim's included: each waiting death publishes
            // once on its own anchor, and the one already out does not publish again.
            for (int slot = 0; slot <= capacity; slot++)
                scene.SetAnchor(BloodFXGibSpillStyle.Mouth, slot, new BloodFXGibSpillAnchor(9000UL + (ulong)slot, GiantAnchor.Offset, default));
            handler.Tick(5.1);
            handler.Tick(10.0);
            Assert(scene.Published.Count == capacity + 1 && handler.PendingCount == 0,
                $"{capacity + 1} deaths gave {scene.Published.Count} publishes and left {handler.PendingCount} waiting.");
            for (uint deathId = 1u; deathId <= (uint)capacity + 1u; deathId++)
            {
                int times = 0;
                foreach (BloodFXGibSpill spill in scene.Published)
                {
                    if (spill.DeathId == deathId)
                        times++;
                }

                Assert(times == 1, $"Death {deathId} published {times} times, expected once.");
            }

            for (int i = 1; i < scene.Published.Count; i++)
            {
                BloodFXGibSpill spill = scene.Published[i];
                Assert(spill.AnchorId == 9000UL + spill.DeathId - 1UL, $"Death {spill.DeathId} was published on anchor {spill.AnchorId}, another victim's.");
            }

            // Each death, the one pushed out included, asked for its anchor at its own place of death.
            for (int slot = 0; slot <= capacity; slot++)
                AssertAskedAt(scene, slot, QueuePlace(slot), $"Death {slot + 1}");

            BloodFXGibVec3 QueuePlace(int slot) => new BloodFXGibVec3(SpillPlace.X + slot, SpillPlace.Y, SpillPlace.Z);
        }

        /// <summary>
        /// The host scene a Spill handler sees: a settable clock, anchors by style and slot, every
        /// anchor lookup with the place of death it was given, and every publish, in order.
        /// </summary>
        private sealed class FakeSpillScene : IBloodFXGibSpillScene
        {
            private readonly Dictionary<(BloodFXGibSpillStyle Style, int Slot), BloodFXGibSpillAnchor> _anchors =
                new Dictionary<(BloodFXGibSpillStyle Style, int Slot), BloodFXGibSpillAnchor>();

            internal readonly List<(int Slot, BloodFXGibVec3 DeathPlace)> Lookups = new List<(int Slot, BloodFXGibVec3 DeathPlace)>();

            internal readonly List<BloodFXGibSpill> Published = new List<BloodFXGibSpill>();

            public double Now { get; set; }

            internal void SetAnchor(BloodFXGibSpillStyle style, int slot, in BloodFXGibSpillAnchor anchor)
            {
                _anchors[(style, slot)] = anchor;
            }

            public bool TryResolveAnchor(BloodFXGibSpillStyle style, int slot, in BloodFXGibVec3 deathPlace, out BloodFXGibSpillAnchor anchor)
            {
                Lookups.Add((slot, deathPlace));
                return _anchors.TryGetValue((style, slot), out anchor);
            }

            public void Publish(in BloodFXGibSpill spill)
            {
                Published.Add(spill);
            }
        }

        /// <summary>A certified Spill outcome at <paramref name="place"/> (default <see cref="SpillPlace"/>), world space, as the host ledger hands it to the handler.</summary>
        private static BloodFXGibOutcome SpillOutcome(
            uint deathId, string sourceKey, int chunkMax = BloodFXGibCounts.DefaultMaxChunks, bool inShip = false, BloodFXGibVec3? place = null)
        {
            return new BloodFXGibOutcome(
                deathId, 0x51110000u + deathId, place ?? SpillPlace, 90f, new BloodFXGibVec3(0f, 1f, 0f), 4, inShip, 75f, 2.5f,
                BloodFXGibCounts.DefaultMaxSurvivors, chunkMax, BloodFXGibKind.Spill, sourceKey);
        }

        private static BloodFXGibSpill LayoutSpill(uint seed, BloodFXGibSpillStyle style, BloodFXGibVec3 velocity, int chunkCount = 7)
        {
            return new BloodFXGibSpill(
                9u, seed, style, BloomAnchor.NetworkObjectId, BloomAnchor.Offset, SpillPlace, false, velocity, chunkCount, 60f);
        }

        /// <summary>
        /// Over 64 seeds, every <paramref name="style"/> chunk without inherited velocity flies
        /// outward and up (<paramref name="upward"/>) or down, and the headings reach every quadrant:
        /// the azimuth covers the full turn in world axes.
        /// </summary>
        private static void AssertSpillHeadings(BloodFXGibSpillStyle style, bool upward)
        {
            var chunks = new BloodFXGibSpillChunk[BloodFXGibSpillLayout.MaxChunks];
            int quadrants = 0;
            for (uint seed = 1u; seed <= 64u; seed++)
            {
                int count = BloodFXGibSpillLayout.Select(LayoutSpill(seed, style, default, BloodFXGibSpillLayout.MaxChunks), 4, chunks);
                for (int i = 0; i < count; i++)
                {
                    BloodFXGibVec3 v = chunks[i].Velocity;
                    Assert(v.IsFinite && (upward ? v.Y > 0f : v.Y < 0f) && v.X * v.X + v.Z * v.Z > 0f,
                        $"A {style} chunk flew {v}; expected outward and {(upward ? "up" : "down")}.");
                    quadrants |= 1 << ((v.X >= 0f ? 1 : 0) | (v.Z >= 0f ? 2 : 0));
                }
            }

            Assert(quadrants == 0xF, $"{style} chunks never flew into some quadrant (mask 0x{quadrants:X}); the azimuth must cover the full turn.");
        }

        private static void AssertAnchoredOn(in BloodFXGibSpill spill, in BloodFXGibSpillAnchor anchor, string what)
        {
            Assert(spill.AnchorId == anchor.NetworkObjectId && Same(spill.AnchorOffset, anchor.Offset) && Same(spill.Velocity, anchor.Velocity),
                $"{what} is anchored on {spill.AnchorId} at {spill.AnchorOffset} moving {spill.Velocity}, expected {anchor.NetworkObjectId} at "
                + $"{anchor.Offset} moving {anchor.Velocity}.");
        }

        private static void AssertAnchorless(in BloodFXGibSpill spill, string what)
        {
            Assert(spill.AnchorId == 0UL && Same(spill.AnchorOffset, default) && Same(spill.Velocity, default),
                $"{what} is anchored on {spill.AnchorId} at {spill.AnchorOffset} moving {spill.Velocity}, expected no anchor.");
        }

        /// <summary>
        /// The handler asked the scene for <paramref name="slot"/>'s anchor at least once, and
        /// always at <paramref name="place"/>: the certified world place of death.
        /// </summary>
        private static void AssertAskedAt(FakeSpillScene scene, int slot, in BloodFXGibVec3 place, string what)
        {
            int asked = 0;
            foreach ((int lookupSlot, BloodFXGibVec3 deathPlace) in scene.Lookups)
            {
                if (lookupSlot != slot)
                    continue;

                asked++;
                Assert(Same(deathPlace, place), $"{what} asked for its anchor at {deathPlace}, expected the place of death {place}.");
            }

            Assert(asked > 0, $"{what} never asked the scene for its anchor.");
        }

        private static void AssertFromOutcome(in BloodFXGibSpill spill, in BloodFXGibOutcome outcome, string what)
        {
            Assert(spill.DeathId == outcome.DeathId && spill.Seed == outcome.Seed && spill.LifetimeSeconds == outcome.LifetimeSeconds
                   && Same(spill.Fallback, outcome.Position) && spill.InShip == outcome.InShip,
                $"{what} carried death {spill.DeathId}, seed {spill.Seed:X}, {spill.LifetimeSeconds} s, place {spill.Fallback}, inShip {spill.InShip}; "
                + $"the outcome has {outcome.DeathId}, {outcome.Seed:X}, {outcome.LifetimeSeconds} s, {outcome.Position}, {outcome.InShip}.");
        }

        private static void AssertOwnerArgsKept(BloodFXGibSpillHandler handler, bool spawnBody, int deathAnimation, bool dropItems, string call)
        {
            var args = new BloodFXGibKillArgs { SpawnBody = spawnBody, DeathAnimation = deathAnimation, SetOverrideDropItems = dropItems };
            handler.ApplyOwner(ref args);
            Assert(args.SpawnBody == spawnBody && args.DeathAnimation == deathAnimation && args.SetOverrideDropItems == dropItems,
                $"Spill changed {call} to spawnBody {args.SpawnBody}, deathAnimation {args.DeathAnimation}, drop items {args.SetOverrideDropItems}; "
                + "the vanilla no-body death must stay as it is.");
        }

        private static bool SameChunks(BloodFXGibSpillChunk[] a, BloodFXGibSpillChunk[] b, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (a[i].Variant != b[i].Variant || !Same(a[i].Offset, b[i].Offset) || !Same(a[i].Velocity, b[i].Velocity)
                    || !Same(a[i].Spin, b[i].Spin) || !Same(a[i].Euler, b[i].Euler))
                {
                    return false;
                }
            }

            return true;
        }

        private static byte[] SpillBytes(in BloodFXGibSpill spill)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibSpill.MaxPayloadBytes);
            spill.Write(writer);
            Assert(!writer.Overflowed, "A spill overflowed the GibSpill ceiling.");
            return Copy(writer);
        }

        private static bool DecodeSpill(byte[] bytes, int length = -1)
        {
            if (!BloodFXWireReader.TryOpen(
                    bytes, length < 0 ? bytes.Length : length, BloodFXWire.GibSpill.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
            {
                return false;
            }

            return BloodFXGibSpill.TryRead(ref reader, out _);
        }

        private static BloodFXGibSpill RoundTripSpill(in BloodFXGibSpill spill)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibSpill.MaxPayloadBytes);
            spill.Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.GibSpill.MaxPayloadBytes);
            Assert(BloodFXGibSpill.TryRead(ref reader, out BloodFXGibSpill back), "A client rejected the host's spill on the wire.");
            return back;
        }

        /// <summary>A copy of <paramref name="bytes"/> with the little-endian float at <paramref name="offset"/> replaced.</summary>
        private static byte[] WithSingle(byte[] bytes, int offset, float value)
        {
            byte[] copy = (byte[])bytes.Clone();
            uint bits = unchecked((uint)BitConverter.SingleToInt32Bits(value));
            for (int i = 0; i < 4; i++)
                copy[offset + i] = (byte)(bits >> (8 * i));
            return copy;
        }

        // #1414 S2 kind gating, ledger body rule and claim stash.

        private static void HelloWithoutSplitTearBitsAgree()
        {
            WithHandlers(() =>
            {
                // The host shows Full, Partial, Split and Tear, and its policy says so.
                BloodFXGibKindRegistry.Register(PartialHandler);
                BloodFXGibKindRegistry.Register(SplitHandler);
                BloodFXGibKindRegistry.Register(TearHandler);
                byte hostKinds = BloodFXGibKindRegistry.RegisteredMask;

                // The victim shows Full only, and its Hello carries no kind bit.
                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Partial);
                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Split);
                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Tear);
                byte victimKinds = KindMaskAnnouncedBy(BloodFXGibKindRegistry.RegisteredMask);
                Assert(victimKinds == FullMask, $"A Full-only victim's Hello was read as kinds 0x{victimKinds:X2}.");

                foreach (bool snippingGibs in new[] { true, false })
                {
                    // Snipping is a partial cause too, so a host that ignored the victim's kinds would expect Partial.
                    BloodFXPolicy policy = RulesPolicy(GibRules(hostKinds, 100, Bits(Snipping), 100), snippingGibs ? Bits(Snipping) : Bits(Blast));
                    string causes = snippingGibs ? "Snipping in 'Deaths That Burst The Body'" : "Snipping not in 'Deaths That Burst The Body'";

                    // A sliced body thrown at 14 m/s (the Barber's death) is a Split under the velocity rules.
                    AssertVictimAndHostAgree(policy, "", Snipping, victimKinds,
                        snippingGibs ? BloodFXGibKind.Full : BloodFXGibKind.None, BloodFXGibKind.None, $"A sliced 14 m/s death, {causes}",
                        speed: 14f, sliced: true);
                    AssertVictimAndHostAgree(policy, "EyelessDog", Mauling, victimKinds,
                        BloodFXGibKind.None, BloodFXGibKind.Tear, $"An Eyeless Dog death, {causes}");
                }
            }, FullHandler);
        }

        private static void MixedLobbyKindGating()
        {
            WithHandlers(() =>
            {
                // The host and peer A show Full, Partial, Split and Tear; peer B shows Full only.
                BloodFXGibKindRegistry.Register(PartialHandler);
                BloodFXGibKindRegistry.Register(SplitHandler);
                BloodFXGibKindRegistry.Register(TearHandler);
                byte hostKinds = BloodFXGibKindRegistry.RegisteredMask;
                byte peerA = KindMaskAnnouncedBy(hostKinds);
                BloodFXPolicy policy = RulesPolicy(GibRules(hostKinds, 100, 0u, 0), Bits(Snipping));

                AssertVictimAndHostAgree(policy, "", Snipping, peerA, BloodFXGibKind.Split, BloodFXGibKind.None, "Peer A's sliced death",
                    speed: 14f, sliced: true);
                AssertVictimAndHostAgree(policy, "EyelessDog", Mauling, peerA, BloodFXGibKind.Tear, BloodFXGibKind.None, "Peer A's dog death");

                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Partial);
                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Split);
                BloodFXGibKindRegistry.Unregister(BloodFXGibKind.Tear);
                byte peerB = KindMaskAnnouncedBy(BloodFXGibKindRegistry.RegisteredMask);

                // B's sliced death falls through to Snipping in 'Deaths That Burst The Body'; Mauling is refused there.
                AssertVictimAndHostAgree(policy, "", Snipping, peerB, BloodFXGibKind.Full, BloodFXGibKind.None, "Peer B's sliced death",
                    speed: 14f, sliced: true);
                AssertVictimAndHostAgree(policy, "EyelessDog", Mauling, peerB, BloodFXGibKind.None, BloodFXGibKind.Tear, "Peer B's dog death");

                // One host, one policy, the same claims: each peer's own kinds decide.
                uint mask = SupportedMask();
                var split = new BloodFXGibClaim(
                    Slot, Snipping, policy.Epoch, Place(), 90f, new BloodFXGibVec3(0f, 14f, 0f), 4, false, BloodFXGibKind.Split, 1u, "",
                    DeathFlags(true, true));
                var tear = new BloodFXGibClaim(Slot, Mauling, policy.Epoch, Place(), 90f, default, 4, false, BloodFXGibKind.Tear, 1u, "EyelessDog");
                Assert(BloodFXGibResolver.ExpectedKind(policy, split, mask, peerA, ThisBuildFeatures, out _) == BloodFXGibKind.Split
                       && BloodFXGibResolver.ExpectedKind(policy, split, mask, peerB, ThisBuildFeatures, out _) == BloodFXGibKind.Full,
                    "The host did not hold peer A's sliced claim to Split and peer B's to Full.");
                Assert(BloodFXGibResolver.ExpectedKind(policy, tear, mask, peerA, ThisBuildFeatures, out _) == BloodFXGibKind.Tear
                       && BloodFXGibResolver.ExpectedKind(policy, tear, mask, peerB, ThisBuildFeatures, out _) == BloodFXGibKind.None,
                    "The host did not hold peer A's dog claim to Tear and peer B's to vanilla.");
            }, FullHandler);
        }

        /// <summary>
        /// For counters 1..10: the victim's <c>ResolveOwner</c> (with this process's registry) and
        /// the host's <c>ExpectedKind</c> (with <paramref name="victimKinds"/>) both give
        /// <paramref name="expected"/>, the victim names <paramref name="missing"/> as the source
        /// kind it could not show, and the host recomputes the victim's roll seed. The death is a
        /// GibClaim.v3's: it kept its body, moves at <paramref name="speed"/> m/s upward and drew
        /// the sliced ragdoll when <paramref name="sliced"/>.
        /// </summary>
        private static void AssertVictimAndHostAgree(
            in BloodFXPolicy policy, string key, int cause, byte victimKinds, BloodFXGibKind expected, BloodFXGibKind missing, string what,
            float speed = 0f, bool sliced = false)
        {
            uint mask = SupportedMask();
            for (uint counter = 1u; counter <= 10u; counter++)
            {
                var asked = new BloodFXGibClaim(
                    Slot, cause, policy.Epoch, Place(), 90f, new BloodFXGibVec3(0f, speed, 0f), 4, false, BloodFXGibKind.Full, counter, key,
                    DeathFlags(true, sliced));
                BloodFXGibResolution victim = BloodFXGibResolver.ResolveOwner(policy, key, BloodFXGibKind.None, cause, true, asked.Motion, RollSeed(counter), mask);
                BloodFXGibClaim claim = asked.WithDecision(victim.Kind, victim.SourceKey);
                BloodFXGibKind host = BloodFXGibResolver.ExpectedKind(policy, claim, mask, victimKinds, ThisBuildFeatures, out uint hostSeed);
                Assert(victim.Kind == expected && host == expected,
                    $"{what}, counter {counter}: the victim resolved {victim.Kind} ({victim.Reason}), the host expects {host}; expected {expected} on both.");
                Assert(victim.MissingKind == missing,
                    $"{what}, counter {counter}: the victim named {victim.MissingKind} as the kind it cannot show, expected {missing}.");
                Assert(hostSeed == RollSeed(counter),
                    $"{what}, counter {counter}: the host recomputed roll seed 0x{hostSeed:X8}, the victim rolled 0x{RollSeed(counter):X8}.");
            }
        }

        /// <summary>
        /// The kinds the host reads from the Hello of a peer with the gib kit whose registry is
        /// <paramref name="registeredMask"/>: the capability byte <c>BloodFXNet.LocalCapabilities</c>
        /// builds, through the Hello codec, back to kinds.
        /// </summary>
        private static byte KindMaskAnnouncedBy(byte registeredMask)
        {
            BloodFXCapabilities capabilities = BloodFXCapabilities.GibRules | BloodFXCapabilities.Gib
                                               | BloodFXKindCapabilities.ForKindMask(registeredMask);
            var writer = new BloodFXWireWriter(BloodFXWire.Hello.MaxPayloadBytes);
            new BloodFXHello(BloodFXHello.ProtocolV1, capabilities, "1.1.0").Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.Hello.MaxPayloadBytes);
            Assert(BloodFXHello.TryRead(ref reader, out BloodFXHello hello), $"A Hello announcing 0x{(byte)capabilities:X2} was rejected.");
            return BloodFXKindCapabilities.KindMaskOf(hello.Capabilities);
        }

        private static void LedgerBodyRule()
        {
            // Partial, Split and Tear claim a death that kept its body, never one without.
            foreach (BloodFXGibKind kind in new[] { BloodFXGibKind.Partial, BloodFXGibKind.Split, BloodFXGibKind.Tear })
            {
                var kept = new BloodFXGibLedger();
                kept.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: true);
                BloodFXGibClaimResult result = kept.Submit(Owner, KindClaimAt(kind), Check(1.1));
                AssertVerdict(result, BloodFXGibClaimVerdict.Accepted, $"A {kind} claim on a death that kept its body");
                Assert(result.Outcome.Kind == kind, $"The {kind} claim's outcome carries {result.Outcome.Kind}.");

                var bodiless = new BloodFXGibLedger();
                bodiless.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: false);
                AssertVerdict(bodiless.Submit(Owner, KindClaimAt(kind), Check(1.1)), BloodFXGibClaimVerdict.BodyMismatch,
                    $"A {kind} claim on a death without a body");
            }

            // Full needs the body gone; the refusal leaves the record for the death's own claim.
            var keptFull = new BloodFXGibLedger();
            keptFull.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept: true);
            AssertVerdict(keptFull.Submit(Owner, KindClaimAt(BloodFXGibKind.Full), Check(1.1)), BloodFXGibClaimVerdict.BodyMismatch,
                "A Full claim on a death that kept its body");
            Assert(keptFull.LastDeathId == 0u, "A body mismatch issued a deathId.");
            AssertVerdict(keptFull.Submit(Owner, KindClaimAt(BloodFXGibKind.Partial), Check(1.2)), BloodFXGibClaimVerdict.Accepted,
                "The Partial claim after a Full claim's body mismatch");

            // Spill does not depend on the body.
            foreach (bool bodyKept in new[] { true, false })
            {
                var spill = new BloodFXGibLedger();
                spill.RecordDeath(Slot, Blast, Owner, 1.0, Place(), bodyKept);
                AssertVerdict(spill.Submit(Owner, KindClaimAt(BloodFXGibKind.Spill), Check(1.1)), BloodFXGibClaimVerdict.Accepted,
                    $"A Spill claim on a death {(bodyKept ? "that kept its body" : "without a body")}");
            }

            // A claim that arrived before its death meets the same rule when the record comes.
            var held = new BloodFXGibLedger();
            AssertVerdict(held.Submit(Owner, KindClaimAt(BloodFXGibKind.Full), Check(1.0)), BloodFXGibClaimVerdict.Held, "An early Full claim");
            held.RecordDeath(Slot, Blast, Owner, 1.2, Place(), bodyKept: true);
            AssertVerdict(held.ResolveHeld(Slot, Check(1.2)), BloodFXGibClaimVerdict.BodyMismatch,
                "A held Full claim meeting a death that kept its body");
            AssertVerdict(held.Submit(Owner, KindClaimAt(BloodFXGibKind.Tear), Check(1.3)), BloodFXGibClaimVerdict.Accepted,
                "The Tear claim after the held Full claim's mismatch");
        }

        /// <summary>The ledger rows' <see cref="Claim"/> (Blast, slot <see cref="Slot"/>, epoch 1) with another kind.</summary>
        private static BloodFXGibClaim KindClaimAt(BloodFXGibKind kind)
        {
            return new BloodFXGibClaim(Slot, Blast, 1u, Place(), 90f, default, 4, false, kind, 1u, "");
        }

        private static void PartialClaimStashRules()
        {
            BloodFXGibPartialClaimStash.Clear();
            try
            {
                var aim = new BloodFXGibVec3(1f, 2f, 3f);
                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Split, 11u, BloodFXGibLimbs.All, default);
                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Tear, 22u, BloodFXGibLimbs.Arm, aim);
                BloodFXGibPartialClaimStash.Note(2, BloodFXGibKind.Partial, 33u, BloodFXGibLimbs.Head, new BloodFXGibVec3(-4f, 0f, 5f));

                Assert(!BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Split, out _, out _, out _, out _),
                    "The slot's older Split entry survived the newer Tear claim.");
                Assert(BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Tear, out uint seed, out BloodFXGibLimbs limbs, out BloodFXGibVec3 taken, out _)
                       && seed == 22u && limbs == BloodFXGibLimbs.Arm && Same(taken, aim),
                    "The newest Tear entry did not come back with its seed, limbs and limb aim.");
                Assert(!BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Tear, out _, out _, out _, out _), "A taken entry was taken again.");

                Assert(!BloodFXGibPartialClaimStash.TryTake(2, BloodFXGibKind.Tear, out _, out _, out _, out _), "Slot 2's Partial entry was taken as Tear.");
                Assert(BloodFXGibPartialClaimStash.TryTake(2, BloodFXGibKind.Partial, out seed, out limbs, out taken, out _)
                       && seed == 33u && limbs == BloodFXGibLimbs.Head && Same(taken, new BloodFXGibVec3(-4f, 0f, 5f)),
                    "A take of another kind consumed slot 2's Partial entry, or another slot's entry replaced it, or its limb aim was lost.");

                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Partial, 44u, BloodFXGibLimbs.Leg, aim);
                BloodFXGibPartialClaimStash.Clear();
                Assert(!BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Partial, out _, out _, out _, out _), "Clear left an entry.");

                // A newer claim without an aim does not keep the older claim's aim.
                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Partial, 66u, BloodFXGibLimbs.All, aim);
                BloodFXGibPartialClaimStash.Note(Slot, BloodFXGibKind.Partial, 77u, BloodFXGibLimbs.All, default);
                Assert(BloodFXGibPartialClaimStash.TryTake(Slot, BloodFXGibKind.Partial, out seed, out _, out taken, out _)
                       && seed == 77u && Same(taken, default),
                    "A newer claim kept the aim of the older one it replaced.");

                // Slots the ledger never tracks are ignored, not thrown on.
                BloodFXGibPartialClaimStash.Note(-1, BloodFXGibKind.Partial, 55u, BloodFXGibLimbs.Leg, aim);
                BloodFXGibPartialClaimStash.Note(BloodFXGibLedger.MaxSlots, BloodFXGibKind.Partial, 55u, BloodFXGibLimbs.Leg, aim);
                Assert(!BloodFXGibPartialClaimStash.TryTake(-1, BloodFXGibKind.Partial, out _, out _, out _, out _)
                       && !BloodFXGibPartialClaimStash.TryTake(BloodFXGibLedger.MaxSlots, BloodFXGibKind.Partial, out _, out _, out _, out _),
                    "A slot outside the ledger's range kept an entry.");
            }
            finally
            {
                BloodFXGibPartialClaimStash.Clear();
            }
        }

        // A joiner without a kind's bit (an S1 build, or a dog patch that failed for Tear) would
        // otherwise get that kind's pieces at rest next to a corpse that never lost them.
        private static void CollectLiveFiltersByKind()
        {
            var ledger = new BloodFXGibLedger();
            BloodFXGibKind[] kinds = { BloodFXGibKind.Partial, BloodFXGibKind.Full, BloodFXGibKind.Split, BloodFXGibKind.Tear };
            for (int slot = 0; slot < kinds.Length; slot++)
            {
                BloodFXGibKind kind = kinds[slot];
                ledger.RecordDeath(slot, Blast, Owner, 1.0, Place(), bodyKept: kind != BloodFXGibKind.Full);
                var claim = new BloodFXGibClaim(slot, Blast, 1u, Place(), 90f, default, 4, false, kind, 1u, "");
                AssertVerdict(ledger.Submit(Owner, claim, Check(1.1)), BloodFXGibClaimVerdict.Accepted, $"The {kind} claim on slot {slot}");
            }

            // deathIds follow the claims: Partial 1, Full 2, Split 3, Tear 4.
            var snapshot = new BloodFXGibSnapshot();
            byte s1Joiner = BloodFXKindCapabilities.KindMaskOf(BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules);
            ledger.CollectLive(2.0, snapshot, s1Joiner);
            Assert(snapshot.Count == 1 && snapshot[0].DeathId == 2u,
                $"An S1 joiner (Full only) was given {snapshot.Count} death(s), expected the Full death #2 alone.");

            snapshot.Clear();
            byte tearJoiner = BloodFXKindCapabilities.KindMaskOf(
                BloodFXCapabilities.Gib | BloodFXCapabilities.GibRules | BloodFXCapabilities.KindTear);
            ledger.CollectLive(2.0, snapshot, tearJoiner);
            Assert(snapshot.Count == 2 && snapshot[0].DeathId == 2u && snapshot[1].DeathId == 4u,
                $"A Full+Tear joiner was given {snapshot.Count} death(s), expected the Full #2 and the Tear #4.");

            Assert(ledger.ActiveCount == kinds.Length,
                $"A filtered collect left {ledger.ActiveCount} active outcomes; the kinds it left out are still live for other joiners.");

            snapshot.Clear();
            ledger.CollectLive(2.0, snapshot);
            Assert(snapshot.Count == kinds.Length, $"The unfiltered collect gave {snapshot.Count} of {kinds.Length} live deaths.");
        }

        // #1414 helpers.

        private sealed class FakeKindHandler : IBloodFXGibKindHandler
        {
            internal FakeKindHandler(BloodFXGibKind kind, bool requiresBody)
            {
                Kind = kind;
                RequiresBody = requiresBody;
            }

            public BloodFXGibKind Kind { get; }

            public bool RequiresBody { get; }

            public void ApplyOwner(ref BloodFXGibKillArgs args)
            {
            }

            public void OnHostCertified(int slot, in BloodFXGibOutcome outcome)
            {
            }

            public void ShowOutcome(in BloodFXGibOutcome outcome)
            {
            }
        }

        /// <summary>The game side of the creature API: one local player, alive unless told otherwise.</summary>
        private sealed class FakeApiHost : IBloodFXGibApiHost
        {
            private readonly PlayerControllerB _local;

            internal FakeApiHost(BloodFXPolicy policy, PlayerControllerB local)
            {
                Policy = policy;
                _local = local;
            }

            public bool GibKitReady { get; set; } = true;

            public BloodFXPolicy Policy { get; set; }

            public int Frame { get; set; }

            internal bool LocalAlive { get; set; } = true;

            public BloodFXGibApiVictim Describe(PlayerControllerB victim)
            {
                return victim != null && ReferenceEquals(victim, _local) ? new BloodFXGibApiVictim(true, LocalAlive, Slot) : default;
            }

            public void Trace(string line)
            {
            }
        }

        /// <summary>
        /// Runs <paramref name="body"/> with exactly <paramref name="handlers"/> registered and the
        /// static gib state (handlers, pending tag, notices, API host) cleared before and after.
        /// </summary>
        private static void WithHandlers(Action body, params IBloodFXGibKindHandler[] handlers)
        {
            ResetGibStatics();
            try
            {
                foreach (IBloodFXGibKindHandler handler in handlers)
                    BloodFXGibKindRegistry.Register(handler);
                body();
            }
            finally
            {
                ResetGibStatics();
            }
        }

        private static void ResetGibStatics()
        {
            for (int kind = 1; kind <= BloodFXGibKinds.MaxKindValue; kind++)
                BloodFXGibKindRegistry.Unregister((BloodFXGibKind)kind);
            BloodFXGibPending.Clear();
            BloodFXGibKindNotice.Reset();
            BloodFXGibApi.Host = null;
        }

        /// <summary>A fresh BepInEx config file under the temp folder that never touches disk, deleted afterwards.</summary>
        private static void WithConfig(Action<ConfigFile> body)
        {
            string path = Path.Combine(Path.GetTempPath(), $"Y4NGZ.BloodFXGibRegression.{Guid.NewGuid():N}.cfg");
            try
            {
                body(new ConfigFile(path, false) { SaveOnConfigSet = false });
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        /// <summary>The causes BloodFXGibCauses.SupportedCauseMask selects in v81.</summary>
        private static uint SupportedMask()
        {
            uint mask = 0u;
            foreach (KeyValuePair<string, int> cause in BloodFXGibCauseList.SelectSupported(V81Causes()))
                mask |= 1u << cause.Value;
            return mask;
        }

        private static BloodFXGibSourceRule[] DefaultSources()
        {
            var sources = new BloodFXGibSourceRule[BloodFXGibSourceTable.Count];
            for (int i = 0; i < sources.Length; i++)
                sources[i] = new BloodFXGibSourceRule(BloodFXGibSourceTable.DefaultKind(i), 100);
            return sources;
        }

        /// <summary>Rules at <see cref="Salt"/> with every limb, default source rules except <paramref name="overrides"/>.</summary>
        private static BloodFXGibRules GibRules(
            byte hostKindMask, byte deathChance, uint partialCauseMask, byte partialChance,
            params (int Index, BloodFXGibKind Kind, byte Chance)[] overrides)
        {
            BloodFXGibSourceRule[] sources = DefaultSources();
            foreach ((int index, BloodFXGibKind kind, byte chance) in overrides)
                sources[index] = new BloodFXGibSourceRule(kind, chance);
            return new BloodFXGibRules(
                Salt, deathChance, partialCauseMask, partialChance, BloodFXGibLimbs.All, hostKindMask,
                BloodFXGibRules.DefaultFullVelocity, BloodFXGibRules.DefaultPartialVelocity, sources);
        }

        private static BloodFXPolicy RulesPolicy(in BloodFXGibRules rules, uint causeMask)
        {
            return new BloodFXPolicy(RulesEpoch, true, false, causeMask, 60f, rules);
        }

        /// <summary>The victim's roll seed at <see cref="RulesEpoch"/> and <see cref="Salt"/>.</summary>
        private static uint RollSeed(uint deathCounter)
        {
            return BloodFXGibRoll.Seed(RulesEpoch, Slot, deathCounter, Salt);
        }

        /// <summary>The claim <c>BloodFXGibNetwork.TryBeginOwnerGib</c> builds from a resolution.</summary>
        private static BloodFXGibClaim OwnerClaim(in BloodFXPolicy policy, int cause, uint deathCounter, in BloodFXGibResolution resolution)
        {
            return new BloodFXGibClaim(
                Slot, cause, policy.Epoch, Place(), 90f, new BloodFXGibVec3(0f, 1f, 0f), 4, false, resolution.Kind, deathCounter, resolution.SourceKey);
        }

        private static void AssertSameRules(in BloodFXGibRules actual, in BloodFXGibRules expected, string what)
        {
            Assert(actual.RoundSalt == expected.RoundSalt && actual.DeathChance == expected.DeathChance
                   && actual.PartialCauseMask == expected.PartialCauseMask && actual.PartialChance == expected.PartialChance
                   && actual.PartialLimbs == expected.PartialLimbs && actual.HostKindMask == expected.HostKindMask,
                $"{what}: salt {actual.RoundSalt:X8}, death {actual.DeathChance}%, partial causes 0x{actual.PartialCauseMask:X} at {actual.PartialChance}%, "
                + $"limbs {actual.PartialLimbs}, kinds 0x{actual.HostKindMask:X2}; expected {expected.RoundSalt:X8}, {expected.DeathChance}%, "
                + $"0x{expected.PartialCauseMask:X} at {expected.PartialChance}%, {expected.PartialLimbs}, 0x{expected.HostKindMask:X2}.");
            Assert(actual.HasVelocityRules == expected.HasVelocityRules && actual.FullVelocity == expected.FullVelocity
                   && actual.PartialVelocity == expected.PartialVelocity,
                $"{what}: velocity rules {actual.DescribeVelocity()}; expected {expected.DescribeVelocity()}.");
            for (int i = 0; i < BloodFXGibSourceTable.Count; i++)
            {
                BloodFXGibSourceRule got = actual.Source(i);
                BloodFXGibSourceRule want = expected.Source(i);
                Assert(got.Kind == want.Kind && got.Chance == want.Chance,
                    $"{what}: {BloodFXGibSourceTable.ConfigName(i)} is {got.Kind} {got.Chance}%, expected {want.Kind} {want.Chance}%.");
            }
        }

        private static void AssertKey(ConfigEntryBase entry, string section, string key)
        {
            Assert(entry != null && entry.Definition.Section == section && entry.Definition.Key == key,
                $"Expected '{section}' / '{key}', got '{entry?.Definition.Section}' / '{entry?.Definition.Key}'.");
        }

        private static void AssertChanceKey(ConfigEntry<int> entry, string section, string key, int defaultValue)
        {
            AssertKey(entry, section, key);
            Assert((int)entry.DefaultValue == defaultValue && entry.Value == defaultValue,
                $"'{key}' defaults to {entry.DefaultValue} (value {entry.Value}), expected {defaultValue}.");
            var range = entry.Description.AcceptableValues as AcceptableValueRange<int>;
            Assert(range != null && range.MinValue == 0 && range.MaxValue == 100, $"'{key}' is not limited to 0-100.");
        }

        private static void AssertVelocityKey(ConfigEntry<float> entry, string section, string key, float defaultValue)
        {
            AssertKey(entry, section, key);
            Assert((float)entry.DefaultValue == defaultValue && entry.Value == defaultValue,
                $"'{key}' defaults to {entry.DefaultValue} (value {entry.Value}), expected {defaultValue}.");
            var range = entry.Description.AcceptableValues as AcceptableValueRange<float>;
            Assert(range != null && range.MinValue == 0f && range.MaxValue == BloodFXGibRules.MaxVelocity,
                $"'{key}' is not limited to 0-{BloodFXGibRules.MaxVelocity} m/s.");
        }

        private static void AssertTextKey(ConfigEntry<string> entry, string section, string key, string defaultValue)
        {
            AssertKey(entry, section, key);
            Assert((string)entry.DefaultValue == defaultValue && entry.Value == defaultValue,
                $"'{key}' defaults to '{entry.DefaultValue}' (value '{entry.Value}'), expected '{defaultValue}'.");
        }

        private static void AssertChoiceKey(ConfigEntry<string> entry, string section, string key, string defaultValue, string[] choices)
        {
            AssertTextKey(entry, section, key, defaultValue);
            var list = entry.Description.AcceptableValues as AcceptableValueList<string>;
            Assert(list != null, $"'{key}' does not limit its value to a list of choices.");
            AssertSequence(list.AcceptableValues, choices, $"'{key}' offers the wrong choices.");
        }

        // ------------------------------------------------------------------ manifest

        private static readonly (BloodFXOptionalCategories Flag, string Key)[] OptionalKeys =
        {
            (BloodFXOptionalCategories.GibTorso, "gib_torso"),
            (BloodFXOptionalCategories.GibPelvis, "gib_pelvis"),
            (BloodFXOptionalCategories.Mist, "mist"),
            (BloodFXOptionalCategories.SfxGibBurst, "sfx_gib_burst"),
            (BloodFXOptionalCategories.SfxGibLand, "sfx_gib_land"),
            (BloodFXOptionalCategories.Plume, "plume"),
            (BloodFXOptionalCategories.Gush, "gush"),
            (BloodFXOptionalCategories.GushSlash, "gush_slash"),
            (BloodFXOptionalCategories.GushDrip, "gush_drip"),
            (BloodFXOptionalCategories.GushSplash, "gush_splash")
        };

        // Phase-1 manifest fixture: the six gib categories and two footprints, none of the optional categories.
        private const string PhaseOneManifestJson =
            "{\"version\":1,\"categories\":{"
            + "\"gib_head\":[\"BloodFX_Gib_Head_01\"],\"gib_arm_l\":[\"BloodFX_Gib_ArmL_01\"],\"gib_arm_r\":[\"BloodFX_Gib_ArmR_01\"],"
            + "\"gib_leg_l\":[\"BloodFX_Gib_LegL_01\"],\"gib_leg_r\":[\"BloodFX_Gib_LegR_01\"],"
            + "\"gib_chunk\":[\"BloodFX_Gib_Chunk_01\",\"BloodFX_Gib_Chunk_02\",\"BloodFX_Gib_Chunk_03\"],"
            + "\"footprint_l\":[\"BloodFX_Footprint_L_01\"],\"footprint_r\":[\"BloodFX_Footprint_R_01\"]}}";

        private static void PhaseOneManifestPlan()
        {
            BloodFXManifest manifest = ParseManifest(PhaseOneManifestJson);
            Assert(manifest != null && manifest.categories != null, "The phase-1 manifest fixture did not parse into the manifest DTOs.");

            BloodFXManifestCategories c = manifest.categories;
            Assert(BloodFXGibPrefabContract.IsCompleteKit(
                    c.gib_head.Length, c.gib_arm_l.Length, c.gib_arm_r.Length, c.gib_leg_l.Length, c.gib_leg_r.Length, c.gib_chunk.Length),
                "The phase-1 manifest does not name a complete gib kit.");

            BloodFXManifestPlan plan = BloodFXManifestPlan.Describe(c);
            Assert(plan.Listed == BloodFXOptionalCategories.None, $"The phase-1 manifest listed optional categories {plan.Listed}.");
            Assert(plan.InfoLines.Count == OptionalKeys.Length,
                $"The phase-1 manifest gave {plan.InfoLines.Count} info lines, expected one per optional category.");
            foreach ((BloodFXOptionalCategories flag, string key) in OptionalKeys)
            {
                Assert(!plan.IsListed(flag), $"'{key}' counted as listed in the phase-1 manifest.");
                Assert(LinesNaming(plan.InfoLines, key) == 1, $"'{key}' did not get exactly one info line.");
            }

            foreach (string line in plan.InfoLines)
                Assert(line.IndexOf("warn", StringComparison.OrdinalIgnoreCase) < 0, $"Absence was worded as a warning: {line}");
        }

        private static void LiveManifestPlan()
        {
            string path = FindLiveManifest();
            BloodFXManifest manifest = ParseManifest(File.ReadAllText(path));
            Assert(manifest != null && manifest.categories != null, $"{path} did not parse into the manifest DTOs.");

            BloodFXManifestCategories c = manifest.categories;
            Assert(c.gib_head != null && c.gib_arm_l != null && c.gib_arm_r != null && c.gib_leg_l != null && c.gib_leg_r != null && c.gib_chunk != null
                    && BloodFXGibPrefabContract.IsCompleteKit(
                        c.gib_head.Length, c.gib_arm_l.Length, c.gib_arm_r.Length, c.gib_leg_l.Length, c.gib_leg_r.Length, c.gib_chunk.Length),
                $"{path} does not name a complete gib kit.");

            BloodFXManifestPlan plan = BloodFXManifestPlan.Describe(c);
            int absent = 0;
            foreach ((BloodFXOptionalCategories flag, string key) in OptionalKeys)
            {
                int expected = plan.IsListed(flag) ? 0 : 1;
                absent += expected;
                Assert(LinesNaming(plan.InfoLines, key) == expected,
                    $"'{key}' (listed: {plan.IsListed(flag)}) got {LinesNaming(plan.InfoLines, key)} info lines in {path}, expected {expected}.");
            }

            Assert(plan.InfoLines.Count == absent,
                $"{path} gave {plan.InfoLines.Count} info lines for {absent} absent optional categories: {string.Join(" | ", plan.InfoLines)}");

            // BloodVFX 1.1.5 ships the creature wound set; a bundle without it draws no wounds.
            foreach (BloodFXOptionalCategories wound in new[]
                { BloodFXOptionalCategories.Gush, BloodFXOptionalCategories.GushSlash, BloodFXOptionalCategories.GushDrip, BloodFXOptionalCategories.GushSplash })
            {
                Assert(plan.IsListed(wound), $"{path} does not list the '{wound}' wound category the shipped bundle carries.");
            }
        }

        private static void FullManifestPlan()
        {
            BloodFXManifest manifest = ParseManifest(
                "{\"version\":2,\"categories\":{\"gib_head\":[\"H\"],\"gib_torso\":[\"BloodFX_Gib_Torso_01\"],"
                + "\"gib_pelvis\":[\"BloodFX_Gib_Pelvis_01\",\"BloodFX_Gib_Pelvis_02\"],\"mist\":[\"BloodFX_Mist_01\"],"
                + "\"sfx_gib_burst\":[\"SFX_GibBurst_01\"],\"sfx_gib_land\":[\"SFX_GibLand_01\",\"SFX_GibLand_02\"],"
                + "\"plume\":[\"BloodFX_Plume_01\"],\"gush\":[\"BloodFX_Gush_01\"],\"gush_slash\":[\"BloodFX_GushSlash_01\"],"
                + "\"gush_drip\":[\"BloodFX_GushDrip_01\"],\"gush_splash\":[\"BloodFX_GushSplash_01\"]}}");
            Assert(manifest.categories.gib_pelvis.Length == 2 && manifest.categories.sfx_gib_land.Length == 2,
                "The synthetic manifest did not parse its optional categories.");

            BloodFXManifestPlan plan = BloodFXManifestPlan.Describe(manifest.categories);
            foreach ((BloodFXOptionalCategories flag, string key) in OptionalKeys)
                Assert(plan.IsListed(flag), $"'{key}' was named but not counted as listed.");
            Assert(plan.InfoLines.Count == 0, $"A manifest naming every optional category gave absence lines: {string.Join(" | ", plan.InfoLines)}");
        }

        private static void BlankOptionalCategoryAbsent()
        {
            BloodFXManifest manifest = ParseManifest(
                "{\"version\":2,\"categories\":{\"gib_torso\":[\"\",\"  \"],\"mist\":[\"BloodFX_Mist_01\"],\"sfx_gib_burst\":[],\"plume\":[\"BloodFX_Plume_01\"]}}");
            BloodFXManifestPlan plan = BloodFXManifestPlan.Describe(manifest.categories);
            Assert(!plan.IsListed(BloodFXOptionalCategories.GibTorso), "Blank torso names counted as listed.");
            Assert(!plan.IsListed(BloodFXOptionalCategories.SfxGibBurst), "An empty sound list counted as listed.");
            Assert(plan.IsListed(BloodFXOptionalCategories.Mist), "A named mist was not counted as listed.");
            Assert(LinesNaming(plan.InfoLines, "gib_torso") == 1 && LinesNaming(plan.InfoLines, "sfx_gib_burst") == 1
                   && LinesNaming(plan.InfoLines, "mist") == 0 && LinesNaming(plan.InfoLines, "gush") == 1
                   && LinesNaming(plan.InfoLines, "gush_splash") == 1 && plan.InfoLines.Count == 8,
                $"Unexpected absence lines: {string.Join(" | ", plan.InfoLines)}");

            BloodFXManifestPlan none = BloodFXManifestPlan.Describe(null);
            Assert(none.Listed == BloodFXOptionalCategories.None && none.InfoLines.Count == OptionalKeys.Length,
                "A manifest without categories did not report every optional category absent once.");
        }

        private static void MistContract()
        {
            Assert(BloodFXMistPrefabContract.FindViolation(0, 0) != null, "A mist without a ParticleSystem was accepted.");
            Assert(BloodFXMistPrefabContract.FindViolation(1, 1) != null, "A mist carrying a script was accepted.");
            Assert(BloodFXMistPrefabContract.FindViolation(3, 0) == null, "A pure particle mist was rejected.");
        }

        // ------------------------------------------------------------------ blood cloud

        private static void CloudPlanShape()
        {
            var plan = new BloodFXGibCloudPlan();
            var seen = new HashSet<int>();
            double now = 100.0;
            float[] rolls = { 0f, 0.2f, 0.49f, 0.5f, 0.75f, 0.9999f, 1f, -1f, 2f };
            foreach (float roll in rolls)
            {
                foreach (bool mist in new[] { false, true })
                {
                    now += 1.0;
                    BloodFXGibCloud cloud = plan.Next(now, inViewerRange: true, mistAvailable: mist, roll: roll);
                    Assert(cloud.ExtraBursts >= 2 && cloud.ExtraBursts <= 3, $"Roll {roll} gave {cloud.ExtraBursts} extra bursts.");
                    Assert(cloud.Mist == mist, $"Mist {(cloud.Mist ? "played" : "skipped")} with mist available={mist}.");
                    seen.Add(cloud.ExtraBursts);
                }

                float scale = BloodFXGibCloudPlan.ScaleFor(roll);
                Assert(scale >= 1.3f && scale <= 1.8f, $"Roll {roll} scaled a cloud burst {scale}x.");
            }

            Assert(seen.Contains(2) && seen.Contains(3), "The cloud never varied between two and three extra bursts.");
            Assert(BloodFXGibCloudPlan.MaxOffsetMetres <= 0.6f, $"Cloud bursts may stray {BloodFXGibCloudPlan.MaxOffsetMetres} m.");
        }

        private static void CloudPlanRateGate()
        {
            var plan = new BloodFXGibCloudPlan();
            Assert(!plan.Next(10.0, true, true, 0.5f).IsEmpty, "The first cloud did not play.");
            Assert(plan.Next(10.1, true, true, 0.5f).IsEmpty, "A second cloud 0.1 s later played.");
            Assert(plan.Next(10.24, true, true, 0.5f).IsEmpty, "A cloud 0.24 s after the first played.");
            Assert(!plan.Next(10.26, true, true, 0.5f).IsEmpty, "A cloud past the 0.25 s window was suppressed.");
            Assert(plan.Next(10.3, true, false, 0.5f).IsEmpty, "The window did not restart from the cloud that played.");
        }

        private static void CloudPlanOutOfRange()
        {
            var plan = new BloodFXGibCloudPlan();
            Assert(plan.Next(5.0, false, true, 0.5f).IsEmpty, "A burst out of the viewer's range played a cloud.");
            Assert(!plan.Next(5.05, true, true, 0.5f).IsEmpty, "An out-of-range burst used up the cloud window.");
        }

        // ------------------------------------------------------------------ gib sound

        private static void AudioPlanGates()
        {
            Assert(!BloodFXGibAudioPlan.ShouldPlay(0, 1f, true), "A sound played from an empty category.");
            Assert(!BloodFXGibAudioPlan.ShouldPlay(3, 0f, true), "A sound played at volume 0.");
            Assert(!BloodFXGibAudioPlan.ShouldPlay(3, -0.5f, true), "A sound played at a negative volume.");
            Assert(!BloodFXGibAudioPlan.ShouldPlay(3, float.NaN, true), "A sound played at a NaN volume.");
            Assert(!BloodFXGibAudioPlan.ShouldPlay(3, 1f, false), "A sound played out of the viewer's range.");
            Assert(BloodFXGibAudioPlan.ShouldPlay(1, 0.01f, true), "A quiet sound in range with a clip did not play.");
            Assert(BloodFXGibAudioPlan.ClampVolume(4f) == 1f && BloodFXGibAudioPlan.ClampVolume(-1f) == 0f
                   && BloodFXGibAudioPlan.ClampVolume(0.4f) == 0.4f,
                "A volume was not kept inside [0, 1].");
        }

        private static void AudioPlanPicksEveryClip()
        {
            const int clips = 5;
            var seen = new HashSet<int>();
            for (int i = 0; i <= 1000; i++)
            {
                int index = BloodFXGibAudioPlan.PickClip(clips, i / 1000f);
                Assert(index >= 0 && index < clips, $"Roll {i / 1000f} picked clip {index} of {clips}.");
                seen.Add(index);
            }

            Assert(seen.Count == clips, $"Only {seen.Count} of {clips} clips were ever picked.");
            Assert(BloodFXGibAudioPlan.PickClip(clips, -0.5f) == 0 && BloodFXGibAudioPlan.PickClip(1, 0.99f) == 0,
                "A roll outside [0, 1) or a one-clip category left the array.");
        }

        private static void LandGateSlidingWindow()
        {
            var gate = new BloodFXGibSoundGate();
            for (int i = 0; i < 6; i++)
                Assert(gate.TryAdmit(i * 0.1), $"Landing sound {i + 1} inside the first second was refused.");

            Assert(!gate.TryAdmit(0.6), "A seventh landing sound inside one second was admitted.");
            Assert(!gate.TryAdmit(0.99), "A landing sound was admitted before the oldest left the window.");
            Assert(gate.TryAdmit(1.0), "A landing sound was refused once the oldest left the window.");
            Assert(!gate.TryAdmit(1.05), "The window did not slide: six were admitted in the second ending at 1.05 s.");
            Assert(gate.TryAdmit(1.1), "A landing sound was refused after the second-oldest left the window.");

            int burst = 0;
            for (int i = 0; i < 20; i++)
            {
                if (gate.TryAdmit(5.0 + i * 0.01))
                    burst++;
            }

            Assert(burst == 6, $"Twenty landings in 0.2 s admitted {burst} sounds, expected 6.");
        }

        private static void BurstLayerGainsCapped()
        {
            const float tolerance = 1e-5f;
            for (int i = 0; i <= 100; i++)
            {
                float volume = i / 100f;
                BloodFXGibAudioPlan.LayerGains(volume, out float primary, out float secondary);
                Assert(primary + secondary <= BloodFXGibAudioPlan.MaxLayeredGain + tolerance,
                    $"Burst layers at volume {volume} summed to {primary + secondary}, past the cap {BloodFXGibAudioPlan.MaxLayeredGain}.");
                if (primary > 0f)
                    Assert(Math.Abs(secondary / primary - 0.708f) < 1e-3f,
                        $"Burst layers at volume {volume} are {secondary}/{primary}, not 3 dB apart.");
            }

            BloodFXGibAudioPlan.LayerGains(0.5f, out float quietPrimary, out float quietSecondary);
            Assert(quietPrimary == 0.5f && Math.Abs(quietSecondary - 0.354f) < 1e-3f,
                $"Burst layers under the cap were scaled: volume 0.5 gave {quietPrimary}/{quietSecondary}.");

            BloodFXGibAudioPlan.LayerGains(1f, out float fullPrimary, out float fullSecondary);
            Assert(Math.Abs(fullPrimary + fullSecondary - BloodFXGibAudioPlan.MaxLayeredGain) < 1e-4f,
                $"Burst layers at full volume summed to {fullPrimary + fullSecondary}, not the cap: over-attenuated.");

            BloodFXGibAudioPlan.LayerGains(4f, out float loudPrimary, out float loudSecondary);
            Assert(loudPrimary + loudSecondary <= BloodFXGibAudioPlan.MaxLayeredGain + tolerance && loudSecondary < loudPrimary,
                $"A louder-than-maximum volume gave burst layers {loudPrimary}/{loudSecondary}, past the cap.");

            BloodFXGibAudioPlan.LayerGains(0f, out float zeroPrimary, out float zeroSecondary);
            BloodFXGibAudioPlan.LayerGains(float.NaN, out float nanPrimary, out float nanSecondary);
            Assert(zeroPrimary == 0f && zeroSecondary == 0f && nanPrimary == 0f && nanSecondary == 0f,
                "A muted or NaN volume left a burst layer audible.");
        }

        private static void BurstSecondClipDiffers()
        {
            for (int clips = 1; clips <= 6; clips++)
            {
                for (int first = 0; first < clips; first++)
                {
                    var seen = new HashSet<int>();
                    for (int i = 0; i <= 1000; i++)
                    {
                        int second = BloodFXGibAudioPlan.PickSecondClip(clips, first, i / 1000f);
                        Assert(second >= 0 && second < clips, $"Second layer picked clip {second} of {clips}.");
                        Assert(clips == 1 || second != first, $"Second layer repeated clip {first} of {clips}.");
                        seen.Add(second);
                    }

                    int expected = clips == 1 ? 1 : clips - 1;
                    Assert(seen.Count == expected, $"Second layer reached {seen.Count} of the {expected} other clip(s) of {clips}.");
                }
            }
        }

        private static void ChunkLandQuieter()
        {
            float piece = BloodFXGibAudioPlan.LandGain(0.8f, false);
            float chunk = BloodFXGibAudioPlan.LandGain(0.8f, true);
            Assert(piece == 0.8f, $"A piece's landing played at {piece}, not the config volume 0.8.");
            Assert(Math.Abs(chunk / piece - 0.501f) < 1e-3f, $"A chunk's landing played at {chunk}, not 6 dB under {piece}.");
            Assert(BloodFXGibAudioPlan.LandGain(3f, true) <= BloodFXGibAudioPlan.MaxVolume * 0.51f
                   && BloodFXGibAudioPlan.LandGain(0f, true) == 0f,
                "A chunk's landing escaped the volume range.");
        }

        private static void LandGateChunkLimit()
        {
            // Times are sixteenths of a second, exact in a double, so window edges are exact.
            // A chunk flood takes four slots; two recognizable pieces still sound, then the second is full.
            var flood = new BloodFXGibSoundGate();
            int chunks = 0;
            for (int i = 0; i < 10; i++)
            {
                if (flood.TryAdmit(i / 16.0, chunk: true))
                    chunks++;
            }

            Assert(chunks == 4, $"Ten chunk landings in 0.6 s admitted {chunks} sounds, expected 4.");
            Assert(flood.TryAdmit(10 / 16.0) && flood.TryAdmit(11 / 16.0), "A piece's landing was refused after a chunk flood: the two piece slots were taken.");
            Assert(!flood.TryAdmit(12 / 16.0) && !flood.TryAdmit(13 / 16.0, chunk: true), "A seventh landing inside one second was admitted.");

            // The window slides: the chunk at 0 leaves at 1, the one at 1/16 at 17/16.
            Assert(!flood.TryAdmit(15 / 16.0, chunk: true), "A chunk was admitted before the oldest chunk left the window.");
            Assert(flood.TryAdmit(1.0, chunk: true), "A chunk was refused once the oldest chunk left the window.");
            Assert(!flood.TryAdmit(16.5 / 16.0, chunk: true), "The window did not slide: a chunk fit in the full second ending at 16.5/16 s.");
            Assert(flood.TryAdmit(17 / 16.0, chunk: true), "A chunk was refused after the second-oldest chunk left the window.");

            // Pieces first: chunks only get what the total leaves.
            var shared = new BloodFXGibSoundGate();
            for (int i = 0; i < 5; i++)
                Assert(shared.TryAdmit(i * 0.1), $"Piece landing {i + 1} inside the first second was refused.");
            Assert(shared.TryAdmit(0.5, chunk: true), "A chunk was refused with a slot free.");
            Assert(!shared.TryAdmit(0.6, chunk: true) && !shared.TryAdmit(0.7), "Chunks and pieces together passed six in one second.");

            // A sustained flood: never more than four chunks in any second, and two pieces always fit.
            var sustained = new BloodFXGibSoundGate();
            var chunkTimes = new List<double>();
            for (int step = 0; step <= 83; step++)
            {
                double now = 10.0 + step / 16.0;
                if (sustained.TryAdmit(now, chunk: true))
                    chunkTimes.Add(now);
            }

            foreach (double end in chunkTimes)
            {
                int inWindow = chunkTimes.FindAll(t => t <= end && end - t < BloodFXGibSoundGate.WindowSeconds).Count;
                Assert(inWindow <= 4, $"{inWindow} chunk landings sounded in the second ending at {end:0.000} s.");
            }

            Assert(chunkTimes.Count == 24, $"A five-second chunk flood admitted {chunkTimes.Count} chunk landings, expected 4 per second.");
            Assert(sustained.TryAdmit(15.25) && sustained.TryAdmit(15.3125),
                "A piece's landing was refused during a sustained chunk flood.");
            Assert(!sustained.TryAdmit(15.375), "A third piece fit beside four chunks: more than six landings in one second.");
        }

        private static void LaunchLatchOncePerLaunch()
        {
            var latch = new BloodFXGibLaunchLatch();
            Assert(!latch.TryFire(), "An unlaunched piece fired its landing.");

            latch.Arm();
            Assert(latch.TryFire(), "A launched piece did not fire on its first landing.");
            Assert(!latch.TryFire() && !latch.TryFire(), "A piece fired its landing twice in one launch.");

            latch.Arm();
            Assert(latch.TryFire(), "A relaunched piece did not fire again.");

            latch.Arm();
            latch.Disarm();
            Assert(!latch.TryFire(), "A piece that settled or returned to the pool still fired its landing.");
        }

        // ------------------------------------------------------------------ helpers

        private static string FindLiveManifest()
        {
            string path = Path.Combine(RepoRoot.Find(), "runtime-assets", "y4ngz-bloodfx.manifest.json");
            if (!File.Exists(path))
                throw new InvalidOperationException($"{path} not found.");

            return path;
        }

        private static BloodFXManifest ParseManifest(string json)
        {
            return JsonSerializer.Deserialize<BloodFXManifest>(json, new JsonSerializerOptions { IncludeFields = true });
        }

        private static int LinesNaming(IReadOnlyList<string> lines, string key)
        {
            int found = 0;
            foreach (string line in lines)
            {
                if (line.Contains("'" + key + "'", StringComparison.Ordinal))
                    found++;
            }

            return found;
        }

        private static Dictionary<string, int> V81Causes()
        {
            // CauseOfDeath.cs, decompiled v81.
            string[] names =
            {
                "Unknown", "Bludgeoning", "Gravity", "Blast", "Strangulation", "Suffocation", "Mauling", "Gunshots", "Crushing",
                "Drowning", "Abandoned", "Electrocution", "Kicking", "Burning", "Stabbing", "Fan", "Inertia", "Snipping", "Scratching"
            };

            var causes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < names.Length; i++)
                causes[names[i]] = i;
            return causes;
        }

        private static uint Bits(params int[] values)
        {
            uint mask = 0u;
            foreach (int value in values)
                mask |= 1u << value;
            return mask;
        }

        private static BloodFXGibVec3 Place()
        {
            return new BloodFXGibVec3(1f, 0f, 1f);
        }

        private static BloodFXGibClaim Claim(
            int slot = Slot,
            int cause = Blast,
            uint epoch = 1u,
            BloodFXGibVec3 position = default,
            BloodFXGibVec3 velocity = default,
            string sourceKey = "")
        {
            BloodFXGibVec3 at = position.X == 0f && position.Y == 0f && position.Z == 0f ? Place() : position;
            return new BloodFXGibClaim(slot, cause, epoch, at, 90f, velocity, 4, false, BloodFXGibKind.Full, 1u, sourceKey);
        }

        private static BloodFXGibClaimCheck Check(
            double now, bool ownsSlot = true, bool slotIsDead = true, uint epoch = 1u, float lifetime = 60f,
            int survivorMax = BloodFXGibCounts.DefaultMaxSurvivors, int chunkMax = BloodFXGibCounts.DefaultMaxChunks)
        {
            return new BloodFXGibClaimCheck(ownsSlot, slotIsDead, now, 7u, epoch, lifetime, survivorMax, chunkMax);
        }

        private static void AcceptAt(BloodFXGibLedger ledger, int slot, double now, float lifetime)
        {
            ledger.RecordDeath(slot, Blast, Owner, now, Place(), bodyKept: false);
            Assert(ledger.Submit(Owner, Claim(slot: slot), Check(now, lifetime: lifetime)).Accepted, $"Slot {slot} was not accepted.");
        }

        private static BloodFXGibSnapshot.Piece Pose(BloodFXGibCategory category, byte variant, bool shipLocal, int entry, int piece)
        {
            return new BloodFXGibSnapshot.Piece(
                category, variant, shipLocal, new BloodFXGibVec3(entry, piece, -entry * piece), 0f, 0.7071068f, 0f, 0.7071068f);
        }

        private static bool SameSpec(in BloodFXGibPieceSpec a, in BloodFXGibPieceSpec b)
        {
            return a.Category == b.Category && a.Variant == b.Variant && Same(a.Offset, b.Offset) && Same(a.Velocity, b.Velocity)
                   && Same(a.Spin, b.Spin);
        }

        private static bool SamePose(in BloodFXGibSnapshot.Piece a, in BloodFXGibSnapshot.Piece b)
        {
            return a.Category == b.Category && a.Variant == b.Variant && a.ShipLocal == b.ShipLocal && Same(a.Position, b.Position)
                   && a.RotationX == b.RotationX && a.RotationY == b.RotationY && a.RotationZ == b.RotationZ && a.RotationW == b.RotationW;
        }

        private static bool Same(in BloodFXGibVec3 a, in BloodFXGibVec3 b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }

        private static int CountOf(BloodFXGibPieceSpec[] pieces, int count, BloodFXGibCategory category)
        {
            int found = 0;
            for (int i = 0; i < count; i++)
            {
                if (pieces[i].Category == category)
                    found++;
            }

            return found;
        }

        private static int Survivors(BloodFXGibPieceSpec[] pieces, int count)
        {
            return count - CountOf(pieces, count, BloodFXGibCategory.Chunk);
        }

        private static byte[] ClaimBytes(in BloodFXGibClaim claim)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibClaim.MaxPayloadBytes);
            claim.Write(writer);
            return Copy(writer);
        }

        private static bool DecodeClaim(byte[] bytes, int length)
        {
            if (!BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.GibClaim.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;
            return BloodFXGibClaim.TryRead(ref reader, out _);
        }

        private static byte[] OutcomeBytes(uint deathId, float lifetime, float yaw)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibOutcome.MaxPayloadBytes);
            new BloodFXGibOutcome(deathId, 1u, default, yaw, default, 0, false, lifetime, 0f, 4, 12, BloodFXGibKind.Full, string.Empty).Write(writer);
            return Copy(writer);
        }

        /// <summary>A copy of <paramref name="bytes"/> with one byte replaced.</summary>
        private static byte[] WithByte(byte[] bytes, int offset, int value)
        {
            byte[] copy = (byte[])bytes.Clone();
            copy[offset] = (byte)value;
            return copy;
        }

        /// <summary>
        /// An untagged claim or outcome payload with its empty key replaced by <paramref name="key"/>,
        /// written byte for byte so the decoder meets keys the writer would cut.
        /// </summary>
        private static byte[] WithRawKey(byte[] untagged, string key)
        {
            int prefix = untagged.Length - 2;
            var bytes = new byte[untagged.Length + key.Length];
            Array.Copy(untagged, bytes, prefix);
            bytes[prefix] = (byte)key.Length;
            bytes[prefix + 1] = (byte)(key.Length >> 8);
            for (int i = 0; i < key.Length; i++)
                bytes[prefix + 2 + i] = (byte)key[i];
            return bytes;
        }

        private static void AssertClaimKey(byte[] untagged, string key, bool valid, string what)
        {
            byte[] bytes = WithRawKey(untagged, key);
            Assert(DecodeClaim(bytes, bytes.Length) == valid, $"A claim with {what} was {(valid ? "rejected" : "accepted")}.");
        }

        private static BloodFXGibClaim RoundTripClaim(in BloodFXGibClaim claim)
        {
            Assert(claim.IsEncodable, "The owner could not encode its claim.");
            var writer = new BloodFXWireWriter(BloodFXWire.GibClaim.MaxPayloadBytes);
            claim.Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.GibClaim.MaxPayloadBytes);
            Assert(BloodFXGibClaim.TryRead(ref reader, out BloodFXGibClaim back), "The host rejected the owner's claim on the wire.");
            return back;
        }

        private static BloodFXGibOutcome RoundTripOutcome(in BloodFXGibOutcome outcome)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibOutcome.MaxPayloadBytes);
            outcome.Write(writer);
            BloodFXWireReader reader = Open(writer, BloodFXWire.GibOutcome.MaxPayloadBytes);
            Assert(BloodFXGibOutcome.TryRead(ref reader, out BloodFXGibOutcome back), "A client rejected the host's outcome on the wire.");
            return back;
        }

        private static bool DecodeOutcome(byte[] bytes, int length = -1)
        {
            if (!BloodFXWireReader.TryOpen(
                    bytes, length < 0 ? bytes.Length : length, BloodFXWire.GibOutcome.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
            {
                return false;
            }

            return BloodFXGibOutcome.TryRead(ref reader, out _);
        }

        private static byte[] SnapshotBytes(Action<BloodFXWireWriter> body)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibSnapshot.MaxPayloadBytes);
            writer.Begin(BloodFXWire.GibSnapshot.Schema);
            body(writer);
            return Copy(writer);
        }

        private static void Entry(BloodFXWireWriter writer, uint deathId, float remaining, byte pieces)
        {
            writer.WriteByte(1);
            writer.WriteUInt32(deathId);
            writer.WriteInt32(0);
            writer.WriteSingle(remaining);
            writer.WriteByte(pieces);
            for (int i = 0; i < pieces; i++)
                Pose(BloodFXGibCategory.Chunk, 0, false, 0, i).Write(writer);
        }

        private static void PieceEntry(BloodFXWireWriter writer, int category = 0, float x = 1f, float rotationW = 1f)
        {
            writer.WriteByte(1);
            writer.WriteUInt32(1u);
            writer.WriteInt32(0);
            writer.WriteSingle(10f);
            writer.WriteByte(1);
            writer.WriteByte((byte)category);
            writer.WriteByte(0);
            writer.WriteBool(false);
            writer.WriteSingle(x);
            writer.WriteSingle(0f);
            writer.WriteSingle(0f);
            writer.WriteSingle(0f);
            writer.WriteSingle(0f);
            writer.WriteSingle(0f);
            writer.WriteSingle(rotationW);
        }

        private static bool DecodeSnapshot(byte[] bytes, int length = -1)
        {
            if (!BloodFXWireReader.TryOpen(
                    bytes, length < 0 ? bytes.Length : length, BloodFXWire.GibSnapshot.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
            {
                return false;
            }

            return new BloodFXGibSnapshot().TryRead(ref reader);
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

        // ------------------------------------------------------------- wall splatter

        // The playtest's feet (#1301 G2), so the rays are checked at real world coordinates.
        private static readonly BloodFXGibVec3 WallFeet = new BloodFXGibVec3(-5.67f, -219.53f, 124.59f);

        // Blasts with a real horizontal part: beside, ahead, behind, flat and mostly up.
        private static readonly BloodFXGibVec3[] SidewaysBlasts =
        {
            new BloodFXGibVec3(-16f, 10f, 0f),
            new BloodFXGibVec3(5f, 18f, -12f),
            new BloodFXGibVec3(0f, 0f, 20f),
            new BloodFXGibVec3(-3f, 19f, -3f),
            new BloodFXGibVec3(12f, -4f, 9f),
        };

        // Under a fifth of the unit heading horizontal, or no usable direction at all.
        private static readonly BloodFXGibVec3[] VerticalBlasts =
        {
            new BloodFXGibVec3(0f, 20f, 0f),
            new BloodFXGibVec3(1f, 20f, 0.5f),
            new BloodFXGibVec3(0f, 0f, 0f),
            new BloodFXGibVec3(float.NaN, 20f, 0f),
        };

        private static void WallPassReachesNearWalls()
        {
            const float wallDistance = 1.5f;
            foreach (BloodFXGibVec3 blast in Concat(SidewaysBlasts, VerticalBlasts))
            {
                for (uint seed = 0u; seed < 150u; seed++)
                {
                    BloodFXGibWallRay[] rays = PlanWallPass(seed, blast, out _, out _);
                    foreach (BloodFXGibWallRay ray in rays)
                    {
                        Assert(Math.Abs(ray.Direction.Magnitude - 1f) < 1e-4f, $"Seed {seed}, blast {blast}: a ray is not unit length.");
                        double pitch = Math.Asin(ray.Direction.Y) * 180.0 / Math.PI;
                        Assert(Math.Abs(pitch) <= 15.0 + 1e-3, $"Seed {seed}, blast {blast}: a ray pitches {pitch:0.#} degrees, past 15.");
                    }

                    // A wall plane 1.5 m from the feet, facing them, at every yaw: each height must meet it in reach.
                    for (int wallYaw = 0; wallYaw < 360; wallYaw += 5)
                    {
                        double radians = wallYaw * Math.PI / 180.0;
                        float nx = (float)Math.Sin(radians);
                        float nz = (float)Math.Cos(radians);
                        float plane = nx * WallFeet.X + nz * WallFeet.Z + wallDistance;
                        foreach (float height in new[] { BloodFXGibWallPass.LowHeight, BloodFXGibWallPass.HighHeight })
                        {
                            bool met = false;
                            foreach (BloodFXGibWallRay ray in rays)
                            {
                                float toward = nx * ray.Direction.X + nz * ray.Direction.Z;
                                if (ray.Height != height || toward <= 0f)
                                    continue;

                                float distance = (plane - (nx * ray.Origin.X + nz * ray.Origin.Z)) / toward;
                                met |= distance >= 0f && distance <= BloodFXGibWallPass.ReachMetres;
                            }

                            Assert(met, $"Seed {seed}, blast {blast}: no {height} m ray meets a wall {wallDistance} m from the feet at yaw {wallYaw} within reach.");
                        }
                    }
                }
            }
        }

        private static void WallPassHeights()
        {
            foreach (BloodFXGibVec3 blast in SidewaysBlasts)
            {
                for (uint seed = 0u; seed < 50u; seed++)
                {
                    BloodFXGibWallRay[] rays = PlanWallPass(seed, blast, out BloodFXGibVec3 origin, out _);
                    int low = 0;
                    int high = 0;
                    foreach (BloodFXGibWallRay ray in rays)
                    {
                        Assert(ray.Origin.X == origin.X && ray.Origin.Z == origin.Z,
                            $"Seed {seed}, blast {blast}: a ray leaves from {ray.Origin}, not above the blast origin {origin}.");
                        float above = ray.Origin.Y - WallFeet.Y;
                        Assert(Math.Abs(above - ray.Height) < 1e-3f,
                            $"Seed {seed}, blast {blast}: a ray leaves {above:0.###} m above the feet, not its {ray.Height} m height.");
                        if (ray.Height == BloodFXGibWallPass.LowHeight)
                            low++;
                        else if (ray.Height == BloodFXGibWallPass.HighHeight)
                            high++;
                    }

                    Assert(low == BloodFXGibWallPass.AzimuthCount && high == BloodFXGibWallPass.AzimuthCount,
                        $"Seed {seed}, blast {blast}: {low} low and {high} high rays, expected {BloodFXGibWallPass.AzimuthCount} of each.");

                    foreach (BloodFXGibWallRay ray in rays)
                    {
                        bool paired = false;
                        foreach (BloodFXGibWallRay other in rays)
                            paired |= other.Height != ray.Height && AngleBetween(YawOf(other.Direction), YawOf(ray.Direction)) < 0.01f;
                        Assert(paired, $"Seed {seed}, blast {blast}: azimuth {YawOf(ray.Direction):0.#} is cast at one height only.");
                    }
                }
            }
        }

        private static void WallPassOutwardWeighting()
        {
            foreach (BloodFXGibVec3 blast in SidewaysBlasts)
            {
                float heading = YawOf(blast);
                for (uint seed = 0u; seed < 300u; seed++)
                {
                    BloodFXGibWallRay[] rays = PlanWallPass(seed, blast, out _, out bool outward);
                    Assert(outward, $"Seed {seed}: the sideways blast {blast} was planned evenly.");

                    List<float> yaws = DistinctYaws(rays);
                    Assert(yaws.Count == BloodFXGibWallPass.AzimuthCount, $"Seed {seed}, blast {blast}: {yaws.Count} distinct azimuths.");
                    int near = 0;
                    foreach (float yaw in yaws)
                    {
                        if (AngleBetween(yaw, heading) <= 67.5f + 1e-3f)
                            near++;
                    }

                    Assert(near >= 5, $"Seed {seed}, blast {blast}: only {near} of 8 azimuths within 67.5 degrees of the blast.");
                    float gap = LargestGap(yaws);
                    Assert(gap <= 90f + 1e-3f, $"Seed {seed}, blast {blast}: the azimuths leave a {gap:0.#} degree gap, over 90.");
                }
            }
        }

        private static void WallPassEvenWhenVertical()
        {
            foreach (BloodFXGibVec3 blast in VerticalBlasts)
            {
                bool hasYaw = blast.IsFinite && (blast.X != 0f || blast.Z != 0f);
                float heading = hasYaw ? YawOf(blast) : 0f;
                for (uint seed = 0u; seed < 300u; seed++)
                {
                    BloodFXGibWallRay[] rays = PlanWallPass(seed, blast, out _, out bool outward);
                    Assert(!outward, $"Seed {seed}: the near-vertical blast {blast} was weighted outward.");

                    List<float> yaws = DistinctYaws(rays);
                    Assert(yaws.Count == BloodFXGibWallPass.AzimuthCount, $"Seed {seed}, blast {blast}: {yaws.Count} distinct azimuths.");
                    float smallest = SmallestGap(yaws);
                    float largest = LargestGap(yaws);
                    Assert(smallest >= 20f && largest <= 70f,
                        $"Seed {seed}, blast {blast}: azimuth gaps run {smallest:0.#}-{largest:0.#} degrees, not an even spread.");

                    if (!hasYaw)
                        continue;

                    int near = 0;
                    foreach (float yaw in yaws)
                    {
                        if (AngleBetween(yaw, heading) <= 67.5f)
                            near++;
                    }

                    Assert(near <= 4, $"Seed {seed}, blast {blast}: {near} azimuths crowd the nearly vertical blast's heading.");
                }
            }
        }

        private static void WallPassFirstEightCoverAll()
        {
            foreach (BloodFXGibVec3 blast in Concat(SidewaysBlasts, VerticalBlasts))
            {
                for (uint seed = 0u; seed < 100u; seed++)
                {
                    BloodFXGibWallRay[] rays = PlanWallPass(seed, blast, out _, out _);
                    var first = new BloodFXGibWallRay[BloodFXGibWallPass.AzimuthCount];
                    Array.Copy(rays, first, first.Length);
                    int low = 0;
                    foreach (BloodFXGibWallRay ray in first)
                    {
                        if (ray.Height == BloodFXGibWallPass.LowHeight)
                            low++;
                    }

                    Assert(DistinctYaws(first).Count == BloodFXGibWallPass.AzimuthCount,
                        $"Seed {seed}, blast {blast}: a budget spent on the first 8 rays leaves azimuths unpainted.");
                    Assert(low == BloodFXGibWallPass.AzimuthCount / 2,
                        $"Seed {seed}, blast {blast}: the first 8 rays hold {low} low rays, not half.");
                }
            }
        }

        private static void WallPassIsDeterministic()
        {
            foreach (BloodFXGibVec3 blast in SidewaysBlasts)
            {
                for (uint seed = 0u; seed < 100u; seed++)
                {
                    BloodFXGibWallRay[] first = PlanWallPass(seed, blast, out _, out _);
                    BloodFXGibWallRay[] again = PlanWallPass(seed, blast, out _, out _);
                    BloodFXGibWallRay[] next = PlanWallPass(seed + 1u, blast, out _, out _);
                    bool differs = false;
                    for (int i = 0; i < first.Length; i++)
                    {
                        Assert(SameRay(first[i], again[i]), $"Seed {seed}, blast {blast}: ray {i} differs between two plans.");
                        differs |= !SameRay(first[i], next[i]);
                    }

                    Assert(differs, $"Seeds {seed} and {seed + 1u} plan the same wall pass for {blast}.");
                }
            }
        }

        private static void WallSplatterNormalBoundaries()
        {
            Assert(BloodFXGibWallPass.IsWallNormal(0.5f), "A splatter hit with normal up 0.5 is not a wall.");
            Assert(!BloodFXGibWallPass.IsWallNormal(MathF.BitIncrement(0.5f)), "A splatter hit just above 0.5 up is a wall.");
            Assert(BloodFXGibWallPass.IsWallNormal(-1f), "A splatter hit on a ceiling is not a wall.");

            AssertContact(1f, BloodFXGibContactSurface.Floor);
            AssertContact(0.7f, BloodFXGibContactSurface.Floor);
            AssertContact(MathF.BitDecrement(0.7f), BloodFXGibContactSurface.Wall);
            AssertContact(0f, BloodFXGibContactSurface.Wall);
            AssertContact(MathF.BitIncrement(-0.5f), BloodFXGibContactSurface.Wall);
            AssertContact(-0.5f, BloodFXGibContactSurface.Ceiling);
            AssertContact(-1f, BloodFXGibContactSurface.Ceiling);
            AssertContact(float.NaN, BloodFXGibContactSurface.Floor);
        }

        private static void DecalShareKeepsWallReserve()
        {
            var share = new BloodFXGibDecalShare();
            share.Open(1u, 48);
            Assert(share.Share(1u) == 24, $"A 48 cap gave a share of {share.Share(1u)}, expected 24.");

            // The ring's 7 and the wall pass's 8, then every chunk that lands on a floor.
            Assert(TakeAll(share, 1u, BloodFXGibDecalKind.Burst, 15) == 15, "The burst could not place its 15 decals.");
            int spots = TakeAll(share, 1u, BloodFXGibDecalKind.FloorSpot, 50);
            Assert(spots == 24 - 15 - BloodFXGibDecalShare.WallReserve,
                $"Floor spots took {spots} slots after the burst, expected {24 - 15 - BloodFXGibDecalShare.WallReserve} (the last {BloodFXGibDecalShare.WallReserve} are the walls').");
            int smears = TakeAll(share, 1u, BloodFXGibDecalKind.WallSmear, 50);
            Assert(smears == BloodFXGibDecalShare.WallReserve, $"Wall smears took {smears} of the reserve, expected {BloodFXGibDecalShare.WallReserve}.");
            Assert(share.Used(1u) == 24 && share.Available(1u, BloodFXGibDecalKind.Burst) == 0, "The share did not end exactly spent.");
            Assert(share.Count(1u, BloodFXGibDecalKind.FloorSpot) == spots && share.Count(1u, BloodFXGibDecalKind.WallSmear) == smears,
                "The per-kind counts disagree with what was taken.");

            // Floor spots alone stop at the reserve too.
            var floorsOnly = new BloodFXGibDecalShare();
            floorsOnly.Open(2u, 48);
            int alone = TakeAll(floorsOnly, 2u, BloodFXGibDecalKind.FloorSpot, 50);
            Assert(alone == 24 - BloodFXGibDecalShare.WallReserve, $"Floor spots alone took {alone} slots, expected {24 - BloodFXGibDecalShare.WallReserve}.");
        }

        private static void DecalShareWallSmearsUseWholeShare()
        {
            var share = new BloodFXGibDecalShare();
            share.Open(3u, 48);
            Assert(TakeAll(share, 3u, BloodFXGibDecalKind.WallSmear, 50) == 24, "Wall smears could not use the whole share.");
            Assert(!share.TryTake(3u, BloodFXGibDecalKind.FloorSpot), "A floor spot was placed past a spent share.");
            Assert(!share.TryTake(3u, BloodFXGibDecalKind.Burst), "A burst decal was placed past a spent share.");

            // Smears and spots interleaved: spots stop with the reserve still free, smears finish it.
            var mixed = new BloodFXGibDecalShare();
            mixed.Open(4u, 48);
            int spots = 0;
            int smears = 0;
            for (int i = 0; i < 40; i++)
            {
                if (mixed.TryTake(4u, BloodFXGibDecalKind.FloorSpot))
                    spots++;
                if (mixed.TryTake(4u, BloodFXGibDecalKind.WallSmear))
                    smears++;
            }

            Assert(spots + smears == 24 && smears >= BloodFXGibDecalShare.WallReserve,
                $"Interleaved landings placed {spots} spots and {smears} smears, expected 24 with at least the reserve on walls.");
        }

        private static void DecalSharePerDeath()
        {
            var share = new BloodFXGibDecalShare();
            share.Open(10u, 48);
            share.Open(11u, 48);
            TakeAll(share, 10u, BloodFXGibDecalKind.WallSmear, 50);
            Assert(share.Available(11u, BloodFXGibDecalKind.WallSmear) == 24 && share.Available(11u, BloodFXGibDecalKind.FloorSpot) == 20,
                "Spending one death's share took slots from another's.");

            Assert(!share.TryTake(99u, BloodFXGibDecalKind.WallSmear), "A death that was never opened placed a decal.");
            share.Open(0u, 48);
            Assert(!share.TryTake(0u, BloodFXGibDecalKind.FloorSpot), "deathId 0 (an unarmed piece) placed a decal.");

            // Eight deaths fit; the ninth forgets the oldest, whose pieces then mark nothing.
            for (uint id = 12u; id < 12u + BloodFXGibDecalShare.Capacity - 1u; id++)
                share.Open(id, 48);
            Assert(!share.TryTake(10u, BloodFXGibDecalKind.WallSmear) && share.Share(10u) == 0, "The oldest death kept its share past the ring.");
            Assert(share.TryTake(11u, BloodFXGibDecalKind.WallSmear), "The second-oldest death lost its share too early.");
            Assert(share.Available(12u + BloodFXGibDecalShare.Capacity - 2u, BloodFXGibDecalKind.Burst) == 24, "The newest death has no share.");
        }

        private static void DecalShareFollowsCap()
        {
            AssertShare(0, 0, 0, 0);
            AssertShare(-5, 0, 0, 0);
            AssertShare(1, 0, 0, 0);
            AssertShare(9, 4, 4, 0);
            AssertShare(47, 23, 23, 19);
            AssertShare(48, 24, 24, 20);
        }

        private static void DecalShareReopenKeepsBooks()
        {
            var share = new BloodFXGibDecalShare();
            share.Open(7u, 48);
            TakeAll(share, 7u, BloodFXGibDecalKind.Burst, 10);
            share.Open(7u, 100);
            Assert(share.Used(7u) == 10 && share.Share(7u) == 24, $"Reopening death 7 left used={share.Used(7u)} share={share.Share(7u)}, expected 10/24.");

            share.Clear();
            Assert(share.Share(7u) == 0 && !share.TryTake(7u, BloodFXGibDecalKind.WallSmear), "A cleared share still placed a decal.");
        }

        private static BloodFXGibWallRay[] PlanWallPass(uint seed, in BloodFXGibVec3 blast, out BloodFXGibVec3 origin, out bool outward)
        {
            // The blast origin exactly as the pieces compute it, for a victim facing 37 degrees.
            const float yaw = 37f;
            BloodFXGibVec3 offset = BloodFXGibBlast.FromBodyFrame(BloodFXGibBlast.Origin(BloodFXGibBlast.ToBodyFrame(blast, yaw)), yaw);
            origin = new BloodFXGibVec3(WallFeet.X + offset.X, WallFeet.Y + offset.Y, WallFeet.Z + offset.Z);
            var rays = new BloodFXGibWallRay[BloodFXGibWallPass.RayCount];
            outward = BloodFXGibWallPass.Plan(seed, WallFeet, origin, blast, rays);
            return rays;
        }

        private static IEnumerable<BloodFXGibVec3> Concat(BloodFXGibVec3[] first, BloodFXGibVec3[] second)
        {
            foreach (BloodFXGibVec3 value in first)
                yield return value;
            foreach (BloodFXGibVec3 value in second)
                yield return value;
        }

        /// <summary>Yaw in [0, 360) of a vector's horizontal part: 0 is +Z, 90 is +X.</summary>
        private static float YawOf(in BloodFXGibVec3 value)
        {
            float yaw = (float)(Math.Atan2(value.X, value.Z) * 180.0 / Math.PI);
            return yaw < 0f ? yaw + 360f : yaw;
        }

        private static float AngleBetween(float a, float b)
        {
            float difference = Math.Abs(a - b) % 360f;
            return difference > 180f ? 360f - difference : difference;
        }

        /// <summary>The distinct ray yaws, read from the directions, ascending.</summary>
        private static List<float> DistinctYaws(BloodFXGibWallRay[] rays)
        {
            var yaws = new List<float>(BloodFXGibWallPass.AzimuthCount);
            foreach (BloodFXGibWallRay ray in rays)
            {
                float yaw = YawOf(ray.Direction);
                bool seen = false;
                foreach (float known in yaws)
                    seen |= AngleBetween(known, yaw) < 0.01f;
                if (!seen)
                    yaws.Add(yaw);
            }

            yaws.Sort();
            return yaws;
        }

        private static float LargestGap(List<float> sorted)
        {
            float largest = sorted[0] + 360f - sorted[sorted.Count - 1];
            for (int i = 1; i < sorted.Count; i++)
                largest = Math.Max(largest, sorted[i] - sorted[i - 1]);
            return largest;
        }

        private static float SmallestGap(List<float> sorted)
        {
            float smallest = sorted[0] + 360f - sorted[sorted.Count - 1];
            for (int i = 1; i < sorted.Count; i++)
                smallest = Math.Min(smallest, sorted[i] - sorted[i - 1]);
            return smallest;
        }

        private static bool SameRay(in BloodFXGibWallRay a, in BloodFXGibWallRay b)
        {
            return a.Origin.X == b.Origin.X && a.Origin.Y == b.Origin.Y && a.Origin.Z == b.Origin.Z
                   && a.Direction.X == b.Direction.X && a.Direction.Y == b.Direction.Y && a.Direction.Z == b.Direction.Z
                   && a.Height == b.Height;
        }

        private static void AssertContact(float normalUp, BloodFXGibContactSurface expected)
        {
            BloodFXGibContactSurface actual = BloodFXGibWallPass.ClassifyContact(normalUp);
            Assert(actual == expected, $"A contact with normal up {normalUp:R} is {actual}, expected {expected}.");
        }

        private static int TakeAll(BloodFXGibDecalShare share, uint deathId, BloodFXGibDecalKind kind, int attempts)
        {
            int taken = 0;
            for (int i = 0; i < attempts; i++)
            {
                if (share.TryTake(deathId, kind))
                    taken++;
            }

            return taken;
        }

        private static void AssertShare(int cap, int burst, int smears, int spots)
        {
            var share = new BloodFXGibDecalShare();
            share.Open(1u, cap);
            int gotBurst = share.Available(1u, BloodFXGibDecalKind.Burst);
            int gotSmears = share.Available(1u, BloodFXGibDecalKind.WallSmear);
            int gotSpots = share.Available(1u, BloodFXGibDecalKind.FloorSpot);
            Assert(gotBurst == burst && gotSmears == smears && gotSpots == spots,
                $"Cap {cap} allows burst={gotBurst} smears={gotSmears} spots={gotSpots}, expected {burst}/{smears}/{spots}.");
            Assert(TakeAll(share, 1u, BloodFXGibDecalKind.FloorSpot, 100) == spots, $"Cap {cap}: floor spots took more than they were allowed.");
        }

        // ------------------------------------------------------------------ prewarm (#1301 G4)

        /// <summary>The kit the shipped bundle loads ("Assets ready": 1 head, 1 per limb, 8 chunks, 2 torsos, 1 pelvis).</summary>
        private static readonly int[] ShippedKit = { 1, 1, 1, 1, 1, 8, 2, 1 };

        private static readonly int[][] PrewarmKits =
        {
            ShippedKit,
            new[] { 1, 1, 1, 1, 1, 1, 1, 1 },
            new[] { 1, 1, 1, 1, 1, 3, 0, 1 },
            new[] { 2, 2, 2, 2, 2, 5, 3, 2 },
            new[] { 1, 1, 1, 1, 1, 16, 1, 0 }
        };

        private static BloodFXGibPrewarmTargets PrewarmOn => BloodFXGibPrewarmPlan.Targets(true, true, true, 1);

        private static void PrewarmBankCoversEveryDraw()
        {
            BloodFXGibPrewarmTargets targets = PrewarmOn;
            var pieces = new BloodFXGibPieceSpec[BloodFXGibLayout.MaxPieces];
            foreach (int[] kit in PrewarmKits)
            {
                int[][] target = PieceTargets(targets, kit);
                int chunkBank = 0;
                for (int v = 0; v < kit[(int)BloodFXGibCategory.Chunk]; v++)
                    chunkBank += target[(int)BloodFXGibCategory.Chunk][v];

                int[][] capMax = NewTally(kit);
                int capChunkMax = 0;
                int[][] drawn = NewTally(kit);
                for (int sMax = 0; sMax <= BloodFXGibCounts.MaxSurvivorsCap; sMax++)
                {
                    for (int cMax = 0; cMax <= BloodFXGibCounts.MaxChunksCap; cMax++)
                    {
                        foreach (bool blast in new[] { false, true })
                        {
                            bool cap = blast && sMax == BloodFXGibCounts.MaxSurvivorsCap && cMax == BloodFXGibCounts.MaxChunksCap;
                            for (uint seed = 1u; seed <= 200u; seed++)
                            {
                                int count = BloodFXGibLayout.Select(seed * 2654435761u, kit, sMax, cMax, pieces, blast);
                                foreach (int[] row in drawn)
                                    Array.Clear(row, 0, row.Length);
                                for (int i = 0; i < count; i++)
                                    drawn[(int)pieces[i].Category][pieces[i].Variant]++;

                                string at = $"Kit [{string.Join(",", kit)}] maxima {sMax}/{cMax} blast={blast} seed {seed}";
                                int chunks = 0;
                                for (int c = 0; c < BloodFXGibLayout.CategoryCount; c++)
                                {
                                    for (int v = 0; v < kit[c]; v++)
                                    {
                                        if (c == (int)BloodFXGibCategory.Chunk)
                                        {
                                            chunks += drawn[c][v];
                                            continue;
                                        }

                                        Assert(drawn[c][v] <= target[c][v],
                                            $"{at}: drew {drawn[c][v]} of {(BloodFXGibCategory)c} variant {v}, the bank holds {target[c][v]}.");
                                        if (cap && drawn[c][v] > capMax[c][v])
                                            capMax[c][v] = drawn[c][v];
                                    }
                                }

                                Assert(chunks <= chunkBank, $"{at}: drew {chunks} chunks, the chunk bank holds {chunkBank}.");
                                if (cap && chunks > capChunkMax)
                                    capChunkMax = chunks;
                            }
                        }
                    }
                }

                // The bank is the blast draw, not merely enough: at the caps every survivor variant is
                // drawn as often as it is banked, and the chunk bank is the cap spread evenly (exactly
                // the cap when the variants divide it).
                for (int c = 0; c < BloodFXGibLayout.CategoryCount; c++)
                {
                    if (c == (int)BloodFXGibCategory.Chunk)
                        continue;

                    for (int v = 0; v < kit[c]; v++)
                    {
                        Assert(capMax[c][v] == target[c][v],
                            $"Kit [{string.Join(",", kit)}]: a full-cap blast drew at most {capMax[c][v]} of {(BloodFXGibCategory)c} variant {v}, the bank holds {target[c][v]}.");
                    }
                }

                int chunkVariants = kit[(int)BloodFXGibCategory.Chunk];
                Assert(capChunkMax == BloodFXGibCounts.MaxChunksCap,
                    $"Kit [{string.Join(",", kit)}]: a full-cap blast drew at most {capChunkMax} chunks, expected the cap {BloodFXGibCounts.MaxChunksCap}.");
                Assert(chunkBank >= capChunkMax && chunkBank - capChunkMax < chunkVariants,
                    $"Kit [{string.Join(",", kit)}]: the chunk bank holds {chunkBank} for a full-cap blast of {capChunkMax} over {chunkVariants} variant(s).");
                if (BloodFXGibCounts.MaxChunksCap % chunkVariants == 0)
                    Assert(chunkBank == capChunkMax, $"Kit [{string.Join(",", kit)}]: the chunk bank holds {chunkBank}, a full-cap blast {capChunkMax}.");
            }
        }

        private static void PrewarmTopUpAddsOnlyMissing()
        {
            int[][] target = PieceTargets(PrewarmOn, ShippedKit);
            int[][] bank = NewTally(ShippedKit);

            // An empty bank fills to the target: 23 pieces for the shipped kit (4 limbs, the pelvis,
            // both torsos and the 16-chunk cap; no loose head).
            Assert(TopUpPass(target, bank) == 23, "The first top-up of the shipped kit did not bank 23 pieces.");
            for (int c = 0; c < bank.Length; c++)
            {
                for (int v = 0; v < bank[c].Length; v++)
                    Assert(bank[c][v] == target[c][v], $"{(BloodFXGibCategory)c} variant {v}: banked {bank[c][v]}, target {target[c][v]}.");
            }

            Assert(TopUpPass(target, bank) == 0, "A top-up of a full bank added pieces.");

            // A round used some: the next top-up adds back exactly those, then nothing.
            bank[(int)BloodFXGibCategory.Chunk][3] = 0;
            bank[(int)BloodFXGibCategory.Chunk][5] = 1;
            bank[(int)BloodFXGibCategory.Torso][1] = 0;
            bank[(int)BloodFXGibCategory.ArmLeft][0] = 0;
            Assert(TopUpPass(target, bank) == 5, "A top-up after a round did not add back exactly the 5 used pieces.");
            Assert(TopUpPass(target, bank) == 0, "A second top-up after a round added pieces.");

            // More than the target (pieces a busy round returned) is never trimmed or topped up.
            Assert(BloodFXGibPrewarmPlan.TopUp(2, 5) == 0, "A bank over its target was topped up.");
            Assert(BloodFXGibPrewarmPlan.TopUp(0, 0) == 0, "A zero target added pieces.");
        }

        private static void PrewarmPlumeFollowsSetting()
        {
            BloodFXGibPrewarmTargets off = BloodFXGibPrewarmPlan.Targets(true, true, false, 1);
            Assert(off.Enabled && off.Plume == 0 && !off.DrawPlume, "Plume off still banked or drew a plume.");
            Assert(off.Audio == BloodFXGibPrewarmPlan.AudioSourceCount && off.HeadVisual == 1 && off.DrawHead,
                "Plume off changed the other targets.");

            BloodFXGibPrewarmTargets missing = BloodFXGibPrewarmPlan.Targets(true, true, true, 0);
            Assert(missing.Plume == 0 && !missing.DrawPlume, "A bundle without a plume still banked or drew one.");

            BloodFXGibPrewarmTargets on = BloodFXGibPrewarmPlan.Targets(true, true, true, 1);
            Assert(on.Plume == BloodFXGibPrewarmPlan.PlumePoolSize && on.DrawPlume, "Plume on did not bank and draw the plume pool.");
        }

        private static void PrewarmDisabledBanksNothing()
        {
            BloodFXGibPrewarmTargets[] disabled =
            {
                BloodFXGibPrewarmPlan.Targets(false, true, true, 1),
                BloodFXGibPrewarmPlan.Targets(true, false, true, 1)
            };

            foreach (BloodFXGibPrewarmTargets targets in disabled)
            {
                Assert(!targets.Enabled && targets.Plume == 0 && targets.Audio == 0 && targets.HeadVisual == 0
                       && !targets.DrawPlume && !targets.DrawHead,
                    "Gib deaths off or a missing kit still banked plume, audio or head.");
                int[][] target = PieceTargets(targets, ShippedKit);
                for (int c = 0; c < target.Length; c++)
                {
                    for (int v = 0; v < target[c].Length; v++)
                        Assert(target[c][v] == 0, $"Gib deaths off still banks {target[c][v]} of {(BloodFXGibCategory)c} variant {v}.");
                }
            }
        }

        private static int[][] PieceTargets(in BloodFXGibPrewarmTargets targets, int[] kit)
        {
            int[][] target = NewTally(kit);
            for (int c = 0; c < BloodFXGibLayout.CategoryCount; c++)
            {
                for (int v = 0; v < kit[c]; v++)
                    target[c][v] = BloodFXGibPrewarmPlan.PieceTarget(targets, kit, (BloodFXGibCategory)c, v);
            }

            return target;
        }

        private static int[][] NewTally(int[] kit)
        {
            var tally = new int[BloodFXGibLayout.CategoryCount][];
            for (int c = 0; c < tally.Length; c++)
                tally[c] = new int[kit[c]];

            return tally;
        }

        /// <summary>One top-up over every prefab, as BloodFXGibPieces.Prewarm runs it; returns the pieces added.</summary>
        private static int TopUpPass(int[][] target, int[][] bank)
        {
            int added = 0;
            for (int c = 0; c < target.Length; c++)
            {
                for (int v = 0; v < target[c].Length; v++)
                {
                    int add = BloodFXGibPrewarmPlan.TopUp(target[c][v], bank[c][v]);
                    bank[c][v] += add;
                    added += add;
                }
            }

            return added;
        }

        // ------------------------------------------------------------------ creature prewarm (#1439 W10-1)

        /// <summary>The shipped slash pool (<c>BloodFXCreatureSlashBook.PoolSize</c>, not linked here).</summary>
        private const int CreatureSlashSlots = 4;

        /// <summary>A cold machine's full plan: frames 0-3, the gush and its drip alone in frame 0.</summary>
        private const string ColdCreaturePlan =
            "WoundGush:0x2@0 WoundSplash:0x1@1 Slash:0x1@1 Slash:1x1@2 Slash:2x1@2 Slash:3x1@3 BodyMark:0x1@3";

        private static void CreaturePrewarmOrder()
        {
            BloodFXCreaturePrewarmStep[] plan = CreaturePlan(CreatureInputs());
            Assert(DescribePlan(plan) == ColdCreaturePlan, $"A cold machine planned [{DescribePlan(plan)}], expected [{ColdCreaturePlan}].");
            Assert(BloodFXCreaturePrewarmPlan.FrameCount(plan, plan.Length) == 4, "A cold machine's plan does not run over 4 frames.");
            Assert(BloodFXCreaturePrewarmPlan.MaxSteps(CreatureSlashSlots) == plan.Length, "The step array does not fit a cold machine's plan exactly.");
        }

        private static void CreaturePrewarmBudget()
        {
            const int budget = BloodFXCreaturePrewarmPlan.MaxActivationsPerFrame;
            Assert(budget == 2, $"The per-frame budget is {budget}, expected 2.");

            // Every switch, prefab and warm-state combination, with every set of warm slash slots.
            for (int bits = 0; bits < 1 << 9; bits++)
            {
                for (int warmSlashes = 0; warmSlashes < 1 << CreatureSlashSlots; warmSlashes++)
                {
                    var inputs = new BloodFXCreaturePrewarmInputs(
                        true,
                        (bits & 1) != 0,
                        (bits & 2) != 0 ? 6 : 0,
                        (bits & 4) != 0,
                        (bits & 8) != 0,
                        (bits & 16) != 0,
                        (bits & 32) != 0,
                        (bits & 64) != 0,
                        CreatureSlashSlots,
                        (bits & 128) != 0,
                        warmSlashes,
                        (bits & 256) != 0);
                    BloodFXCreaturePrewarmStep[] plan = CreaturePlan(inputs);
                    string at = $"Inputs {bits}/{warmSlashes} [{DescribePlan(plan)}]";
                    int frame = -1;
                    int used = 0;
                    int rank = -1;
                    for (int i = 0; i < plan.Length; i++)
                    {
                        BloodFXCreaturePrewarmStep step = plan[i];
                        int stepRank = CreatureRank(step);
                        Assert(stepRank > rank, $"{at}: {step.Item} {step.Slot} is out of order.");
                        rank = stepRank;
                        if (step.Frame != frame)
                        {
                            Assert(step.Frame == frame + 1, $"{at}: frame {frame} is followed by frame {step.Frame}.");
                            Assert(frame < 0 || used + step.Activations > budget, $"{at}: {step.Item} opened frame {step.Frame} while frame {frame} had room.");
                            frame = step.Frame;
                            used = 0;
                        }

                        used += step.Activations;
                        Assert(used <= budget, $"{at}: frame {frame} switches on {used}.");
                        if (step.Item == BloodFXCreaturePrewarmItem.WoundGush)
                        {
                            Assert(step.Activations == (inputs.Drip ? 2 : 1), $"{at}: the gush step counts {step.Activations} activation(s).");
                            if (inputs.Drip)
                            {
                                Assert((i == 0 || plan[i - 1].Frame != step.Frame) && (i + 1 == plan.Length || plan[i + 1].Frame != step.Frame),
                                    $"{at}: another step shares the frame of the gush and its drip.");
                            }
                        }
                    }

                    Assert(BloodFXCreaturePrewarmPlan.FrameCount(plan, plan.Length) == frame + 1, $"{at}: FrameCount disagrees with the last step.");
                }
            }
        }

        private static void CreaturePrewarmSkipsWarm()
        {
            Assert(BloodFXCreaturePrewarmPlan.NeedsOpen(true, true, 6, false), "A cold machine with a closed bundle did not open it.");
            Assert(!BloodFXCreaturePrewarmPlan.NeedsOpen(true, true, 6, true), "An open bundle was opened again.");

            string pooled = DescribePlan(CreaturePlan(CreatureInputs(woundSetWarm: true)));
            Assert(pooled == "Slash:0x1@0 Slash:1x1@0 Slash:2x1@1 Slash:3x1@1 BodyMark:0x1@2", $"A pooled wound set was warmed again: [{pooled}].");

            string someSlashes = DescribePlan(CreaturePlan(CreatureInputs(woundSetWarm: true, warmSlashes: 0b0101, bodyWarm: true)));
            Assert(someSlashes == "Slash:1x1@0 Slash:3x1@0", $"Made slash slots 0 and 2 were warmed again, or 1 and 3 were not: [{someSlashes}].");

            string markOnly = DescribePlan(CreaturePlan(CreatureInputs(woundSetWarm: true, warmSlashes: 0b1111)));
            Assert(markOnly == "BodyMark:0x1@0", $"A machine missing only the body mark planned [{markOnly}].");

            BloodFXCreaturePrewarmStep[] warm = CreaturePlan(CreatureInputs(woundSetWarm: true, warmSlashes: 0b1111, bodyWarm: true));
            Assert(warm.Length == 0 && BloodFXCreaturePrewarmPlan.FrameCount(warm, 0) == 0, $"A fully warm machine planned [{DescribePlan(warm)}].");
        }

        private static void CreaturePrewarmFollowsSwitches()
        {
            BloodFXCreaturePrewarmStep[] off = CreaturePlan(CreatureInputs(blood: false));
            Assert(off.Length == 0, $"Blood off planned [{DescribePlan(off)}].");
            Assert(!BloodFXCreaturePrewarmPlan.Wanted(false, true, 6) && !BloodFXCreaturePrewarmPlan.NeedsOpen(false, true, 6, false),
                "Blood off still asked for the bundle.");

            string woundsOff = DescribePlan(CreaturePlan(CreatureInputs(wounds: false)));
            Assert(woundsOff == "BodyMark:0x1@0", $"Creature Streams off planned [{woundsOff}], expected the body mark alone.");
            Assert(BloodFXCreaturePrewarmPlan.NeedsOpen(true, false, 6, false), "Creature Streams off did not open the bundle for the body mark.");

            BloodFXCreaturePrewarmStep[] nothing = CreaturePlan(CreatureInputs(wounds: false, bodyCap: 0));
            Assert(nothing.Length == 0 && !BloodFXCreaturePrewarmPlan.Wanted(true, false, 0) && !BloodFXCreaturePrewarmPlan.NeedsOpen(true, false, 0, false),
                "Creature Streams off with 'Max Blood On Each Creature' 0 still planned or opened something.");

            const string noMark = "WoundGush:0x2@0 WoundSplash:0x1@1 Slash:0x1@1 Slash:1x1@2 Slash:2x1@2 Slash:3x1@3";
            string capZero = DescribePlan(CreaturePlan(CreatureInputs(bodyCap: 0)));
            Assert(capZero == noMark, $"'Max Blood On Each Creature' 0 planned [{capZero}].");
            string noBody = DescribePlan(CreaturePlan(CreatureInputs(body: false)));
            Assert(noBody == noMark, $"A bundle without body prefabs planned [{noBody}].");
        }

        private static void CreaturePrewarmMissingParts()
        {
            // Without the drip the gush is one activation, so the splash shares its frame.
            string noDrip = DescribePlan(CreaturePlan(CreatureInputs(drip: false)));
            Assert(noDrip == "WoundGush:0x1@0 WoundSplash:0x1@0 Slash:0x1@1 Slash:1x1@1 Slash:2x1@2 Slash:3x1@2 BodyMark:0x1@3",
                $"A bundle without the drip planned [{noDrip}].");

            string noSplash = DescribePlan(CreaturePlan(CreatureInputs(splash: false)));
            Assert(noSplash == "WoundGush:0x2@0 Slash:0x1@1 Slash:1x1@1 Slash:2x1@2 Slash:3x1@2 BodyMark:0x1@3",
                $"A bundle without the splash planned [{noSplash}].");

            string noSlash = DescribePlan(CreaturePlan(CreatureInputs(slash: false)));
            Assert(noSlash == "WoundGush:0x2@0 WoundSplash:0x1@1 BodyMark:0x1@1", $"A bundle without the slash planned [{noSlash}].");

            // No gush means no wound set (the rig makes none), whatever drip and splash there are.
            string noGush = DescribePlan(CreaturePlan(CreatureInputs(gush: false)));
            Assert(noGush == "Slash:0x1@0 Slash:1x1@0 Slash:2x1@1 Slash:3x1@1 BodyMark:0x1@2", $"A bundle without the gush planned [{noGush}].");
        }

        private static BloodFXCreaturePrewarmInputs CreatureInputs(
            bool blood = true,
            bool wounds = true,
            int bodyCap = 6,
            bool gush = true,
            bool drip = true,
            bool splash = true,
            bool slash = true,
            bool body = true,
            bool woundSetWarm = false,
            int warmSlashes = 0,
            bool bodyWarm = false)
        {
            return new BloodFXCreaturePrewarmInputs(
                blood, wounds, bodyCap, gush, drip, splash, slash, body, CreatureSlashSlots, woundSetWarm, warmSlashes, bodyWarm);
        }

        private static BloodFXCreaturePrewarmStep[] CreaturePlan(in BloodFXCreaturePrewarmInputs inputs)
        {
            var steps = new BloodFXCreaturePrewarmStep[BloodFXCreaturePrewarmPlan.MaxSteps(inputs.SlashSlots)];
            int count = BloodFXCreaturePrewarmPlan.Build(in inputs, steps);
            Array.Resize(ref steps, count);
            return steps;
        }

        /// <summary>The canonical order: gush, splash, slash slots ascending, body mark.</summary>
        private static int CreatureRank(in BloodFXCreaturePrewarmStep step)
        {
            switch (step.Item)
            {
                case BloodFXCreaturePrewarmItem.WoundGush:
                    return 0;
                case BloodFXCreaturePrewarmItem.WoundSplash:
                    return 1;
                case BloodFXCreaturePrewarmItem.Slash:
                    return 2 + step.Slot;
                default:
                    return 2 + BloodFXCreaturePrewarmPlan.MaxSlashSlots;
            }
        }

        /// <summary>"Item:slot x activations @ frame" per step.</summary>
        private static string DescribePlan(BloodFXCreaturePrewarmStep[] plan)
        {
            var parts = new string[plan.Length];
            for (int i = 0; i < plan.Length; i++)
                parts[i] = $"{plan[i].Item}:{plan[i].Slot}x{plan[i].Activations}@{plan[i].Frame}";

            return string.Join(" ", parts);
        }

        // ------------------------------------------------------------------ decal bank (#1301 G4)

        /// <summary>A banked instance; <see cref="Alive"/> false stands for a GameObject something else destroyed.</summary>
        private sealed class BankedThing
        {
            internal readonly string Key;
            internal bool Alive = true;

            internal BankedThing(string key)
            {
                Key = key;
            }
        }

        /// <summary>The decal bank's rules over plain objects, counting factory calls and discards.</summary>
        private sealed class BankRig
        {
            internal readonly BloodFXInstanceBank<string, BankedThing> Bank;
            internal int Created;
            internal int Discarded;

            internal BankRig()
            {
                Bank = new BloodFXInstanceBank<string, BankedThing>(Create, thing => thing.Alive, Discard);
            }

            private BankedThing Create(string key)
            {
                Created++;
                return new BankedThing(key);
            }

            private void Discard(BankedThing thing)
            {
                Discarded++;
                thing.Alive = false;
            }
        }

        private static void DecalBankRentsReturnedInstance()
        {
            var rig = new BankRig();
            rig.Bank.SetTarget("spots", 2);
            BankedThing first = rig.Bank.Rent("spots");
            Assert(first != null && rig.Created == 1, $"An empty bank's rent made {rig.Created} instance(s), expected one.");
            Assert(rig.Bank.Return("spots", first), "A return under the cap was not banked.");

            BankedThing again = rig.Bank.Rent("spots");
            Assert(ReferenceEquals(again, first), "Renting after a return did not hand back the returned instance.");
            Assert(rig.Created == 1, $"Renting after a return called the factory ({rig.Created} calls, expected 1).");

            rig.Bank.Return("spots", again);
            BankedThing other = rig.Bank.Rent("wall");
            Assert(other.Key == "wall" && rig.Created == 2 && rig.Bank.Banked("spots") == 1,
                "A rent of one prefab took the banked instance of another.");
        }

        private static void DecalBankWarmServesTarget()
        {
            var rig = new BankRig();
            int added = rig.Bank.Fill("spots", 7);
            Assert(added == 7 && rig.Created == 7 && rig.Bank.Banked("spots") == 7,
                $"Fill 7 added {added} with {rig.Created} factory calls and banked {rig.Bank.Banked("spots")}.");

            var rented = new HashSet<BankedThing>();
            for (int i = 0; i < 7; i++)
                rented.Add(rig.Bank.Rent("spots"));

            Assert(rig.Created == 7, $"A warm bank of 7 called the factory {rig.Created - 7} time(s) for 7 rents.");
            Assert(rented.Count == 7 && !rented.Contains(null), "A warm bank handed out one instance twice, or nothing.");

            BankedThing extra = rig.Bank.Rent("spots");
            Assert(extra != null && !rented.Contains(extra) && rig.Created == 8,
                $"The eighth rent from a bank of 7 made {rig.Created - 7} instance(s), expected exactly one new one.");
        }

        private static void DecalBankRoundClearKeepsTargets()
        {
            var rig = new BankRig();
            rig.Bank.Fill("spots", 4);
            rig.Bank.Fill("wall", 2);

            // A busy round: more decals placed than either prefab banks.
            var placed = new List<BankedThing>();
            for (int i = 0; i < 6; i++)
                placed.Add(rig.Bank.Rent("spots"));
            for (int i = 0; i < 3; i++)
                placed.Add(rig.Bank.Rent("wall"));

            foreach (BankedThing thing in placed)
                rig.Bank.Return(thing.Key, thing);

            Assert(rig.Bank.Banked("spots") == 4 && rig.Bank.Banked("wall") == 2,
                $"Round clear banked spots={rig.Bank.Banked("spots")} wall={rig.Bank.Banked("wall")}, expected their targets 4 and 2.");
            Assert(rig.Bank.BankedTotal == 6, $"Round clear left BankedTotal {rig.Bank.BankedTotal}, expected 6.");
            Assert(rig.Discarded == 3, $"Round clear discarded {rig.Discarded} past the caps, expected 3.");
            Assert(rig.Bank.Fill("spots", 4) + rig.Bank.Fill("wall", 2) == 0, "The next round's prewarm still added decals to a full bank.");
        }

        private static void DecalBankFillRefillsOnlyLost()
        {
            var rig = new BankRig();
            Assert(rig.Bank.Fill("spots", 5) == 5, "A first fill of 5 did not add 5.");
            Assert(rig.Bank.Fill("spots", 5) == 0 && rig.Created == 5, $"A second fill added instances ({rig.Created} made, expected 5).");

            var banked = new List<BankedThing>();
            for (int i = 0; i < 5; i++)
                banked.Add(rig.Bank.Rent("spots"));
            foreach (BankedThing thing in banked)
                rig.Bank.Return("spots", thing);

            // A scene unload took two banked decals with their parent.
            banked[0].Alive = false;
            banked[3].Alive = false;

            int refilled = rig.Bank.Fill("spots", 5);
            Assert(refilled == 2 && rig.Created == 7, $"Refill after losing 2 added {refilled} ({rig.Created} made), expected 2.");
            Assert(rig.Bank.Banked("spots") == 5 && rig.Bank.BankedTotal == 5,
                $"After the refill spots banked {rig.Bank.Banked("spots")} (total {rig.Bank.BankedTotal}), expected 5 live.");
            Assert(rig.Bank.Fill("spots", 5) == 0, "A fill straight after the refill still added decals.");
        }

        private static void DecalBankSkipsDestroyed()
        {
            var rig = new BankRig();
            rig.Bank.Fill("spots", 3);
            var banked = new List<BankedThing>();
            for (int i = 0; i < 3; i++)
                banked.Add(rig.Bank.Rent("spots"));
            foreach (BankedThing thing in banked)
                rig.Bank.Return("spots", thing);

            // Something destroyed the bank root, and every banked decal with it.
            foreach (BankedThing thing in banked)
                thing.Alive = false;

            BankedThing rented = rig.Bank.Rent("spots");
            Assert(rented != null && rented.Alive && !banked.Contains(rented) && rig.Created == 4,
                "A rent after the banked decals were destroyed handed out a destroyed one.");
            Assert(rig.Bank.BankedTotal == 0, $"Destroyed decals still count as banked ({rig.Bank.BankedTotal}).");
            Assert(!rig.Bank.Return("spots", banked[1]) && rig.Bank.Banked("spots") == 0 && rig.Discarded == 0,
                "A destroyed decal was banked or discarded again on return.");
        }

        private static void DecalBankTargetsCoverFullGib()
        {
            BloodFXManifestCategories c = ParseManifest(File.ReadAllText(FindLiveManifest())).categories;
            int spots = c.spots.Length;
            int wall = c.wall.Length;
            int puddle = c.puddle.Length;
            Assert(spots > 0 && wall > 0 && puddle > 0, $"The live manifest lacks a decal pool: spots={spots} wall={wall} puddle={puddle}.");

            // Defaults: 'Max Wall And Floor Blood' 48, 'Blood Amount' 1, so the gib ring places at most the heavy
            // tier's 7 and every spray decal picks a wall prefab with 1 - the heavy spots weight 0.2.
            const int worldCap = 48;
            const float wallWeight = 1f - 0.2f;
            int gibSpray = 7 + BloodFXGibWallPass.DecalBudget;
            BloodFXDecalBankQuota quota = BloodFXDecalBankPlan.Quotas(worldCap, gibSpray, wallWeight, spots, wall, puddle);

            int share = BloodFXGibDecalShare.ShareFor(worldCap);
            int total = SpreadSum(quota.Spots, spots) + SpreadSum(quota.Wall, wall) + SpreadSum(quota.Puddle, puddle);
            Assert(total == 32 && total == share + BloodFXDecalBankPlan.DeathDecals + BloodFXDecalBankPlan.Puddles,
                $"Per-prefab targets sum to {total}, expected 32 (gib share {share} + 4 death + 4 puddle).");

            // A full gib: its ring and wall pass decals pick a wall prefab with the wall weight,
            // everything else it places (the rest of the spray, floor spots, smears) is a spots prefab.
            int gibWall = (int)Math.Round(wallWeight * Math.Min(share, gibSpray));
            int gibSpots = share - gibWall;
            AssertEachTargetAtLeast(quota.Spots, spots, (gibSpots + spots - 1) / spots, "spots");
            AssertEachTargetAtLeast(quota.Wall, wall, (gibWall + wall - 1) / wall, "wall");
        }

        private static void DecalBankPlanFollowsPools()
        {
            int gibSpray = 7 + BloodFXGibWallPass.DecalBudget;
            BloodFXDecalBankQuota noWall = BloodFXDecalBankPlan.Quotas(48, gibSpray, 0.8f, 2, 0, 4);
            Assert(noWall.Spots == 28 && noWall.Wall == 0 && noWall.Puddle == 4,
                $"Without wall prefabs the quota was spots={noWall.Spots} wall={noWall.Wall} puddle={noWall.Puddle}, expected 28/0/4.");

            BloodFXDecalBankQuota noSpots = BloodFXDecalBankPlan.Quotas(48, gibSpray, 0.8f, 0, 12, 4);
            Assert(noSpots.Spots == 0 && noSpots.Wall == 28,
                $"Without spots prefabs the quota was spots={noSpots.Spots} wall={noSpots.Wall}, expected 0/28.");

            BloodFXDecalBankQuota noPuddle = BloodFXDecalBankPlan.Quotas(48, gibSpray, 0.8f, 2, 12, 0);
            Assert(noPuddle.Puddle == 0 && noPuddle.Total == 28, $"Without puddle prefabs the bank still sized {noPuddle.Puddle} puddles.");

            BloodFXDecalBankQuota off = BloodFXDecalBankPlan.Quotas(0, gibSpray, 0.8f, 2, 12, 4);
            Assert(off.Total == 0, $"'Max Wall And Floor Blood' 0 still sized {off.Total} decals.");

            for (int prefabs = 1; prefabs <= 16; prefabs++)
            {
                Assert(SpreadSum(15, prefabs) == 15, $"Spreading 15 over {prefabs} prefabs gave {SpreadSum(15, prefabs)}.");
                Assert(BloodFXDecalBankPlan.Spread(15, prefabs, prefabs - 1) >= 15 / prefabs,
                    $"The last of {prefabs} prefabs got less than its even part of 15.");
            }
        }

        private static int SpreadSum(int quota, int prefabs)
        {
            int sum = 0;
            for (int i = 0; i < prefabs; i++)
                sum += BloodFXDecalBankPlan.Spread(quota, prefabs, i);

            return sum;
        }

        private static void AssertEachTargetAtLeast(int quota, int prefabs, int least, string pool)
        {
            for (int i = 0; i < prefabs; i++)
            {
                int target = BloodFXDecalBankPlan.Spread(quota, prefabs, i);
                Assert(target >= least, $"{pool} prefab {i} of {prefabs} banks {target}, but a full gib draws about {least} from it.");
            }
        }

        private static void AssertVerdict(in BloodFXGibClaimResult result, BloodFXGibClaimVerdict expected, string what)
        {
            Assert(result.Verdict == expected, $"{what} gave {result.Verdict}, expected {expected}.");
        }

        private static void AssertClose(in BloodFXGibVec3 actual, in BloodFXGibVec3 expected, string message)
        {
            Assert(BloodFXGibVec3.Distance(actual, expected) < 0.001f, $"{message} Got {actual}, expected {expected}.");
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
    }
}
