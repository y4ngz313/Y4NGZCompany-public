using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// The ammo provider's readout ownership (HotbarAmmoProvider.OwnsAmmoReadout: HotbarReadout.Owns over the provider's
// BindsReadout and whether the local player holds a utility-slot item the provider answers for) over the real packages
// and owners of the frame fixture: true only while the provider binds the readout, the local player is not holding a fed
// utility item, the frame's hotbar view claimed it and still draws it, the claim's renderer is the Hotbar's current
// renderer and Y4NGZUI owns the Hotbar; never about alpha. The frame's hotbar draws the spare, pull and throwable only
// while it owns the readout (HotbarFeedCache's gate), so the frame and the provider's own counter never both or neither
// draw. Runs after HudIdleFadeRows, so the Idle Fade config VF-OWN2 binds is already bound for every row before it.
// Every message starts with its row id (VF-OWNn:).
internal static partial class ImmersiveFrameSwitchRows
{
    internal static void RunReadout(Action<bool, string> check)
    {
        try
        {
            ReadoutNeedsEveryCondition(check);
            ReadoutIgnoresAlpha(check);
            ReadoutEndsAtRelease(check);
            ReadoutEndsAtAThemeSwitch(check);
            ReadoutYieldsToHotbarMods(check);
            ReadoutNeedsTheProvidersMembers(check);
            ReadoutEndsAtShutdown(check);
            ReadoutKeepsAFlashlightInTheUtilitySlot(check);
            ReadoutYieldsAFedUtilityItem(check);
            ReadoutGateClosesWithoutTheViewsParts(check);
            ReadoutAndGateFlipTogetherWithinAFrame(check);
            ReadoutYieldsAnIdleSawInTheUtilitySlot(check);
            ReadoutStaysInItsCallBudget(check);
        }
        finally
        {
            HotbarReadout.Reset();
            HudThemeContractRows.Reset();
            HUDManager.Instance = null;
        }
    }

    // Owned with the provider bound and the local player on a row slot.
    private static bool Owned() => HotbarReadout.Owns(true, false);

    private static void ReadoutNeedsEveryCondition(Action<bool, string> check)
    {
        HotbarReadout.Reset();
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        var view = new ReadoutView();
        bool unclaimed = !Owned();
        HotbarReadout.Claim(view, fixture.Clock);
        bool otherRenderer = !Owned();
        HotbarReadout.Claim(view, fixture.Hotbar);
        bool all = Owned() && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Hotbar);
        bool unbound = !HotbarReadout.Owns(false, false);
        view.Draws = false;
        bool notDrawing = !Owned();
        view.Draws = true;
        fixture.Draw(false);
        bool frameOff = !Owned();
        check(unclaimed && otherRenderer && all && unbound && notDrawing && frameOff,
            $"VF-OWN1: the readout is owned only while the provider binds it, a view drawing it claimed it with the Hotbar's current renderer and Y4NGZUI owns the Hotbar; nothing claimed, a claim with another renderer, an unbound provider, a view missing its parts and the frame standing down each read false (got unclaimed {unclaimed}, other renderer {otherRenderer}, all {all}, unbound {unbound}, not drawing {notDrawing}, frame off {frameOff}).");
        fixture.Dispose();
    }

    private static void ReadoutIgnoresAlpha(Action<bool, string> check)
    {
        HotbarReadout.Reset();
        var fixture = new FrameFixture(HudTheme.Immersive);
        HUDElement inventory = fixture.Hud.Inventory = Stock("Inventory", 1f);
        fixture.Draw(true);
        var view = new ReadoutView();
        HotbarReadout.Claim(view, fixture.Hotbar);

        HudIdleFadeRows.BindSettings();
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Hide;
        HudIdleFade.Initialize();
        HudIdleFade.Reset();
        HudIdleFade.Tick(HudIdleFadeSettings.DelaySeconds.Value);
        HudIdleFade.Tick(HudIdleFadeSettings.FadeSeconds.Value);
        bool idleHidden = HudIdleFade.Effective(inventory, 1f) == 0f && Owned();
        HudIdleFadeRows.RestoreDefaults();
        HudIdleFade.Shutdown();

        HudSuppressionRegistry.Suppress(inventory.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        bool held = inventory.canvasGroup.alpha == 0f && Owned();
        HudSuppressionRegistry.Release(inventory.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        check(idleHidden && held,
            $"VF-OWN2: the readout stays owned while the idle fade rests the hotbar at Hide and while a hiding holder holds the Inventory group at 0 (got idle hidden {idleHidden}, held {held}).");
        fixture.Dispose();
    }

    private static void ReadoutEndsAtRelease(Action<bool, string> check)
    {
        HotbarReadout.Reset();
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        var view = new ReadoutView();
        HotbarReadout.Claim(view, fixture.Hotbar);
        HotbarReadout.Release(new ReadoutView());
        bool otherKept = Owned();
        HotbarReadout.Release(view);
        bool released = !Owned();
        HotbarReadout.Release(view);
        bool stillReleased = !Owned();
        check(otherKept && released && stillReleased,
            $"VF-OWN3: another view's release keeps the readout owned, and the claimed view's release ends it at once, the frame still drawing (got other kept {otherKept}, released {released}, again {stillReleased}).");
        fixture.Dispose();
    }

    // The surface's re-sync disposes the frame's hotbar view after the switch; until then the renderer compare reads false.
    private static void ReadoutEndsAtAThemeSwitch(Action<bool, string> check)
    {
        HotbarReadout.Reset();
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        var view = new ReadoutView();
        HotbarReadout.Claim(view, fixture.Hotbar);
        bool owned = Owned();

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudSurfaceRenderer hairline = HudThemePackages.RendererFor(HudSurface.Hotbar);
        bool hairlineOff = hairline != null && !ReferenceEquals(hairline, fixture.Hotbar) && !Owned();
        HotbarReadout.Release(view);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        bool backUnclaimed = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), fixture.Hotbar) && !Owned();
        var rebuilt = new ReadoutView();
        HotbarReadout.Claim(rebuilt, fixture.Hotbar);
        bool reclaimed = Owned();

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        bool vanillaOff = HudThemePackages.RendererFor(HudSurface.Hotbar) == null && !Owned();
        HotbarReadout.Release(rebuilt);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        bool vanillaBackUnclaimed = !Owned();
        HotbarReadout.Claim(new ReadoutView(), fixture.Hotbar);
        bool vanillaReclaimed = Owned();
        check(owned && hairlineOff && backUnclaimed && reclaimed && vanillaOff && vanillaBackUnclaimed && vanillaReclaimed,
            $"VF-OWN4: switching to Hairline (its own hotbar renderer) or to Vanilla ends the readout at once, before the frame's view is torn down; back under Immersive it is owned again only once a view claims it (got owned {owned}, Hairline {hairlineOff}, back {backUnclaimed}/{reclaimed}, Vanilla {vanillaOff}, back {vanillaBackUnclaimed}/{vanillaReclaimed}).");
        fixture.Dispose();
    }

    private static void ReadoutYieldsToHotbarMods(Action<bool, string> check)
    {
        foreach (string mod in new[] { "FlipMods.HotbarPlus", "FlipMods.ReservedItemSlotCore" })
        {
            HotbarReadout.Reset();
            var fixture = new FrameFixture(HudTheme.Immersive);
            var loaded = new HashSet<string>();
            BeginOwners(loaded);
            fixture.Draw(true);
            HudSurfaceOwnership.Resolve();
            var view = new ReadoutView();
            HotbarReadout.Claim(view, fixture.Hotbar);
            bool owned = Owned();
            loaded.Add(mod);
            HudSurfaceOwnership.Resolve();
            bool yields = !Owned() && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), fixture.Hotbar);
            loaded.Clear();
            HudSurfaceOwnership.Resolve();
            bool back = Owned();
            check(owned && yields && back,
                $"VF-OWN5: with {mod} loaded the Hotbar is the mod's and the readout is not Y4NGZUI's, though the package still hands out the frame's hotbar renderer; unloaded, it is owned again (got owned {owned}, yields {yields}, back {back}).");
            fixture.Dispose();
        }
    }

    private static void ReadoutNeedsTheProvidersMembers(Action<bool, string> check)
    {
        HotbarReadout.Reset();
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        HotbarReadout.Claim(new ReadoutView(), fixture.Hotbar);
        var source = new HotbarAmmoSource<FeedItem, FeedIcon>();
        bool none = !HotbarReadout.Owns(source.BindsReadout, false);
        bool old = source.Register(new OldFeed()) && !HotbarReadout.Owns(source.BindsReadout, false);
        var full = new FullFeed();
        bool bound = source.Register(full) && HotbarReadout.Owns(source.BindsReadout, false);
        source.Unregister(full);
        bool unregistered = !HotbarReadout.Owns(source.BindsReadout, false);
        check(none && old && bound && unregistered,
            $"VF-OWN6: the readout needs a provider binding the spare, pull, throwable and keys members: none, an older provider with only TryGetHotbarAmmo and an unregistered one read false (got none {none}, old {old}, bound {bound}, unregistered {unregistered}).");
        fixture.Dispose();
    }

    private static void ReadoutEndsAtShutdown(Action<bool, string> check)
    {
        HotbarReadout.Reset();
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        var view = new ReadoutView();
        HotbarReadout.Claim(view, fixture.Hotbar);
        bool owned = Owned();
        HotbarReadout.Reset();
        bool reset = !Owned();
        HotbarReadout.Release(view);
        bool stays = !Owned();
        check(owned && reset && stays,
            $"VF-OWN7: a shutdown reset ends the readout with the frame still drawing, and nothing reads it as owned until a view claims it again (got owned {owned}, reset {reset}, stays {stays}).");
        fixture.Dispose();
    }

    // A flashlight in the utility slot: the provider answers neither ammo nor pull for it, so the readout stays the frame's
    // while it is held, and the frame draws the spare, pull and throwable.
    private static void ReadoutKeepsAFlashlightInTheUtilitySlot(Action<bool, string> check)
    {
        var rig = new ReadoutRig();
        HotbarSlotFeed vitals = rig.ReadUtility(1, rig.Flashlight);
        bool owned = rig.Owns(1, true, rig.Flashlight);
        bool draws = rig.Paint(1, owned, out HotbarSlotFeed gun, out HotbarSlotFeed saw, out bool thrown);
        rig.Paint(1, owned, out _, out _, out _);
        rig.Paint(1, owned, out _, out _, out _);
        bool flows = draws && gun.Fed && gun.Spared && gun.Spare == 16 && saw.Pulling && saw.Landed == 1 && saw.Needed == 3 && thrown;
        int throwableCalls = rig.Feed.ThrowableCalls;
        check(owned && !vitals.Fed && flows && throwableCalls == 1,
            $"VF-OWN8: with a flashlight (no ammo or pull answer) in the held utility slot the readout stays the frame's, its spare, pull prompt and throwable answers flow, and the throwable is asked once across three paints of the frame (got owned {owned}, flows {flows}, throwable calls {throwableCalls}).");
        rig.Dispose();
    }

    // A gun the feed answers for in the utility slot, the vitals' reader not running (Vitals another mod's): ownership reads
    // the utility slot itself, so the readout is the provider's on that frame and the frame's hotbar gets no spare, no pull
    // and no throwable; each slot keeps the ammo answer and the labels stay.
    private static void ReadoutYieldsAFedUtilityItem(Action<bool, string> check)
    {
        var rig = new ReadoutRig();
        bool rowSelected = rig.Owns(2, false, rig.UtilityGun) && rig.Feed.Calls == 0;
        bool owned = rig.Owns(2, true, rig.UtilityGun);
        int before = rig.Feed.Calls;
        bool draws = rig.Paint(2, owned, out HotbarSlotFeed gun, out HotbarSlotFeed saw, out bool thrown);
        int asked = rig.Feed.Calls - before;
        bool gated = !draws && gun.Fed && gun.Rounds == 5 && !gun.Spared && !saw.Pulling && !saw.Fed && !thrown;
        bool keys = rig.Keys(2);
        bool dropped = rig.Owns(2, true, null);
        check(rowSelected && !owned && before == 1 && gated && keys && asked == ReadoutRig.HotbarCalls && dropped,
            $"VF-OWN9: with a gun the feed answers for in the held utility slot and the vitals' reader not running, the readout is not the frame's on that frame (one ammo read of the utility item), and the frame's hotbar reads no spare, no pull (the saw falls back to the ammo answer) and no throwable while the key labels stay; the gate still asks every hotbar member once; a row slot selected keeps it the frame's without asking, and the gun dropped from the utility slot gives it back on the same frame (got row selected {rowSelected}, owned {owned}, utility calls {before}, gated {gated}, keys {keys}, hotbar calls {asked} of {ReadoutRig.HotbarCalls}, dropped {dropped}).");
        rig.Dispose();
    }

    // A partial bundle: the frame's hotbar view lacks its readout parts.
    private static void ReadoutGateClosesWithoutTheViewsParts(Action<bool, string> check)
    {
        var rig = new ReadoutRig();
        rig.View.Draws = false;
        bool owned = rig.Owns(3, true, rig.Flashlight);
        bool draws = rig.Paint(3, owned, out HotbarSlotFeed gun, out HotbarSlotFeed saw, out bool thrown);
        check(!owned && !draws && gun.Fed && !gun.Spared && !saw.Pulling && !thrown,
            $"VF-OWN10: with the frame's hotbar view missing its readout parts the readout is not the frame's and its hotbar reads no spare, pull or throwable (got owned {owned}, draws {draws}, spare {gun.Spared}, pull {saw.Pulling}, throwable {thrown}).");
        rig.Dispose();
    }

    // Within one frame, the vitals' reader running: a flashlight held in the utility slot, a fed gun swapped in (before
    // the vitals read it, then after), a row slot selected, the utility slot again, the gun dropped. At each step the frame
    // draws the readout exactly when it owns it, so the provider's counter (drawn while not owned) and the frame never both
    // or neither draw; the flips ask the feed only for the swapped-in gun's ammo.
    private static void ReadoutAndGateFlipTogetherWithinAFrame(Action<bool, string> check)
    {
        const int Frame = 4;
        var rig = new ReadoutRig();
        rig.ReadUtility(Frame, rig.Flashlight);
        bool flashlight = Exclusive(rig, Frame, true, rig.Flashlight, out bool flashlightOwned);
        int afterFirst = rig.Feed.Calls;
        bool swapped = Exclusive(rig, Frame, true, rig.UtilityGun, out bool swappedOwned);
        rig.ReadUtility(Frame, rig.UtilityGun);
        bool read = Exclusive(rig, Frame, true, rig.UtilityGun, out bool readOwned);
        bool row = Exclusive(rig, Frame, false, rig.UtilityGun, out bool rowOwned);
        bool back = Exclusive(rig, Frame, true, rig.UtilityGun, out bool backOwned);
        bool dropped = Exclusive(rig, Frame, true, null, out bool droppedOwned);
        int extra = rig.Feed.Calls - afterFirst;
        bool owners = flashlightOwned && !swappedOwned && !readOwned && rowOwned && !backOwned && droppedOwned;
        check(flashlight && swapped && read && row && back && dropped && owners && extra == 1,
            $"VF-OWN11: within one frame the readout's owner and the frame hotbar's gate must flip together (flashlight held: the frame's; a fed gun swapped in: the provider's at once, before and after the vitals read it; a row slot: the frame's; the utility slot: the provider's; the gun dropped: the frame's), never both or neither drawing, and the flips ask the feed only for the gun's ammo (got exclusive {flashlight}/{swapped}/{read}/{row}/{back}/{dropped}, owners {owners}, extra calls {extra}).");
        rig.Dispose();
    }

    // An idle chainsaw in the utility slot: the feed answers its pull, not its ammo, so it is the provider's to prompt; the
    // vitals' utility bar stays the ammo answer alone.
    private static void ReadoutYieldsAnIdleSawInTheUtilitySlot(Action<bool, string> check)
    {
        var rig = new ReadoutRig();
        bool owned = rig.Owns(5, true, rig.IdleSaw);
        int unread = rig.Feed.Calls;
        bool draws = rig.Paint(5, owned, out _, out HotbarSlotFeed saw, out _);
        HotbarSlotFeed vitals = rig.ReadUtility(5, rig.IdleSaw);

        HotbarSlotFeed vitalsFirst = rig.ReadUtility(6, rig.IdleSaw);
        bool ownedAfterVitals = rig.Owns(6, true, rig.IdleSaw);
        check(!owned && unread == 2 && !draws && !saw.Pulling && !vitals.Fed && !vitals.Pulling && !vitalsFirst.Pulling
                && !ownedAfterVitals,
            $"VF-OWN12: with an idle chainsaw (pull answered, ammo not) in the held utility slot the readout is not the frame's, read first by ownership (one ammo and one pull read) or after the vitals' read, the frame's hotbar draws no pull prompt and the vitals' utility bar reads no pull (got owned {owned}, utility calls {unread}, draws {draws}, vitals pull {vitals.Pulling}/{vitalsFirst.Pulling}, after vitals {ownedAfterVitals}).");
        rig.Dispose();
    }

    // The provider's calls per frame: every hotbar slot's ammo, spare and pull, the throwable and the labels once, the
    // utility item's ammo once (the vitals and ownership share it), and its pull once while the utility slot is selected,
    // however many paints and ownership reads the frame has.
    private static void ReadoutStaysInItsCallBudget(Action<bool, string> check)
    {
        var rig = new ReadoutRig();
        int flashlight = FrameCalls(rig, 7, true, rig.Flashlight, true);
        int rowSelected = FrameCalls(rig, 8, false, rig.Flashlight, true);
        int fedNoVitals = FrameCalls(rig, 9, true, rig.UtilityGun, false);
        int sawNoVitals = FrameCalls(rig, 10, true, rig.IdleSaw, false);
        const int Hotbar = ReadoutRig.HotbarCalls;
        check(flashlight == Hotbar + 2 && rowSelected == Hotbar + 1 && fedNoVitals == Hotbar + 1 && sawNoVitals == Hotbar + 2,
            $"VF-OWN13: a frame of three paints and two more ownership reads must ask the provider at most {Hotbar} + 1 (utility ammo) + 1 (utility pull, only while the utility slot is selected) times (got flashlight held {flashlight}, row slot {rowSelected}, fed gun without the vitals {fedNoVitals}, idle saw without the vitals {sawNoVitals}).");
        rig.Dispose();
    }

    // One frame: the vitals' read of the utility slot (when running), three paints each reading ownership, and two more
    // ownership reads (the provider's own HUD); the provider's calls it made.
    private static int FrameCalls(ReadoutRig rig, int frame, bool utilitySelected, FeedItem utilityItem, bool vitals)
    {
        int before = rig.Feed.Calls;
        if (vitals)
            rig.ReadUtility(frame, utilityItem);
        for (int paint = 0; paint < 3; paint++)
            rig.Paint(frame, rig.Owns(frame, utilitySelected, utilityItem), out _, out _, out _);
        rig.Owns(frame, utilitySelected, utilityItem);
        rig.Owns(frame, utilitySelected, utilityItem);
        return rig.Feed.Calls - before;
    }

    // One paint with the ownership read as the provider reads it: true when exactly one of the frame (its readout) and
    // the provider's own counter (drawn while the frame does not own it) draws.
    private static bool Exclusive(ReadoutRig rig, int frame, bool utilitySelected, FeedItem utilityItem, out bool owned)
    {
        owned = rig.Owns(frame, utilitySelected, utilityItem);
        bool visor = rig.Paint(frame, owned, out _, out _, out _);
        return visor == owned;
    }

    // A frame hotbar view whose readout parts are present while Draws is true.
    private sealed class ReadoutView : IHotbarReadoutView
    {
        internal bool Draws { get; set; } = true;

        public bool DrawsReadout => Draws;
    }

    // The frame's eight-slot hotbar (slot 0 a gun with spare rounds, slot 1 a chainsaw waiting to start, the rest guns) and
    // the utility slot's reads over a stand-in Better Armory feed, as HotbarRenderer, the frame's vitals and
    // HotbarAmmoProvider.OwnsAmmoReadout read them; the utility slot holds a flashlight, a gun or an idle saw.
    private sealed class ReadoutRig
    {
        // A paint's provider calls on the frame's first paint: each slot's ammo, spare and pull, the throwable and labels.
        internal const int HotbarCalls = Slots * 3 + 2;
        private const int Slots = 8;

        internal readonly FrameFixture Fixture = new FrameFixture(HudTheme.Immersive);
        internal readonly ReadoutView View = new ReadoutView();
        internal readonly ArmoryFeed Feed = new ArmoryFeed();
        internal readonly FeedItem Flashlight = new FeedItem();
        internal readonly FeedItem UtilityGun = new FeedItem { Weapon = true };
        internal readonly FeedItem IdleSaw = new FeedItem { Saw = true };
        private readonly FeedItem[] _row = new FeedItem[Slots];
        private readonly HotbarAmmoSource<FeedItem, FeedIcon> _source = new HotbarAmmoSource<FeedItem, FeedIcon>();
        private readonly HotbarFeedCache<FeedItem, FeedIcon> _utility;
        private readonly HotbarFeedCache<FeedItem, FeedIcon> _hotbar;

        internal ReadoutRig()
        {
            HotbarReadout.Reset();
            Fixture.Draw(true);
            HotbarReadout.Claim(View, Fixture.Hotbar);
            _source.Register(Feed);
            _utility = new HotbarFeedCache<FeedItem, FeedIcon>(_source, 1, false);
            _hotbar = new HotbarFeedCache<FeedItem, FeedIcon>(_source, Slots, true);
            _row[1] = new FeedItem { Saw = true };
            for (int i = 0; i < Slots; i++)
                _row[i] = _row[i] ?? new FeedItem { Weapon = true };
        }

        // The frame's vitals reading the utility slot (HotbarGaugeReader over HotbarAmmoProvider.UtilityFeed, no readout).
        internal HotbarSlotFeed ReadUtility(int frame, FeedItem item) => _utility.Drawn(frame, 0, item, false);

        // HotbarAmmoProvider.OwnsAmmoReadout, the local player's utility selection and item standing in.
        internal bool Owns(int frame, bool utilitySelected, FeedItem utilityItem) =>
            HotbarReadout.Owns(_source.BindsReadout, utilitySelected && _utility.Feeds(frame, 0, utilityItem));

        // One paint of the frame's hotbar (HotbarRenderer.ApplyPrefabRow): true when it draws any of the readout.
        internal bool Paint(int frame, bool readout, out HotbarSlotFeed gun, out HotbarSlotFeed saw, out bool thrown)
        {
            gun = _hotbar.Drawn(frame, 0, _row[0], readout);
            saw = _hotbar.Drawn(frame, 1, _row[1], readout);
            bool spares = gun.Spared;
            for (int i = 2; i < Slots; i++)
                spares |= _hotbar.Drawn(frame, i, _row[i], readout).Spared;
            thrown = _hotbar.Throwable(frame, readout, out _, out _, out _);
            _hotbar.Keys(frame, out _, out _);
            return spares || saw.Pulling || thrown;
        }

        internal bool Keys(int frame) => _hotbar.Keys(frame, out string reload, out string throwKey) && reload == "R" && throwKey == "G";

        internal void Dispose() => Fixture.Dispose();
    }

    private sealed class FeedItem
    {
        internal bool Weapon;
        internal bool Saw;
    }

    private sealed class FeedIcon
    {
    }

    // A stand-in Better Armory feed counting its calls: a weapon has 5 of 8 rounds and 16 spare, a saw waits on 1 of 3
    // pulls with no ammo answer, anything else has no answer; the throwable slot shows 2, the labels R and G.
    private sealed class ArmoryFeed
    {
        private readonly FeedIcon _icon = new FeedIcon();
        internal int Calls;
        internal int ThrowableCalls;

        public bool TryGetHotbarAmmo(FeedItem item, out int rounds, out int capacity)
        {
            Calls++;
            rounds = item.Weapon ? 5 : 0;
            capacity = item.Weapon ? 8 : 0;
            return item.Weapon;
        }

        public bool TryGetHotbarSpare(FeedItem item, out int spare)
        {
            Calls++;
            spare = item.Weapon ? 16 : 0;
            return item.Weapon;
        }

        public bool TryGetHotbarPull(FeedItem item, out int landed, out int needed)
        {
            Calls++;
            landed = item.Saw ? 1 : 0;
            needed = item.Saw ? 3 : 0;
            return item.Saw;
        }

        public bool TryGetHotbarThrowable(out FeedIcon icon, out int count, out bool held)
        {
            Calls++;
            ThrowableCalls++;
            icon = _icon;
            count = 2;
            held = false;
            return true;
        }

        public bool TryGetHotbarKeys(out string reload, out string throwKey)
        {
            Calls++;
            reload = "R";
            throwKey = "G";
            return true;
        }
    }

    // A provider from before the optional members.
    private class OldFeed
    {
        public bool TryGetHotbarAmmo(FeedItem item, out int rounds, out int capacity)
        {
            rounds = capacity = 0;
            return false;
        }
    }

    private sealed class FullFeed : OldFeed
    {
        public bool TryGetHotbarSpare(FeedItem item, out int spare)
        {
            spare = 0;
            return false;
        }

        public bool TryGetHotbarPull(FeedItem item, out int landed, out int needed)
        {
            landed = needed = 0;
            return false;
        }

        public bool TryGetHotbarThrowable(out FeedIcon icon, out int count, out bool held)
        {
            icon = null;
            count = 0;
            held = false;
            return false;
        }

        public bool TryGetHotbarKeys(out string reload, out string throwKey)
        {
            reload = throwKey = null;
            return false;
        }
    }
}
