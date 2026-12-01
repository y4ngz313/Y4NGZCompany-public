using System;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The helmet's motion (<see cref="HelmetMotionModel"/>, and its trail of a turn, <see cref="HelmetLookModel"/>),
    /// driven with timed camera turns, steps, landings and the calm at 30, 60 and 144 fps, every screen point projected
    /// exactly here (px of a 1440 px tall screen, 16:9, vertical field of view 66 degrees, Helmet Sway 1 unless a row says
    /// otherwise). Helmet Sway scales all of it and 0 holds it still; a turn trails in proportion from the slowest turn,
    /// never past 14 px held and never with a roll; standing breathes a little; the step bob shows, keeps the text readable
    /// and eases out; a landing dips and settles; the frame rate does not change the motion; nothing jumps; the calm eases the
    /// helmet to rest and back; a hitch, a jump and a reset read as no turn.
    /// </summary>
    internal static class HelmetLookRows
    {
        private const double ScreenPx = 1440.0;
        private const float RestFov = 66f;
        private const float StockAspect = 16f / 9f;
        private const float WideFov = 67f;
        private const float WideAspect = 2560f / 1080f;
        private const double BrowY = 0.5 - 90.0 / 1440.0; // the brow's centre, (1280, 90) of 2560 x 1440: frame heights up
        private const double Walk = 4.6; // m/s
        private const double Sprint = 10.35;
        private const double SettledPx = 0.5;
        // Bounds, each from the measured value the row's message prints.
        private const double SwayPx = 1e-6; // sway 2 against twice sway 1
        private const double HeldTolerancePx = 0.1; // a held turn against 1.4, 6.5 and 12.7 px
        private const double TrailCapPx = 14.0;
        private const double StretchPx = 0.1; // the exact projection past the trail's own corner measure, a wide screen's far corner
        private const double SwingPx = 2.0; // a flick's swing past rest
        private const double FlickSettleSeconds = 0.5;
        private const double StandMinPx = 1.0;
        private const double StandMaxPx = 2.5;
        private const double WalkLowPx = 3.5; // the walk's measured 4.11 px less 15 %: the bob shows
        private const double WalkCentrePx = 4.2;
        private const double SprintCentrePx = 5.4;
        private const double BobKeep = 0.75; // the stride's share one frame after it starts to ease out, at 30 fps or faster
        private const double BobGonePx = 0.05; // the stride's share 1 s later
        private const double LandLowPx = 13.5;
        private const double LandHighPx = 14.5;
        private const double LandSettleSeconds = 1.0;
        private const double CapTolerance = 0.01; // the 30 m/s dip's peak against 1.5 times the 13 m/s dip's
        private const double FpsPeakPx = 0.3;
        private const double FpsInstantPx = 1.1;
        private const double FpsSteppingPx = 3.5;
        private const double JumpPx = 5.0; // a run's largest corner move in one frame at 60 fps: 4.92 px, a landing's first frame
        private const double EventJumpPx = 4.0; // the events' largest: 3.72 px, a 0.15 s hitch's frame stepping the trail 0.1 s
        private const double CalmSeconds = 0.6;
        private const double CalmSettleSeconds = 1.0;
        private const double CalmSnapPx = 0.05; // the settle once the calm has all but stilled it
        private static readonly double[] FrameRates = { 30.0, 60.0, 144.0 };
        private static readonly double[] HeldRates = { 30.0, 150.0, 450.0 };
        private static readonly double[] HeldPx = { 1.4, 6.5, 12.7 };

        internal static void Run(Action<bool, string> assert)
        {
            HelmetSwayScalesTheMotion(assert);
            ATurnTrailsInProportionAndStaysSmall(assert);
            ATurnAddsNoRoll(assert);
            StandingBreathesALittle(assert);
            TheStepBobKeepsTextReadable(assert);
            ALandingDipsAndSettles(assert);
            TheFrameRateDoesNotChangeTheMotion(assert);
            NothingJumps(assert);
            TheCalmEasesToRestAndBack(assert);
            CutsReadAsNoTurn(assert);
        }

        // ---------------------------------------------------------------- HLK-SWAY

        private static void HelmetSwayScalesTheMotion(Action<bool, string> assert)
        {
            foreach (double fps in FrameRates)
            {
                Frame[] none = Drive(Play(fps, 0f));
                Frame[] one = Drive(Play(fps, 1f));
                Frame[] two = Drive(Play(fps, 2f));
                bool still = true;
                double worst = 0;
                double peak = 0;
                for (int k = 0; k < one.Length; k++)
                {
                    still &= none[k].Yaw == 0 && none[k].Pitch == 0 && none[k].Roll == 0;
                    worst = Math.Max(worst, CornerStep(two[k], one[k].Times(2.0), RestFov, StockAspect));
                    peak = Math.Max(peak, WorstCorner(one[k], RestFov, StockAspect));
                }

                assert(still && worst <= SwayPx && peak > 10.0,
                    $"HLK-SWAY: at {fps} fps Helmet Sway 0 must hold the helmet exactly still through turns, a walk, a sprint and a landing, and Helmet Sway 2 must turn it twice Helmet Sway 1 (whose worst corner peaks above 10 px) every frame, within {SwayPx} px at the worst corner (got still {still}, peak {peak:F2} px, worst {worst:E2} px).");
            }
        }

        // ---------------------------------------------------------------- HLK-TRAIL

        private static void ATurnTrailsInProportionAndStaysSmall(Action<bool, string> assert)
        {
            foreach (double fps in FrameRates)
            {
                // Held turns: the worst corner once the helmet has long settled on the turn, the look alone (no breath).
                var held = new double[HeldRates.Length];
                bool heldOk = true;
                for (int i = 0; i < HeldRates.Length; i++)
                {
                    held[i] = WorstCorner(Held(fps, HeldRates[i], 0.0, RestFov, StockAspect), RestFov, StockAspect);
                    heldOk &= Math.Abs(held[i] - HeldPx[i]) <= HeldTolerancePx;
                }

                // No held turn passes 14 px, on both screens: yaw and pitch held 3 s, slow to fast; either diagonal held
                // while the camera's pitch sweeps from -70 to +70 degrees or back, as fast as that sweep lets it settle. The
                // trail aims in its own (first-order) measure of the worst corner; the exact projection stretches the far
                // corners of a wide screen a little past it.
                double cap = 0;
                double projected = 0;
                string capAt = "";
                foreach ((float fov, float aspect) in new[] { (RestFov, StockAspect), (WideFov, WideAspect) })
                {
                    var turns = new (string Name, Frame Held)[]
                    {
                        ("yaw 1000 deg/s", Held(fps, 1000.0, 0.0, fov, aspect)), ("yaw 700 deg/s", Held(fps, 700.0, 0.0, fov, aspect)),
                        ("pitch 1000 deg/s", Held(fps, 0.0, 1000.0, fov, aspect)), ("pitch 700 deg/s", Held(fps, 0.0, 700.0, fov, aspect)),
                        ("rising diagonal 280 deg/s", HeldDiagonal(fps, 280.0, true, fov, aspect)),
                        ("falling diagonal 280 deg/s", HeldDiagonal(fps, 280.0, false, fov, aspect)),
                        ("rising diagonal 150 deg/s", HeldDiagonal(fps, 150.0, true, fov, aspect)),
                        ("falling diagonal 150 deg/s", HeldDiagonal(fps, 150.0, false, fov, aspect)),
                    };
                    foreach ((string name, Frame turn) in turns)
                    {
                        double corner = HelmetLookModel.CornerHeights(turn.Yaw * Math.PI / 180.0, turn.Pitch * Math.PI / 180.0, fov, aspect)
                            * ScreenPx;
                        projected = Math.Max(projected, WorstCorner(turn, fov, aspect));
                        if (corner > cap)
                        {
                            cap = corner;
                            capAt = $"{name} at fov {fov}";
                        }
                    }
                }

                // A 450 deg/s, 0.2 s flick, the look alone: its peak and its swing past rest (the helmet's yaw the other way).
                var look = new Script { Fps = fps, Seconds = 2.5, Yaw = Pulses((1.0, 450.0, 90.0)) };
                double peak = 0;
                double swing = 0;
                foreach (Frame f in DriveLook(look))
                {
                    double corner = WorstCorner(f, RestFov, StockAspect);
                    peak = Math.Max(peak, corner);
                    if (f.Yaw > 0)
                        swing = Math.Max(swing, corner);
                }

                // The same flick standing (the breath on) against the run without it: within 0.5 px by 0.5 s after it ends.
                Frame[] flick = Drive(new Script { Fps = fps, Seconds = 3.0, Yaw = Pulses((1.0, 450.0, 90.0)) });
                Frame[] calm = Drive(new Script { Fps = fps, Seconds = 3.0 });
                double settled = SettledAfter(flick, calm, 1.2, RestFov, StockAspect);

                assert(heldOk && cap <= TrailCapPx && projected <= TrailCapPx + StretchPx && peak < TrailCapPx && swing < SwingPx
                        && settled <= FlickSettleSeconds,
                    $"HLK-TRAIL: at {fps} fps a held turn of 30, 150 and 450 deg/s must move the worst corner 1.4, 6.5 and 12.7 px within {HeldTolerancePx} px, no held turn (yaw or pitch to 1000 deg/s, either diagonal to 280 deg/s, 16:9 at fov 66 or 2560x1080 at fov 67) may pass {TrailCapPx} px in the trail's own measure of the worst corner nor {TrailCapPx + StretchPx} px projected exactly, and a 450 deg/s 0.2 s flick must peak under {TrailCapPx} px without the breath, swing past rest under {SwingPx} px and be within {SettledPx} px of the run without it by {FlickSettleSeconds} s after it ends (got held {held[0]:F3}, {held[1]:F3} and {held[2]:F3} px, largest held {cap:F3} px, {capAt}, {projected:F3} px projected, flick peak {peak:F3} px, swing {swing:F3} px, settled in {settled:F3} s).");
            }
        }

        // ---------------------------------------------------------------- HLK-ROLL

        private static void ATurnAddsNoRoll(Action<bool, string> assert)
        {
            double side = 450.0 / Math.Sqrt(2.0);
            foreach (double fps in FrameRates)
            {
                bool flat = true;
                double moved = 0;
                foreach ((Func<double, double> yaw, Func<double, double> pitch) in new[]
                {
                    (Pulses((1.0, 450.0, 90.0)), Still),
                    (Still, Pulses((1.0, 400.0, 40.0))),
                    (Pulses((1.0, side, side * 0.2)), Pulses((1.0, side, side * 0.2))),
                    (Pulses((1.0, 150.0, 300.0)), Still),
                })
                {
                    foreach (Frame f in Drive(new Script { Fps = fps, Seconds = 4.0, Yaw = yaw, Pitch = pitch }))
                    {
                        flat &= f.Roll == 0;
                        moved = Math.Max(moved, WorstCorner(f, RestFov, StockAspect));
                    }
                }

                assert(flat && moved > 10.0,
                    $"HLK-ROLL: at {fps} fps standing and turning (a yaw, a pitch and a diagonal flick, a held 150 deg/s yaw) must never roll the helmet while it trails the turns past 10 px (got roll exactly 0 {flat}, worst corner {moved:F2} px).");
            }
        }

        // ---------------------------------------------------------------- HLK-STAND

        private static void StandingBreathesALittle(Action<bool, string> assert)
        {
            foreach (double fps in FrameRates)
            {
                double peak = 0;
                foreach (Frame f in Drive(new Script { Fps = fps, Seconds = 10.0 }))
                    peak = Math.Max(peak, PointMove(f, default, 0.0, BrowY, RestFov));

                assert(peak >= StandMinPx && peak <= StandMaxPx,
                    $"HLK-STAND: at {fps} fps over 10 s standing the brow's centre (1280, 90) must travel at least {StandMinPx} px and never more than {StandMaxPx} px from rest (got {peak:F3} px).");
            }
        }

        // ---------------------------------------------------------------- HLK-BOB

        private static void TheStepBobKeepsTextReadable(Action<bool, string> assert)
        {
            foreach (double fps in FrameRates)
            {
                double walk = 0;
                double sprint = 0;
                Frame[] walking = Drive(new Script { Fps = fps, Seconds = 20.0, Speed = Steps((0.0, Walk)) });
                Frame[] sprinting = Drive(new Script { Fps = fps, Seconds = 20.0, Speed = Steps((0.0, Sprint)) });
                for (int k = 0; k < walking.Length; k++)
                {
                    if (walking[k].Time < 1.0)
                        continue;
                    walk = Math.Max(walk, PointMove(walking[k], default, 0.0, 0.0, RestFov));
                    sprint = Math.Max(sprint, PointMove(sprinting[k], default, 0.0, 0.0, RestFov));
                }

                // Leaving the ground and slowing under 0.5 m/s, each where the stride's share (the walk against standing, at
                // the centre) is past 1 px: one frame later it keeps most of it, 1 s later almost none.
                Frame[] standing = Drive(new Script { Fps = fps, Seconds = 4.0 });
                walking = Drive(new Script { Fps = fps, Seconds = 4.0, Speed = Steps((0.0, Walk)) });
                int at = 0;
                while (at + 1 < walking.Length
                    && (walking[at].Time < 2.0 || PointMove(walking[at], standing[at], 0.0, 0.0, RestFov) < 1.0))
                    at++;
                bool found = at + 1 < walking.Length;
                bool eases = found;
                double kept = found ? 1 : 0;
                double gone = 0;
                if (found)
                {
                    double from = walking[at + 1].Time;
                    Frame[] air = Drive(new Script
                    {
                        Fps = fps, Seconds = 4.0, Speed = Steps((0.0, Walk)), Airborne = t => t >= from - 1e-9,
                    });
                    Frame[] slow = Drive(new Script { Fps = fps, Seconds = 4.0, Speed = Steps((0.0, Walk), (from, 0.4)) });
                    foreach (Frame[] run in new[] { air, slow })
                    {
                        double before = PointMove(run[at], standing[at], 0.0, 0.0, RestFov);
                        double after = PointMove(run[at + 1], standing[at + 1], 0.0, 0.0, RestFov);
                        kept = Math.Min(kept, after / before);
                        eases &= after >= BobKeep * before;
                        for (int k = at; k < run.Length; k++)
                        {
                            if (run[k].Time >= from + 1.0 - 1e-9)
                                gone = Math.Max(gone, PointMove(run[k], standing[k], 0.0, 0.0, RestFov));
                        }
                    }
                }

                assert(walk >= WalkLowPx && walk <= WalkCentrePx && sprint <= SprintCentrePx && eases && gone <= BobGonePx,
                    $"HLK-BOB: at {fps} fps walking at {Walk} m/s must move the screen centre {WalkLowPx} to {WalkCentrePx} px from rest and sprinting at {Sprint} m/s no more than {SprintCentrePx} px (the breath included), and the stride's share must pass 1 px between 2 s and 4 s of walking, where leaving the ground or slowing under 0.5 m/s must ease the bob out, never cut it: at least {BobKeep:P0} of that share one frame later and under {BobGonePx} px 1 s later (got walk {walk:F3} px, sprint {sprint:F3} px, past 1 px {found}, kept {kept:P1}, after 1 s {gone:F4} px).");
            }
        }

        // ---------------------------------------------------------------- HLK-LAND

        private static void ALandingDipsAndSettles(Action<bool, string> assert)
        {
            foreach (double fps in FrameRates)
            {
                Frame[] none = Drive(Landing(fps, 0f));
                Frame[] normal = Drive(Landing(fps, 13f));
                Frame[] soft = Drive(Landing(fps, 2.9f));
                Frame[] hard = Drive(Landing(fps, 30f));
                Frame[] capped = Drive(Landing(fps, 19.5f));
                double dip = 0;
                double hardDip = 0;
                double first = 0;
                bool softSame = true;
                bool capSame = true;
                for (int k = 0; k < none.Length; k++)
                {
                    double moved = PointMove(normal[k], none[k], 0.0, BrowY, RestFov);
                    dip = Math.Max(dip, moved);
                    hardDip = Math.Max(hardDip, PointMove(hard[k], none[k], 0.0, BrowY, RestFov));
                    if (first == 0 && moved > 0.1)
                        first = Place(normal[k], 0.0, BrowY, RestFov).Y - Place(none[k], 0.0, BrowY, RestFov).Y;
                    softSame &= soft[k].Yaw == none[k].Yaw && soft[k].Pitch == none[k].Pitch && soft[k].Roll == none[k].Roll;
                    capSame &= capped[k].Yaw == hard[k].Yaw && capped[k].Pitch == hard[k].Pitch && capped[k].Roll == hard[k].Roll;
                }
                double settled = SettledAfter(normal, none, 1.0, RestFov, StockAspect);
                double ratio = hardDip / dip;

                assert(dip >= LandLowPx && dip <= LandHighPx && first < 0 && settled <= LandSettleSeconds && softSame && capSame
                        && Math.Abs(ratio - 1.5) <= CapTolerance,
                    $"HLK-LAND: at {fps} fps a 13 m/s landing must dip the brow's centre {LandLowPx} to {LandHighPx} px, down first, and be within {SettledPx} px of the run without it by {LandSettleSeconds} s; 2.9 m/s must not dip at all; 30 m/s must dip exactly as 19.5 m/s, 1.5 times 13 m/s within {CapTolerance} (got dip {dip:F3} px, first move {-first * ScreenPx:F3} px down, settled in {settled:F3} s, 2.9 m/s unchanged {softSame}, 30 m/s as 19.5 m/s {capSame}, ratio {ratio:F4}).");
            }
        }

        // ---------------------------------------------------------------- HLK-FPS

        private static void TheFrameRateDoesNotChangeTheMotion(Action<bool, string> assert)
        {
            var runs = new Frame[FrameRates.Length][];
            for (int i = 0; i < FrameRates.Length; i++)
                runs[i] = Drive(Play(FrameRates[i], 1f));
            Frame[] reference = runs[Array.IndexOf(FrameRates, 60.0)];
            double peaks = 0;
            string worstPeak = "";
            foreach ((string name, double from, double to, bool brow) in new[]
            {
                ("standing travel", 0.0, 3.0, true), ("flick peak", 3.0, 4.0, false), ("walking amplitude", 7.5, 10.0, false),
                ("sprinting amplitude", 10.5, 13.0, false), ("landing peak", 13.75, 15.0, true),
            })
            {
                double at60 = Peak(reference, from, to, brow);
                for (int i = 0; i < FrameRates.Length; i++)
                {
                    double gap = Math.Abs(Peak(runs[i], from, to, brow) - at60);
                    if (gap > peaks)
                    {
                        peaks = gap;
                        worstPeak = $"{name} at {FrameRates[i]} fps";
                    }
                }
            }

            // Every shared instant, apart while stepping (7 s to the landing at 13.75 s). A frame takes the body's speed for its
            // whole length, so each change of pace sets the stride's phase ahead by up to a frame, most at 30 fps; a landing's
            // dip likewise starts with the frame it falls in.
            double instants = 0;
            double stepping = 0;
            string worstInstant = "";
            for (int i = 0; i < FrameRates.Length; i++)
            {
                int per = (int)Math.Round(FrameRates[i] / 6.0);
                for (int j = 0; j * per < runs[i].Length && j * 10 < reference.Length; j++)
                {
                    Frame at60 = reference[j * 10];
                    double gap = CornerStep(runs[i][j * per], at60, RestFov, StockAspect);
                    if (at60.Time >= 7.0 - 1e-9 && at60.Time < 13.75 - 1e-9)
                    {
                        stepping = Math.Max(stepping, gap);
                    }
                    else if (gap > instants)
                    {
                        instants = gap;
                        worstInstant = $"{FrameRates[i]} fps at {at60.Time:F2} s";
                    }
                }
            }

            assert(peaks <= FpsPeakPx && instants <= FpsInstantPx && stepping <= FpsSteppingPx,
                $"HLK-FPS: at 30 and 144 fps the standing travel, a flick's peak, the walking and sprinting amplitudes and a landing's peak must agree with 60 fps within {FpsPeakPx} px, and the poses at every shared instant (every 1/6 s) within {FpsInstantPx} px at the worst corner, {FpsSteppingPx} px while stepping (got largest peak gap {peaks:F3} px, {worstPeak}, largest instant gap {instants:F3} px, {worstInstant}, stepping {stepping:F3} px).");
        }

        // ---------------------------------------------------------------- HLK-JUMP

        private static void NothingJumps(Action<bool, string> assert)
        {
            Frame[] play = Drive(Play(60.0, 1f));
            double playStep = 0;
            double playAt = 0;
            for (int k = 1; k < play.Length; k++)
            {
                double step = CornerStep(play[k], play[k - 1], RestFov, StockAspect);
                if (step > playStep)
                {
                    playStep = step;
                    playAt = play[k].Time;
                }
            }

            // Standing and turning 150 deg/s from 0.5 s to 5.5 s: a 90 degree camera jump at 1.5 s, a 0.15 s hitch (frame
            // 150), three frames of no time (frames 210 to 212), a reset (frame 270); then crossing 0.5 m/s up at 6.5 s and
            // down at 7.5 s, and leaving the ground mid-stride at 9.7 s, landing at 10.2 s too slow to dip.
            Func<double, double> turning = Pulses((0.5, 150.0, 750.0));
            var events = new Script
            {
                Fps = 60.0, Seconds = 11.0,
                Yaw = t => turning(t) + (t >= 1.5 - 1e-9 ? 90.0 : 0.0),
                Speed = Steps((6.0, 0.3), (6.5, 0.7), (7.5, 0.3), (8.0, Walk)),
                Airborne = t => t >= 9.7 - 1e-9 && t < 10.2 - 1e-9,
                Landings = new[] { (10.2, 2.9f) },
                Dt = k => k == 150 ? 0.15f : k >= 210 && k <= 212 ? 0f : 1f / 60f,
                Reset = 270,
            };
            Frame[] run = Drive(events);
            var report = new System.Text.StringBuilder();
            bool smooth = true;
            foreach ((string name, int start) in new[]
            {
                ("jump", FrameAt(run, 1.5)), ("hitch", 150), ("no time", 210), ("reset", 271), ("0.5 m/s up", FrameAt(run, 6.5)),
                ("0.5 m/s down", FrameAt(run, 7.5)), ("airborne", FrameAt(run, 9.7)),
            })
            {
                double worst = 0;
                for (int k = start; k < Math.Min(start + 30, run.Length); k++)
                    worst = Math.Max(worst, CornerStep(run[k], run[k - 1], RestFov, StockAspect));
                smooth &= worst <= EventJumpPx;
                report.Append($" {name} {worst:F3} px,");
            }

            assert(playStep <= JumpPx && smooth,
                $"HLK-JUMP: at 60 fps the worst corner must never move more than {JumpPx} px in one frame over a run of turns, flicks, a walk, a sprint and a 13 m/s landing, nor more than {EventJumpPx} px in the half second from a 90 degree camera jump, a 0.15 s hitch, frames of no time, the frame after a reset mid-turn (the reset itself is a snap to rest), crossing 0.5 m/s up and down or leaving the ground mid-stride (got the run's largest {playStep:F3} px at {playAt:F2} s;{report.ToString().TrimEnd(',')}).");
        }

        // ---------------------------------------------------------------- HLK-CALM

        private static void TheCalmEasesToRestAndBack(Action<bool, string> assert)
        {
            foreach (double fps in FrameRates)
            {
                // Sprinting and turning 150 deg/s from 1 s, calm from 4 s with the inputs going on and a 13 m/s landing at
                // 4.3 s while it eases; then the same calm left at 4.2 s mid-ease, and left at 6 s once settled.
                Func<double, bool> always = t => t >= 4.0 - 1e-9;
                Frame[] calm = Drive(Calming(fps, always));
                Frame[] left = Drive(Calming(fps, t => t >= 4.0 - 1e-9 && t < 4.2 - 1e-9));
                Frame[] back = Drive(Calming(fps, t => t >= 4.0 - 1e-9 && t < 6.0 - 1e-9));
                Frame[] none = Drive(Calming(fps, Never));
                double step = 0;
                double late = 0;
                double settledAt = double.NaN;
                double snap = 0;
                bool held = true;
                for (int k = 1; k < calm.Length; k++)
                {
                    if (calm[k].Time < 4.0 - 1e-9)
                        continue;
                    // Per 1/60 s, so every frame rate reads against the 60 fps bound.
                    double move = Math.Max(CornerStep(calm[k], calm[k - 1], RestFov, StockAspect),
                        Math.Max(CornerStep(left[k], left[k - 1], RestFov, StockAspect), CornerStep(back[k], back[k - 1], RestFov, StockAspect)));
                    step = Math.Max(step, move * fps / 60.0);
                    if (calm[k].Time >= 4.0 + CalmSeconds - 1e-9)
                        late = Math.Max(late, WorstCorner(calm[k], RestFov, StockAspect));
                    if (double.IsNaN(settledAt) && calm[k].Resting)
                    {
                        settledAt = calm[k].Time - 4.0;
                        snap = CornerStep(calm[k], calm[k - 1], RestFov, StockAspect);
                    }
                    if (!double.IsNaN(settledAt))
                        held &= calm[k].Resting && calm[k].Yaw == 0 && calm[k].Pitch == 0 && calm[k].Roll == 0;
                }
                double returned = SettledAfter(left, none, 4.2, RestFov, StockAspect);
                double moving = Peak(back, 6.5, 7.0, false);

                assert(step <= JumpPx && late <= SettledPx && settledAt <= CalmSettleSeconds && snap <= CalmSnapPx && held
                        && returned <= CalmSeconds && moving > 5.0,
                    $"HLK-CALM: at {fps} fps the calm entered while sprinting and turning (a 13 m/s landing in it) must move the worst corner no more than {JumpPx} px per 1/60 s, be within {SettledPx} px of rest from {CalmSeconds} s on, settle by {CalmSettleSeconds} s with a snap under {CalmSnapPx} px and then hold exactly at rest; left mid-ease it must be back within {SettledPx} px of the run without it by {CalmSeconds} s, and left once settled the motion must start again (got largest move {step:F3} px, from {CalmSeconds} s {late:F3} px, settled after {settledAt:F3} s with {snap:F4} px, held {held}, back in {returned:F3} s, moving again {moving:F2} px).");
            }
        }

        // ---------------------------------------------------------------- HLK-CUT

        private static void CutsReadAsNoTurn(Action<bool, string> assert)
        {
            foreach (double fps in FrameRates)
            {
                float dt = (float)(1.0 / fps);
                int half = (int)Math.Round(fps * 0.5);

                // A 90 degree yaw jump, then a 90 degree pitch jump, each in one frame between still frames.
                var state = default(HelmetLookState);
                bool jumpStill = true;
                for (int k = 0; k < 4 * half; k++)
                {
                    float yaw = k < half ? 10f : 100f;
                    float pitch = k < 2 * half ? -45f : 45f;
                    HelmetLookModel.Step(ref state, yaw, pitch, dt, RestFov, StockAspect, 1f);
                    jumpStill &= state.Yaw == 0 && state.Pitch == 0;
                }

                // A 0.15 s frame that turned 35 degrees (233 deg/s if it counted), between still frames.
                state = default;
                bool hitchStill = true;
                for (int k = 0; k < 2 * half; k++)
                {
                    float yaw = k < half ? 10f : 45f;
                    HelmetLookModel.Step(ref state, yaw, 0f, k == half ? 0.15f : dt, RestFov, StockAspect, 1f);
                    hitchStill &= state.Yaw == 0 && state.Pitch == 0;
                }

                // A reset in the middle of a 300 deg/s turn with the camera at 20 degrees, within the cut of the reset state's
                // (0, 0), so only the missing sample reads it as no turn: its frame holds the helmet at rest.
                state = default;
                Func<double, double> turn = t => Wrap(300.0 * t - 130.0);
                for (int k = 0; k < half; k++)
                    HelmetLookModel.Step(ref state, (float)turn(k / fps), 0f, dt, RestFov, StockAspect, 1f);
                bool moving = state.Yaw < 0;
                state = default;
                HelmetLookModel.Step(ref state, (float)turn(half / fps), 0f, dt, RestFov, StockAspect, 1f);
                bool resetStill = state.Yaw == 0 && state.Pitch == 0;

                assert(jumpStill && hitchStill && moving && resetStill,
                    $"HLK-CUT: at {fps} fps a 90 degree jump in one frame, a 0.15 s hitch and a reset mid-turn at a camera yaw of 20 degrees must each read as no turn and leave the trail exactly at rest (got jump {jumpStill}, hitch {hitchStill}, turning before the reset {moving}, reset {resetStill}).");
            }
        }

        // ---------------------------------------------------------------- scripts

        private static readonly Func<double, double> Still = t => 0.0;
        private static readonly Func<double, bool> Never = t => false;

        // A run of play at fps: standing; a 450 deg/s yaw flick (3.0 to 3.2 s); a diagonal turn out and back (4.0 to 5.0 s);
        // a 400 deg/s pitch flick up and back (5.5 and 6.0 s); a walk (7 to 10 s); a sprint (10 to 13 s) with a 120 deg/s
        // turn (11.0 to 11.75 s); a jump from it (13.0 s) and a 13 m/s landing (13.75 s); standing again.
        private static Script Play(double fps, float sway) => new Script
        {
            Fps = fps, Seconds = 16.0, Sway = sway,
            Yaw = Pulses((3.0, 450.0, 90.0), (4.0, 100.0, 40.0), (4.6, -100.0, 40.0), (11.0, 120.0, 90.0)),
            Pitch = Pulses((4.0, 100.0, 40.0), (4.6, -100.0, 40.0), (5.5, 400.0, 40.0), (6.0, -400.0, 40.0)),
            Speed = Steps((7.0, Walk), (10.0, Sprint), (13.75, 0.0)),
            Airborne = t => t >= 13.0 - 1e-9 && t < 13.75 - 1e-9,
            Landings = new[] { (13.75, 13f) },
        };

        // Standing 3 s with a landing at 1 s (none for fallSpeed 0).
        private static Script Landing(double fps, float fallSpeed) => new Script
        {
            Fps = fps, Seconds = 3.0, Landings = fallSpeed > 0f ? new[] { (1.0, fallSpeed) } : NoLandings,
        };

        // Sprinting and turning 150 deg/s from 1 s, a 13 m/s landing at 4.3 s, calm while calm says so.
        private static Script Calming(double fps, Func<double, bool> calm) => new Script
        {
            Fps = fps, Seconds = 7.0, Calm = calm,
            Yaw = Pulses((1.0, 150.0, 900.0)),
            Speed = Steps((1.0, Sprint)),
            Landings = new[] { (4.3, 13f) },
        };

        private static readonly (double Time, float FallSpeed)[] NoLandings = Array.Empty<(double, float)>();

        // Turns at a rate (deg/s) from a start (s) until each has turned its degrees, summed.
        private static Func<double, double> Pulses(params (double Start, double Rate, double Degrees)[] pulses) => t =>
        {
            double angle = 0.0;
            foreach ((double start, double rate, double degrees) in pulses)
                angle += Math.Sign(rate) * Math.Min(Math.Abs(rate) * Math.Max(t - start, 0.0), degrees);
            return angle;
        };

        // A ground speed (m/s) set at each time (s), 0 before the first.
        private static Func<double, double> Steps(params (double From, double Speed)[] steps) => t =>
        {
            double speed = 0.0;
            foreach ((double from, double value) in steps)
            {
                if (t >= from - 1e-9)
                    speed = value;
            }
            return speed;
        };

        private sealed class Script
        {
            internal double Fps = 60.0;
            internal double Seconds;
            internal Func<double, double> Yaw = Still; // the camera, degrees
            internal Func<double, double> Pitch = Still;
            internal Func<double, double> Speed = Still; // the body's ground speed, m/s
            internal Func<double, bool> Airborne = Never;
            internal Func<double, bool> Calm = Never;
            internal (double Time, float FallSpeed)[] Landings = NoLandings;
            internal Func<int, float> Dt; // frame k's length, s; 1 / Fps when null
            internal int Reset = -1; // the frame the model resets before
            internal float Sway = 1f;
            internal float Fov = RestFov;
            internal float Aspect = StockAspect;
        }

        // ---------------------------------------------------------------- drivers

        // The production model as the rig steps it: a landing before its frame's step unless at rest, a settle (state
        // default, the helmet at rest) once Calmed, and no step while calm at rest.
        private static Frame[] Drive(Script s)
        {
            var run = new Frame[(int)Math.Round(s.Seconds * s.Fps) + 1];
            var state = default(HelmetMotionState);
            bool resting = false;
            int landing = 0;
            double time = 0.0;
            for (int k = 0; k < run.Length; k++)
            {
                float dt = s.Dt != null ? s.Dt(k) : (float)(1.0 / s.Fps);
                time = s.Dt == null ? k / s.Fps : k == 0 ? 0.0 : time + dt;
                if (k == s.Reset)
                    state = default;
                for (; landing < s.Landings.Length && s.Landings[landing].Time <= time + 1e-9; landing++)
                {
                    if (!resting)
                        HelmetMotionModel.Land(ref state, s.Landings[landing].FallSpeed);
                }

                bool calm = s.Calm(time);
                var pose = default(HelmetMotionPose);
                if (calm && resting)
                {
                    state = default;
                }
                else
                {
                    resting = false;
                    var input = new HelmetMotionInput
                    {
                        YawDegrees = (float)Wrap(s.Yaw(time)),
                        PitchDegrees = (float)s.Pitch(time),
                        Dt = dt,
                        FovDegrees = s.Fov,
                        Aspect = s.Aspect,
                        Sway = s.Sway,
                        GroundSpeed = (float)s.Speed(time),
                        Grounded = !s.Airborne(time),
                        Calm = calm,
                    };
                    HelmetMotionModel.Step(ref state, input, out pose);
                    if (HelmetMotionModel.Calmed(state))
                    {
                        state = default;
                        pose = default;
                        resting = true;
                    }
                }
                run[k] = new Frame(time, pose.YawDegrees, pose.PitchDegrees, pose.RollDegrees, resting);
            }
            return run;
        }

        // The trail alone (HelmetLookModel), stepped like Drive.
        private static Frame[] DriveLook(Script s)
        {
            var run = new Frame[(int)Math.Round(s.Seconds * s.Fps) + 1];
            var state = default(HelmetLookState);
            float dt = (float)(1.0 / s.Fps);
            for (int k = 0; k < run.Length; k++)
            {
                double time = k / s.Fps;
                HelmetLookModel.Step(ref state, (float)Wrap(s.Yaw(time)), (float)s.Pitch(time), dt, s.Fov, s.Aspect, s.Sway);
                run[k] = new Frame(time, state.Yaw, state.Pitch, 0.0, false);
            }
            return run;
        }

        // The trail alone 3 s into a steady yaw or pitch turn (deg/s), long settled on it.
        private static Frame Held(double fps, double yawRate, double pitchRate, float fov, float aspect)
        {
            Frame[] run = DriveLook(new Script
            {
                Fps = fps, Seconds = 3.0, Fov = fov, Aspect = aspect, Yaw = t => yawRate * t, Pitch = t => pitchRate * t,
            });
            return run[run.Length - 1];
        }

        // The trail alone at the end of a diagonal turn of rate deg/s on screen, equal parts across and up (rising) or down:
        // the camera's pitch sweeps from -70 to +70 degrees (or back) while its yaw turns 1 / cos(pitch) as fast, so the
        // turn on screen holds; that yaw is the inverse Gudermannian of the pitch.
        private static Frame HeldDiagonal(double fps, double rate, bool rising, float fov, float aspect)
        {
            double side = rate / Math.Sqrt(2.0);
            double sign = rising ? 1.0 : -1.0;
            double seconds = 140.0 / side;
            Func<double, double> pitch = t => sign * (side * Math.Min(t, seconds) - 70.0);
            Func<double, double> stretch = degrees => Math.Log(Math.Tan(Math.PI / 4.0 + degrees * Math.PI / 360.0)) * 180.0 / Math.PI;
            Frame[] run = DriveLook(new Script
            {
                Fps = fps, Seconds = seconds, Fov = fov, Aspect = aspect, Pitch = pitch,
                Yaw = t => sign * (stretch(pitch(t)) - stretch(pitch(0.0))),
            });
            return run[(int)Math.Floor(seconds * fps)];
        }

        // ---------------------------------------------------------------- measures

        // Where a point fixed to the helmet at (x, y) frame heights from the frame centre at rest (right, up) shows when
        // the helmet turns by the frame's pose about the eye, frame heights: Unity's Quaternion.Euler(-pitch, yaw, roll) =
        // Ry(yaw) Rx(-pitch) Rz(roll), as the rig turns the visor, projected again.
        private static (double X, double Y) Place(in Frame f, double x, double y, float fov)
        {
            double scale = 2.0 * Math.Tan(fov * Math.PI / 360.0);
            double u = x * scale;
            double v = y * scale;
            double roll = f.Roll * Math.PI / 180.0;
            double pitch = f.Pitch * Math.PI / 180.0;
            double yaw = f.Yaw * Math.PI / 180.0;
            double x1 = u * Math.Cos(roll) - v * Math.Sin(roll);
            double y1 = u * Math.Sin(roll) + v * Math.Cos(roll);
            double y2 = y1 * Math.Cos(pitch) + Math.Sin(pitch);
            double z2 = -y1 * Math.Sin(pitch) + Math.Cos(pitch);
            double x3 = x1 * Math.Cos(yaw) + z2 * Math.Sin(yaw);
            double z3 = -x1 * Math.Sin(yaw) + z2 * Math.Cos(yaw);
            return (x3 / z3 / scale, y2 / z3 / scale);
        }

        // How far apart a point (frame heights at rest) shows under two poses, px.
        private static double PointMove(in Frame a, in Frame b, double x, double y, float fov)
        {
            (double ax, double ay) = Place(a, x, y, fov);
            (double bx, double by) = Place(b, x, y, fov);
            return Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by)) * ScreenPx;
        }

        // The worst of the four screen corners' distance between two poses, px.
        private static double CornerStep(in Frame a, in Frame b, float fov, float aspect)
        {
            double worst = 0;
            for (int corner = 0; corner < 4; corner++)
            {
                double x = ((corner & 1) == 0 ? -0.5 : 0.5) * aspect;
                double y = (corner & 2) == 0 ? -0.5 : 0.5;
                worst = Math.Max(worst, PointMove(a, b, x, y, fov));
            }
            return worst;
        }

        // The worst screen corner's move from rest, px.
        private static double WorstCorner(in Frame f, float fov, float aspect) => CornerStep(f, default, fov, aspect);

        // The largest move from rest in [from, to) s of the worst corner or the brow's centre, px.
        private static double Peak(Frame[] run, double from, double to, bool brow)
        {
            double peak = 0;
            foreach (Frame f in run)
            {
                if (f.Time >= from - 1e-9 && f.Time < to - 1e-9)
                    peak = Math.Max(peak, brow ? PointMove(f, default, 0.0, BrowY, RestFov) : WorstCorner(f, RestFov, StockAspect));
            }
            return peak;
        }

        // Seconds after from until the worst corner stays within SettledPx of the reference run; infinity if it never does.
        private static double SettledAfter(Frame[] run, Frame[] reference, double from, float fov, float aspect)
        {
            double last = from;
            for (int k = 0; k < run.Length; k++)
            {
                if (run[k].Time >= from - 1e-9 && CornerStep(run[k], reference[k], fov, aspect) >= SettledPx)
                    last = k + 1 < run.Length ? run[k + 1].Time : double.PositiveInfinity;
            }
            return last - from;
        }

        private static int FrameAt(Frame[] run, double time)
        {
            int k = 0;
            while (run[k].Time < time - 1e-9)
                k++;
            return k;
        }

        private static double Wrap(double degrees)
        {
            double wrapped = degrees % 360.0;
            return wrapped < 0 ? wrapped + 360.0 : wrapped;
        }

        private readonly struct Frame
        {
            internal readonly double Time; // seconds into the run
            internal readonly double Yaw; // the helmet's turn about the eye, degrees, right positive
            internal readonly double Pitch; // degrees, up positive
            internal readonly double Roll; // degrees, counter-clockwise positive
            internal readonly bool Resting; // settled by the calm: at rest, unstepped

            internal Frame(double time, double yaw, double pitch, double roll, bool resting)
            {
                Time = time;
                Yaw = yaw;
                Pitch = pitch;
                Roll = roll;
                Resting = resting;
            }

            internal Frame Times(double factor) => new Frame(Time, Yaw * factor, Pitch * factor, Roll * factor, Resting);
        }
    }
}
