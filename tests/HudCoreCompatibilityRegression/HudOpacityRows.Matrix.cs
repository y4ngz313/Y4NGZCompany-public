using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1882 (R2b, verifier round 8): HUD opacity's matrix. Each transition that changes the factor a group's values carry
// (T1 m changes, T2 vanilla's planet intro starts in the group and exempts its element, T3 a writer starts driving the
// group, T4 it stops, T5 a new HUD starts, T6 the plugin's teardown) in each state the group can be in at that moment
// (S1 free, S2 held and settled, S3 a timed fade-out running, S4 a timed restoration running, S5 captured later on the
// same frame), for each kind of group it applies to: a stock element's (PlayerInfo's, under Monitor Takeover's
// group-only hold or a prefab theme's hold carrying the element), a Hairline prefab layer, a plate mirror of PlayerInfo's
// group. Each cell runs one frame script twice, at m == 1 throughout and with HUD opacity, and compares every value the
// group has on every frame: its displayed alpha, what its release hands back (the hold's saved alpha or target, or the
// running fade-in's destination), the hold's saved alpha, the stock element's live target and the layer writer's eased
// value. Each must be the factor the values carry (before the change, then from its frame on) x the m == 1 run's on the
// same frame. Every frame: the registry's fader, the hold's events, the change, then the group's writer.
internal static partial class HudOpacityRows
{
    private enum Change { MChanges = 1, IntroFlips, WriterStarts, WriterStops, HudStarts, Teardown }

    private enum Hold { Free = 1, Held, FadingOut, Restoring, CapturedAfter }

    private enum Subject { Stock, StockCarried, Layer, Mirror }

    private const int MatrixFrames = 120;
    private const int HoldFrame = 2;
    private const int RestorationLead = 20;

    // Per frame: displayed alpha, hand-back, saved alpha, live target, eased value (NaN where the group has none).
    private const int Slots = 5;
    private static readonly string[] SlotNames = { "alpha", "hand-back", "saved alpha", "target", "eased value" };

    private static void FactorMatrix(Action<bool, string> check)
    {
        foreach (Subject subject in new[] { Subject.Stock, Subject.StockCarried, Subject.Layer, Subject.Mirror })
        {
            foreach (Change change in ChangesOf(subject))
            {
                foreach (Hold hold in new[] { Hold.Free, Hold.Held, Hold.FadingOut, Hold.Restoring, Hold.CapturedAfter })
                {
                    // No hold: the stock group's cell is the same under either holder.
                    if (subject == Subject.StockCarried && hold == Hold.Free)
                        continue;

                    float[] twin = Cell(subject, change, hold, false, Settled, RestorationLead, out bool twinState);
                    float[] run = Cell(subject, change, hold, true, Settled, RestorationLead, out bool runState);
                    Factors(subject, change, out float before, out float after);
                    int at = ChangeFrame(hold, RestorationLead);
                    bool scaled = ScaledFrames(run, twin, at, before, after, out string first);
                    check(twinState && runState && scaled,
                        $"R2b-OP25-T{(int)change}S{(int)hold}-{subject}: {Describe(subject, change, hold)}: the group is in that state when it happens (m == 1 run {twinState}, scaled run {runState}), and on each of {MatrixFrames} frames its alpha, hand-back, saved alpha, live target and eased value are {before} x the m == 1 run's before frame {at} and {after} x it from then on ({first}).");
                }
            }
        }
    }

    // The transitions that change the factor each kind of group carries: a stock element's never changes when one of its
    // writers starts or stops (each writes its value x f), and a layer's or a mirror's not when a new HUD starts (m is
    // unchanged and the old HUD's groups go with its scene) nor, for a layer, when the intro starts (Hairline holds the
    // card in its own layer, and layers carry m alone).
    private static Change[] ChangesOf(Subject subject)
    {
        switch (subject)
        {
            case Subject.Layer:
                return new[] { Change.MChanges, Change.WriterStarts, Change.WriterStops, Change.Teardown };
            case Subject.Mirror:
                return new[] { Change.MChanges, Change.IntroFlips, Change.WriterStarts, Change.WriterStops, Change.Teardown };
            default:
                return new[] { Change.MChanges, Change.IntroFlips, Change.HudStarts, Change.Teardown };
        }
    }

    // m before the change and after it in the scaled run; the m == 1 run keeps 1.
    private static void Strengths(Change change, out float first, out float then)
    {
        switch (change)
        {
            case Change.MChanges:
                first = 0.5f;
                then = 0.2f;
                return;
            case Change.IntroFlips:
                first = 0.5f;
                then = 0.5f;
                return;
            case Change.Teardown:
                first = 0.5f;
                then = HudOpacity.Max;
                return;
            default:
                first = 0.2f;
                then = 0.2f;
                return;
        }
    }

    // The factor the group's values carry before the change and from it on.
    private static void Factors(Subject subject, Change change, out float before, out float after)
    {
        Strengths(change, out float first, out float then);
        switch (change)
        {
            case Change.IntroFlips:
                before = first;
                after = HudOpacity.Max;
                return;
            case Change.WriterStarts:
            case Change.HudStarts:
                before = HudOpacity.Max;
                after = then;
                return;
            case Change.WriterStops:
                before = first;
                after = subject == Subject.Layer ? HudOpacity.Max : then;
                return;
            default:
                before = first;
                after = then;
                return;
        }
    }

    private static int ChangeFrame(Hold hold, int lead)
    {
        switch (hold)
        {
            case Hold.Held: return 40;
            case Hold.FadingOut: return 12;
            case Hold.Restoring: return 35 + lead;
            default: return 20;
        }
    }

    private static int ReleaseFrame(Hold hold)
    {
        switch (hold)
        {
            case Hold.Held:
            case Hold.FadingOut:
                return 50;
            case Hold.Restoring:
                return 35;
            case Hold.CapturedAfter:
                return 60;
            default:
                return -1;
        }
    }

    // One run of a cell, at m == 1 throughout or with HUD opacity (Strengths): every frame's slots. state: the group was
    // in the cell's state on the change's frame, before it (S5: free before it and held right after), and neither held
    // nor fading at the end. A layer's intent is intent; a stock element's (and the mirror's) vanilla value is 0.8; a
    // timed hold takes and hands back the group over 0.5 s, lead frames into its restoration for S4.
    private static float[] Cell(Subject subject, Change change, Hold hold, bool opacity, float intent, int lead,
        out bool state)
    {
        Reset();
        Strengths(change, out float first, out float then);
        if (!opacity)
        {
            first = HudOpacity.Max;
            then = HudOpacity.Max;
        }
        int at = ChangeFrame(hold, lead);
        int release = ReleaseFrame(hold);

        Fixture fixture = null;
        HUDElement element = null;
        Animator intro = null;
        PrefabLayer layer = null;
        PlateMirror mirror = null;
        CanvasGroup group;
        bool stock = subject == Subject.Stock || subject == Subject.StockCarried;
        if (subject == Subject.Layer)
        {
            layer = new PrefabLayer(intent, true);
            group = layer.Group;
        }
        else
        {
            fixture = new Fixture();
            element = fixture.Hud.PlayerInfo;
            intro = IntroCard(fixture);
            intro.CurrentState = "PlanetIntroDisappear";
            fixture.Write(element, 0.8f);
            element.canvasGroup.alpha = element.targetAlpha;
            if (subject == Subject.Mirror)
                mirror = new PlateMirror(element);
            group = stock ? element.canvasGroup : mirror.Group;
        }

        HUDManager hud = fixture != null ? fixture.Hud : null;
        // A new HUD's elements carry no HUD opacity before its Start (HudOpacity.Started): m is set without the HUD.
        HudOpacity.Set(first, change == Change.HudStarts ? null : hud);
        string holder = subject == Subject.StockCarried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
        HUDElement carried = subject == Subject.StockCarried ? element : null;
        bool driven = !stock && change != Change.WriterStarts;
        bool held = false;
        state = true;

        var frames = new float[MatrixFrames * Slots];
        for (int frame = 0; frame < MatrixFrames; frame++)
        {
            HudSuppressionRegistry.AdvanceFades(Step);
            if (frame == HoldFrame && hold != Hold.Free && hold != Hold.CapturedAfter)
            {
                HudSuppressionRegistry.Suppress(group, holder, carried, 0.5f);
                held = true;
            }
            if (frame == release && held)
                HudSuppressionRegistry.Release(group, holder, 0.5f);

            if (frame == at)
            {
                state &= InState(group, hold);
                switch (change)
                {
                    case Change.MChanges:
                        HudOpacity.Set(then, hud);
                        break;
                    case Change.IntroFlips:
                        intro.CurrentState = "PlanetIntro";
                        intro.CurrentNormalizedTime = 0.02f;
                        HudOpacity.Frame(hud);
                        break;
                    case Change.WriterStarts:
                        driven = true;
                        if (layer != null)
                            layer.Write();
                        else
                            mirror.Write();
                        break;
                    case Change.WriterStops:
                        driven = false;
                        if (layer != null)
                            layer.Stop();
                        else
                            mirror.Stop();
                        break;
                    case Change.HudStarts:
                        HudOpacity.Started(hud);
                        break;
                    default:
                        // HudOpacity.Uninstall: m back to 1, then nothing named any more.
                        HudOpacity.Set(HudOpacity.Max, hud);
                        HudOpacity.Carriers = null;
                        break;
                }
                if (hold == Hold.CapturedAfter)
                {
                    HudSuppressionRegistry.Suppress(group, holder, carried, 0.5f);
                    held = true;
                    state &= HudSuppressionRegistry.IsSuppressed(group);
                }
            }

            if (driven)
            {
                if (layer != null)
                    layer.Write();
                else
                    mirror.Write();
            }

            int slot = frame * Slots;
            frames[slot] = group.alpha;
            frames[slot + 1] = HudSuppressionRegistry.TryGetHandBackAlpha(group, out float back) ? back : float.NaN;
            frames[slot + 2] = HudSuppressionRegistry.TryGetSnapshotAlpha(group, out float saved) ? saved : float.NaN;
            frames[slot + 3] = stock ? element.targetAlpha : float.NaN;
            frames[slot + 4] = layer != null ? layer.Eased : float.NaN;
        }

        state &= !HudSuppressionRegistry.IsSuppressed(group) && !HudSuppressionRegistry.IsFadingIn(group);
        return frames;
    }

    // The group's state on the change's frame, before the change.
    private static bool InState(CanvasGroup group, Hold hold)
    {
        bool suppressed = HudSuppressionRegistry.IsSuppressed(group);
        bool fadingIn = HudSuppressionRegistry.IsFadingIn(group);
        switch (hold)
        {
            case Hold.Held:
                return suppressed && group.alpha == 0f && !fadingIn;
            case Hold.FadingOut:
                return suppressed && group.alpha > 0f;
            case Hold.Restoring:
                return !suppressed && fadingIn;
            default:
                return !suppressed && !fadingIn;
        }
    }

    // Whether every slot of every frame is the factor (before before the change's frame, after from it on) x the m == 1
    // run's, both absent where one is; first names the first that is not.
    private static bool ScaledFrames(float[] run, float[] twin, int at, float before, float after, out string first)
    {
        for (int i = 0; i < twin.Length; i++)
        {
            int frame = i / Slots;
            float expected = (frame < at ? before : after) * twin[i];
            bool same = float.IsNaN(twin[i]) ? float.IsNaN(run[i]) : Near(run[i], expected);
            if (!same)
            {
                first = $"frame {frame} {SlotNames[i % Slots]}: {run[i]}, expected {expected}";
                return false;
            }
        }
        first = "every frame";
        return true;
    }

    private static string Describe(Subject subject, Change change, Hold hold)
    {
        string group;
        switch (subject)
        {
            case Subject.Stock: group = "PlayerInfo's stock group (Monitor Takeover's group-only hold)"; break;
            case Subject.StockCarried: group = "PlayerInfo's stock group (a prefab theme's hold carrying the element)"; break;
            case Subject.Layer: group = $"a prefab layer (intent {Settled})"; break;
            default: group = "a plate mirror of PlayerInfo's group"; break;
        }

        string what;
        switch (change)
        {
            case Change.MChanges: what = "m 0.5 -> 0.2"; break;
            case Change.IntroFlips: what = "at m = 0.5 the planet intro starts in PlayerInfo's group"; break;
            case Change.WriterStarts: what = "at m = 0.2 its writer starts"; break;
            case Change.WriterStops: what = "at m = 0.2 its writer stops"; break;
            case Change.HudStarts: what = "at m = 0.2 its HUD starts"; break;
            default: what = "at m = 0.5 the teardown"; break;
        }

        string when;
        switch (hold)
        {
            case Hold.Free: when = "free"; break;
            case Hold.Held: when = "held and settled at 0"; break;
            case Hold.FadingOut: when = "10 frames into a timed fade-out"; break;
            case Hold.Restoring: when = $"{RestorationLead} frames into a timed restoration"; break;
            default: when = "captured later on the same frame"; break;
        }

        return $"{group}, {what} while {when}";
    }
}
