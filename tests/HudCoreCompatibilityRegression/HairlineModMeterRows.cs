using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;
using Meters = Y4NGZUI.Themes.Hairline.HairlineModMeters;
using Object = UnityEngine.Object;
using VitalsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.VitalsPath;

// #1882 (C4): Oxygen's and InsanityDisplay's bars (HairlineModMeters) on the Vitals prefab instance. The instance is the
// contract Vitals prefab with the Battery the Hairline bundle authors, attached by the real HudVitalsPrefabRenderer through
// the real HudSurfaceSlot under a host's Vitals prefab sub-layer. GameplayHudHost and NativePlayerHudController are
// plugin-only: each host is a stand-in component on its own root with that sub-layer under it, the current host's newest
// sub-layer child stands for GameplayHudHost.PrefabInstance(Vitals), its root group for the gate's fade of the host root,
// and Controller runs the controller's C4 lines (its slot, its meters, the own-host check VitalsHostRebind.OwnInstance,
// Release with no view, at stand-down and at OnDestroy). The readers are fakes. Each message starts with its row id.
internal static class HairlineModMeterRows
{
    private const string BarPrefix = "C4Meter.";

    // The authored Battery's place: sheet (222, 172) at 1672/900 sheet px a canvas unit, y up from the root's top-left
    // (UiThemesGroup1Author.BuildVitals).
    private static readonly Vector2 BatteryAt = new Vector2(222f * 900f / 1672f, -172f * 900f / 1672f);

    private enum BatteryState
    {
        NoItem,
        Held,
        LowBlink,
    }

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            OxygenBarFollowsItsReader(check);
            InsanityBarFollowsItsReader(check);
            SameInstanceKeepsOneBarPerMod(check);
            ReattachBuildsOnceOnTheNewInstance(check);
            ReleaseLeavesNoBarAndDestroysNothing(check);
            RoundStartKeepsTheBars(check);
            ShipLeaveKeepsTheBars(check);
            DeathKeepsTheBars(check);
            SpectatingWritesNothing(check);
            ReviveKeepsTheBars(check);
            LeaveToMenuLeavesNothing(check);
            ReplacedInstanceStartsItsBarsAfresh(check);
            NullCandidateBuildsNothing(check);
            CanvasRebuildDrawsOnlyOnTheNewHost(check);
            CopyFollowsOnlyTheVitalsAlpha(check);
            OriginalBatteryStaysAsWithoutBars(check);
            LayoutClearsEveryVital(check);
            SteadyTicksAllocateNothing(check);
            WritesOnlyOnChange(check);
        }
        finally
        {
            HudThemeContractRows.Reset();
            HUDManager.Instance = null;
            Object.EndFrame();
        }
    }

    // M2: oxygen's bar. Not ready: built but inactive; ready: active at the reader's fill, 0 included, in slot 1 (pick b: also
    // with no battery item held); not available: no C4Meter object at all.
    private static void OxygenBarFollowsItsReader(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Ready = false };
        Controller controller = world.Build(world.Current, oxygen, new FakeMeter { Loaded = false });
        controller.Frame();
        Transform instance = world.Candidate;
        Transform bar = instance.Find(Meters.OxygenName);
        check(bar != null && !bar.gameObject.activeSelf && Bars(instance, Meters.InsanityName) == 0,
            "M2: Oxygen not ready (oxygenHUD null) must leave its bar inactive, and an unavailable InsanityDisplay gets none.");

        oxygen.Ready = true;
        oxygen.Fill = 0.4f;
        controller.View.SetBattery(false, 0f, "0%");
        controller.Frame();
        check(bar.gameObject.activeSelf && Meter(bar).fillAmount == 0.4f && At(bar) == Slot(instance, 1) && Copies() == 1,
            "M2: Oxygen ready at 0.4 must show the bar it built while not ready (no second copy) at fill 0.4 in slot 1, under the battery's even with no battery item held.");

        oxygen.Fill = 0f;
        controller.Frame();
        check(bar.gameObject.activeSelf && Meter(bar).fillAmount == 0f,
            "M2: Oxygen ready and empty must show its bar at fill 0, not hide it.");
        world.Dispose();

        var bare = new World();
        Controller none = bare.Build(bare.Current, new FakeMeter { Loaded = false }, new FakeMeter { Loaded = false });
        for (int i = 0; i < 3; i++)
            none.Frame();
        check(bare.Candidate != null && LiveBars() == 0 && Copies() == 0,
            "M2: an unavailable Oxygen (reader unbound or not loaded) must build no C4Meter object at all.");
        bare.Dispose();
    }

    // M3: InsanityDisplay's bar follows its reader: slot 1 while oxygen's is hidden, slot 2 under it while it shows, hidden
    // without a value (no local player); not available (not loaded, or "Meter enabled" off), it has no bar.
    private static void InsanityBarFollowsItsReader(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Ready = false };
        var insanity = new FakeMeter { Fill = 0.3f };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        Transform instance = world.Candidate;
        Transform bar = instance.Find(Meters.InsanityName);
        check(bar != null && bar.gameObject.activeSelf && Meter(bar).fillAmount == 0.3f && At(bar) == Slot(instance, 1),
            "M3: InsanityDisplay at 0.3 with Oxygen's bar hidden must show its bar at fill 0.3 in slot 1.");

        oxygen.Ready = true;
        oxygen.Fill = 0.8f;
        insanity.Fill = 0.85f;
        controller.Frame();
        check(Meter(bar).fillAmount == 0.85f && At(bar) == Slot(instance, 2)
                && At(instance.Find(Meters.OxygenName)) == Slot(instance, 1),
            "M3: InsanityDisplay's fill must follow its reader (0.85), in slot 2 under Oxygen's bar in slot 1.");

        insanity.Ready = false;
        controller.Frame();
        check(!bar.gameObject.activeSelf, "M3: InsanityDisplay without a value (no local player) must hide its bar.");
        world.Dispose();

        var off = new World();
        Controller only = off.Build(off.Current, new FakeMeter { Fill = 0.5f }, new FakeMeter { Loaded = false });
        only.Frame();
        only.Frame();
        check(LiveBars(Meters.InsanityName) == 0 && Bars(off.Candidate, Meters.OxygenName) == 1,
            "M3: an unavailable InsanityDisplay must have no bar while Oxygen keeps its own.");
        off.Dispose();
    }

    // M4: the same instance ticked again keeps exactly one bar per mod and copies nothing more.
    private static void SameInstanceKeepsOneBarPerMod(Action<bool, string> check)
    {
        var world = new World();
        Controller controller = world.Build(world.Current, new FakeMeter { Fill = 0.6f }, new FakeMeter { Fill = 0.2f });
        controller.Frame();
        int copies = Copies();
        controller.Frame();
        check(copies == 2 && Copies() == 2 && OnlyOn(world.Candidate),
            "M4: the same instance ticked twice must keep exactly one bar per mod and copy nothing more.");
        world.Dispose();
    }

    // M4: each dispose and re-attach through the real slot leaves exactly one bar per mod on the new instance and none
    // anywhere else: a package or renderer change (SyncTheme: the same controller's slot re-attaches, the same meters tick
    // the new instance), the theme to Vanilla and back, and Vitals ownership lost and back (StandDown releases the slot; a
    // new controller binds a new one). The canvas rebuild is C4-HOST1. Mutation target: without the instance-changed rebind,
    // the renderer change leaves the new instance bare.
    private static void ReattachBuildsOnceOnTheNewInstance(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Fill = 0.6f };
        var insanity = new FakeMeter { Fill = 0.2f };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        Transform first = world.Candidate;

        world.SwapRenderer();
        controller.Slot.Sync();
        controller.Frame();
        controller.Frame();
        Transform second = world.Candidate;
        check(first == null && second != null && OnlyOn(second),
            "M4: a package or renderer change must re-attach and leave exactly one bar per mod on the new instance, none elsewhere.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        controller.StandDown();
        check(second == null && world.Candidate == null && LiveBars() == 0,
            "M4: the theme switched to Vanilla must leave no bar (they went with the instance).");
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        Transform third = world.Candidate;
        check(third != null && OnlyOn(third),
            "M4: the theme switched back to Hairline must leave exactly one bar per mod on the new instance, none elsewhere.");

        controller.StandDown();
        check(third == null && world.Candidate == null && LiveBars() == 0,
            "M4: Vitals ownership lost must leave no bar.");
        controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        Transform fourth = world.Candidate;
        check(fourth != null && OnlyOn(fourth) && Copies() == 8,
            "M4: Vitals ownership back must leave exactly one bar per mod on the new instance, none elsewhere, each built once.");
        world.Dispose();
    }

    // M4: Release destroys nothing: the bars on a live instance stay, and the next tick there finds them by name again,
    // never a second set. The view released (the slot let go of it, so no prefab draws the vitals) releases the meters, and
    // no bar is left.
    private static void ReleaseLeavesNoBarAndDestroysNothing(Action<bool, string> check)
    {
        var world = new World();
        Controller controller = world.Build(world.Current, new FakeMeter { Fill = 0.6f }, new FakeMeter { Fill = 0.2f });
        controller.Frame();
        Transform instance = world.Candidate;

        controller.Meters.Release();
        check(OnlyOn(instance), "M4: Release must destroy nothing: the bars stay on their live instance.");
        controller.Frame();
        check(OnlyOn(instance) && Copies() == 2,
            "M4: a tick after Release on the same instance must find its bars by name again, never build a second set.");

        controller.Slot.Unbind();
        controller.Frame();
        check(instance == null && world.Candidate == null && LiveBars() == 0,
            "M4: the view released must leave no bar.");
        world.Dispose();
    }

    // M4-ROUND: round start and landing. Nothing of the HUD is rebuilt: HUDManager.Start does not run again (moon scenes load
    // additively), the landing's ownership re-resolve changes nothing, so it raises no OwnershipChanged, and no package changes,
    // so the slot keeps its instance. The gate's landing term closes the host root and opens it again; the controller ticks
    // the same instance every frame meanwhile, while Oxygen's value drains inside.
    private static void RoundStartKeepsTheBars(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Fill = 1f };
        var insanity = new FakeMeter { Fill = 0.1f };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        var built = new Built(world.Candidate);
        string fault = Fault(() =>
        {
            Gated(world, controller, 0f, 30);
            world.Current.Gate.alpha = 1f;
            for (int i = 0; i <= 80; i++)
            {
                oxygen.Fill = 1f - i * 0.01f;
                controller.Frame();
            }
        });
        check(fault == null && built.Kept() && Meter(built.Oxygen).fillAmount == oxygen.Fill
                && Same(Meter(built.Oxygen).color, HairlineStyle.Danger),
            $"M4-ROUND: through the landing (gate closed, then open with Oxygen draining into Danger) the same instance must keep its own two bars, built once, none elsewhere, their groups unwritten, at the last fill ({fault ?? "no fault"}).");
        world.Dispose();
    }

    // M4-LEAVE: ship leave and round end. The takeoff window and the report close the gate and orbit opens it again; the moon
    // scene, loaded additively, unloads while the relay scene keeps HUDManager, the host and the instance. The controller
    // ticks the same instance throughout while the values move.
    private static void ShipLeaveKeepsTheBars(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Fill = 0.3f };
        var insanity = new FakeMeter { Fill = 0.6f };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        var built = new Built(world.Candidate);
        var moon = new GameObject("Environment");
        string fault = Fault(() =>
        {
            Gated(world, controller, 0f, 30);
            Object.Destroy(moon);
            Object.EndFrame();
            for (int i = 0; i < 30; i++)
            {
                oxygen.Fill = 0.3f + i * 0.02f;
                insanity.Fill = 0.6f - i * 0.01f;
                controller.Frame();
            }
            Gated(world, controller, 1f, 10);
        });
        check(fault == null && moon == null && built.Kept() && Meter(built.Oxygen).fillAmount == oxygen.Fill
                && Meter(built.Insanity).fillAmount == insanity.Fill,
            $"M4-LEAVE: through takeoff, the moon scene's unload and orbit the same instance must keep its own two bars, built once, none elsewhere, their groups unwritten, at the last fills ({fault ?? "no fault"}).");
        world.Dispose();
    }

    // M4-DEATH: the local player dies. Vanilla's hudHidden closes the gate; nothing is destroyed, and the controller keeps
    // resolving the same local player (localPlayerController), so it ticks the same instance. The dropped items leave no
    // battery item; Oxygen stops computing on death, so its value holds. Pick b keeps both slots.
    private static void DeathKeepsTheBars(Action<bool, string> check)
    {
        var world = new World();
        Controller controller = world.Build(world.Current, new FakeMeter { Fill = 0.6f }, new FakeMeter { Fill = 0.3f });
        controller.View.SetBattery(true, 0.72f, "72%");
        controller.Frame();
        var built = new Built(world.Candidate);
        string fault = Fault(() => Die(world, controller));
        check(fault == null && built.Kept() && built.Oxygen.gameObject.activeSelf && built.Insanity.gameObject.activeSelf
                && At(built.Oxygen) == Slot(built.Instance, 1) && At(built.Insanity) == Slot(built.Instance, 2),
            $"M4-DEATH: after a death (gate closed, no battery item) the same instance must keep its own two bars, built once, none elsewhere, their groups unwritten, in slots 1 and 2 ({fault ?? "no fault"}).");
        world.Dispose();
    }

    // M4-SPECTATE: spectating after the death. hudHidden stays set, so the gate stays closed; the controller still resolves
    // the local player (never the spectated one) and ticks the same instance. With the values holding, a long spectate writes
    // nothing to either bar.
    private static void SpectatingWritesNothing(Action<bool, string> check)
    {
        var world = new World();
        Controller controller = world.Build(world.Current, new FakeMeter { Fill = 0.5f }, new FakeMeter { Fill = 0.4f });
        controller.Frame();
        var built = new Built(world.Candidate);
        Die(world, controller);
        var o = new Writes(built.Oxygen);
        var n = new Writes(built.Insanity);
        string fault = Fault(() => Gated(world, controller, 0f, 600));
        check(fault == null && built.Kept() && o.Any == 0 && n.Any == 0 && built.Oxygen.gameObject.activeSelf
                && built.Insanity.gameObject.activeSelf,
            $"M4-SPECTATE: 600 frames of spectating must keep the same two bars on the same instance, built once, none elsewhere, and write nothing to them ({fault ?? "no fault"}).");
        world.Dispose();
    }

    // M4-REVIVE: revive and the next round. ReviveDeadPlayers clears hudHidden, so the gate opens; the instance is the same,
    // a battery item is held again, and the values move again (Oxygen's from Danger back above it).
    private static void ReviveKeepsTheBars(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Fill = 0.1f };
        var insanity = new FakeMeter { Fill = 0.7f };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        var built = new Built(world.Candidate);
        Die(world, controller);
        var o = new Writes(built.Oxygen);
        string fault = Fault(() =>
        {
            oxygen.Fill = 1f;
            insanity.Fill = 0.2f;
            controller.View.SetBattery(true, 0.72f, "72%");
            Gated(world, controller, 1f, 10);
        });
        check(fault == null && built.Kept() && Meter(built.Oxygen).fillAmount == 1f && Meter(built.Insanity).fillAmount == 0.2f
                && Same(Meter(built.Oxygen).color, HairlineStyle.Ink) && o.MeterColour == 1
                && At(built.Oxygen) == Slot(built.Instance, 1) && At(built.Insanity) == Slot(built.Instance, 2),
            $"M4-REVIVE: after the revive (gate open, a battery item held, Oxygen out of Danger) the same instance must keep its own two bars, built once, none elsewhere, at the new fills, Oxygen's back in Ink once ({fault ?? "no fault"}).");
        world.Dispose();
    }

    // M4-MENU: leave to the menu. Disconnect loads MainMenu in Single mode; the unload destroys HUDManager, the canvas with the
    // host, its sub-layer, the instance and its bars, the stock group, and the controller under the host, whose OnDestroy
    // releases the slot (ReleaseTheme) and the meters (ReleaseModMeters). Unity does not order the OnDestroy calls of one
    // unload, so both orders run: the controller's before the tree goes, and after it. The frames between Disconnect and the
    // unload may have no local player, so the controller ticks none of them. The teardown alone (no tick after it) must leave
    // no bar and the meters holding nothing; a later Tick(null) is checked apart. Not modelled here: ReleaseModMeters'
    // clearing of InsanityMeterReader.Shared's player, which needs the game's PlayerControllerB (GlobalUiToggle's C4-IN4 shows
    // a dropped player reads no value).
    private static void LeaveToMenuLeavesNothing(Action<bool, string> check)
    {
        foreach (bool controllerFirst in new[] { true, false })
        {
            var world = new World();
            Controller controller = world.Build(world.Current, new FakeMeter { Fill = 0.6f }, new FakeMeter { Fill = 0.2f });
            controller.Frame();
            Transform instance = world.Candidate;
            bool built = OnlyOn(instance) && HeldReferences(controller.Meters) > 0;
            string fault = Fault(() =>
            {
                if (controllerFirst)
                    controller.OnDestroy();
                world.Unload();
                if (!controllerFirst)
                    controller.OnDestroy();
            });
            string order = controllerFirst ? "the controller's OnDestroy first" : "the tree destroyed first";
            int held = HeldReferences(controller.Meters);
            check(fault == null && built && instance == null && LiveBars() == 0 && held == 0,
                $"M4-MENU: leaving to the menu ({order}) must, with no tick after the teardown, leave no C4Meter object and the meters holding no Unity object (holding {held}; {fault ?? "no fault"}).");

            string later = Fault(() => controller.Meters.Tick(null));
            check(later == null && LiveBars() == 0 && HeldReferences(controller.Meters) == 0,
                $"M4-MENU: a Tick(null) after leaving to the menu ({order}) must not throw and must still leave nothing held and no C4Meter object ({later ?? "no fault"}).");
            world.Dispose();
        }
    }

    // A local death as the controller sees it: the dropped items leave no battery item, vanilla's hudHidden closes the gate,
    // and the controller keeps ticking the same instance.
    private static void Die(World world, Controller controller)
    {
        controller.View.SetBattery(false, 0f, "0%");
        Gated(world, controller, 0f, 30);
    }

    // The gate's fade of the current host's root at alpha, then frames ticks of the controller.
    private static void Gated(World world, Controller controller, float alpha, int frames)
    {
        world.Current.Gate.alpha = alpha;
        for (int i = 0; i < frames; i++)
            controller.Frame();
    }

    // Null when drive runs through, else the exception it threw.
    private static string Fault(Action drive)
    {
        try
        {
            drive();
            return null;
        }
        catch (Exception e)
        {
            return e.GetType().Name + ": " + e.Message;
        }
    }

    // Every Unity object the meters and their bars still reference, destroyed or not (a reference, not Unity's null).
    private static int HeldReferences(HairlineModMeters meters)
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        int count = 0;
        foreach (FieldInfo field in typeof(HairlineModMeters).GetFields(Fields))
        {
            object value = field.GetValue(meters);
            if (value is Object)
            {
                count++;
            }
            else if (value != null && value.GetType().DeclaringType == typeof(HairlineModMeters))
            {
                foreach (FieldInfo inner in value.GetType().GetFields(Fields))
                {
                    if (inner.GetValue(value) is Object)
                        count++;
                }
            }
        }
        return count;
    }

    // M4: an instance replaced within one frame (the slot disposes the old one and attaches a new one in the same call, with
    // no frame without a view in between) gets bars only on the new one, built afresh: Oxygen in Danger and InsanityDisplay
    // hidden on the old instance come out Danger and hidden on the new one, at their slots and fills.
    private static void ReplacedInstanceStartsItsBarsAfresh(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Fill = 0.1f };
        var insanity = new FakeMeter { Ready = false };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        Transform old = world.Candidate;

        world.SwapRenderer();
        controller.Slot.Sync();
        controller.Frame();
        Transform replaced = world.Candidate;
        Transform bar = replaced.Find(Meters.OxygenName);
        Transform insanityBar = replaced.Find(Meters.InsanityName);
        bool fresh = bar != null && bar.gameObject.activeSelf && At(bar) == Slot(replaced, 1) && Meter(bar).fillAmount == 0.1f
            && Same(Meter(bar).color, HairlineStyle.Danger) && Same(Get<TMP_Text>(bar, "Pct").color, HairlineStyle.Danger)
            && insanityBar != null && !insanityBar.gameObject.activeSelf;
        check(old == null && fresh && OnePerMod(replaced) && LiveBars() == 2 && AllBarsUnder(replaced),
            "M4: an instance replaced within one frame must get its own bars, in their slots, fills and colours, and none may stay on the old one.");
        world.Dispose();
    }

    // M4: a null candidate (no host, no sub-layer, or an instance under another host) and null readers build nothing and throw
    // nothing; on built meters a null candidate drops the references and leaves the bars on their instance.
    private static void NullCandidateBuildsNothing(Action<bool, string> check)
    {
        var world = new World();
        var fresh = new HairlineModMeters(new FakeMeter(), new FakeMeter());
        var unread = new HairlineModMeters(null, null);
        bool threw = false;
        try
        {
            for (int i = 0; i < 3; i++)
            {
                fresh.Tick(null);
                unread.Tick(null);
            }
            Controller detached = world.Build(world.Current, new FakeMeter { Loaded = false }, new FakeMeter { Loaded = false });
            detached.Frame();
            unread.Tick(world.Candidate);
            unread.Tick(world.Candidate);
            fresh.Release();
            detached.StandDown();
        }
        catch (Exception)
        {
            threw = true;
        }
        check(!threw && Copies() == 0 && LiveBars() == 0,
            "M4: a null candidate, and null readers on an instance, must build no bar and throw nothing.");

        Controller controller = world.Build(world.Current, new FakeMeter { Fill = 0.6f }, new FakeMeter { Fill = 0.2f });
        controller.Frame();
        Transform instance = world.Candidate;
        try
        {
            controller.Meters.Tick(null);
            controller.Meters.Tick(null);
        }
        catch (Exception)
        {
            threw = true;
        }
        check(!threw && OnlyOn(instance),
            "M4: a null candidate after a build must not throw and must leave the bars on their instance.");
        world.Dispose();
    }

    // C4-HOST1: a HUD canvas rebuild. The old controller's instance is under the old host; the new host becomes current and
    // the old host's Destroy is pending. The old controller, ticked while the new host holds a new instance, builds nothing
    // there (its candidate fails the real own-host check); it stands down (its slot disposes the old instance with its bars),
    // and the new controller's instance under the new host gets exactly one bar per available mod. In the deferred frame and
    // after it: no bar under the old host, and never a bar without a live Vitals instance.
    private static void CanvasRebuildDrawsOnlyOnTheNewHost(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Fill = 0.6f };
        var insanity = new FakeMeter { Fill = 0.2f };
        Host oldHost = world.Current;
        Controller old = world.Build(oldHost, oxygen, insanity);
        old.Frame();
        Transform oldInstance = world.Candidate;
        bool built = OnlyOn(oldInstance);

        Host newHost = world.NewCurrent("NewHost");
        Object.Destroy(oldHost.gameObject);
        old.Frame();
        bool gap = world.Candidate == null && OnlyOn(oldInstance) && EveryBarOnAnInstance();

        Controller rebuilt = world.Build(newHost, oxygen, insanity);
        Transform newInstance = world.Candidate;
        old.Frame();
        bool refused = newInstance != null && VitalsHostRebind.OwnInstance(newInstance, oldHost) == null
            && VitalsHostRebind.OwnInstance(newInstance, newHost) == newInstance && Bars(newInstance, null) == 0;

        old.StandDown();
        rebuilt.Frame();
        check(built && gap && refused,
            "C4-HOST1: the old controller must keep its bars on its own instance and build none on the new host's.");
        check(oldHost != null && oldInstance == null && OnlyOn(newInstance) && NoBarUnder(oldHost.transform) && EveryBarOnAnInstance(),
            "C4-HOST1: in the deferred frame the bars must be exactly on the new host's instance, one per mod, none under the old host.");

        Object.EndFrame();
        rebuilt.Frame();
        check(oldHost == null && OnlyOn(newInstance) && EveryBarOnAnInstance(),
            "C4-HOST1: after the frame's end the bars must still be exactly on the new host's instance, one per mod.");
        world.Dispose();
    }

    // M5: each bar's group is a direct child of the instance root at alpha 1 that follows its parents (ignoreParentGroups
    // off), even when the authored Battery ignores them and sits at alpha 0 (no battery item); its only alpha write is at the
    // build, so ticks while the Vitals group's alpha moves (HUD opacity, the idle fade) leave it at 1.
    private static void CopyFollowsOnlyTheVitalsAlpha(Action<bool, string> check)
    {
        var world = new World(battery => battery.GetComponent<CanvasGroup>().ignoreParentGroups = true);
        Controller controller = world.Build(world.Current, new FakeMeter { Fill = 0.6f }, new FakeMeter { Fill = 0.2f });
        controller.View.SetBattery(false, 0f, "0%");
        controller.Frame();
        Transform instance = world.Candidate;
        CanvasGroup oxygen = instance.Find(Meters.OxygenName).GetComponent<CanvasGroup>();
        CanvasGroup insanity = instance.Find(Meters.InsanityName).GetComponent<CanvasGroup>();
        check(Followed(oxygen, instance) && Followed(insanity, instance),
            "M5: each bar's group must be a direct child of the instance root at alpha 1 with ignoreParentGroups off.");

        int oxygenWrites = oxygen.AlphaWrites;
        int insanityWrites = insanity.AlphaWrites;
        CanvasGroup vitals = world.Current.Group.GetComponent<CanvasGroup>();
        for (int i = 0; i < 20; i++)
        {
            vitals.alpha = (i % 5) / 4f;
            controller.View.SetBattery(i % 2 == 0, 0.5f, "50%");
            controller.Frame();
        }
        check(oxygen.alpha == 1f && insanity.alpha == 1f && oxygen.AlphaWrites == oxygenWrites && insanity.AlphaWrites == insanityWrites,
            "M5: ticks while the Vitals group's alpha moves must leave each bar's group at 1, unwritten since its build.");
        world.Dispose();
    }

    // M6: the original Battery (its group alpha, Meter fill and colour, MeterFrame and LowTick colours, Pct text, its place,
    // children and every write to them) after the same frames with bars built and ticked equals a run without bars: with no
    // battery item (alpha 0), an item held (alpha 1, fill 0.72, "72%") and the low blink (frame and fill at 0.425, the low tick
    // at 1, as the BatteryLow clip poses them). Each bar starts visible: alpha 1, opaque ink, no low tick.
    private static void OriginalBatteryStaysAsWithoutBars(Action<bool, string> check)
    {
        foreach (BatteryState state in new[] { BatteryState.NoItem, BatteryState.Held, BatteryState.LowBlink })
        {
            string without = RunBattery(state, false, check);
            string with = RunBattery(state, true, check);
            check(string.Equals(with, without, StringComparison.Ordinal),
                $"M6: with bars built and ticked the original Battery ({state}) must equal a run without bars; with: {with} | without: {without}");
        }
    }

    private static string RunBattery(BatteryState state, bool bars, Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Loaded = bars };
        var insanity = new FakeMeter { Loaded = bars };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        Transform instance = world.Candidate;
        Transform battery = instance.Find(VitalsPath.Battery);
        for (int i = 0; i < 6; i++)
        {
            Pose(controller.View, battery, state);
            // The values move and oxygen crosses its Danger line.
            oxygen.Fill = 0.9f - 0.15f * i;
            insanity.Fill = 0.1f + 0.15f * i;
            controller.Frame();
            if (bars && i == 0)
            {
                check(StartsVisible(instance.Find(Meters.OxygenName)) && StartsVisible(instance.Find(Meters.InsanityName)),
                    $"M6: each bar built while the original Battery is {state} must start visible: active, group alpha 1, frame and fill in opaque Ink, no low tick.");
            }
        }
        check(bars ? OnlyOn(instance) : LiveBars() == 0,
            $"M6: the {(bars ? "run with bars" : "run without bars")} ({state}) must have {(bars ? "one bar per mod" : "none")}.");
        string snapshot = Snapshot(battery);
        world.Dispose();
        return snapshot;
    }

    // M7: from the layout constants. Bar slots 1 and 2 (pick b: one and two pitches under the battery's frame and label)
    // overlap neither each other nor the battery group, ring, utility box, HP, weight or mic, and stay inside the Vitals root;
    // the Upgrades perk row's clearance above slot 1, 34.07 s - 5.625, is positive across HUD scale 0.7-1.0.
    private static void LayoutClearsEveryVital(Action<bool, string> check)
    {
        check(Meters.FirstSlot == 1 && Meters.InsanitySlot(false) == 1 && Meters.InsanitySlot(true) == 2 && Meters.Pitch == 12f,
            "M7: Oxygen must take slot 1, InsanityDisplay slot 1 alone and slot 2 under Oxygen, 12 units apart.");

        Meters.LayoutBox first = SlotBox(Meters.FirstSlot);
        Meters.LayoutBox second = SlotBox(Meters.InsanitySlot(true));
        check(Near(first, 120.57f, 195.37f, 107.06f, 114.81f) && Near(second, 120.57f, 195.37f, 119.06f, 126.81f),
            "M7: the slots must sit at answer 3's places: slot 1 y 107.06-114.81, slot 2 y 119.06-126.81, x 120.57-195.37.");
        check(!Overlap(first, second), "M7: bar slots 1 and 2 must not overlap.");

        var others = new (string Name, Meters.LayoutBox Box)[]
        {
            ("the battery group", Meters.BatteryGroup), ("the ring", Meters.Ring), ("the utility box", Meters.Utility),
            ("the HP text", Meters.HpText), ("the weight text", Meters.WeightText), ("the mic", Meters.Mic),
        };
        foreach ((string name, Meters.LayoutBox box) in others)
        {
            check(!Overlap(first, box) && !Overlap(second, box), $"M7: no bar slot may overlap {name} ({Describe(box)}).");
        }
        check(second.Bottom <= Meters.RootHeight && first.Top >= 0f, "M7: both bar slots must stay inside the Vitals root.");

        for (int step = 0; step <= 6; step++)
        {
            float scale = HudScaleSettings.MinScale + step * 0.05f;
            float clearance = Scaled(first.Top, scale) - (Scaled(Meters.RingCentreY, scale) + Meters.PerkRowHalfHeight);
            check(clearance > 0f && Math.Abs(clearance - (34.07f * scale - 5.625f)) < 0.01f,
                FormattableString.Invariant($"M7: at HUD scale {scale:0.00} the perk row must clear bar slot 1 by 34.07 s - 5.625 > 0 (got {clearance:0.000})."));
        }
        check(Math.Abs(HudScaleSettings.MaxScale - (HudScaleSettings.MinScale + 6 * 0.05f)) < 1e-4f,
            "M7: the clearance sweep must reach HUD scale 1.0.");
    }

    // C4-COST2: after warm-up, 1000 frames of the C4 hook (the candidate, the own-host check and the tick) with both bars
    // shown and their values moving (Oxygen across its Danger line) allocate nothing.
    private static void SteadyTicksAllocateNothing(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter();
        var insanity = new FakeMeter();
        Controller controller = world.Build(world.Current, oxygen, insanity);
        Steps(controller, oxygen, insanity, 300);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Steps(controller, oxygen, insanity, 1000);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Transform instance = world.Candidate;
        check(allocated == 0 && OnlyOn(instance) && instance.Find(Meters.OxygenName).gameObject.activeSelf
                && instance.Find(Meters.InsanityName).gameObject.activeSelf,
            $"C4-COST2: 1000 ticks with both bars shown and their values changing must allocate nothing ({allocated} bytes).");
        world.Dispose();
    }

    private static void Steps(Controller controller, FakeMeter oxygen, FakeMeter insanity, int count)
    {
        for (int i = 0; i < count; i++)
        {
            oxygen.Fill = 0.05f + (i % 10) * 0.1f;
            insanity.Fill = (i % 7) / 7f;
            controller.Frame();
        }
    }

    // C4-COST3: writes on change only. Meter.fillAmount once per change above 0.001 and never for an equal value; Pct.text
    // once per build; SetActive and anchoredPosition only when the shown set changes; colours only when Oxygen crosses its
    // Danger line (InsanityDisplay's never).
    private static void WritesOnlyOnChange(Action<bool, string> check)
    {
        var world = new World();
        var oxygen = new FakeMeter { Fill = 0.6f };
        var insanity = new FakeMeter { Fill = 0.4f };
        Controller controller = world.Build(world.Current, oxygen, insanity);
        controller.Frame();
        Transform instance = world.Candidate;
        var o = new Writes(instance.Find(Meters.OxygenName));
        var n = new Writes(instance.Find(Meters.InsanityName));
        check(Labelled(o, instance, "O2") && Labelled(n, instance, "INS"),
            "C4-COST3: a build must write each bar's Pct column once, to its label only ('O2', 'INS'), in InkDim.");

        for (int i = 0; i < 50; i++)
            controller.Frame();
        check(o.Any == 0 && n.Any == 0, "C4-COST3: frames with equal values must write nothing to either bar.");

        oxygen.Fill = 0.6009f;
        controller.Frame();
        oxygen.Fill = 0.6f;
        controller.Frame();
        check(o.Fill == 0, "C4-COST3: a fill change of 0.001 or less must not be written.");
        oxygen.Fill = 0.65f;
        controller.Frame();
        controller.Frame();
        check(o.Fill == 1 && o.Meter.fillAmount == 0.65f && o.Any == 1,
            "C4-COST3: a fill change above 0.001 must be written once, and nothing else.");

        o.Mark();
        oxygen.Fill = 0.25f;
        controller.Frame();
        bool atLine = o.MeterColour == 0 && o.LabelColour == 0;
        oxygen.Fill = 0.2f;
        controller.Frame();
        bool crossed = o.MeterColour == 1 && o.LabelColour == 1 && Same(o.Meter.color, HairlineStyle.Danger)
            && Same(o.Label.color, HairlineStyle.Danger);
        oxygen.Fill = 0.1f;
        controller.Frame();
        bool stayed = o.MeterColour == 1 && o.LabelColour == 1;
        oxygen.Fill = 0.3f;
        controller.Frame();
        bool back = o.MeterColour == 2 && o.LabelColour == 2 && Same(o.Meter.color, HairlineStyle.Ink)
            && Same(o.Label.color, HairlineStyle.InkDim);
        n.Mark();
        insanity.Fill = 0.1f;
        controller.Frame();
        check(atLine && crossed && stayed && back && n.MeterColour == 0 && n.LabelColour == 0 && n.Fill == 1,
            "C4-COST3: Oxygen's fill and label must turn Danger once below 0.25 (pick c) and back once above it; InsanityDisplay's never recolour.");

        o.Mark();
        n.Mark();
        oxygen.Ready = false;
        controller.Frame();
        controller.Frame();
        bool hidden = o.Active == 1 && o.Position == 0 && n.Active == 0 && n.Position == 1 && At(n.Root.transform) == Slot(instance, 1);
        oxygen.Ready = true;
        controller.Frame();
        controller.Frame();
        bool shown = o.Active == 2 && o.Position == 0 && n.Active == 0 && n.Position == 2 && At(n.Root.transform) == Slot(instance, 2);
        insanity.Ready = false;
        controller.Frame();
        bool insanityHidden = n.Active == 1 && n.Position == 2 && o.Active == 2 && o.Position == 0;
        check(hidden && shown && insanityHidden,
            "C4-COST3: SetActive and anchoredPosition must be written only when the shown set changes, once each.");

        insanity.Ready = true;
        world.SwapRenderer();
        controller.Slot.Sync();
        for (int i = 0; i < 3; i++)
            controller.Frame();
        Transform rebuilt = world.Candidate;
        check(OnlyOn(rebuilt) && Labelled(new Writes(rebuilt.Find(Meters.OxygenName)), rebuilt, "O2")
                && Labelled(new Writes(rebuilt.Find(Meters.InsanityName)), rebuilt, "INS"),
            "C4-COST3: a build on a new instance must write each new bar's label once.");
        world.Dispose();
    }

    // The label in the Pct column once since the copy was taken from the Battery (it carries the Battery's write count), in
    // InkDim.
    private static bool Labelled(Writes bar, Transform instance, string label)
    {
        TMP_Text original = Get<TMP_Text>(instance.Find(VitalsPath.Battery), "Pct");
        return bar.Label.text == label && bar.Label.TextWrites == original.TextWrites + 1
            && Same(bar.Label.color, HairlineStyle.InkDim);
    }

    private static bool Followed(CanvasGroup group, Transform instance) =>
        group != null && group.alpha == 1f && !group.ignoreParentGroups && group.transform.parent == instance;

    private static bool StartsVisible(Transform bar)
    {
        CanvasGroup group = bar != null ? bar.GetComponent<CanvasGroup>() : null;
        return group != null && bar.gameObject.activeSelf && group.alpha == 1f
            && Same(Meter(bar).color, HairlineStyle.Ink) && HairlineStyle.Ink.a == 1f
            && Same(Get<Image>(bar, "MeterFrame").color, HairlineStyle.Ink)
            && (object)bar.Find("LowTick") == null;
    }

    // The original Battery as a vanilla state poses it: the view's SetBattery, and for the blink the BatteryLow clip's pose
    // mid-blink, which the prefab Animator writes on Battery's own paths.
    private static void Pose(IHudVitalsView view, Transform battery, BatteryState state)
    {
        switch (state)
        {
            case BatteryState.NoItem:
                view.SetBattery(false, 0f, "0%");
                break;
            case BatteryState.Held:
                view.SetBattery(true, 0.72f, "72%");
                break;
            default:
                view.SetBattery(true, 0.15f, "15%");
                Get<Image>(battery, "MeterFrame").color = new Color(1f, 1f, 1f, 0.425f);
                Get<Image>(battery, "Meter").color = new Color(1f, 1f, 1f, 0.425f);
                Get<Image>(battery, "LowTick").color = new Color(1f, 1f, 1f, 1f);
                break;
        }
    }

    private static string Snapshot(Transform battery)
    {
        CanvasGroup group = battery.GetComponent<CanvasGroup>();
        var rect = (RectTransform)battery;
        Image meter = Get<Image>(battery, "Meter");
        Image frame = Get<Image>(battery, "MeterFrame");
        Image lowTick = Get<Image>(battery, "LowTick");
        TMP_Text pct = Get<TMP_Text>(battery, "Pct");
        var children = new List<string>();
        for (int i = 0; i < battery.childCount; i++)
            children.Add(battery.GetChild(i).gameObject.name);
        return FormattableString.Invariant(
            $"group {group.alpha:R}/{group.AlphaWrites} ignore {group.ignoreParentGroups}; fill {meter.fillAmount:R}/{meter.FillWrites}; ")
            + "Meter " + Colour(meter) + "; MeterFrame " + Colour(frame) + "; LowTick " + Colour(lowTick) + "; "
            + FormattableString.Invariant(
                $"Pct '{pct.text}'/{pct.TextWrites} {Colour(pct)}; at {rect.anchoredPosition.x:R},{rect.anchoredPosition.y:R}/{rect.AnchoredPositionWrites}; ")
            + FormattableString.Invariant($"active {battery.gameObject.activeSelf}/{battery.gameObject.SetActiveCalls}; children ")
            + string.Join(",", children);
    }

    private static string Colour(Graphic graphic)
    {
        Color c = graphic.color;
        return FormattableString.Invariant($"{c.r:R},{c.g:R},{c.b:R},{c.a:R}/{graphic.ColorWrites}");
    }

    private static Meters.LayoutBox SlotBox(int slot)
    {
        Meters.LayoutBox battery = Meters.BatterySlot;
        float down = 12f * slot;
        return new Meters.LayoutBox(battery.Left, battery.Right, battery.Top + down, battery.Bottom + down);
    }

    private static bool Overlap(Meters.LayoutBox a, Meters.LayoutBox b) =>
        a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    private static bool Near(Meters.LayoutBox box, float left, float right, float top, float bottom) =>
        Math.Abs(box.Left - left) < 0.005f && Math.Abs(box.Right - right) < 0.005f
        && Math.Abs(box.Top - top) < 0.005f && Math.Abs(box.Bottom - bottom) < 0.005f;

    private static string Describe(Meters.LayoutBox box) =>
        FormattableString.Invariant($"x {box.Left}-{box.Right}, y {box.Top}-{box.Bottom}");

    // A y at HUD scale s in the scale-1 frame: the prefab layer shrinks toward the HUD box centre.
    private static float Scaled(float y, float scale) => Meters.HudScaleCentreY + (y - Meters.HudScaleCentreY) * scale;

    // The contract Vitals prefab with the Battery the Hairline bundle authors (UiThemesGroup1Author.BuildVitals; the contract
    // table has only Battery, Meter and Pct): the group at alpha 1 at its sheet place, MeterFrame, Meter at 0.72, LowTick at
    // alpha 0 and Pct "72%". author edits the Battery further.
    private static GameObject AuthoredVitals(Action<Transform> author)
    {
        GameObject prefab = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Vitals);
        Transform battery = prefab.transform.Find(VitalsPath.Battery);
        ((RectTransform)battery).anchoredPosition = BatteryAt;
        battery.GetComponent<CanvasGroup>().alpha = 1f;
        AddImage(battery, "MeterFrame", Color.white);
        AddImage(battery, "LowTick", new Color(1f, 1f, 1f, 0f));
        Get<Image>(battery, "Meter").fillAmount = 0.72f;
        Get<TMP_Text>(battery, "Pct").text = "72%";
        author?.Invoke(battery);
        return prefab;
    }

    private static void AddImage(Transform parent, string name, Color colour)
    {
        var node = new GameObject(name);
        node.transform.SetParent(parent, false);
        node.AddComponent<Image>().color = colour;
    }

    private static T Get<T>(Transform parent, string path)
    {
        Transform node = parent.Find(path);
        return (object)node == null ? default : node.GetComponent<T>();
    }

    private static Image Meter(Transform bar) => Get<Image>(bar, "Meter");

    private static Vector2 At(Transform node) => ((RectTransform)node).anchoredPosition;

    // Pick b's place for a slot: the Battery's anchored position, 12 canvas units lower per slot.
    private static Vector2 Slot(Transform instance, int slot)
    {
        Vector2 battery = At(instance.Find(VitalsPath.Battery));
        return new Vector2(battery.x, battery.y - 12f * slot);
    }

    private static bool Same(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

    // Direct children of the instance named name (null: any bar).
    private static int Bars(Transform instance, string name)
    {
        int count = 0;
        for (int i = 0; i < instance.childCount; i++)
        {
            string child = instance.GetChild(i).gameObject.name;
            if (name == null ? child.StartsWith(BarPrefix, StringComparison.Ordinal) : child == name)
                count++;
        }
        return count;
    }

    private static bool OnePerMod(Transform instance) =>
        Bars(instance, Meters.OxygenName) == 1 && Bars(instance, Meters.InsanityName) == 1;

    // Exactly one bar per mod on instance, and no live bar anywhere else.
    private static bool OnlyOn(Transform instance) =>
        instance != null && OnePerMod(instance) && Bars(instance, null) == 2 && LiveBars() == 2 && AllBarsUnder(instance);

    // Every copy the meters made since the world began, live or destroyed.
    private static int Copies()
    {
        int count = 0;
        foreach (GameObject clone in Object.Instantiated)
        {
            if (clone.name.StartsWith(BarPrefix, StringComparison.Ordinal))
                count++;
        }
        return count;
    }

    // Every live bar (name null), or every live one named name.
    private static int LiveBars(string name = null)
    {
        int count = 0;
        foreach (GameObject clone in Object.Instantiated)
        {
            if (clone != null && (name == null ? clone.name.StartsWith(BarPrefix, StringComparison.Ordinal) : clone.name == name))
                count++;
        }
        return count;
    }

    private static bool AllBarsUnder(Transform instance)
    {
        foreach (GameObject clone in Object.Instantiated)
        {
            if (clone != null && clone.name.StartsWith(BarPrefix, StringComparison.Ordinal)
                && !ReferenceEquals(clone.transform.parent, instance))
                return false;
        }
        return true;
    }

    // Every live bar sits on a live Vitals instance: the newest child of a live host's Vitals prefab sub-layer.
    private static bool EveryBarOnAnInstance()
    {
        foreach (GameObject clone in Object.Instantiated)
        {
            if (clone == null || !clone.name.StartsWith(BarPrefix, StringComparison.Ordinal))
                continue;
            Transform instance = clone.transform.parent;
            Transform group = instance != null ? instance.parent : null;
            Host host = group != null && group.parent != null ? group.parent.GetComponent<Host>() : null;
            if (host == null || !ReferenceEquals(host.Group, group) || !ReferenceEquals(Newest(group), instance))
                return false;
        }
        return true;
    }

    private static bool NoBarUnder(Transform root)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.gameObject.name.StartsWith(BarPrefix, StringComparison.Ordinal) || !NoBarUnder(child))
                return false;
        }
        return true;
    }

    private static Transform Newest(Transform group) =>
        group != null && group.childCount > 0 ? group.GetChild(group.childCount - 1) : null;

    private static Host NewHost(string name)
    {
        var root = new GameObject(name);
        Host host = root.AddComponent<Host>();
        host.Gate = root.AddComponent<CanvasGroup>();
        var group = new GameObject("VitalsPrefabs");
        group.AddComponent<CanvasGroup>();
        group.transform.SetParent(root.transform, false);
        host.Group = group.transform;
        return host;
    }

    // GameplayHudHost's stand-in: a component on its own root, whose group the gate fades, with its Vitals prefab sub-layer
    // under it.
    private sealed class Host : MonoBehaviour
    {
        internal CanvasGroup Gate;
        internal Transform Group;
    }

    // The bars on an instance right after their build: which two they are and their groups' alpha writes, so a row can tell
    // that the same two are still there later, built once and their groups unwritten.
    private sealed class Built
    {
        private readonly int _oxygenAlpha;
        private readonly int _insanityAlpha;

        internal Built(Transform instance)
        {
            Instance = instance;
            Oxygen = instance != null ? instance.Find(Meters.OxygenName) : null;
            Insanity = instance != null ? instance.Find(Meters.InsanityName) : null;
            _oxygenAlpha = AlphaWrites(Oxygen);
            _insanityAlpha = AlphaWrites(Insanity);
        }

        internal Transform Instance { get; }
        internal Transform Oxygen { get; }
        internal Transform Insanity { get; }

        // The same instance alive with the same two bars on it and none anywhere else, built once, their groups at alpha 1
        // and unwritten since the build.
        internal bool Kept() =>
            Instance != null && Oxygen != null && Insanity != null && OnlyOn(Instance) && Copies() == 2
            && ReferenceEquals(Instance.Find(Meters.OxygenName), Oxygen) && ReferenceEquals(Instance.Find(Meters.InsanityName), Insanity)
            && Unwritten(Oxygen, _oxygenAlpha) && Unwritten(Insanity, _insanityAlpha);

        private static int AlphaWrites(Transform bar)
        {
            CanvasGroup group = bar != null ? bar.GetComponent<CanvasGroup>() : null;
            return group != null ? group.AlphaWrites : -1;
        }

        private static bool Unwritten(Transform bar, int writes)
        {
            CanvasGroup group = bar.GetComponent<CanvasGroup>();
            return group != null && group.alpha == 1f && group.AlphaWrites == writes;
        }
    }

    // A mod meter as a row sets it: loaded (Available), ready (TryRead) and its fill.
    private sealed class FakeMeter : IHudMeterReader
    {
        internal bool Loaded = true;
        internal bool Ready = true;
        internal float Fill;

        public bool Available => Loaded;

        public bool TryRead(out float fill)
        {
            fill = Ready ? Fill : 0f;
            return Ready;
        }
    }

    // One HUD: the stock player-info group the slot claims (vanilla's PlayerInfo under HUDManager.Instance), the hosts (the
    // last made is current, as GameplayHudHost.Ensure makes it), and the Hairline package whose Vitals renderer instantiates
    // the authored prefab under the current host's sub-layer.
    private sealed class World
    {
        private readonly List<Controller> _controllers = new List<Controller>();
        private readonly List<Host> _hosts = new List<Host>();
        private readonly Action<Transform> _authorBattery;
        private StubThemePackage _package;

        internal World(Action<Transform> authorBattery = null)
        {
            HudThemeContractRows.Reset();
            Object.EndFrame();
            Object.Instantiated.Clear();
            _authorBattery = authorBattery;
            var stock = new GameObject("PlayerInfo");
            CanvasGroup group = stock.AddComponent<CanvasGroup>();
            HUDManager.Instance = new HUDManager { PlayerInfo = new HUDElement { canvasGroup = group } };
            Stock = stock.transform;
            NewCurrent("Host");
            SwapRenderer();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
        }

        internal Transform Stock { get; }

        internal Host Current { get; private set; }

        // GameplayHudHost.PrefabInstance(Vitals): the current host's sub-layer's newest child.
        internal Transform Candidate
        {
            get
            {
                Host host = Current;
                return host != null ? Newest(host.Group) : null;
            }
        }

        internal Host NewCurrent(string name)
        {
            Host host = NewHost(name);
            _hosts.Add(host);
            Current = host;
            return host;
        }

        // A package or renderer change: a new Hairline package with a new Vitals renderer; a slot's next Sync re-attaches.
        internal void SwapRenderer()
        {
            if (_package != null)
                HudThemePackages.Unregister(_package);
            var renderer = new HudVitalsPrefabRenderer(new StubPrefabSource(AuthoredVitals(_authorBattery)),
                () => Current != null ? Current.Group : null);
            _package = new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.Vitals, renderer);
            HudThemePackages.Register(_package);
        }

        internal Controller Build(Host host, IHudMeterReader oxygen, IHudMeterReader insanity)
        {
            var controller = new Controller(this, host, oxygen, insanity);
            _controllers.Add(controller);
            return controller;
        }

        internal void Dispose()
        {
            foreach (Controller controller in _controllers)
                controller.Slot.Unbind();
            foreach (Host host in _hosts)
            {
                if (host != null)
                    Object.DestroyImmediate(host.gameObject);
            }
            HUDManager.Instance = null;
            HudThemeContractRows.Reset();
            Object.EndFrame();
        }

        // The relay scene's unload (leave to the menu): HUDManager, every host root and the stock group destroyed with the
        // frame.
        internal void Unload()
        {
            foreach (Host host in _hosts)
            {
                if (host != null)
                    Object.Destroy(host.gameObject);
            }
            Object.Destroy(Stock.gameObject);
            if (HUDManager.Instance != null)
                Object.Destroy(HUDManager.Instance);
            Object.EndFrame();
        }
    }

    // NativePlayerHudController's C4 lines: its Vitals slot bound to the stock group, the meters built with the shared
    // readers, the host it was built under, DrivePrefab's tick after the vitals replay, and StandDown's and OnDestroy's release.
    private sealed class Controller
    {
        private readonly World _world;

        internal Controller(World world, Host host, IHudMeterReader oxygen, IHudMeterReader insanity)
        {
            _world = world;
            Host = host;
            Meters = new HairlineModMeters(oxygen, insanity);
            Slot.Bind(world.Stock);
        }

        internal HudSurfaceSlot Slot { get; } = new HudSurfaceSlot(HudSurface.Vitals);

        internal HairlineModMeters Meters { get; }

        internal Host Host { get; }

        internal IHudVitalsView View => Slot.Attachment as IHudVitalsView;

        // DrivePrefab: no view releases the meters; otherwise the current host's newest instance ticks them when it lies
        // under this controller's own host.
        internal void Frame()
        {
            if (!(Slot.Attachment is IHudVitalsView))
            {
                Meters.Release();
                return;
            }
            Meters.Tick(VitalsHostRebind.OwnInstance(_world.Candidate, Host));
        }

        // StandDown (Vitals lost, theme Vanilla, or Ensure's Replace): the slot let go now, the meters released.
        internal void StandDown()
        {
            Slot.Unbind();
            Meters.Release();
        }

        // OnDestroy (the scene unload): ReleaseTheme lets the slot go and ReleaseModMeters drops the meters' references, as
        // StandDown does.
        internal void OnDestroy() => StandDown();
    }

    // One bar's write counters, read as deltas since the last Mark.
    private sealed class Writes
    {
        private int _active;
        private int _position;
        private int _fill;
        private int _meterColour;
        private int _labelColour;
        private int _text;

        internal Writes(Transform bar)
        {
            Root = bar.gameObject;
            Rect = (RectTransform)bar;
            Meter = Get<Image>(bar, "Meter");
            Label = Get<TMP_Text>(bar, "Pct");
            Mark();
        }

        internal GameObject Root { get; }
        internal RectTransform Rect { get; }
        internal Image Meter { get; }
        internal TMP_Text Label { get; }

        internal int Active => Root.SetActiveCalls - _active;
        internal int Position => Rect.AnchoredPositionWrites - _position;
        internal int Fill => Meter.FillWrites - _fill;
        internal int MeterColour => Meter.ColorWrites - _meterColour;
        internal int LabelColour => Label.ColorWrites - _labelColour;
        internal int Text => Label.TextWrites - _text;
        internal int Any => Active + Position + Fill + MeterColour + LabelColour + Text;

        internal void Mark()
        {
            _active = Root.SetActiveCalls;
            _position = Rect.AnchoredPositionWrites;
            _fill = Meter.FillWrites;
            _meterColour = Meter.ColorWrites;
            _labelColour = Label.ColorWrites;
            _text = Label.TextWrites;
        }
    }
}
