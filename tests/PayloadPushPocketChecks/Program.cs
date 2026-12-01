using System;
using Y4NGZCompany.Contracts.Payload;
using static Checks;
using Outcome = Y4NGZCompany.Contracts.Payload.PayloadPushPocketRule.Outcome;

namespace PayloadPushPocketChecks
{
    /// <summary>
    /// Headless checks for when a cart grab pockets the pusher's held item and what the release does
    /// with it. The cart feeds the rule vanilla's inventory; here the inputs are plain slot numbers
    /// and flags.
    /// </summary>
    internal static class Program
    {
        private const int HeldSlot = 0;
        private const int PocketSlot = 2;
        private const int NoSlot = PayloadPushPocketRule.NoSlot;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("the grab pockets into the first empty slot", GrabPocketsIntoFirstEmptySlot);
            Run("a full inventory keeps the item in hand", FullInventoryKeepsItemInHand);
            Run("busy hands at the grab keep the item in hand", BusyHandsKeepItemInHand);
            Run("the held slot is never the pocket", HeldSlotIsNeverThePocket);
            Run("the release restores when nothing changed", ReleaseRestoresWhenNothingChanged);
            Run("busy hands at the release wait, then restore once free", BusyHandsWaitThenRestore);
            Run("no restore after death, busy hands or not", NoRestoreAfterDeath);
            Run("no restore after a manual slot change", NoRestoreAfterManualSlotChange);
            Run("no restore after the item left its slot", NoRestoreAfterItemLeftSlot);
            Run("no restore when the pocket slot was filled", NoRestoreWhenPocketSlotFilled);
            Run("a two-handed item comes back after a slot change", TwoHandedRestoresAfterSlotChange);
            Run("a two-handed item stays pocketed while another two-handed item is held", TwoHandedStaysBesideHeldTwoHanded);
            Run("no restore without a pocket", NoRestoreWithoutPocket);
            Run("pickup is refused while pushing and while a two-handed item is pocketed", PickupBlockedWhilePushingOrTwoHandedPocketed);
            Run("a grab while a two-handed pocket waits keeps it, pockets nothing new and keeps pickup blocked", GrabWhilePocketWaitsKeepsIt);
            Run("a two-handed pocket refuses triggers vanilla refuses with two hands full, and the press releases", TwoHandedPocketRefusesHandsFullTriggers);
            Run("a plain trigger still reaches vanilla with a two-handed pocket", PlainTriggerReachesVanilla);
            Run("a one-handed pocket refuses no trigger", OneHandedPocketRefusesNoTrigger);
            Run("getting off a ladder in use is never refused", LadderDismountIsNeverRefused);
            Run("the press releases when no trigger is hovered", PressReleasesWithoutTrigger);

            if (_failed == 0)
            {
                Console.WriteLine($"Payload push pocket checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Payload push pocket checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void GrabPocketsIntoFirstEmptySlot()
        {
            Check(PayloadPushPocketRule.PocketSlot(pocketOpen: false, handsBusy: false, HeldSlot, PocketSlot) == PocketSlot,
                "An idle grab with an empty slot must switch to vanilla's first empty slot.");
        }

        private static void FullInventoryKeepsItemInHand()
        {
            Check(PayloadPushPocketRule.PocketSlot(pocketOpen: false, handsBusy: false, HeldSlot, firstEmptySlot: -1) == NoSlot,
                "FirstEmptyItemSlot -1 (full inventory) must leave the item in hand.");
        }

        private static void BusyHandsKeepItemInHand()
        {
            Check(PayloadPushPocketRule.PocketSlot(pocketOpen: false, handsBusy: true, HeldSlot, PocketSlot) == NoSlot,
                "A grab, throw, item use or special animation must leave the item in hand.");
        }

        private static void HeldSlotIsNeverThePocket()
        {
            Check(PayloadPushPocketRule.PocketSlot(pocketOpen: false, handsBusy: false, PocketSlot, PocketSlot) == NoSlot,
                "Switching to the slot already held is no pocket.");
        }

        private static void ReleaseRestoresWhenNothingChanged()
        {
            Check(Resolve() == Outcome.Restore,
                "Alive, on the pocket slot, pocket still empty and the item still in its slot must switch back.");
        }

        private static void BusyHandsWaitThenRestore()
        {
            Check(Resolve(handsBusy: true) == Outcome.Wait, "A release on a ladder or in an interaction must wait, not switch.");
            Check(Resolve(twoHanded: true, handsBusy: true) == Outcome.Wait, "A two-handed item must wait for free hands too.");
            Check(Resolve(handsBusy: false) == Outcome.Restore, "The wait must end in a restore once the hands are free.");
        }

        private static void NoRestoreAfterDeath()
        {
            Check(Resolve(aliveAndControlled: false) == Outcome.Drop, "A dead or uncontrolled pusher must not switch slots.");
            Check(Resolve(aliveAndControlled: false, handsBusy: true) == Outcome.Drop, "Death must drop a waiting pocket, not keep it waiting.");
            Check(Resolve(twoHanded: true, aliveAndControlled: false) == Outcome.Drop, "Death must drop a two-handed pocket.");
        }

        private static void NoRestoreAfterManualSlotChange()
        {
            Check(Resolve(currentSlot: 1) == Outcome.Drop, "A pusher no longer on the pocket slot chose another slot; a one-handed item must stay.");
        }

        private static void NoRestoreAfterItemLeftSlot()
        {
            Check(Resolve(originalSlotHoldsItem: false) == Outcome.Drop, "A dropped or moved item must not be switched to.");
            Check(Resolve(twoHanded: true, originalSlotHoldsItem: false) == Outcome.Drop, "A dropped or moved two-handed item must not be switched to.");
            Check(Resolve(originalSlotHoldsItem: false, handsBusy: true) == Outcome.Drop, "A waiting pocket whose item left must be dropped.");
        }

        private static void NoRestoreWhenPocketSlotFilled()
        {
            Check(Resolve(pocketSlotEmpty: false) == Outcome.Drop, "An item picked up into the pocket slot must stay in hand.");
        }

        private static void TwoHandedRestoresAfterSlotChange()
        {
            Check(Resolve(twoHanded: true, currentSlot: 1, pocketSlotEmpty: false) == Outcome.Restore,
                "A two-handed item still in its slot must come back after another slot was selected.");
        }

        private static void TwoHandedStaysBesideHeldTwoHanded()
        {
            Check(Resolve(twoHanded: true, currentSlot: 1, holdingTwoHanded: true) == Outcome.Drop,
                "A two-handed item must not be switched to while another two-handed item is in hand.");
        }

        private static void NoRestoreWithoutPocket()
        {
            Check(Resolve(pocketSlot: NoSlot, currentSlot: NoSlot) == Outcome.Drop, "A push that pocketed nothing must never switch slots.");
        }

        private static void PickupBlockedWhilePushingOrTwoHandedPocketed()
        {
            Check(PayloadPushPocketRule.BlocksItemGrab(pushing: true, pocketHoldsTwoHanded: false), "Pushing must refuse pickup.");
            Check(PayloadPushPocketRule.BlocksItemGrab(pushing: false, pocketHoldsTwoHanded: true), "A waiting two-handed pocket must refuse pickup.");
            Check(!PayloadPushPocketRule.BlocksItemGrab(pushing: false, pocketHoldsTwoHanded: false), "Without a push or a two-handed pocket pickup is vanilla.");
        }

        private static void GrabWhilePocketWaitsKeepsIt()
        {
            Check(PayloadPushPocketRule.PocketSlot(pocketOpen: true, handsBusy: false, HeldSlot, PocketSlot) == NoSlot,
                "A push begun while a pocket waits must take it over and pocket nothing new, even with an item in hand and a free slot.");
            Check(PayloadPushPocketRule.BlocksItemGrab(pushing: true, pocketHoldsTwoHanded: true)
                && PayloadPushPocketRule.BlocksItemGrab(pushing: false, pocketHoldsTwoHanded: true),
                "Pickup must stay refused through the new push and after its release while the two-handed pocket waits.");
            Check(Resolve(twoHanded: true, handsBusy: true) == Outcome.Wait,
                "The new push's release while still climbing must keep the taken-over pocket waiting.");
            Check(Resolve(twoHanded: true) == Outcome.Restore, "Free hands must then bring the two-handed item back.");
        }

        private static void TwoHandedPocketRefusesHandsFullTriggers()
        {
            Check(RefusesTrigger(twoHandedItemAllowed: false), "A trigger that disallows two-handed items must be refused.");
            Check(RefusesTrigger(specialCharacterAnimation: true), "A seat or other special-animation trigger must be refused.");
            Check(RefusesTrigger(isLadder: true), "Getting on a ladder must be refused.");
            Check(PayloadPushPocketRule.ReleasesOnInteract(hoveringInteractable: true, triggerRefused: true),
                "A refused hovered trigger must leave the press to the cart's release.");
        }

        private static void PlainTriggerReachesVanilla()
        {
            Check(!RefusesTrigger(), "A trigger that allows two-handed items without a special animation must not be refused.");
            Check(!PayloadPushPocketRule.ReleasesOnInteract(hoveringInteractable: true, triggerRefused: false),
                "A hovered trigger vanilla accepts must take the press instead of the release.");
        }

        private static void OneHandedPocketRefusesNoTrigger()
        {
            Check(!RefusesTrigger(pocketHoldsTwoHanded: false, twoHandedItemAllowed: false, specialCharacterAnimation: true, isLadder: true),
                "A one-handed pocket must leave every trigger to vanilla's own rules.");
        }

        private static void LadderDismountIsNeverRefused()
        {
            Check(!RefusesTrigger(isLadder: true, usingLadder: true), "Interact on the ladder in use gets the player off it and must pass.");
        }

        private static void PressReleasesWithoutTrigger()
        {
            Check(PayloadPushPocketRule.ReleasesOnInteract(hoveringInteractable: false, triggerRefused: false),
                "With no usable hovered trigger the press must release the cart.");
        }

        private static bool RefusesTrigger(
            bool pocketHoldsTwoHanded = true,
            bool twoHandedItemAllowed = true,
            bool specialCharacterAnimation = false,
            bool isLadder = false,
            bool usingLadder = false)
        {
            return PayloadPushPocketRule.RefusesTrigger(pocketHoldsTwoHanded, twoHandedItemAllowed, specialCharacterAnimation, isLadder, usingLadder);
        }

        private static Outcome Resolve(
            bool twoHanded = false,
            bool aliveAndControlled = true,
            bool handsBusy = false,
            int currentSlot = PocketSlot,
            bool pocketSlotEmpty = true,
            bool originalSlotHoldsItem = true,
            bool holdingTwoHanded = false,
            int pocketSlot = PocketSlot)
        {
            return PayloadPushPocketRule.Resolve(
                pocketSlot, twoHanded, aliveAndControlled, handsBusy, currentSlot, pocketSlotEmpty, originalSlotHoldsItem, holdingTwoHanded);
        }

        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception error)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {error.Message}");
            }
        }
    }
}
