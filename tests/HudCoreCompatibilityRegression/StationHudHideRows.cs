using System;
using System.Reflection;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Surveillance;
using Y4NGZCompany.ShipSystems.Takeover;
using Y4NGZCore.Modules.Hud;
using Y4NGZUI;

// #1523 (S2): the one Hide HUD at stations setting. Every station that hides vanilla's stock HUD reads one Core bit
// (StationHudHideSignal) and claims through the shared suppression registry under its own holder. These rows run the
// signal, the names Y4NGZUpgrades binds by reflection, each owner's exact hand-back on its way out and on a reset, the
// gate with the setting off, and two owners holding the same groups. Each owner is driven with what its driver feeds
// it (the drivers themselves are plugin-only): the terminal and turret holds and the CCTV focus get the bit as their
// enabled flag. Every row starts and ends on the unpublished signal and on the HUDManager.Instance it found, and leaves
// the registry's group count where it found it. Time moves only through HudSuppressionFader.Advance. Every message
// starts with its row id (SH1:).
internal static class StationHudHideRows
{
    private const float Fade = StationHudHold.FadeSeconds;
    // TurretFocusStockHudFallback.Holder (the Ship Systems driver is plugin-only).
    private const string Fallback = "Y4NGZShipSystems.TurretFocus";
    // OptionalStationHudHold.Holder in Y4NGZUpgrades, which reaches Core by name only.
    private const string Upgrades = "Y4NGZUpgrades.PurchaseMenu";

    internal static void Run(Action<bool, string> check)
    {
        Row(check, UnpublishedSignalKeepsTheDefaultHide);
        Row(check, SetRaisesOnlyOnAChange);
        Row(check, ResetReturnsToTheDefaultAndKeepsListeners);
        Row(check, AThrowingListenerDoesNotSilenceTheNext);
        Row(check, UpgradesReflectionBindsTheStationHold);
        Row(check, c => CheckOwner(c, "SH6", "the ship terminal (HudTerminalHold)", () => new TerminalStation()));
        Row(check, c => CheckOwner(c, "SH7", "the ship turret under Y4NGZUI (HudTurretFocusHold)", () => new TurretStation()));
        Row(check, c => CheckOwner(c, "SH8", "the ship turret's Ship Systems fallback (StationHudHold)", () => new FallbackStation()));
        Row(check, c => CheckOwner(c, "SH9", "the upgrades purchase menu (StationHudHold)", () => new UpgradesStation()));
        Row(check, c => CheckOwner(c, "SH10", "the CCTV station focus (CctvFocusHudHold)", () => new CctvStation()));
        Row(check, c => CheckOwner(c, "SH11", "the facility mainframe (MainframeHudHold)", () => new MainframeStation()));
        Row(check, SettingOffClaimsNothingAtAnyStation);
        Row(check, TurretFollowsTheSettingWhileFocused);
        Row(check, c => CheckOverlap(c, "SH14", "the terminal and Monitor Takeover",
            () => new TerminalStation(), () => new TakeoverStation()));
        Row(check, c => CheckOverlap(c, "SH15", "the upgrades purchase menu and the CCTV focus",
            () => new UpgradesStation(), () => new CctvStation()));
        Row(check, c => CheckOverlap(c, "SH16", "the Ship Systems turret fallback and the upgrades purchase menu, two holders of Core's one station hold",
            () => new FallbackStation(), () => new UpgradesStation()));
    }

    // Each row on the unpublished signal and the HUD instance it found, both put back however the row ends.
    private static void Row(Action<bool, string> check, Action<Action<bool, string>> row)
    {
        HUDManager previous = HUDManager.Instance;
        StationHudHideSignal.ResetForTests();
        try
        {
            row(check);
        }
        finally
        {
            HUDManager.Instance = previous;
            StationHudHideSignal.ResetForTests();
        }
    }

    // No publisher (a profile without Y4NGZUI): the bit reads true, the setting's default, so a station that gates on it
    // (the CCTV focus) still hides as it always did, and IsPublished reads false, which is how Y4NGZUpgrades tells this
    // apart from a published on and keeps its menu from hiding the HUD there.
    private static void UnpublishedSignalKeepsTheDefaultHide(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool unpublished = StationHudHideSignal.HideAtStations && !StationHudHideSignal.IsPublished;
        var fixture = new HudHideHoldRows.Fixture();
        HUDElement inventory = fixture.Hud.Inventory;
        var cctv = new CctvFocusHudHold();
        bool took = cctv.Take(inventory.canvasGroup, inventory, StationHudHideSignal.HideAtStations, Fade);
        bool hidden = took && inventory.canvasGroup.alpha == 0f
            && HudSuppressionRegistry.IsHeldBy(inventory.canvasGroup, CctvFocusHudHold.Holder);
        cctv.ReleaseAllInstant();
        check(unpublished && hidden && inventory.canvasGroup.alpha == 1f
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "SH1 (1523-S2): with nothing published (no Y4NGZUI) Hide HUD at stations must read true, the setting's default, so the CCTV focus still hides the HUD as before, and IsPublished must read false so the upgrades menu can keep its no-hide there.");
    }

    // The publisher binding its config publishes the default (published, no change, no event); a change raises once
    // with the new value, a repeat raises nothing, and the way back raises once.
    private static void SetRaisesOnlyOnAChange(Action<bool, string> check)
    {
        int raised = 0;
        bool last = true;
        StationHudHideSignal.Changed += value =>
        {
            raised++;
            last = value;
        };

        StationHudHideSignal.Set(true);
        bool boundDefault = StationHudHideSignal.IsPublished && StationHudHideSignal.HideAtStations && raised == 0;
        StationHudHideSignal.Set(false);
        bool off = StationHudHideSignal.IsPublished && !StationHudHideSignal.HideAtStations && raised == 1 && !last;
        StationHudHideSignal.Set(false);
        bool repeat = !StationHudHideSignal.HideAtStations && raised == 1;
        StationHudHideSignal.Set(true);
        bool on = StationHudHideSignal.HideAtStations && raised == 2 && last;
        check(boundDefault && off && repeat && on,
            "SH2 (1523-S2): publishing the default on bind must mark the signal published without raising Changed; turning the setting off must raise Changed(false) once, repeating it must raise nothing, and turning it back on must raise Changed(true) once.");
    }

    // Y4NGZUI's teardown returns the bit to unpublished and true, raising only where that is a change, and keeps the
    // stations' listeners, which belong to the reading plugins, so a Y4NGZUI that loads again reaches them.
    private static void ResetReturnsToTheDefaultAndKeepsListeners(Action<bool, string> check)
    {
        int raised = 0;
        bool last = false;
        StationHudHideSignal.Changed += value =>
        {
            raised++;
            last = value;
        };

        StationHudHideSignal.Set(false);
        StationHudHideSignal.Reset();
        bool backOn = StationHudHideSignal.HideAtStations && !StationHudHideSignal.IsPublished && raised == 2 && last;
        StationHudHideSignal.Reset();
        bool repeat = raised == 2;
        StationHudHideSignal.Set(true);
        StationHudHideSignal.Reset();
        bool fromOn = !StationHudHideSignal.IsPublished && StationHudHideSignal.HideAtStations && raised == 2;
        StationHudHideSignal.Set(false);
        bool kept = raised == 3 && !last;
        check(backOn && repeat && fromOn && kept,
            "SH3 (1523-S2): the publisher's teardown from off must return Hide HUD at stations to true and unpublished with one Changed(true), from on or a second time must raise nothing, and must keep the stations' listeners so the next publish still reaches them.");
    }

    // One station's listener throwing must not keep the next station from hearing the setting turn off, or that
    // station would keep hiding the HUD the player just asked to keep.
    private static void AThrowingListenerDoesNotSilenceTheNext(Action<bool, string> check)
    {
        int heard = 0;
        StationHudHideSignal.Changed += _ => throw new InvalidOperationException("station listener failed");
        StationHudHideSignal.Changed += value =>
        {
            if (!value)
                heard++;
        };

        StationHudHideSignal.Set(false);
        check(heard == 1 && !StationHudHideSignal.HideAtStations,
            "SH4 (1523-S2): a station listener that throws must not stop the next listener hearing Hide HUD at stations turn off, nor strand the published value.");
    }

    // Y4NGZUpgrades binds Core by name only (OptionalStationHudHold): the two type names, the bool getters IsPublished
    // and HideAtStations, and void Hold, Release and ReleaseNow taking one string, all or nothing. A rename or a changed
    // signature compiles everywhere and silently stops the purchase menu hiding the HUD, so this binds exactly as the
    // bridge does and drives the menu's claim through the bound delegates alone.
    private static void UpgradesReflectionBindsTheStationHold(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        Type signal = typeof(StationHudHideSignal);
        Type hold = typeof(StationHudHold);
        bool names = signal.FullName == "Y4NGZCore.Modules.Hud.StationHudHideSignal"
            && hold.FullName == "Y4NGZCompany.Experience.UITheme.StationHudHold";
        Func<bool> isPublished = Getter(signal, "IsPublished");
        Func<bool> hideAtStations = Getter(signal, "HideAtStations");
        Action<string> holdMethod = Method(hold, "Hold");
        Action<string> release = Method(hold, "Release");
        Action<string> releaseNow = Method(hold, "ReleaseNow");
        if (isPublished == null || hideAtStations == null || holdMethod == null || release == null || releaseNow == null)
        {
            check(false,
                "SH5 (1523-S2): Y4NGZUpgrades' reflection must bind StationHudHideSignal's public static bool IsPublished and HideAtStations getters and StationHudHold's public static void Hold, Release and ReleaseNow(string), or the purchase menu silently stops hiding the HUD.");
            return;
        }

        bool unpublished = !isPublished() && hideAtStations();
        StationHudHideSignal.Set(false);
        bool publishedOff = isPublished() && !hideAtStations();
        StationHudHideSignal.ResetForTests();

        var fixture = new HudHideHoldRows.Fixture();
        Prior prior = Vary(fixture);
        HUDManager.Instance = fixture.Hud;
        holdMethod(Upgrades);
        HudSuppressionFader.Advance(Fade);
        holdMethod(Upgrades);
        bool held = StationHudHold.IsHeld(Upgrades) && prior.HiddenBy(Upgrades, 6);
        release(Upgrades);
        HudSuppressionFader.Advance(Fade);
        bool fadedBack = !StationHudHold.IsHeld(Upgrades) && prior.Matches();
        holdMethod(Upgrades);
        releaseNow(Upgrades);
        bool atOnce = !StationHudHold.IsHeld(Upgrades) && prior.Matches();
        check(names && unpublished && publishedOff && held && fadedBack && atOnce
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "SH5 (1523-S2): Y4NGZUpgrades binds Core by these exact names, so StationHudHideSignal and StationHudHold must keep their full names, the bound bool getters must read the live signal, and the bound void Hold(string) must hide every stock group but Tooltips under the purchase menu's holder, with the bound Release fading back and ReleaseNow handing back at once, exactly.");
    }

    // Each owner, the setting on, hides the groups it holds and hands every stock group back exactly as it found it
    // (alpha, element target, interactable, blocksRaycasts) from a HUD that was not all at 1: on its normal way out (over
    // the fade where it fades), on a reset or teardown (at once), and on a reset mid-fade. A group it never holds
    // (Tooltips, for the owners that leave the control tips up) is never touched. A late reset after the way out has
    // nothing left to change.
    private static void CheckOwner(Action<bool, string> check, string id, string owner, Func<Station> create)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] ok = new bool[3];
        for (int path = 0; path < 3; path++)
        {
            var fixture = new HudHideHoldRows.Fixture();
            Prior prior = Vary(fixture);
            Station station = create();
            station.Frame(fixture.Hud);
            if (path == 2)
            {
                HudSuppressionFader.Advance(Fade * 0.25f);
                station.Frame(fixture.Hud);
                station.Reset();
                bool atOnce = fixture.NoneHeld(station.Holder) && prior.Matches();
                HudSuppressionFader.Advance(Fade);
                ok[path] = atOnce && prior.Matches();
                continue;
            }

            Settle(fixture.Hud, station);
            bool hidden = prior.HiddenBy(station.Holder, station.Groups);
            if (path == 0)
                station.Exit();
            else
                station.Reset();

            bool released = fixture.NoneHeld(station.Holder);
            bool instant = path == 0 || prior.Matches();
            HudSuppressionFader.Advance(Fade);
            HudSuppressionFader.Advance(Fade);
            bool restored = prior.Matches();
            station.Reset();
            ok[path] = hidden && released && instant && restored && prior.Matches();
        }

        check(ok[0] && ok[1] && ok[2] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            $"{id} (1523-S2): {owner}, with Hide HUD at stations on, must hide every group it holds and hand every stock group back exactly as it was (alpha, target, input; chat 0.2, clock 0, groups without input) on its way out, on a reset and on a reset mid-fade, never touching a group it does not hold (exit {ok[0]}, reset {ok[1]}, mid-fade reset {ok[2]}).");
    }

    // Hide HUD at stations off: the terminal, the turret and the CCTV focus, each observed at its station for a fade's
    // worth of frames with the bit as its enabled flag, claim nothing and write nothing.
    private static void SettingOffClaimsNothingAtAnyStation(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        StationHudHideSignal.Set(false);
        var fixture = new HudHideHoldRows.Fixture();
        Prior prior = Vary(fixture);
        HUDElement[] elements = fixture.Elements;
        int[] writes = new int[elements.Length];
        for (int i = 0; i < elements.Length; i++)
            writes[i] = elements[i].canvasGroup.AlphaWrites;

        var stations = new Station[] { new TerminalStation(), new TurretStation(), new CctvStation() };
        Frames(fixture.Hud, stations, 4);
        bool none = HudSuppressionRegistry.SuppressedGroupCount == groupsBefore;
        foreach (Station station in stations)
            none &= fixture.NoneHeld(station.Holder);

        bool unwritten = prior.Matches();
        for (int i = 0; i < elements.Length; i++)
            unwritten &= elements[i].canvasGroup.AlphaWrites == writes[i];

        foreach (Station station in stations)
            station.Exit();
        check(none && unwritten && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "SH12 (1523-S2): with Hide HUD at stations off the terminal, the turret and the CCTV focus must take no registry claim and write no alpha, target or input at their stations.");
    }

    // The setting turned off while the pilot stays at the turret: the next observation releases and the HUD fades back
    // exactly; turned on again while still focused, the next observation hides it again. The terminal's twin is HH4c.
    private static void TurretFollowsTheSettingWhileFocused(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        Prior prior = Vary(fixture);
        var turret = new TurretStation();
        Settle(fixture.Hud, turret);
        bool hidden = prior.HiddenBy(turret.Holder, turret.Groups);

        StationHudHideSignal.Set(false);
        turret.Frame(fixture.Hud);
        bool released = fixture.NoneHeld(turret.Holder);
        Frames(fixture.Hud, new Station[] { turret }, 4);
        bool back = fixture.NoneHeld(turret.Holder) && prior.Matches();

        StationHudHideSignal.Set(true);
        Settle(fixture.Hud, turret);
        bool hiddenAgain = prior.HiddenBy(turret.Holder, turret.Groups);
        turret.Reset();
        check(hidden && released && back && hiddenAgain && prior.Matches()
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "SH13 (1523-S2): turning Hide HUD at stations off while piloting the turret must release in the next observation and fade the HUD back to exactly its prior state, and turning it on again while still piloting must hide it again.");
    }

    // Two owners hold the same groups. Whichever claims first (and so captures the registry's snapshot) and whichever
    // leaves first, the groups stay hidden under the one still holding through a fade's worth of its frames, and the
    // last release hands back exactly the state before either claimed.
    private static void CheckOverlap(Action<bool, string> check, string id, string pair, Func<Station> createA,
        Func<Station> createB)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] ok = new bool[4];
        for (int combo = 0; combo < 4; combo++)
        {
            var fixture = new HudHideHoldRows.Fixture();
            Prior prior = Vary(fixture);
            Station a = createA();
            Station b = createB();
            Station first = (combo & 1) != 0 ? b : a;
            Station leaving = (combo & 2) != 0 ? b : a;
            Station staying = ReferenceEquals(leaving, a) ? b : a;

            Settle(fixture.Hud, first);
            Frames(fixture.Hud, new[] { a, b }, 4);
            bool bothHide = prior.HiddenBy(a.Holder, a.Groups) && prior.HiddenBy(b.Holder, b.Groups);

            leaving.Exit();
            Frames(fixture.Hud, new[] { staying }, 4);
            bool oneLeft = fixture.NoneHeld(leaving.Holder) && prior.HiddenBy(staying.Holder, staying.Groups);

            staying.Exit();
            HudSuppressionFader.Advance(Fade);
            HudSuppressionFader.Advance(Fade);
            bool restored = fixture.NoneHeld(staying.Holder) && prior.Matches();
            staying.Reset();
            leaving.Reset();
            ok[combo] = bothHide && oneLeft && restored && prior.Matches();
        }

        check(ok[0] && ok[1] && ok[2] && ok[3] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            $"{id} (1523-S2): with {pair} holding the same stock groups, in every claim and exit order the groups must stay hidden under the owner still holding after the other leaves, and the last release must hand back exactly the state before either claimed (orders: {ok[0]}, {ok[1]}, {ok[2]}, {ok[3]}).");
    }

    // A HUD not all at 1, as a live one rests: vanilla's chat settled at 0.2, the clock at 0, the player info and the
    // instability counter part-faded, and groups that take no input. Each element's alpha sits on its target, where
    // HUDManager's lerp leaves it.
    private static Prior Vary(HudHideHoldRows.Fixture fixture)
    {
        HUDManager hud = fixture.Hud;
        Rest(hud.Chat, 0.2f);
        Rest(hud.Clock, 0f);
        Rest(hud.PlayerInfo, 0.6f);
        Rest(hud.InstabilityCounter, 0.8f);
        hud.PlayerInfo.canvasGroup.interactable = false;
        hud.InstabilityCounter.canvasGroup.blocksRaycasts = false;
        hud.Compass.canvasGroup.interactable = false;
        hud.Compass.canvasGroup.blocksRaycasts = false;
        return new Prior(fixture.Elements);
    }

    private static void Rest(HUDElement element, float alpha)
    {
        element.canvasGroup.alpha = alpha;
        element.targetAlpha = alpha;
    }

    // A first frame and a fade's worth more, each frame the station's own re-assert, then the fader.
    private static void Settle(HUDManager hud, Station station)
    {
        station.Frame(hud);
        HudSuppressionFader.Advance(Fade * 0.5f);
        station.Frame(hud);
        HudSuppressionFader.Advance(Fade * 0.5f);
        station.Frame(hud);
    }

    // Frames at half the fade each: every station's frame, then the fader.
    private static void Frames(HUDManager hud, Station[] stations, int count)
    {
        for (int i = 0; i < count; i++)
        {
            foreach (Station station in stations)
                station.Frame(hud);
            HudSuppressionFader.Advance(Fade * 0.5f);
        }
    }

    private static HUDElement[] Stock(HUDManager hud) => new[]
    {
        hud.Inventory, hud.Chat, hud.PlayerInfo, hud.Tooltips, hud.InstabilityCounter, hud.Clock, hud.Compass,
    };

    // As OptionalStationHudHold.Getter binds it.
    private static Func<bool> Getter(Type type, string name)
    {
        MethodInfo getter = type.GetProperty(name, BindingFlags.Public | BindingFlags.Static, null, typeof(bool),
            Type.EmptyTypes, null)?.GetGetMethod();
        return getter == null ? null : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter);
    }

    // As OptionalStationHudHold.Method binds it.
    private static Action<string> Method(Type type, string name)
    {
        MethodInfo method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Static, null,
            new[] { typeof(string) }, null);
        return method == null || method.ReturnType != typeof(void)
            ? null
            : (Action<string>)Delegate.CreateDelegate(typeof(Action<string>), method);
    }

    // Every stock group's alpha, element target and input before any owner claimed.
    private sealed class Prior
    {
        private readonly HUDElement[] _elements;
        private readonly float[] _alpha;
        private readonly float[] _target;
        private readonly bool[] _interactable;
        private readonly bool[] _blocksRaycasts;

        internal Prior(HUDElement[] elements)
        {
            _elements = elements;
            _alpha = new float[elements.Length];
            _target = new float[elements.Length];
            _interactable = new bool[elements.Length];
            _blocksRaycasts = new bool[elements.Length];
            for (int i = 0; i < elements.Length; i++)
            {
                CanvasGroup group = elements[i].canvasGroup;
                _alpha[i] = group.alpha;
                _target[i] = elements[i].targetAlpha;
                _interactable[i] = group.interactable;
                _blocksRaycasts[i] = group.blocksRaycasts;
            }
        }

        internal bool Matches()
        {
            for (int i = 0; i < _elements.Length; i++)
            {
                if (!Matches(i))
                    return false;
            }
            return true;
        }

        // Exactly <expected> groups held by <holder>, each at 0 with no input; a group nobody holds exactly as it was.
        internal bool HiddenBy(string holder, int expected)
        {
            int held = 0;
            for (int i = 0; i < _elements.Length; i++)
            {
                CanvasGroup group = _elements[i].canvasGroup;
                if (HudSuppressionRegistry.IsHeldBy(group, holder))
                {
                    held++;
                    if (group.alpha != 0f || group.interactable || group.blocksRaycasts)
                        return false;
                }
                else if (HudSuppressionRegistry.HolderCount(group) == 0 && !Matches(i))
                {
                    return false;
                }
            }
            return held == expected;
        }

        private bool Matches(int i)
        {
            CanvasGroup group = _elements[i].canvasGroup;
            return group.alpha == _alpha[i] && _elements[i].targetAlpha == _target[i]
                && group.interactable == _interactable[i] && group.blocksRaycasts == _blocksRaycasts[i];
        }
    }

    // One station owner as its driver feeds it.
    private abstract class Station
    {
        internal abstract string Holder { get; }

        // How many of the fixture's stock groups it holds.
        internal abstract int Groups { get; }

        // One frame at the station: claims, then re-asserts.
        internal abstract void Frame(HUDManager hud);

        // The normal way out.
        internal abstract void Exit();

        // A round or session reset, a death or a teardown.
        internal abstract void Reset();
    }

    // HudHideHolds.ObserveTerminal: the terminal state and the bit as enabled; HudHideHolds' reset hands back at once.
    private sealed class TerminalStation : Station
    {
        private readonly HudTerminalHold _hold = new HudTerminalHold();
        private HUDManager _hud;

        internal override string Holder => HudTerminalHold.Holder;
        internal override int Groups => 6;

        internal override void Frame(HUDManager hud)
        {
            _hud = hud;
            _hold.Observe(hud, true, StationHudHideSignal.HideAtStations, Fade);
        }

        internal override void Exit() => _hold.Observe(_hud, false, StationHudHideSignal.HideAtStations, Fade);

        internal override void Reset() => _hold.Reset();
    }

    // HudHideHolds.ObserveTurret: the focus and the bit as enabled, no host root.
    private sealed class TurretStation : Station
    {
        private readonly HudTurretFocusHold _hold = new HudTurretFocusHold();
        private HUDManager _hud;

        internal override string Holder => HudTurretFocusHold.Holder;
        internal override int Groups => 6;

        internal override void Frame(HUDManager hud)
        {
            _hud = hud;
            _hold.Observe(hud, true, StationHudHideSignal.HideAtStations, Fade);
        }

        internal override void Exit() => _hold.Observe(_hud, false, StationHudHideSignal.HideAtStations, Fade);

        internal override void Reset() => _hold.Reset();
    }

    // TurretFocusStockHudFallback: the driver seam each focused frame, Release on the way out, ReleaseNow on a reset.
    private sealed class FallbackStation : Station
    {
        internal override string Holder => Fallback;
        internal override int Groups => 6;

        internal override void Frame(HUDManager hud) => StationHudHold.Hold(hud, Fallback, StationHudHold.FadeSeconds);

        internal override void Exit() => StationHudHold.Release(Fallback);

        internal override void Reset() => StationHudHold.ReleaseNow(Fallback);
    }

    // Y4NGZUpgrades' purchase menu through the public face it binds, on the live HUDManager.Instance.
    private sealed class UpgradesStation : Station
    {
        internal override string Holder => Upgrades;
        internal override int Groups => 6;

        internal override void Frame(HUDManager hud)
        {
            HUDManager.Instance = hud;
            StationHudHold.Hold(Upgrades);
        }

        internal override void Exit() => StationHudHold.Release(Upgrades);

        internal override void Reset() => StationHudHold.ReleaseNow(Upgrades);
    }

    // MonitorFocus: every stock element group (here all seven) with the bit as enabled; ReleaseAll on the way out,
    // ReleaseAllInstant on teardown.
    private sealed class CctvStation : Station
    {
        private readonly CctvFocusHudHold _hold = new CctvFocusHudHold();

        internal override string Holder => CctvFocusHudHold.Holder;
        internal override int Groups => 7;

        internal override void Frame(HUDManager hud)
        {
            foreach (HUDElement element in Stock(hud))
                _hold.Take(element.canvasGroup, element, StationHudHideSignal.HideAtStations, Fade);
        }

        internal override void Exit() => _hold.ReleaseAll(Fade);

        internal override void Reset() => _hold.ReleaseAllInstant();
    }

    // MainframeInteractionSession: Take every LateTick, Release on Stop and on Shutdown alike.
    private sealed class MainframeStation : Station
    {
        internal override string Holder => MainframeHudHold.Holder;
        internal override int Groups => 7;

        internal override void Frame(HUDManager hud) => MainframeHudHold.Take(hud);

        internal override void Exit() => MainframeHudHold.Release();

        internal override void Reset() => MainframeHudHold.Release();
    }

    // Monitor Takeover: every group on the HUD canvas, Tooltips included, each element group with its element (held
    // instantly, group-only); ReleaseAll then Pump on the way out, DestroyAllNow on teardown.
    private sealed class TakeoverStation : Station
    {
        private readonly TakeoverHudHold _hold = new TakeoverHudHold(_ => { });

        internal override string Holder => HudSuppressionHolders.MonitorTakeover;
        internal override int Groups => 7;

        internal override void Frame(HUDManager hud)
        {
            foreach (HUDElement element in Stock(hud))
                _hold.Claim(element.canvasGroup, element, Fade);
        }

        internal override void Exit()
        {
            _hold.ReleaseAll(Fade);
            _hold.Pump();
        }

        internal override void Reset() => _hold.DestroyAllNow(true);
    }
}
