using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 C2: the pickup pulse and the scan fade on objects other mods clone, and the pickup flash on a text that
    /// carries our vertex ink. <c>HudPulseDriver</c> and <c>ScanNodeFadeDriver</c> are MonoBehaviours and cannot be
    /// constructed headless, so these rows drive the engine-free code both call (<see cref="StockInkCopyGuard.Acts"/>,
    /// <see cref="HudFeedbackCurve.WritesFlashColor"/>, <see cref="HudFeedbackCurve.ColorStep"/>, <see cref="HudPulseState"/>
    /// with its <see cref="HudPulseState.RetireColor"/>, and the ink's hook order
    /// <see cref="StockRoleInk.HookAfterFlashRetire{TText,TInk}"/>) with a small model of the drivers' lifecycle around
    /// them; the in-game result is human verification.
    /// </summary>
    internal static class HudFeedbackCopyRows
    {
        private static readonly Vector3 BaseScale = new Vector3(1f, 1f, 1f);
        private static readonly Color Stock = new Color(0.4f, 0.5f, 0.6f, 1f);
        private static readonly Color Flash = new Color(1f, 0.5f, 0.1f, 1f);

        // The weight text's colors as its Animator writes them: a light load (the stock color above), then a heavy one.
        private static readonly Color Light = Stock;
        private static readonly Color Heavy = new Color(0.9f, 0.25f, 0.15f, 1f);

        internal static void Run(Action<bool, string> assert)
        {
            ACopiedDriverIsInert(assert);
            AnOriginalDriverStillRuns(assert);
            TheFlashSkipsAnInkedTextButNotTheScale(assert);
            TheFlashStillWritesOnAnUninkedText(assert);
            ARetireRestoresTheCurrentPulsesBase(assert);
            ARetireKeepsAnAnimatorWrite(assert);
            TheInkHookRetiresTheFlashBeforeItHooks(assert);
        }

        // The drivers' Awake and entry points as HudPulseDriver and ScanNodeFadeDriver run them. A static flag is set
        // only around this plugin's own AddComponent; the private marker is set after it. Instantiate copies serialized
        // data only, so a copy has neither.
        private sealed class Driver
        {
            internal bool Original;
            internal bool Destroyed;
            internal int Writes;
            internal bool GroupAdded;

            internal static Driver Attach()
            {
                var driver = new Driver();
                driver.Awake(attaching: true);
                driver.Original = true;
                return driver;
            }

            internal Driver Instantiate() => new Driver();

            internal void Awake(bool attaching)
            {
                if (!StockInkCopyGuard.Acts(attaching, Original))
                {
                    Destroyed = true;
                    return;
                }

                GroupAdded = true;
            }

            // OnEnable, LateUpdate, Update, Stop and Restart all begin with this.
            internal void EntryPoint(bool attaching = false)
            {
                if (StockInkCopyGuard.Acts(attaching, Original))
                    Writes++;
            }
        }

        private static void ACopiedDriverIsInert(Action<bool, string> assert)
        {
            Driver original = Driver.Attach();
            Driver activeClone = original.Instantiate();
            activeClone.Awake(attaching: false);
            activeClone.EntryPoint();
            assert(activeClone.Destroyed && !activeClone.GroupAdded && activeClone.Writes == 0,
                "C2-FB1: a copy of the fade or pulse driver (ScanTweaks' scan element, GeneralImprovements' weight counter) "
                + "removes itself in Awake without touching the clone, and does nothing until then.");

            Driver inactiveClone = original.Instantiate();
            inactiveClone.EntryPoint();
            inactiveClone.EntryPoint();
            assert(inactiveClone.Writes == 0 && !StockInkCopyGuard.Acts(false, inactiveClone.Original),
                "C2-FB1: a copy on an inactive clone, whose Awake has not run yet, must not act.");

            // A copy another mod makes while it pulses is still a copy: only the private marker tells it apart.
            Driver whilePulsing = original.Instantiate();
            whilePulsing.Awake(attaching: false);
            assert(whilePulsing.Destroyed && original.Writes == 0 && !original.Destroyed,
                "C2-FB1: destroying a copy must leave the original's driver alone.");
        }

        private static void AnOriginalDriverStillRuns(Action<bool, string> assert)
        {
            Driver original = Driver.Attach();
            original.EntryPoint();
            original.EntryPoint();
            assert(!original.Destroyed && original.GroupAdded && original.Writes == 2,
                "C2-FB2: a driver this plugin attached must keep fading and pulsing.");

            // On an active object OnEnable runs inside AddComponent, before the marker is set: the static flag admits it.
            var attaching = new Driver();
            attaching.EntryPoint(attaching: true);
            assert(attaching.Writes == 1, "C2-FB2: an original's OnEnable inside the attach must act, so the first fade starts.");
        }

        // The pulse as HudPulseDriver writes it: the scale always, the flash color only where the decision admits it.
        private static (Vector3 Scale, Color Color) PulsePeak(bool themeAllowsFlash, bool carriesInk)
        {
            var pulse = new HudPulseState();
            Vector3 scale = BaseScale;
            Color color = Stock;
            pulse.Begin(scale, color, HudFeedbackCurve.WeightBump, HudFeedbackCurve.WeightDuration, Flash, 0f);
            pulse.Step(scale, color, HudFeedbackCurve.WeightDuration * 0.5f, out Vector3 newScale, out Color newColor);
            scale = newScale;
            if (HudFeedbackCurve.WritesFlashColor(themeAllowsFlash, carriesInk))
                color = newColor;
            return (scale, color);
        }

        private static bool Same(Color a, Color b) => a.r.Equals(b.r) && a.g.Equals(b.g) && a.b.Equals(b.b) && a.a.Equals(b.a);

        private static void TheFlashSkipsAnInkedTextButNotTheScale(Action<bool, string> assert)
        {
            var (scale, color) = PulsePeak(themeAllowsFlash: true, carriesInk: true);
            assert(Same(color, Stock),
                "C2-B8: the pickup flash must never write Graphic.color on a text that carries our vertex ink "
                + "(the weight counter under a tint preset).");
            assert(scale.x > 1f && Math.Abs(scale.x - (1f + HudFeedbackCurve.WeightBump)) < 0.0001f,
                "C2-B8: the scale pulse stays on an inked text.");
        }

        private static void TheFlashStillWritesOnAnUninkedText(Action<bool, string> assert)
        {
            var (scale, color) = PulsePeak(themeAllowsFlash: true, carriesInk: false);
            assert(!Same(color, Stock) && Math.Abs(scale.x - (1f + HudFeedbackCurve.WeightBump)) < 0.0001f,
                "C2-B8: an un-inked text (the scrap box's value text) still flashes and pulses.");

            var (scaleOff, colorOff) = PulsePeak(themeAllowsFlash: false, carriesInk: false);
            assert(Same(colorOff, Stock) && scaleOff.x > 1f,
                "C2-B8: where the theme allows no color flash (Vanilla preset) the color stays stock, the scale pulses.");

            assert(HudFeedbackCurve.WritesFlashColor(true, false) && !HudFeedbackCurve.WritesFlashColor(true, true)
                && !HudFeedbackCurve.WritesFlashColor(false, false) && !HudFeedbackCurve.WritesFlashColor(false, true),
                "C2-B8: the flash color is written only when the theme allows it and the text carries no ink.");
        }

        // HudPulseDriver's color half, transcribed field for field: Update (RetireFlash before the step, then Write), Stop,
        // RetireColorIfBlocked (the theme event) and RetireFlashBeforeInk (the ink's hook). Real: HudPulseState (Begin,
        // Step, Cancel, RetireColor), HudFeedbackCurve.ColorStep and WritesFlashColor, and StockRoleInk.HookAfterFlashRetire
        // over a registry of StockRoleTextInk's kind (instance id -> ink), whose entry is what IsHooked reads. Modelled: the
        // MonoBehaviour around them, Graphic.color, HudFeedback.MayFlashColor, the Animator's writes and the event order.
        private sealed class PulseModel
        {
            private const int TextId = 1;
            private readonly Dictionary<int, object> _hooked = new Dictionary<int, object>();
            private readonly List<Color> _writes = new List<Color>();
            private HudPulseState _state;
            private bool _colorWritten;

            internal PulseModel(Color color)
            {
                GraphicColor = color;
            }

            internal Color GraphicColor { get; private set; }

            // HudFeedback.MayFlashColor: true under Hairline and under Vanilla with a tint preset, false on the Vanilla preset.
            internal bool MayFlash { get; set; } = true;

            internal int WritesWhileHooked { get; private set; }

            internal int Writes => _writes.Count;

            internal bool Hooked => _hooked.ContainsKey(TextId);

            internal bool ColorWritten => _colorWritten;

            internal bool Active => _state.Active;

            // True when every color the driver wrote from write number from on is color.
            internal bool OnlyWrote(int from, Color color)
            {
                for (int i = from; i < _writes.Count; i++)
                {
                    if (!Same(_writes[i], color))
                        return false;
                }

                return true;
            }

            // The weight text's Animator writing the carried load's color (not a driver write).
            internal void Animator(Color color) => GraphicColor = color;

            // Play -> Restart.
            internal void Begin(float now) =>
                _state.Begin(BaseScale, GraphicColor, HudFeedbackCurve.WeightBump, HudFeedbackCurve.WeightDuration, Flash, now);

            // Update with the feedback on; a driver whose pulse has ended is disabled.
            internal void Frame(float now)
            {
                if (!_state.Active)
                    return;

                RetireFlash(MayFlash);
                _state.Step(BaseScale, GraphicColor, now, out _, out Color color);
                Write(color);
            }

            // The feedback turned off (Update -> Stop) or teardown (HudFeedback.Shutdown).
            internal void Stop()
            {
                RetireFlash(MayFlash);
                if (_state.Cancel(BaseScale, GraphicColor, out _, out Color color))
                    Write(color);
            }

            // HudFeedback.RestoreColorFlashes -> RetireColorIfBlocked.
            internal void ThemeEvent() => RetireFlash(MayFlash);

            // VanillaUiThemePolish.EnsureTextInk -> StockRoleTextInk.Hook: the real hook order around the driver's retire.
            internal void HookInk() =>
                StockRoleInk.HookAfterFlashRetire(_hooked, TextId, (object)"ink", this, model => model.RetireFlashBeforeInk());

            // An ink entered with no retire before it, which no path does: what the driver then does on its own.
            internal void HookInkWithoutRetire() => _hooked[TextId] = "ink";

            // HudFeedback.RetireFlashBeforeInk -> HudPulseDriver.RetireFlashBeforeInk.
            private void RetireFlashBeforeInk() => RetireFlash(false);

            private void RetireFlash(bool themeAllowsFlash)
            {
                if (!_colorWritten)
                    return;

                switch (HudFeedbackCurve.ColorStep(themeAllowsFlash, Hooked, true))
                {
                    case PulseColorStep.RetireToBase:
                        _colorWritten = false;
                        if (_state.RetireColor(GraphicColor, out Color color))
                            SetColor(color);
                        break;
                    case PulseColorStep.None:
                        _colorWritten = false;
                        break;
                }
            }

            private void Write(Color color)
            {
                if (!HudFeedbackCurve.WritesFlashColor(MayFlash, Hooked))
                    return;
                SetColor(color);
                _colorWritten = _state.Active;
            }

            private void SetColor(Color color)
            {
                GraphicColor = color;
                _writes.Add(color);
                if (Hooked)
                    WritesWhileHooked++;
            }
        }

        // How a pulse's written flash comes off, or ends.
        private enum RetirePath
        {
            // Hairline -> Vanilla with a tint preset: the recolor's handler hooks the weight text's ink, whose hook takes
            // the flash off; the feedback's theme event and the frames then find nothing (flashes stay allowed).
            InkHook,
            // Hairline -> Vanilla with the Vanilla preset (flashes withdrawn, no ink): the feedback's theme event first.
            ThemeEvent,
            // The same block met first by the pulse's next frame (the driver's own check), the event after it.
            NextFrame,
            // The feedback turned off mid-pulse (Update -> Stop), flashes still allowed: Cancel's base is written.
            Stop,
            // Teardown (HudFeedback.Shutdown -> Stop) as flashes are withdrawn, before the event reached the driver.
            StopAsWithdrawn,
            // Nothing blocks the flash: the pulse runs to its own end.
            OwnEnd,
        }

        private static readonly RetirePath[] Paths =
        {
            RetirePath.InkHook, RetirePath.ThemeEvent, RetirePath.NextFrame, RetirePath.Stop, RetirePath.StopAsWithdrawn,
            RetirePath.OwnEnd,
        };

        private static string Describe(RetirePath path)
        {
            switch (path)
            {
                case RetirePath.InkHook: return "ink hook";
                case RetirePath.ThemeEvent: return "theme event first";
                case RetirePath.NextFrame: return "next frame first";
                case RetirePath.Stop: return "Stop";
                case RetirePath.StopAsWithdrawn: return "Stop as flashes are withdrawn";
                default: return "own end";
            }
        }

        // Offsets from a pulse's start: the frames that write its flash, one more over an Animator write, the frame that
        // meets a block first, and the frames that run it out (0.23 is past WeightDuration).
        private static readonly float[] FlashFrames = { 0.02f, 0.05f };
        private const float FlashAgainFrame = 0.055f;
        private const float BlockFrame = 0.06f;
        private static readonly float[] LaterFrames = { 0.10f, 0.15f, 0.20f, 0.23f, 0.30f };

        private static void Flashes(PulseModel model, float start)
        {
            for (int i = 0; i < FlashFrames.Length; i++)
                model.Frame(start + FlashFrames[i]);
        }

        private static void RunOut(PulseModel model, float start)
        {
            for (int i = 0; i < LaterFrames.Length; i++)
                model.Frame(start + LaterFrames[i]);
        }

        // The path's block and handlers, in their order, on the pulse that began at start.
        private static void Retire(PulseModel model, RetirePath path, float start)
        {
            switch (path)
            {
                case RetirePath.InkHook:
                    model.HookInk();
                    model.ThemeEvent();
                    break;
                case RetirePath.ThemeEvent:
                    model.MayFlash = false;
                    model.ThemeEvent();
                    break;
                case RetirePath.NextFrame:
                    model.MayFlash = false;
                    model.Frame(start + BlockFrame);
                    model.ThemeEvent();
                    break;
                case RetirePath.Stop:
                    model.Stop();
                    break;
                case RetirePath.StopAsWithdrawn:
                    model.MayFlash = false;
                    model.Stop();
                    break;
            }
        }

        private static string Show(Color color) => "(" + color.r + ", " + color.g + ", " + color.b + ", " + color.a + ")";

        // C2-B8-BASELINE (a, c): the weight text pulses on a light load, the load grows (its Animator writes the heavy
        // color) and a second pickup pulses over it. On every path the flash comes off to the heavy color, the second
        // pulse's base, never the light one (the driver's old first-use snapshot, captured on the first pulse).
        private static void ARetireRestoresTheCurrentPulsesBase(Action<bool, string> assert)
        {
            const float second = 1f;
            foreach (RetirePath path in Paths)
            {
                string row = "C2-B8-BASELINE: " + Describe(path) + ": ";
                var model = new PulseModel(Light);
                model.Begin(0f);
                Flashes(model, 0f);
                RunOut(model, 0f);
                assert(!model.Active && Same(model.GraphicColor, Light),
                    row + "the first pulse must end on the light load's color (got " + Show(model.GraphicColor) + ").");

                model.Animator(Heavy);
                model.Begin(second);
                Flashes(model, second);
                assert(model.ColorWritten && !Same(model.GraphicColor, Heavy) && !Same(model.GraphicColor, Light),
                    row + "the second pulse must have written its flash.");

                Retire(model, path, second);
                if (path != RetirePath.OwnEnd)
                    assert(Same(model.GraphicColor, Heavy),
                        row + "the flash must come off to the second pulse's base (the heavy load's color), not the first's (got "
                        + Show(model.GraphicColor) + ").");

                RunOut(model, second);
                assert(!model.Active && !model.ColorWritten && Same(model.GraphicColor, Heavy),
                    row + "the second pulse must end on the heavy load's color (got " + Show(model.GraphicColor) + ").");
            }
        }

        // C2-B8-EXTERNAL (b, c): mid-pulse the Animator writes the color of a load that changed, over the flash. On every
        // path the retire keeps that write and the pulse adopts it as its base, never replaying the light color from
        // before it. The ink hook and theme withdrawal write nothing, not even that color again. Then with the pulse
        // flashing once more over the adopted color before the block: the retire writes that color back.
        private static void ARetireKeepsAnAnimatorWrite(Action<bool, string> assert)
        {
            foreach (RetirePath path in Paths)
            {
                for (int again = 0; again < 2; again++)
                {
                    string row = "C2-B8-EXTERNAL: " + Describe(path) + (again == 1 ? ", flashed over it again" : "") + ": ";
                    var model = new PulseModel(Light);
                    model.Begin(0f);
                    Flashes(model, 0f);
                    model.Animator(Heavy);
                    if (again == 1)
                    {
                        model.Frame(FlashAgainFrame);
                        assert(model.ColorWritten && !Same(model.GraphicColor, Heavy),
                            row + "the pulse must have flashed over the Animator's color.");
                    }

                    bool mustNotWrite = again == 0 && (path == RetirePath.InkHook || path == RetirePath.ThemeEvent
                        || path == RetirePath.NextFrame || path == RetirePath.StopAsWithdrawn);
                    int mark = model.Writes;
                    Retire(model, path, 0f);
                    if (path != RetirePath.OwnEnd)
                        assert(Same(model.GraphicColor, Heavy) && model.OnlyWrote(mark, Heavy),
                            row + "the retire must keep the Animator's color, never replay the one from before it (got "
                            + Show(model.GraphicColor) + ").");
                    if (mustNotWrite)
                        assert(model.Writes == mark,
                            row + "retiring an Animator-replaced flash must add zero Graphic.color writes (got "
                            + (model.Writes - mark) + ").");

                    RunOut(model, 0f);
                    assert(!model.Active && Same(model.GraphicColor, Heavy)
                        && (path == RetirePath.OwnEnd || model.OnlyWrote(mark, Heavy)),
                        row + "the pulse must end on the Animator's color, with no write of an older one (got "
                        + Show(model.GraphicColor) + ").");
                    if (mustNotWrite)
                        assert(model.Writes == mark,
                            row + "after retiring an Animator-replaced flash the remaining pulse must add zero Graphic.color writes (got "
                            + (model.Writes - mark) + ").");
                }
            }
        }

        // C2-B8-INKORDER (d): Hairline -> Vanilla with a tint preset mid-pulse. The weight text's ink goes on through the
        // real StockRoleInk.HookAfterFlashRetire, which runs the driver's retire before the registry entry IsHooked reads:
        // the flash is off Graphic.color (one write, the base) by the time the text counts as hooked, whichever theme
        // handler runs first, and with a frame between the switch and a later HUD pass that hooks. From then on no
        // Graphic.color write happens while the text is hooked: frames, the theme event, Stop.
        private static void TheInkHookRetiresTheFlashBeforeItHooks(Action<bool, string> assert)
        {
            string[] orders = { "the recolor's handler first", "the feedback's handler first", "a frame before the hook" };
            for (int order = 0; order < orders.Length; order++)
            {
                string row = "C2-B8-INKORDER: " + orders[order] + ": ";
                var model = new PulseModel(Light);
                model.Begin(0f);
                Flashes(model, 0f);
                if (order == 1)
                    model.ThemeEvent(); // flashes still allowed and no ink yet: nothing to do
                else if (order == 2)
                    model.Frame(BlockFrame); // still no ink: the frame writes the flash
                assert(model.ColorWritten && !Same(model.GraphicColor, Light),
                    row + "the pulse must have written its flash before the ink.");

                int before = model.Writes;
                model.HookInk();
                assert(model.Hooked && !model.ColorWritten && Same(model.GraphicColor, Light) && model.Writes == before + 1,
                    row + "the flash must be off Graphic.color, in one write of the base, before the text counts as hooked (got "
                    + Show(model.GraphicColor) + ", " + (model.Writes - before) + " writes).");

                if (order == 0)
                    model.ThemeEvent();
                RunOut(model, 0f);
                model.Stop();
                assert(model.WritesWhileHooked == 0 && Same(model.GraphicColor, Light),
                    row + "no Graphic.color write may happen while the text is hooked (" + model.WritesWhileHooked + " writes).");
            }

            // A pulse that starts on an already hooked text writes no color at all, flash or retire, through to Stop.
            var hooked = new PulseModel(Light);
            hooked.HookInk();
            hooked.Begin(0f);
            Flashes(hooked, 0f);
            hooked.ThemeEvent();
            RunOut(hooked, 0f);
            hooked.Stop();
            assert(hooked.Writes == 0 && Same(hooked.GraphicColor, Light),
                "C2-B8-INKORDER: a pulse on an already hooked text must write no color (" + hooked.Writes + " writes).");

            // An ink entered with no retire before it, which no path does. The driver still writes nothing while the text
            // is hooked: not when the feedback's handler meets the switch to the Vanilla preset before the recolor unhooks,
            // nor on the frames with flashes allowed. The flash stays in Graphic.color until the Animator's next write.
            for (int frames = 0; frames < 2; frames++)
            {
                string row = "C2-B8-INKORDER: hooked without the retire, " + (frames == 1 ? "frames" : "theme event") + ": ";
                var unretired = new PulseModel(Light);
                unretired.Begin(0f);
                Flashes(unretired, 0f);
                Color leftover = unretired.GraphicColor;
                unretired.HookInkWithoutRetire();
                if (frames == 1)
                {
                    RunOut(unretired, 0f);
                }
                else
                {
                    unretired.MayFlash = false;
                    unretired.ThemeEvent();
                }

                unretired.Stop();
                assert(unretired.WritesWhileHooked == 0 && Same(unretired.GraphicColor, leftover),
                    row + "no Graphic.color write may happen while the text is hooked (" + unretired.WritesWhileHooked
                    + " writes); the flash waits for the Animator.");
            }
        }
    }
}
