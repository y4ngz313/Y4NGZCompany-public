using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXHeadBodyRegression
{
    /// <summary>
    /// #1301 grabbable head (D1-B): the host's head ledger and its lifecycle rule, the round-end
    /// insured-head tally, the hoarder-bug detach rule, the head tag codec, the spawn gate,
    /// visibility, show-on-ready, prefab hash and registration latch rules, the pickup box and
    /// resting height fit, and the prop collider filter, executed against the production sources
    /// linked by the csproj.
    /// </summary>
    internal static class Program
    {
        private const ulong Host = 0;
        private const string Guid = "com.y4ngz.bloodfx";

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            // Host ledger and lifecycle.
            Run("one head per deathId; a repeat is refused even after the head is gone", OneHeadPerDeathId);
            Run("a second death of the same slot replaces its first head", SecondDeathReplacesHead);
            Run("a negative slot or deathId 0 spawns nothing", InvalidDeathSpawnsNothing);
            Run("a slot alive again loses its head; dead slots keep theirs", RevivedSlotLosesHead);
            Run("ReviveDeadPlayers removes every head", ReviveAllRemovesEveryHead);
            Run("a slot that disconnects loses its head; other slots keep theirs", DisconnectedSlotLosesHead);
            Run("the round clear (ShipHasLeft) keeps heads for the tally; the round end then removes them all", RoundClearKeepsHeadsUntilRoundEnd);
            Run("a head that went away by itself is forgotten once", ForgetDropsOnlyThatHead);
            Run("session end forgets every head", SessionEndForgetsHeads);

            // Tally.
            Run("head in the ship for a dead slot adds one insured body (8% path)", HeadInShipAddsOne);
            Run("head off the ship adds nothing (20% path)", HeadOffShipAddsNothing);
            Run("each vanilla ship condition alone insures a head", EachShipConditionInsures);
            Run("head of a living slot adds nothing", LivingSlotAddsNothing);
            Run("slot whose vanilla body is already insured adds nothing", VanillaBodyAlreadyCounted);
            Run("two heads of one slot add one", TwoHeadsOneSlotAddOne);
            Run("head held by a player in the elevator adds one", HeldInElevatorAddsOne);
            Run("head picked up in the ship and carried out adds nothing", CarriedOutOfShipAddsNothing);
            Run("heads of different dead slots add one each", DistinctSlotsAddEach);
            Run("a head nobody may pick up adds nothing in the ship; the same head with pickup adds one", NoPickupHeadAddsNothing);

            // Hoarder bugs.
            Run("a bug-held head removed on revive leaves no bug holding or listing it", BugHeldHeadRemovedOnRevive);
            Run("a bug-held head removed on disconnect leaves no bug holding or listing it", BugHeldHeadRemovedOnDisconnect);
            Run("a bug-held head removed at round end leaves no bug holding or listing it", BugHeldHeadRemovedAtRoundEnd);
            Run("a bug holding another item keeps it and other nest entries stay", OtherBugItemsStay);
            Run("a bug targeting the removed head forgets the target", TargetingBugForgetsHead);
            Run("an externally despawned head held by a bug is forgotten, detached and no longer tallied", ExternalDespawnOfBugHeldHead);
            Run("an externally despawned free head is forgotten and no longer tallied", ExternalDespawnOfFreeHead);
            Run("a head a bug holds is not insured even inside the ship", BugHeldHeadNotInsured);
            Run("a head a bug dropped inside the ship counts by ship bounds", BugDroppedHeadCountsByShipBounds);
            Run("a head a bug carried to its nest off the ship adds nothing despite stale elevator flags", BugNestedHeadOffShipAddsNothing);
            Run("a bug-moved head picked up by a player follows the player rules", PlayerPickupEndsBugRule);

            // Tag.
            Run("tag round-trips slot, deathId, variant, suit and placement", TagRoundTrips);
            Run("tag round-trips the no-pickup bit, and a re-placed tag keeps it", TagRoundTripsNoPickup);
            Run("tag rejects wrong schema, truncation, trailing bytes, deathId 0 and flag bits past no-pickup", TagRejectsMalformed);
            Run("tag writer refuses a tag it cannot encode", TagWriterRefusesUnencodable);
            Run("variant wraps to this peer's head count; none without heads", VariantWrapsToLocalCount);

            // Network rules.
            Run("prefab handler registers once per NetworkManager and again for a new one", LatchRegistersOncePerManager);
            Run("registration latch compares references, not equality", LatchUsesReferenceIdentity);
            Run("prefab hash is non-zero and differs for another prefab name", StableHashIsSpecific);
            Run("spawn refused while a client is silent, on another protocol, or lacks Gib or HeadBody", SpawnRefusedForIncapablePeers);
            Run("spawn refused while an NGO-connected joiner has not announced Gib and HeadBody", SyncingJoinerBlocksSpawn);
            Run("spawn allowed for a solo host and for all-capable clients", SpawnAllowedForCapablePeers);
            Run("host and capable clients see heads; vanilla, silent, Gib-only and other-protocol clients do not", VisibilityFollowsCapabilities);
            Run("a ready client is shown heads only when capable and not yet an observer", ShowOnReadyOnlyForCapableUnseen);
            Run("a head nobody may pick up is seen by the host and HeadBodyNoPickup clients only; a pickup head ignores the bit", NoPickupVisibilityNeedsFeature);
            Run("a ready client is shown a head nobody may pick up only with HeadBodyNoPickup", NoPickupShowOnReadyNeedsFeature);

            // Fit.
            Run("pickup box covers the phase-1 and phase-2 head meshes by the margin; tiny and huge meshes clamp", PickupBoxCoversHeadMesh);
            Run("resting offset is half the head height, so a taller head rests on the floor", RestingOffsetFollowsHeadHeight);

            // Scan node.
            Run("scan header reads Head of <name> for the slot's player", ScanHeaderNamesSlotPlayer);
            Run("scan header is Head for an unknown name or a slot out of range", ScanHeaderUnnamedWhenUnknown);
            Run("scan header refreshes when a late joiner learns the name and not again for the same name", ScanHeaderRefreshesOnNameChange);
            Run("node hidden while held: the scan child's tag is not one vanilla EnablePhysics skips", ScanChildHiddenWhileHeld);
            Run("the scan child's fallback layer is the layer HUDManager's scan mask hits", ScanFallbackLayerIsScanned);

            // Prop colliders.
            Run("the colliders GrabbableObject.Start keeps are the pickup box and the scan node, never the head visual's", PropCollidersExcludeVisual);

            if (_failed == 0)
            {
                Console.WriteLine($"BloodFX head body regression passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"BloodFX head body regression failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------------ ledger

        private static void OneHeadPerDeathId()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var first = new Head("first");
            Assert(ledger.Admit(1, 10u, out _) == BloodFXHeadBodyAdmission.Spawn, "The first head of a death was not admitted.");
            ledger.Add(1, 10u, first);

            Assert(ledger.Admit(1, 10u, out Head replaced) == BloodFXHeadBodyAdmission.DuplicateDeath,
                "A second head for the same deathId was admitted.");
            Assert(replaced == null && ledger.Count == 1 && ledger.HeadAt(0) == first,
                "Refusing a duplicate touched the live head.");

            Assert(ledger.Forget(first), "The live head was not recorded.");
            Assert(ledger.Admit(1, 10u, out _) == BloodFXHeadBodyAdmission.DuplicateDeath,
                "A deathId whose head is gone got a second head.");
        }

        private static void SecondDeathReplacesHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var first = new Head("first");
            var other = new Head("other slot");
            AdmitAndAdd(ledger, 2, 10u, first);
            AdmitAndAdd(ledger, 3, 11u, other);

            Assert(ledger.Admit(2, 12u, out Head replaced) == BloodFXHeadBodyAdmission.Replace,
                "A later death of a slot with a head was not a replacement.");
            Assert(replaced == first, "The replacement did not hand back the slot's older head to despawn.");

            var second = new Head("second");
            ledger.Add(2, 12u, second);
            AssertHeads(ledger, new[] { other, second }, "After the replacement the slot must have only its newer head.");
            Assert(DeathIdOf(ledger, second) == 12u, "The newer head is not recorded under the newer death.");
        }

        private static void InvalidDeathSpawnsNothing()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            Assert(ledger.Admit(-1, 5u, out _) == BloodFXHeadBodyAdmission.Invalid, "A negative slot was admitted.");
            Assert(ledger.Admit(0, 0u, out _) == BloodFXHeadBodyAdmission.Invalid, "DeathId 0 was admitted.");
            Assert(ledger.Admit(0, 5u, out _) == BloodFXHeadBodyAdmission.Spawn,
                "Refusing invalid deaths used up a valid deathId.");
        }

        private static void RevivedSlotLosesHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var revived = new Head("revived");
            var stillDead = new Head("still dead");
            AdmitAndAdd(ledger, 0, 1u, revived);
            AdmitAndAdd(ledger, 1, 2u, stillDead);

            var gone = new List<Head>();
            ledger.CollectRevived(slot => slot != 0, gone);
            AssertSequence(gone, new[] { revived }, "Only the revived slot's head must be removed.");
            AssertHeads(ledger, new[] { stillDead }, "A dead slot lost its head to another slot's revive.");

            gone.Clear();
            ledger.CollectRevived(slot => true, gone);
            Assert(gone.Count == 0 && ledger.Count == 1, "With every slot dead, a head was still removed.");
        }

        private static void ReviveAllRemovesEveryHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var a = new Head("a");
            var b = new Head("b");
            AdmitAndAdd(ledger, 0, 1u, a);
            AdmitAndAdd(ledger, 3, 2u, b);

            var gone = new List<Head>();
            ledger.Apply(BloodFXHeadBodyEvent.AllRevived, gone);
            AssertSequence(gone, new[] { a, b }, "ReviveDeadPlayers must remove every head.");
            Assert(ledger.Count == 0, "Heads survived ReviveDeadPlayers.");
        }

        private static void DisconnectedSlotLosesHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var leaver = new Head("leaver");
            var stays = new Head("stays");
            AdmitAndAdd(ledger, 2, 1u, leaver);
            AdmitAndAdd(ledger, 1, 2u, stays);

            var gone = new List<Head>();
            ledger.CollectSlot(2, gone);
            AssertSequence(gone, new[] { leaver }, "The leaving slot's head was not removed.");
            AssertHeads(ledger, new[] { stays }, "Another slot's head was removed with the leaver's.");

            gone.Clear();
            ledger.CollectSlot(2, gone);
            Assert(gone.Count == 0, "A slot without a head handed one back.");
        }

        private static void RoundClearKeepsHeadsUntilRoundEnd()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var inShip = new Head("in ship");
            var onMoon = new Head("on moon");
            AdmitAndAdd(ledger, 0, 1u, inShip);
            AdmitAndAdd(ledger, 1, 2u, onMoon);

            // ShipHasLeft raises RoundCleared before the tally.
            var gone = new List<Head>();
            ledger.Apply(BloodFXHeadBodyEvent.RoundCleared, gone);
            Assert(gone.Count == 0 && ledger.Count == 2, "The round clear (ShipHasLeft) removed heads before the tally.");

            // GetBodiesInShip: both slots dead, only slot 0's head in the ship.
            var states = new List<BloodFXHeadBodyState>();
            for (int i = 0; i < ledger.Count; i++)
                states.Add(State(ledger.SlotAt(i), parented: ledger.HeadAt(i) == inShip));
            Assert(BloodFXHeadBodyTally.CountAdded(states, slot => true, slot => false) == 1,
                "The tally after the round clear (ShipHasLeft) did not count the head lying in the ship.");

            // DespawnPropsAtEndOfRound, after the tally.
            ledger.Apply(BloodFXHeadBodyEvent.RoundEnded, gone);
            AssertSequence(gone, new[] { inShip, onMoon }, "The round end must remove every head.");
            Assert(ledger.Count == 0, "Heads survived the round end.");
        }

        private static void ForgetDropsOnlyThatHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var despawned = new Head("despawned by vanilla");
            var kept = new Head("kept");
            AdmitAndAdd(ledger, 0, 1u, despawned);
            AdmitAndAdd(ledger, 1, 2u, kept);

            Assert(ledger.Forget(despawned), "A recorded head was not forgotten.");
            Assert(!ledger.Forget(despawned), "A head was forgotten twice.");
            AssertHeads(ledger, new[] { kept }, "Forgetting one head dropped another.");

            var gone = new List<Head>();
            ledger.Apply(BloodFXHeadBodyEvent.RoundEnded, gone);
            AssertSequence(gone, new[] { kept }, "A forgotten head was despawned again at the round end.");
        }

        private static void SessionEndForgetsHeads()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            AdmitAndAdd(ledger, 0, 1u, new Head("a"));
            AdmitAndAdd(ledger, 1, 2u, new Head("b"));

            ledger.Clear();
            var gone = new List<Head>();
            ledger.Apply(BloodFXHeadBodyEvent.RoundEnded, gone);
            Assert(ledger.Count == 0 && gone.Count == 0, "Heads of an ended session were still despawned later.");
        }

        // ------------------------------------------------------------------ tally

        private static void HeadInShipAddsOne()
        {
            var heads = new[] { State(2, parented: true, inElevator: true) };
            Assert(Tally(heads, dead: new[] { 2 }) == 1, "A dead slot's head in the ship did not count as a recovered body.");
        }

        private static void HeadOffShipAddsNothing()
        {
            var heads = new[] { State(2) };
            Assert(Tally(heads, dead: new[] { 2 }) == 0, "A head left on the moon counted as recovered.");
        }

        private static void EachShipConditionInsures()
        {
            Assert(Tally(new[] { State(0, parented: true) }, dead: new[] { 0 }) == 1, "A head parented to the ship was not insured.");
            Assert(Tally(new[] { State(0, inElevator: true) }, dead: new[] { 0 }) == 1, "A head flagged isInElevator was not insured.");
            Assert(Tally(new[] { State(0, insideBounds: true) }, dead: new[] { 0 }) == 1, "A head inside shipBounds was not insured.");
            Assert(Tally(new[] { State(0, held: true, holderInElevator: true) }, dead: new[] { 0 }) == 1, "A head carried in the elevator was not insured.");
        }

        private static void LivingSlotAddsNothing()
        {
            var heads = new[] { State(1, parented: true, inElevator: true, insideBounds: true) };
            Assert(Tally(heads, dead: Array.Empty<int>()) == 0, "A living slot's head counted as a recovered body.");
        }

        private static void VanillaBodyAlreadyCounted()
        {
            var heads = new[] { State(1, parented: true) };
            Assert(Tally(heads, dead: new[] { 1 }, vanillaInsured: new[] { 1 }) == 0,
                "A head counted for a slot whose vanilla body was already insured; that slot would be charged twice less.");
        }

        private static void TwoHeadsOneSlotAddOne()
        {
            var heads = new[] { State(3, parented: true), State(3, insideBounds: true) };
            Assert(Tally(heads, dead: new[] { 3 }) == 1, "Two heads of one slot counted as two bodies.");

            heads = new[] { State(3), State(3, inElevator: true) };
            Assert(Tally(heads, dead: new[] { 3 }) == 1, "A slot whose second head is the insured one did not count.");
        }

        private static void HeldInElevatorAddsOne()
        {
            var heads = new[] { State(0, held: true, holderInElevator: true) };
            Assert(Tally(heads, dead: new[] { 0 }) == 1, "A head carried by a player in the elevator did not count.");
        }

        private static void CarriedOutOfShipAddsNothing()
        {
            // A grab keeps the elevator parent, so a head lifted in the ship is still parented there
            // while its holder walks off the ship; isInElevator follows the holder.
            var heads = new[] { State(0, parented: true, held: true, holderInElevator: false) };
            Assert(Tally(heads, dead: new[] { 0 }) == 0, "A head carried out of the ship counted through its stale ship parent.");
        }

        private static void DistinctSlotsAddEach()
        {
            var heads = new[] { State(0, parented: true), State(1, inElevator: true), State(2) };
            Assert(Tally(heads, dead: new[] { 0, 1, 2 }) == 2, "Insured heads of different dead slots did not count once each.");
        }

        private static void NoPickupHeadAddsNothing()
        {
            Assert(Tally(new[] { State(2, parented: true, inElevator: true, insideBounds: true, noPickup: true) }, dead: new[] { 2 }) == 0,
                "A head nobody may pick up counted as a recovered body in the ship; its body must count as lost (20%).");
            Assert(Tally(new[] { State(2, parented: true, inElevator: true, insideBounds: true) }, dead: new[] { 2 }) == 1,
                "The same head with pickup did not count as a recovered body (8%).");
        }

        // ------------------------------------------------------------------ hoarder bugs

        private static void BugHeldHeadRemovedOnRevive()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var world = new BugWorld();
            var revived = new Head("revived slot's head");
            var stillDead = new Head("dead slot's head");
            AdmitAndAdd(ledger, 0, 1u, world.AddCandidate(revived));
            AdmitAndAdd(ledger, 1, 2u, world.AddCandidate(stillDead));
            world.Grab(world.AddBug("bug A"), revived);
            world.Grab(world.AddBug("bug B"), stillDead);
            AssertTickSurvives(world, "Setup: bugs holding live heads");

            // A revive by another mod, found by the host's Tick.
            var gone = new List<Head>();
            ledger.CollectRevived(slot => slot != 0, gone);
            AssertSequence(gone, new[] { revived }, "Setup: only the revived slot's head goes.");
            RemoveOnPeer(world, ledger, gone);
            AssertLetGo(world, revived, "After slot 0 lived again");

            // ReviveDeadPlayers.
            gone.Clear();
            ledger.Apply(BloodFXHeadBodyEvent.AllRevived, gone);
            AssertSequence(gone, new[] { stillDead }, "Setup: ReviveDeadPlayers removes the remaining head.");
            RemoveOnPeer(world, ledger, gone);
            AssertLetGo(world, stillDead, "After ReviveDeadPlayers");
        }

        private static void BugHeldHeadRemovedOnDisconnect()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var world = new BugWorld();
            var leaver = new Head("leaver's head");
            var stays = new Head("other slot's head");
            AdmitAndAdd(ledger, 2, 1u, world.AddCandidate(leaver));
            AdmitAndAdd(ledger, 1, 2u, world.AddCandidate(stays));
            world.Grab(world.AddBug("bug A"), leaver);

            var gone = new List<Head>();
            ledger.CollectSlot(2, gone);
            AssertSequence(gone, new[] { leaver }, "Setup: the leaving slot's head goes.");
            RemoveOnPeer(world, ledger, gone);
            AssertLetGo(world, leaver, "After slot 2 left");
            Assert(world.Candidates.Contains(stays), "The other slot's lying head stopped being a candidate.");
        }

        private static void BugHeldHeadRemovedAtRoundEnd()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var world = new BugWorld();
            var orphaned = new Head("head a despawned bug held");
            var carried = new Head("head a live bug holds");
            AdmitAndAdd(ledger, 0, 1u, world.AddCandidate(orphaned));
            AdmitAndAdd(ledger, 1, 2u, world.AddCandidate(carried));

            // UnloadSceneObjectsEarly despawns every enemy before the tally and a bug drops nothing
            // when it goes, so the shared nest list still names what it held.
            Bug despawnedBug = world.AddBug("despawned bug");
            world.Grab(despawnedBug, orphaned);
            world.Bugs.Remove(despawnedBug);

            // One bug still alive at the round end (another mod's late spawn) must let go as well.
            world.Grab(world.AddBug("late bug"), carried);

            ledger.Apply(BloodFXHeadBodyEvent.RoundCleared, new List<Head>());
            var removed = new List<Head>();
            ledger.Apply(BloodFXHeadBodyEvent.RoundEnded, removed);
            AssertSequence(removed, new[] { orphaned, carried }, "Setup: the round end removes every head.");
            RemoveOnPeer(world, ledger, removed);
            AssertLetGo(world, orphaned, "After the round end");
            AssertLetGo(world, carried, "After the round end");
        }

        private static void OtherBugItemsStay()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var world = new BugWorld();
            var head = new Head("removed head");
            var otherHead = new Head("another slot's head");
            var flashlight = world.AddCandidate(new Head("flashlight"));
            var key = world.AddCandidate(new Head("key"));
            var shovel = world.AddCandidate(new Head("shovel"));
            AdmitAndAdd(ledger, 0, 1u, world.AddCandidate(head));
            AdmitAndAdd(ledger, 1, 2u, world.AddCandidate(otherHead));

            Bug carrier = world.AddBug("bug carrying the head");
            Bug keeper = world.AddBug("bug carrying a flashlight");
            Bug hoarder = world.AddBug("bug that hoarded a key and the other head");
            world.Grab(hoarder, key);
            world.DropInNest(hoarder);
            world.Grab(hoarder, otherHead);
            world.DropInNest(hoarder);
            world.Grab(keeper, flashlight);
            world.Grab(carrier, head);
            hoarder.Target = shovel;

            var gone = new List<Head>();
            ledger.CollectSlot(0, gone);
            RemoveOnPeer(world, ledger, gone);
            AssertLetGo(world, head, "After the head was removed");
            Assert(keeper.Held != null && keeper.Held.Item == flashlight, "A bug lost the flashlight it was carrying when another bug's head went.");
            Assert(hoarder.Target == shovel, "A bug forgot the shovel it was walking to when a head went.");
            AssertSequence(world.ItemsInNest(), new[] { key, otherHead, flashlight }, "Other nest entries changed when one head went.");
            AssertSequence(world.Candidates, new[] { shovel }, "Other candidates changed when one head went.");
        }

        private static void TargetingBugForgetsHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var world = new BugWorld();
            var head = new Head("targeted head");
            var flashlight = world.AddCandidate(new Head("flashlight"));
            AdmitAndAdd(ledger, 0, 1u, world.AddCandidate(head));
            Bug walker = world.AddBug("bug walking to the head");
            Bug other = world.AddBug("bug walking to a flashlight");
            walker.Target = head;
            other.Target = flashlight;

            // RemoveOnPeer ticks between the despawn and the end of the frame, when the head still
            // exists and a bug still walking to it would take it.
            var gone = new List<Head>();
            ledger.Apply(BloodFXHeadBodyEvent.AllRevived, gone);
            RemoveOnPeer(world, ledger, gone);
            AssertLetGo(world, head, "After the targeted head was removed");
            Assert(other.Target == flashlight, "A bug walking to something else lost its target.");
        }

        private static void ExternalDespawnOfBugHeldHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var world = new BugWorld();
            var eaten = new Head("bug-held head the baby eats");
            var inShip = new Head("head lying in the ship");
            AdmitAndAdd(ledger, 0, 1u, world.AddCandidate(eaten));
            AdmitAndAdd(ledger, 1, 2u, world.AddCandidate(inShip));
            world.Grab(world.AddBug("bug A"), eaten);
            var states = new Dictionary<Head, BloodFXHeadBodyState>
            {
                [eaten] = State(0, parented: true, inElevator: true, insideBounds: true, heldByEnemy: true, movedByEnemy: true),
                [inShip] = State(1, parented: true, inElevator: true, insideBounds: true),
            };
            Assert(TallyLedger(ledger, states, dead: new[] { 0, 1 }) == 1, "Setup: only the lying head counts before the despawn.");

            // The Maneater baby despawns what it eats on the server (CaveDwellerAI.cs:914); a
            // bug-held head reads isHeld == false, so the baby may eat it. No ledger event runs.
            RemoveOnPeer(world, ledger, new List<Head> { eaten });
            AssertLetGo(world, eaten, "After the baby ate the bug's head");
            AssertHeads(ledger, new[] { inShip }, "The host still records a head the baby ate.");
            Assert(TallyLedger(ledger, states, dead: new[] { 0, 1 }) == 1, "The eaten head changed the tally.");
            Assert(ledger.Admit(0, 3u, out Head replaced) == BloodFXHeadBodyAdmission.Spawn && replaced == null,
                "A later death of slot 0 would replace the eaten head instead of spawning a fresh one.");
        }

        private static void ExternalDespawnOfFreeHead()
        {
            var ledger = new BloodFXHeadBodyLedger<Head>();
            var world = new BugWorld();
            var eaten = new Head("lying head the baby eats");
            var kept = new Head("other lying head");
            AdmitAndAdd(ledger, 0, 1u, world.AddCandidate(eaten));
            AdmitAndAdd(ledger, 1, 2u, world.AddCandidate(kept));
            world.AddBug("bug A").Target = eaten;
            var states = new Dictionary<Head, BloodFXHeadBodyState>
            {
                [eaten] = State(0, parented: true, inElevator: true, insideBounds: true),
                [kept] = State(1, parented: true, inElevator: true, insideBounds: true),
            };
            Assert(TallyLedger(ledger, states, dead: new[] { 0, 1 }) == 2, "Setup: both heads lying in the ship count.");

            RemoveOnPeer(world, ledger, new List<Head> { eaten });
            AssertLetGo(world, eaten, "After the baby ate a lying head");
            AssertHeads(ledger, new[] { kept }, "The host still records a head the baby ate.");
            Assert(TallyLedger(ledger, states, dead: new[] { 0, 1 }) == 1, "The eaten head still counted as a recovered body.");
            Assert(ledger.Admit(0, 3u, out Head replaced) == BloodFXHeadBodyAdmission.Spawn && replaced == null,
                "A later death of slot 0 would replace the eaten head instead of spawning a fresh one.");
        }

        private static void BugHeldHeadNotInsured()
        {
            // A bug that took the head off the ship floor leaves its elevator parent (the grab only
            // sets parentObject, HoarderBugAI.cs:940) and its isInElevator as they were.
            var heads = new[] { State(0, parented: true, inElevator: true, insideBounds: true, heldByEnemy: true, movedByEnemy: true) };
            Assert(Tally(heads, dead: new[] { 0 }) == 0,
                "A head in a hoarder bug's grip counted as recovered; vanilla does not count a body a bug holds.");
        }

        private static void BugDroppedHeadCountsByShipBounds()
        {
            // DropItem puts it under propsContainer (HoarderBugAI.cs:910) and leaves isInElevator alone;
            // inside shipBounds the head then puts itself on the ship and rides it, so it stays inside
            // the bounds whatever the ship's pose. The rule reads the bounds alone either way.
            Assert(Tally(new[] { State(0, insideBounds: true, movedByEnemy: true) }, dead: new[] { 0 }) == 1,
                "A head a bug dropped inside the ship did not count; a body dropped there does.");
            Assert(Tally(new[] { State(0, insideBounds: false, movedByEnemy: true) }, dead: new[] { 0 }) == 0,
                "A head a bug dropped outside the ship counted.");
        }

        private static void BugNestedHeadOffShipAddsNothing()
        {
            // Dropped in the ship by a player (isInElevator set), then taken to a nest outside.
            var heads = new[] { State(0, inElevator: true, movedByEnemy: true) };
            Assert(Tally(heads, dead: new[] { 0 }) == 0, "A head a bug carried off the ship counted through its stale isInElevator.");
        }

        private static void PlayerPickupEndsBugRule()
        {
            // A player's hold refreshes the elevator flags; the bug rule must not overrule it.
            Assert(Tally(new[] { State(0, held: true, holderInElevator: true, movedByEnemy: true) }, dead: new[] { 0 }) == 1,
                "A bug-moved head carried by a player in the elevator did not count.");
            Assert(Tally(new[] { State(0, held: true, holderInElevator: false, movedByEnemy: true) }, dead: new[] { 0 }) == 0,
                "A bug-moved head carried by a player outside the ship counted.");
        }

        /// <summary>
        /// What every peer does for each removed head, in the head's order: OnNetworkDespawn lets
        /// the bugs go, then the ledger forgets it; a frame of bug AI may run before the end-of-frame
        /// destroy, where OnDestroy lets go again. The bugs then keep ticking.
        /// </summary>
        private static void RemoveOnPeer(BugWorld world, BloodFXHeadBodyLedger<Head> ledger, List<Head> removed)
        {
            foreach (Head head in removed)
            {
                head.Despawned = true;
                world.Detach(head);
                ledger.Forget(head);
            }

            AssertTickSurvives(world, "Between the despawn and the end of the frame");
            foreach (Head head in removed)
            {
                world.Detach(head);
                head.Destroyed = true;
            }

            AssertTickSurvives(world, "After the removed heads were destroyed");
        }

        private static void AssertLetGo(BugWorld world, Head head, string when)
        {
            foreach (Bug bug in world.Bugs)
            {
                Assert(bug.Held == null || bug.Held.Item != head, $"{when}: {bug} still holds {head}.");
                Assert(bug.Target != head, $"{when}: {bug} still walks to {head}.");
            }

            Assert(!world.ItemsInNest().Contains(head), $"{when}: the bugs' nest list still names {head}.");
            Assert(!world.Candidates.Contains(head), $"{when}: the bugs' candidate list still lists {head}.");
        }

        private static void AssertTickSurvives(BugWorld world, string when)
        {
            try
            {
                world.Tick();
            }
            catch (InvalidOperationException e)
            {
                throw new InvalidOperationException($"{when}: a bug's AI tick threw: {e.Message}");
            }
        }

        /// <summary>CountInsuredHeads over the heads the ledger still records, as the host builds it.</summary>
        private static int TallyLedger(BloodFXHeadBodyLedger<Head> ledger, Dictionary<Head, BloodFXHeadBodyState> states, int[] dead)
        {
            var heads = new BloodFXHeadBodyState[ledger.Count];
            for (int i = 0; i < ledger.Count; i++)
            {
                Head head = ledger.HeadAt(i);
                Assert(!head.Destroyed, $"The tally reached {head}, which was destroyed.");
                heads[i] = states[head];
            }

            return Tally(heads, dead);
        }

        // ------------------------------------------------------------------ tag

        private static void TagRoundTrips()
        {
            var tag = new BloodFXHeadBodyTag(
                513,
                0xDEADBEEFu,
                7,
                -1,
                BloodFXHeadBodyPlacement.InElevator | BloodFXHeadBodyPlacement.InFactory);
            byte[] bytes = Encode(tag);
            Assert(bytes.Length == BloodFXHeadBodyTag.PayloadBytes, $"Tag encoded to {bytes.Length} bytes, not {BloodFXHeadBodyTag.PayloadBytes}.");
            Assert(BloodFXHeadBodyTag.TryRead(bytes, bytes.Length, out BloodFXHeadBodyTag back), "A valid tag was rejected.");
            Assert(back.Slot == 513 && back.DeathId == 0xDEADBEEFu && back.Variant == 7 && back.SuitId == -1,
                "Tag identity did not round-trip.");
            Assert(back.InElevator && !back.InShipRoom && back.InFactory, "Tag placement did not round-trip.");

            BloodFXHeadBodyTag moved = back.WithPlacement(BloodFXHeadBodyTag.PlacementOf(false, true, false));
            Assert(BloodFXHeadBodyTag.TryRead(Encode(moved), BloodFXHeadBodyTag.PayloadBytes, out BloodFXHeadBodyTag movedBack)
                   && !movedBack.InElevator && movedBack.InShipRoom && !movedBack.InFactory
                   && movedBack.DeathId == 0xDEADBEEFu,
                "A re-placed tag lost its placement or its identity.");
        }

        private static void TagRoundTripsNoPickup()
        {
            var tag = new BloodFXHeadBodyTag(
                4, 77u, 1, 2, BloodFXHeadBodyPlacement.InElevator | BloodFXHeadBodyPlacement.InShipRoom, noPickup: true);
            byte[] bytes = Encode(tag);
            Assert(bytes.Length == BloodFXHeadBodyTag.PayloadBytes && bytes[bytes.Length - 1] == 0x0B,
                "The no-pickup bit is not 0x08 of the flags byte beside the placement bits, or the tag changed size.");
            Assert(BloodFXHeadBodyTag.TryRead(bytes, bytes.Length, out BloodFXHeadBodyTag back)
                   && back.NoPickup && back.InElevator && back.InShipRoom && !back.InFactory && back.DeathId == 77u,
                "The no-pickup bit or the placement beside it did not round-trip.");

            BloodFXHeadBodyTag moved = back.WithPlacement(BloodFXHeadBodyTag.PlacementOf(false, false, true));
            Assert(BloodFXHeadBodyTag.TryRead(Encode(moved), BloodFXHeadBodyTag.PayloadBytes, out BloodFXHeadBodyTag movedBack)
                   && movedBack.NoPickup && movedBack.InFactory && !movedBack.InElevator,
                "A re-placed tag (a late joiner's sync) lost the no-pickup bit.");

            byte[] pickup = Encode(new BloodFXHeadBodyTag(4, 77u, 1, 2, BloodFXHeadBodyPlacement.InElevator));
            Assert(BloodFXHeadBodyTag.TryRead(pickup, pickup.Length, out BloodFXHeadBodyTag pickupBack) && !pickupBack.NoPickup,
                "A pickup tag read back as no-pickup.");
        }

        private static void TagRejectsMalformed()
        {
            byte[] valid = Encode(new BloodFXHeadBodyTag(1, 9u, 0, 3, BloodFXHeadBodyPlacement.None));

            Assert(!BloodFXHeadBodyTag.TryRead(valid, valid.Length - 1, out _), "A truncated tag was accepted.");

            byte[] trailing = new byte[valid.Length + 1];
            Array.Copy(valid, trailing, valid.Length);
            Assert(!BloodFXHeadBodyTag.TryRead(trailing, trailing.Length, out _), "A tag with a trailing byte was accepted.");

            byte[] schema = (byte[])valid.Clone();
            schema[0] = 2;
            Assert(!BloodFXHeadBodyTag.TryRead(schema, schema.Length, out _), "A tag with another schema byte was accepted.");

            byte[] zeroDeath = (byte[])valid.Clone();
            zeroDeath[3] = zeroDeath[4] = zeroDeath[5] = zeroDeath[6] = 0;
            Assert(!BloodFXHeadBodyTag.TryRead(zeroDeath, zeroDeath.Length, out _), "A tag with deathId 0 was accepted.");

            for (int bit = 0x10; bit <= 0x80; bit <<= 1)
            {
                byte[] unknownBit = (byte[])valid.Clone();
                unknownBit[valid.Length - 1] = (byte)bit;
                Assert(!BloodFXHeadBodyTag.TryRead(unknownBit, unknownBit.Length, out _), $"A tag with unknown flag bit 0x{bit:X2} was accepted.");
            }

            Assert(!BloodFXHeadBodyTag.TryRead(null, 0, out _), "A missing tag was accepted.");
        }

        private static void TagWriterRefusesUnencodable()
        {
            var writer = new BloodFXWireWriter(BloodFXHeadBodyTag.PayloadBytes);
            Assert(!new BloodFXHeadBodyTag(ushort.MaxValue + 1, 1u, 0, 0, BloodFXHeadBodyPlacement.None).Write(writer),
                "A slot past ushort was written.");
            Assert(!new BloodFXHeadBodyTag(0, 0u, 0, 0, BloodFXHeadBodyPlacement.None).Write(writer), "DeathId 0 was written.");
            Assert(!new BloodFXHeadBodyTag(0, 1u, 256, 0, BloodFXHeadBodyPlacement.None).Write(writer), "A variant past a byte was written.");
            Assert(!new BloodFXHeadBodyTag(-1, 1u, 0, 0, BloodFXHeadBodyPlacement.None).Write(writer), "A negative slot was written.");
            Assert(new BloodFXHeadBodyTag(ushort.MaxValue, uint.MaxValue, 255, int.MinValue, BloodFXHeadBodyPlacement.InShipRoom).Write(writer)
                   && writer.Length == BloodFXHeadBodyTag.PayloadBytes,
                "The largest encodable tag was refused or overflowed its payload.");
        }

        private static void VariantWrapsToLocalCount()
        {
            Assert(BloodFXHeadBodyTag.ResolveVariant(0, 1) == 0, "Variant 0 of a one-head bundle is not that head.");
            Assert(BloodFXHeadBodyTag.ResolveVariant(5, 3) == 2, "A host variant past this peer's count did not wrap.");
            Assert(BloodFXHeadBodyTag.ResolveVariant(2, 4) == 2, "A variant this peer has was changed.");
            Assert(BloodFXHeadBodyTag.ResolveVariant(1, 0) == -1, "A peer without head prefabs picked one.");
        }

        // ------------------------------------------------------------------ rules

        private static void LatchRegistersOncePerManager()
        {
            var latch = new BloodFXHeadBodyRegistrationLatch();
            var first = new object();
            var second = new object();

            Assert(!latch.ShouldRegister(null), "A missing NetworkManager asked for registration.");
            Assert(!latch.IsRegisteredOn(first), "A fresh latch claimed a registration.");
            Assert(latch.ShouldRegister(first), "The first NetworkManager was not registered.");
            latch.MarkRegistered(first);
            Assert(!latch.ShouldRegister(first) && latch.IsRegisteredOn(first), "The same NetworkManager asked to register twice.");

            Assert(latch.ShouldRegister(second) && !latch.IsRegisteredOn(second), "A new NetworkManager was treated as registered.");
            latch.MarkRegistered(second);
            Assert(latch.IsRegisteredOn(second) && !latch.IsRegisteredOn(first), "The registration did not move to the new NetworkManager.");
            Assert(!latch.IsRegisteredOn(null), "A missing NetworkManager reported a registration.");
        }

        private static void LatchUsesReferenceIdentity()
        {
            var latch = new BloodFXHeadBodyRegistrationLatch();
            var registered = new AlwaysEqual();
            latch.MarkRegistered(registered);
            var lookalike = new AlwaysEqual();
            Assert(lookalike.Equals(registered), "Test setup: the lookalike must compare equal.");
            Assert(latch.ShouldRegister(lookalike) && !latch.IsRegisteredOn(lookalike),
                "A different NetworkManager that compares equal was treated as already registered.");
        }

        private static void StableHashIsSpecific()
        {
            uint hash = BloodFXHeadBodyRules.StableHash(Guid, BloodFXHeadBodyRules.PrefabName);
            Assert(hash != 0u, "The head's hash is 0, which NGO reads as no hash.");
            Assert(BloodFXHeadBodyRules.StableHash(Guid, "BloodFX_Other") != hash,
                "Another prefab name produced the head's hash.");
        }

        private static void SpawnRefusedForIncapablePeers()
        {
            var silent = NewPeers();
            silent.Announce(5, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required));
            silent.MarkConnected(6);
            AssertGap(silent, Ngo(5, 6), BloodFXPeerGap.Silent, 6, "a connected client that never announced");

            var mismatch = NewPeers();
            mismatch.Announce(5, Hello(2, BloodFXHeadBodyRules.Required));
            AssertGap(mismatch, Ngo(5), BloodFXPeerGap.ProtocolMismatch, 5, "a client on another protocol");

            var noGib = NewPeers();
            noGib.Announce(5, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.HeadBody | BloodFXCapabilities.Footprint));
            AssertGap(noGib, Ngo(5), BloodFXPeerGap.MissingCapability, 5, "a client without the gib kit");

            var noHead = NewPeers();
            noHead.Announce(5, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint));
            AssertGap(noHead, Ngo(5), BloodFXPeerGap.MissingCapability, 5, "a Gib-only client (an older BloodVFX)");
        }

        private static void SyncingJoinerBlocksSpawn()
        {
            // NGO lists a joiner at approval; the registry hears of it only at its SynchronizeComplete.
            var peers = NewPeers();
            peers.Announce(4, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required));
            Assert(peers.FindGap(BloodFXHeadBodyRules.Required, out _) == BloodFXPeerGap.None,
                "Test setup: the registry must not know the syncing joiner yet.");
            AssertGap(peers, Ngo(4, 12), BloodFXPeerGap.Silent, 12, "a joiner NGO lists but the registry does not");

            peers.Announce(12, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            AssertGap(peers, Ngo(4, 12), BloodFXPeerGap.MissingCapability, 12, "a joiner that announced Gib only");

            peers.Announce(12, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required));
            AssertGap(peers, Ngo(4, 12), BloodFXPeerGap.None, 0, "a joiner that announced Gib and HeadBody");
        }

        private static void SpawnAllowedForCapablePeers()
        {
            var solo = NewPeers();
            AssertGap(solo, Ngo(), BloodFXPeerGap.None, 0, "a solo host (NGO lists only the host)");

            var capable = NewPeers();
            capable.Announce(4, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required));
            capable.Announce(9, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required | BloodFXCapabilities.Footprint));
            AssertGap(capable, Ngo(4, 9), BloodFXPeerGap.None, 0, "all-capable clients");

            capable.Remove(9);
            capable.MarkConnected(11);
            AssertGap(capable, Ngo(4, 11), BloodFXPeerGap.Silent, 11, "a joiner that has not announced yet");
        }

        private static void VisibilityFollowsCapabilities()
        {
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required));
            peers.Announce(2, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            peers.Announce(3, Hello(2, BloodFXHeadBodyRules.Required));
            peers.MarkConnected(4);

            Assert(BloodFXHeadBodyRules.IsVisibleTo(Host, Host, peers, noPickup: false), "The host cannot see its own heads.");
            Assert(BloodFXHeadBodyRules.IsVisibleTo(1, Host, peers, noPickup: false), "A capable client cannot see heads.");
            Assert(!BloodFXHeadBodyRules.IsVisibleTo(2, Host, peers, noPickup: false), "A Gib-only client was shown a head it cannot build.");
            Assert(!BloodFXHeadBodyRules.IsVisibleTo(3, Host, peers, noPickup: false), "A client on another protocol was shown a head.");
            Assert(!BloodFXHeadBodyRules.IsVisibleTo(4, Host, peers, noPickup: false), "A silent client was shown a head.");
            Assert(!BloodFXHeadBodyRules.IsVisibleTo(7, Host, peers, noPickup: false), "A vanilla client was shown a head.");
        }

        private static void ShowOnReadyOnlyForCapableUnseen()
        {
            Assert(BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXHeadBodyRules.Required, BloodFXFeatures.None, noPickup: false, alreadyVisible: false),
                "A capable joiner was not shown a head it cannot see.");
            Assert(!BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXHeadBodyRules.Required, BloodFXFeatures.None, noPickup: false, alreadyVisible: true),
                "A head was shown again to a client that already sees it (NGO throws on that).");
            Assert(!BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXCapabilities.Gib | BloodFXCapabilities.Footprint, BloodFXFeatures.None, noPickup: false, alreadyVisible: false),
                "A Gib-only client was shown a head.");
            Assert(!BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXCapabilities.HeadBody, BloodFXFeatures.None, noPickup: false, alreadyVisible: false),
                "A client without the gib kit was shown a head.");
        }

        private static void NoPickupVisibilityNeedsFeature()
        {
            // Client 1: a head-capable build before the no-pickup bit. Client 2: this build. Client 3: the bit without HeadBody.
            var peers = NewPeers();
            peers.Announce(1, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required));
            peers.AnnounceFeatures(1, BloodFXFeatures.GibImpactTear | BloodFXFeatures.GibSourceAllowances);
            peers.Announce(2, Hello(BloodFXHello.ProtocolV1, BloodFXHeadBodyRules.Required));
            peers.AnnounceFeatures(2, BloodFXFeatures.GibSourceAllowances | BloodFXFeatures.HeadBodyNoPickup);
            peers.Announce(3, Hello(BloodFXHello.ProtocolV1, BloodFXCapabilities.Gib));
            peers.AnnounceFeatures(3, BloodFXFeatures.HeadBodyNoPickup);

            Assert(BloodFXHeadBodyRules.IsVisibleTo(Host, Host, peers, noPickup: true), "The host cannot see its own head nobody may pick up.");
            Assert(!BloodFXHeadBodyRules.IsVisibleTo(1, Host, peers, noPickup: true),
                "An older head-capable client was shown a head nobody may pick up; it would draw nothing and leave it grabbable.");
            Assert(BloodFXHeadBodyRules.IsVisibleTo(2, Host, peers, noPickup: true), "A HeadBodyNoPickup client cannot see a head nobody may pick up.");
            Assert(!BloodFXHeadBodyRules.IsVisibleTo(3, Host, peers, noPickup: true), "A client without HeadBody was shown a head nobody may pick up.");

            Assert(BloodFXHeadBodyRules.IsVisibleTo(1, Host, peers, noPickup: false) && BloodFXHeadBodyRules.IsVisibleTo(2, Host, peers, noPickup: false),
                "A pickup head was hidden from a head-capable client over the no-pickup bit.");
            Assert(!BloodFXHeadBodyRules.IsVisibleTo(3, Host, peers, noPickup: false), "The no-pickup bit stood in for HeadBody on a pickup head.");
        }

        private static void NoPickupShowOnReadyNeedsFeature()
        {
            BloodFXFeatures older = BloodFXFeatures.GibImpactTear | BloodFXFeatures.GibSourceAllowances;
            BloodFXFeatures current = older | BloodFXFeatures.HeadBodyNoPickup;
            Assert(!BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXHeadBodyRules.Required, older, noPickup: true, alreadyVisible: false),
                "An older head-capable joiner was shown a head nobody may pick up.");
            Assert(BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXHeadBodyRules.Required, current, noPickup: true, alreadyVisible: false),
                "A HeadBodyNoPickup joiner was not shown a head nobody may pick up.");
            Assert(!BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXHeadBodyRules.Required, current, noPickup: true, alreadyVisible: true),
                "A head nobody may pick up was shown again to a client that already sees it.");
            Assert(!BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXCapabilities.Gib, current, noPickup: true, alreadyVisible: false),
                "A joiner without HeadBody was shown a head nobody may pick up.");
            Assert(BloodFXHeadBodyRules.ShouldShowOnReady(BloodFXHeadBodyRules.Required, older, noPickup: false, alreadyVisible: false),
                "An older head-capable joiner was not shown a pickup head.");
        }

        // ------------------------------------------------------------------ fit

        private static void PickupBoxCoversHeadMesh()
        {
            // Head mesh sides from the shipped phase-1 bundle and the phase-2 candidate (UnityPy, m_LocalAABB).
            float[] meshSides = { 0.452f, 0.461f, 0.397f, 0.548f };
            for (int i = 0; i < meshSides.Length; i++)
            {
                float side = BloodFXHeadBodyFit.PickupSide(meshSides[i]);
                Assert(side > meshSides[i] && side <= meshSides[i] + BloodFXHeadBodyFit.MarginMetres + 0.0001f,
                    $"A {meshSides[i]} m head side got a {side} m pickup side; it must cover the mesh by at most the margin.");
            }

            Assert(BloodFXHeadBodyFit.PickupSide(0.02f) == BloodFXHeadBodyFit.MinSideMetres,
                "A tiny head mesh made a pickup box smaller than the minimum.");
            Assert(BloodFXHeadBodyFit.PickupSide(3f) == BloodFXHeadBodyFit.MaxSideMetres,
                "A huge head mesh made a pickup box larger than the maximum.");
        }

        private static void RestingOffsetFollowsHeadHeight()
        {
            // Phase-1 head 0.461 m tall, phase-2 head 0.548 m: the old fixed 0.2 m sank both.
            float[] heights = { 0.461f, 0.548f };
            for (int i = 0; i < heights.Length; i++)
            {
                float clearance = BloodFXHeadBodyFit.RestingOffset(heights[i]) - heights[i] * 0.5f;
                Assert(clearance >= 0f && clearance <= 0.01f,
                    $"A {heights[i]} m head rests {clearance} m above the floor; it must rest on it (0 to 0.01 m).");
            }

            Assert(BloodFXHeadBodyFit.RestingOffset(-1f) == BloodFXHeadBodyFit.FloorClearanceMetres,
                "A degenerate mesh height put the head's root below the floor.");
        }

        // ------------------------------------------------------------------ scan node

        private static readonly Func<string, string> NameOf = name => name;

        private static void ScanHeaderNamesSlotPlayer()
        {
            string[] names = { "Alice", "  Bob  ", "Carol" };
            Assert(BloodFXHeadBodyScan.Header(BloodFXHeadBodyScan.NameAt(0, names, NameOf)) == "Head of Alice",
                "Slot 0's head was not named after slot 0's player.");
            string bob = BloodFXHeadBodyScan.Header(BloodFXHeadBodyScan.NameAt(1, names, NameOf));
            Assert(bob == "Head of Bob", $"Slot 1's head read '{bob}', not 'Head of Bob' (another slot, or the name untrimmed).");
        }

        private static void ScanHeaderUnnamedWhenUnknown()
        {
            string[] names = { "Alice", null, "Carol" };
            string[] unknown = { null, string.Empty, "   " };
            for (int i = 0; i < unknown.Length; i++)
            {
                string header = BloodFXHeadBodyScan.Header(unknown[i]);
                Assert(header == "Head", $"Unknown name #{i} gave the header '{header}', not 'Head'.");
            }

            int[] slots = { -1, names.Length, names.Length + 5, 1 };
            for (int i = 0; i < slots.Length; i++)
            {
                string header = BloodFXHeadBodyScan.Header(BloodFXHeadBodyScan.NameAt(slots[i], names, NameOf));
                Assert(header == "Head", $"Slot {slots[i]} (out of range or empty) gave the header '{header}', not 'Head'.");
            }

            Assert(BloodFXHeadBodyScan.Header(BloodFXHeadBodyScan.NameAt<string>(0, null, NameOf)) == "Head",
                "No player list (no StartOfRound yet) named the head.");
        }

        private static void ScanHeaderRefreshesOnNameChange()
        {
            // What the glue sees each frame: the name is unknown until the late joiner syncs it, then
            // the same name again (a fresh string with equal text, then the same instance), then another.
            string alice = "Alice";
            string[] frames = { null, null, alice, new string(alice.ToCharArray()), alice, "Alicia" };
            bool[] expectRefresh = { false, false, true, false, false, true };

            string applied = null;
            string header = BloodFXHeadBodyScan.UnnamedHeader;
            for (int i = 0; i < frames.Length; i++)
            {
                bool refresh = BloodFXHeadBodyScan.NeedsRefresh(applied, frames[i]);
                Assert(refresh == expectRefresh[i], $"Frame {i} ('{frames[i] ?? "<unknown>"}'): refresh={refresh}, expected {expectRefresh[i]}.");
                if (refresh)
                {
                    applied = frames[i];
                    header = BloodFXHeadBodyScan.Header(applied);
                }

                if (i == 2)
                    Assert(header == "Head of Alice", $"After the name arrived the header read '{header}'.");
            }

            Assert(header == "Head of Alicia", $"After the rename the header read '{header}'.");
        }

        private static void ScanChildHiddenWhileHeld()
        {
            Assert(BloodFXHeadBodyScan.EnablePhysicsToggles(BloodFXHeadBodyScan.ChildTag),
                $"The scan child is tagged '{BloodFXHeadBodyScan.ChildTag}', which EnablePhysics skips: a carried head stays scannable.");

            string[] skipped = { "InteractTrigger", "DoNotSet", "Enemy" };
            for (int i = 0; i < skipped.Length; i++)
            {
                Assert(!BloodFXHeadBodyScan.EnablePhysicsToggles(skipped[i]),
                    $"'{skipped[i]}' counted as toggled, but vanilla EnablePhysics skips it (GrabbableObject.cs:220-229).");
            }
        }

        private static void ScanFallbackLayerIsScanned()
        {
            int fallback = BloodFXHeadBodyScan.ResolveLayer(-1);
            Assert(1 << fallback == BloodFXHeadBodyScan.HudScanMask,
                $"Without a named ScanNode layer the child goes on layer {fallback}, which HUDManager's mask 4194304 misses.");
            Assert(BloodFXHeadBodyScan.HudScanHits(fallback), "HudScanHits disagrees with the mask on the fallback layer.");
            Assert(BloodFXHeadBodyScan.ResolveLayer(5) == 5, "A ScanNode layer the game names was overridden by the fallback.");
            Assert(!BloodFXHeadBodyScan.HudScanHits(6), "The props layer (the pickup box) counted as scanned.");
        }

        private static void PropCollidersExcludeVisual()
        {
            // The head as BuildVisual leaves it: the pickup box on the root, the template's ScanNode
            // child, and the HeadVisual child whose kit collider StripPhysics disabled and handed to a
            // deferred Destroy.
            var root = new FakeNode("Head", null);
            var scan = new FakeNode("ScanNode", root);
            var visual = new FakeNode("HeadVisual", root);
            var pickup = new FakeCollider("pickup", root);
            var scanBox = new FakeCollider("scan", scan);
            var kit = new FakeCollider("visual", visual) { Enabled = false, PendingDestroy = true };
            FakeCollider[] own = { pickup, scanBox };

            // Unity's gather returns the disabled, Destroy-pending collider too.
            FakeCollider[] gathered = Gather(root);
            Assert(Array.IndexOf(gathered, kit) >= 0, "Test setup: the gather model left out the pending visual collider.");
            AssertSequence(KeepOwn(gathered, visual), own, "With the visual collider pending Destroy, Start kept the wrong colliders.");

            // Unity ran the Destroy between the gather and the filter: the entry is Unity-null.
            kit.Destroyed = true;
            AssertSequence(KeepOwn(gathered, visual), own, "With the visual collider already destroyed, Start kept the wrong colliders.");
            AssertSequence(KeepOwn(new[] { pickup, null, scanBox }, visual), own, "A null entry was kept as a prop collider.");

            // No kit head: the template alone, and nothing to drop.
            var bare = new FakeNode("Head", null);
            var bareScan = new FakeCollider("scan", new FakeNode("ScanNode", bare));
            var barePickup = new FakeCollider("pickup", bare);
            AssertSequence(KeepOwn(Gather(bare), null), new[] { barePickup, bareScan }, "Without a visual, Start dropped a template collider.");
        }

        private static FakeCollider[] KeepOwn(FakeCollider[] colliders, FakeNode visual)
        {
            return BloodFXHeadBodyColliders.KeepOwn(colliders, visual, collider => !collider.Destroyed, (collider, node) => collider.Transform.IsUnder(node));
        }

        /// <summary>
        /// GetComponentsInChildren&lt;Collider&gt;() on an active hierarchy, depth first: disabled and
        /// Destroy-pending colliders are returned, destroyed ones are not.
        /// </summary>
        private static FakeCollider[] Gather(FakeNode root)
        {
            var found = new List<FakeCollider>();
            Gather(root, found);
            return found.ToArray();
        }

        private static void Gather(FakeNode node, List<FakeCollider> found)
        {
            foreach (FakeCollider collider in node.Colliders)
            {
                if (!collider.Destroyed)
                    found.Add(collider);
            }

            foreach (FakeNode child in node.Children)
                Gather(child, found);
        }

        // ------------------------------------------------------------------ helpers

        private static void AdmitAndAdd(BloodFXHeadBodyLedger<Head> ledger, int slot, uint deathId, Head head)
        {
            BloodFXHeadBodyAdmission admission = ledger.Admit(slot, deathId, out _);
            Assert(admission == BloodFXHeadBodyAdmission.Spawn, $"Setup: slot {slot} death {deathId} was {admission}, not Spawn.");
            ledger.Add(slot, deathId, head);
        }

        private static uint DeathIdOf(BloodFXHeadBodyLedger<Head> ledger, Head head)
        {
            for (int i = 0; i < ledger.Count; i++)
            {
                if (ledger.HeadAt(i) == head)
                    return ledger.DeathIdAt(i);
            }

            return 0u;
        }

        private static void AssertHeads(BloodFXHeadBodyLedger<Head> ledger, Head[] expected, string message)
        {
            var live = new List<Head>();
            for (int i = 0; i < ledger.Count; i++)
                live.Add(ledger.HeadAt(i));

            live.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            var sorted = new List<Head>(expected);
            sorted.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            AssertSequence(live, sorted, message);
        }

        private static BloodFXHeadBodyState State(
            int slot,
            bool parented = false,
            bool inElevator = false,
            bool insideBounds = false,
            bool held = false,
            bool holderInElevator = false,
            bool heldByEnemy = false,
            bool movedByEnemy = false,
            bool noPickup = false)
        {
            return new BloodFXHeadBodyState(slot, parented, inElevator, insideBounds, held, holderInElevator, heldByEnemy, movedByEnemy, noPickup);
        }

        private static int Tally(BloodFXHeadBodyState[] heads, int[] dead, int[] vanillaInsured = null)
        {
            var deadSlots = new HashSet<int>(dead);
            var insuredSlots = new HashSet<int>(vanillaInsured ?? Array.Empty<int>());
            return BloodFXHeadBodyTally.CountAdded(heads, deadSlots.Contains, insuredSlots.Contains);
        }

        private static byte[] Encode(in BloodFXHeadBodyTag tag)
        {
            var writer = new BloodFXWireWriter(BloodFXHeadBodyTag.PayloadBytes);
            Assert(tag.Write(writer), "Test setup: a valid tag was not written.");
            var bytes = new byte[writer.Length];
            Array.Copy(writer.Buffer, bytes, writer.Length);
            return bytes;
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

        /// <summary>NGO's <c>ConnectedClientsIds</c> on the host: the host itself, then the given clients.</summary>
        private static List<ulong> Ngo(params ulong[] clients)
        {
            var ids = new List<ulong> { Host };
            ids.AddRange(clients);
            return ids;
        }

        private static void AssertGap(
            BloodFXCapabilityRegistry peers, List<ulong> ngoConnected, BloodFXPeerGap expected, ulong expectedClient, string who)
        {
            BloodFXPeerGap gap = BloodFXHeadBodyRules.SpawnGap(peers, ngoConnected, Host, out ulong clientId);
            Assert(gap == expected && clientId == expectedClient,
                $"With {who}, the spawn gate reported {gap} for client {clientId}, expected {expected} for client {expectedClient}.");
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

        /// <summary>A head object; reference identity is what the ledger keys on.</summary>
        private sealed class Head
        {
            internal Head(string name)
            {
                Name = name;
            }

            internal string Name { get; }

            /// <summary>OnNetworkDespawn ran on this peer; the object lives until the end of the frame.</summary>
            internal bool Despawned { get; set; }

            /// <summary>Destroyed: Unity calls it null, and reading its transform throws.</summary>
            internal bool Destroyed { get; set; }

            public override string ToString() => Name;
        }

        /// <summary>A transform: the head's root or a child of it.</summary>
        private sealed class FakeNode
        {
            internal FakeNode(string name, FakeNode parent)
            {
                Name = name;
                Parent = parent;
                parent?.Children.Add(this);
            }

            internal string Name { get; }

            internal FakeNode Parent { get; }

            internal List<FakeNode> Children { get; } = new List<FakeNode>();

            internal List<FakeCollider> Colliders { get; } = new List<FakeCollider>();

            /// <summary>Transform.IsChildOf: true for the node itself and anything below it.</summary>
            internal bool IsUnder(FakeNode ancestor)
            {
                for (FakeNode node = this; node != null; node = node.Parent)
                {
                    if (node == ancestor)
                        return true;
                }

                return false;
            }

            public override string ToString() => Name;
        }

        /// <summary>A collider on a node. Disabled and Destroy-pending colliders are still gathered.</summary>
        private sealed class FakeCollider
        {
            internal FakeCollider(string name, FakeNode node)
            {
                Name = name;
                Node = node;
                node.Colliders.Add(this);
            }

            internal string Name { get; }

            internal FakeNode Node { get; }

            /// <summary>Collider.transform: reading it on a destroyed collider throws, as in Unity.</summary>
            internal FakeNode Transform => Destroyed
                ? throw new InvalidOperationException($"MissingReferenceException: the {Name} collider was destroyed but its transform was read.")
                : Node;

            internal bool Enabled { get; set; } = true;

            internal bool PendingDestroy { get; set; }

            /// <summary>Destroy has run: Unity calls it null.</summary>
            internal bool Destroyed { get; set; }

            public override string ToString() => Name;
        }

        /// <summary>Stands in for a NetworkManager whose Equals claims every instance is the same.</summary>
        private sealed class AlwaysEqual
        {
            public override bool Equals(object obj) => obj is AlwaysEqual;

            public override int GetHashCode() => 1;
        }

        /// <summary>A <c>HoarderBugAI</c>: the <c>heldItem</c> and <c>targetItem</c> it keeps.</summary>
        private sealed class Bug
        {
            internal Bug(string name)
            {
                Name = name;
            }

            internal string Name { get; }

            internal NestEntry Held { get; set; }

            internal Head Target { get; set; }

            public override string ToString() => Name;
        }

        /// <summary>A <c>HoarderBugItem</c>: the shared nest list's record of an item a bug took.</summary>
        private sealed class NestEntry
        {
            internal NestEntry(Head item)
            {
                Item = item;
            }

            internal Head Item { get; }
        }

        /// <summary>
        /// One peer's hoarder bugs and the two static lists they share: <c>HoarderBugItems</c> (the
        /// nest) and <c>grabbableObjectsInMap</c> (the candidates, where a head stands for its
        /// GameObject). Grab, drop and tick follow HoarderBugAI.
        /// </summary>
        private sealed class BugWorld
        {
            private static readonly BloodFXHeadBodyBugAccess<Head, Bug, NestEntry> Access =
                new BloodFXHeadBodyBugAccess<Head, Bug, NestEntry>(
                    bug => bug.Held,
                    bug => bug.Held = null,
                    bug => bug.Target,
                    bug => bug.Target = null,
                    entry => entry.Item);

            internal readonly List<Bug> Bugs = new List<Bug>();
            internal readonly List<NestEntry> Nest = new List<NestEntry>();
            internal readonly List<Head> Candidates = new List<Head>();

            internal Bug AddBug(string name)
            {
                var bug = new Bug(name);
                Bugs.Add(bug);
                return bug;
            }

            /// <summary>GrabbableObject.Start lists every non-scrap item (GrabbableObject.cs:161-163).</summary>
            internal Head AddCandidate(Head item)
            {
                Candidates.Add(item);
                return item;
            }

            /// <summary>HoarderBugAI.GrabItem (HoarderBugAI.cs:936-944).</summary>
            internal void Grab(Bug bug, Head item)
            {
                bug.Target = null;
                var entry = new NestEntry(item);
                Nest.Add(entry);
                bug.Held = entry;
                Candidates.Remove(item);
            }

            /// <summary>HoarderBugAI.DropItem at the nest (HoarderBugAI.cs:908-921): the entry stays, no candidate again.</summary>
            internal void DropInNest(Bug bug)
            {
                bug.Held = null;
            }

            /// <summary>The production rule, as BloodFXHeadBody runs it on this peer.</summary>
            internal void Detach(Head head)
            {
                BloodFXHeadBodyEnemies.Detach(head, head, Bugs, Access, Nest, Candidates);
            }

            internal List<Head> ItemsInNest()
            {
                var items = new List<Head>(Nest.Count);
                foreach (NestEntry entry in Nest)
                    items.Add(entry.Item);
                return items;
            }

            /// <summary>
            /// One AI interval of every bug, reading items as HoarderBugAI does but deliberately
            /// stricter than vanilla: any read of a destroyed item throws (MissingReferenceException),
            /// where vanilla throws only on its Unity calls and not on field reads such as
            /// <c>isHeld</c> (HoarderBugAI.cs:237, 1043). A destroyed target reads as null, as any
            /// Unity object does. Destroyed candidates are skipped (EnemyAI.CheckLineOfSight, EnemyAI.cs:909-912).
            /// </summary>
            internal void Tick()
            {
                foreach (Bug bug in Bugs)
                {
                    // The heldItem.itemGrabbableObject dereferences: DoAIInterval :295 and :327,
                    // DropItemAndCallDropRPC :767, GrabItem :933-934, KillEnemy :1035.
                    if (bug.Held != null)
                        Read(bug.Held.Item, $"{bug}'s held item");

                    // GrabTargetItemIfClose :136-147 takes a live target and sends it as a
                    // NetworkObjectReference, which NGO refuses for a despawned object.
                    if (bug.Target != null && !bug.Target.Destroyed && bug.Target.Despawned)
                        throw new InvalidOperationException($"{bug} took the despawned {bug.Target}: NetworkObjectReference can only be created from spawned NetworkObjects.");

                    // Stricter than vanilla: every nest entry is read. Vanilla throws for a nest entry
                    // only at DetectAndLookAtPlayers :523 (exactly one entry, not Stolen) and at
                    // CheckLineOfSightForItem :1047 (grabbableToEnemies and not isHeld).
                    foreach (NestEntry entry in Nest)
                        Read(entry.Item, $"a nest entry {bug} looked at");
                }
            }

            private static void Read(Head item, string what)
            {
                if (item.Destroyed)
                    throw new InvalidOperationException($"MissingReferenceException: {what} ({item}) was destroyed.");
            }
        }
    }
}
