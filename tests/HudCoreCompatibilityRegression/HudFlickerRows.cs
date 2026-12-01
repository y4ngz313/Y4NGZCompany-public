using System;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

// The HUD's hit flicker: one flat dip that shows exactly while its hit sound is heard, under every theme. The real HudHitDip
// over a fake hit voice, with the real route, HUD opacity's dip and flicker model at 144 fps: each frame surface takes the dip
// exactly once (FLK-R3); a hand-over between the frame and the stock HUD mid-dip (FLK-HANDOVER); for each route, each of the
// three sounds and 1, 20 and 50 damage, the dip from the first heard sample to the last at its depth (FLK-SYNC) and nothing
// after (FLK-AFTER); the depth and the brightness knots (FLK-KNOTS); the sound's pick (FLK-PICK); the gap and restart rules
// (FLK-RESTART, FLK-R6-GAP), the wake (FLK-WAKE), the gates (FLK-GATES) and a missing clip (FLK-MISSING). The engine glue
// (HudHitFlicker, LocalHitFeedback) is plugin-only; Rig.Frame is its Advance's routing: the dip's step, the route, HUD
// opacity's dip written when it changes, and the model's step. Every message starts with its row id.
internal static class HudFlickerRows
{
    private const float FrameSeconds = 1f / 144f;
    private const float Light = 1f; // the light's strength the rows run at
    private const int SamplesPerFrame = 306; // 44.1 kHz at 144 fps
    private const int LatencyFrames = 3; // the frames from a Play to its first heard sample in the frame rows
    private const int RunFrames = 48; // the longest sound's latency and 29 heard frames, and the frames after

    // The three hit sounds' lengths in samples per channel at 44.1 kHz (0.135, 0.135 and 0.195 s), as HudThemeSoundRows reads
    // them from the WAV headers.
    internal static readonly int[] HitLengths = { 5942, 5942, 8582 };
    // A draw that picks each sound.
    private static readonly float[] Draws = { 0.1f, 0.5f, 0.9f };
    private static readonly int[] Damages = { 1, 20, 50 };
    // HUD opacity's dip factor and the frame's display brightness for those damages.
    private static readonly float[] StockFactors = { 0.591f, 0.42f, 0.15f };
    private static readonly float[] FrameBrightness = { 0.2f, 0.1f, 0.05f };

    // One R2 surface: the flicker surface whose multiplier it takes, the single place it takes it (a description), and whether
    // its source alpha already carries HudOpacity's multiplier.
    private sealed class Entry
    {
        internal string Name;
        internal HudFlickerSurface Surface;
        internal string Place;
        internal bool CarriesOpacity;
    }

    // The places are labels for the printed table: the rows check the route and the model, not each surface's own code.
    private static readonly Entry[] Table =
    {
        new Entry { Name = "vitals", Surface = HudFlickerSurface.Vitals, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = true },
        new Entry { Name = "utility slot", Surface = HudFlickerSurface.Hotbar, Place = "copies the hotbar group's alpha", CarriesOpacity = true },
        new Entry { Name = "oxygen row", Surface = HudFlickerSurface.Vitals, Place = "under the vitals root, carried by the vitals group", CarriesOpacity = true },
        new Entry { Name = "perk row", Surface = HudFlickerSurface.Perk, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = true },
        new Entry { Name = "clock and compass", Surface = HudFlickerSurface.Clock, Place = "VisorFrameAttachment.SetGroupAlpha on the clock root", CarriesOpacity = true },
        new Entry { Name = "contract card", Surface = HudFlickerSurface.ContractCard, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = false },
        new Entry { Name = "moon card", Surface = HudFlickerSurface.MoonCard, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = false },
        new Entry { Name = "hotbar", Surface = HudFlickerSurface.Hotbar, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = true },
        new Entry { Name = "chat", Surface = HudFlickerSurface.Chat, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = true },
        new Entry { Name = "control tips", Surface = HudFlickerSurface.ControlTips, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = true },
        new Entry { Name = "notices", Surface = HudFlickerSurface.Notices, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = false },
        new Entry { Name = "pickup line", Surface = HudFlickerSurface.Pickup, Place = "VisorFrameAttachment.SetGroupAlpha", CarriesOpacity = false },
        new Entry { Name = "radar", Surface = HudFlickerSurface.Radar, Place = "VisorRadarScope radar root CanvasGroup", CarriesOpacity = false },
    };

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            EverySurfaceTakesTheHitOnce(check);
            NoneNeverDips(check);
            HandOverMidDip(check);
            DipFollowsTheSound(check);
            NothingAfterTheSound(check);
            Knots(check);
            Pick(check);
            GapAndRestarts(check);
            Wake(check);
            Gates(check);
            MissingClip(check);
        }
        finally
        {
            Begin(HudOpacity.Max);
        }
    }

    // m back on the setting, no dip, no carriers: where every row starts.
    private static void Begin(float setting)
    {
        HudOpacity.Carriers = null;
        HudOpacity.SetDip(HudOpacity.Max, null);
        HudOpacity.Set(setting, null);
    }

    // The hit voice as the dip sees it: Play starts the picked sound unless its clip is missing (Loaded false), at a heard
    // position below 0 (FirstPass) as the driver reports it until the first sample is heard; the row says what is heard
    // next (Hear), and Stop silences it. TryHeard is false only while it plays nothing.
    private sealed class FakeVoice : IHudSoundOut
    {
        // The driver's L for a 44.1 kHz clip at 1024 x 4 and 48 kHz: the position right after a Play.
        internal const int FirstPass = -1882;

        internal bool Loaded = true;
        internal int Plays;
        internal int Stops;
        internal HudSound Sound;
        internal bool Playing;
        private int _samples;

        internal int Length => HitLengths[Sound - HudSound.HitFlicker1];

        internal void Hear(int samples) => _samples = samples;

        public bool Play(HudVoice voice, HudSound sound, bool loop)
        {
            Plays++;
            Sound = sound;
            _samples = FirstPass;
            Playing = Loaded && voice == HudVoice.Hit && !loop;
            return Loaded;
        }

        public bool PlayOneShot(HudVoice voice, HudSound sound) => false;

        public void SetGain(HudVoice voice, float gain)
        {
        }

        public void Stop(HudVoice voice)
        {
            Stops++;
            Playing = false;
        }

        public bool TryHeard(HudVoice voice, out int samples, out int length)
        {
            samples = _samples;
            length = Playing ? Length : 0;
            return Playing;
        }
    }

    // The real dip on a fake voice, with HudHitFlicker.Step's frame over the real route, HUD opacity and model: nothing while
    // the dip is settled (its early return), else the dip's step, the route and HUD opacity's dip written when it changes;
    // the model (HudFlicker.Step) steps every frame on the brightness last handed out.
    private sealed class Rig
    {
        internal readonly HudHitDip Dip = new HudHitDip();
        internal readonly FakeVoice Voice = new FakeVoice();
        internal readonly HudFlickerModel Model = new HudFlickerModel(7u);
        private float _applied = HudOpacity.Max;
        // The display brightness the model took on the last frame.
        internal float Brightness = 1f;

        // A jolting hit on a shown HUD.
        internal HudHitStart Hit(float now, float strength01, bool accepted, bool drives, float draw, bool showing = true) =>
            Dip.Hit(Voice, now, strength01, accepted, drives, true, showing, draw);

        internal void Frame(bool drives, float now, bool showing = true)
        {
            if (!HudHitFlicker.Settled(Dip.Running, _applied, Brightness))
            {
                Dip.Step(Voice, now, showing);
                HudHitFlicker.Route(drives, Dip.Factor, Dip.Brightness, out float opacityDip, out Brightness);
                if (opacityDip != _applied)
                {
                    _applied = opacityDip;
                    HudOpacity.SetDip(opacityDip, null);
                }
            }

            Model.Step(now, 0f, Light, Brightness, 0);
        }

        // A frame of a sound heard from LatencyFrames after its Play, SamplesPerFrame a frame, below 0 before.
        internal void HeardFrame(bool drives, int frame)
        {
            Voice.Hear((frame - LatencyFrames) * SamplesPerFrame);
            Frame(drives, frame * FrameSeconds);
        }

        // Nothing dims: no dip, m on the setting and every model multiplier exactly 1.
        internal bool Off(float setting)
        {
            bool ones = !Dip.On && HudOpacity.Multiplier == setting && Brightness == 1f;
            for (int s = 0; s < HudFlickerModel.SurfaceCount; s++)
                ones &= Model.Multiplier((HudFlickerSurface)s) == 1f;
            return ones;
        }

        // The dip shows at the setting 1: on the stock HUD m is the factor and the model 1; on the frame m is 1 and every
        // surface but None the alpha of the brightness, all on the same frame.
        internal bool Shows(bool drives, float factor, float brightness)
        {
            if (!Dip.On)
                return false;
            if (!drives)
            {
                bool stock = Near(HudOpacity.Multiplier, factor) && Brightness == 1f;
                for (int s = 0; s < HudFlickerModel.SurfaceCount; s++)
                    stock &= Model.Multiplier((HudFlickerSurface)s) == 1f;
                return stock;
            }

            float alpha = VisorHudLightPlan.SurfaceAlpha(brightness, Light);
            bool frame = HudOpacity.Multiplier == 1f && Near(Brightness, brightness) && Model.Multiplier(HudFlickerSurface.None) == 1f;
            for (int s = 1; s < HudFlickerModel.SurfaceCount; s++)
                frame &= Near(Model.Multiplier((HudFlickerSurface)s), alpha);
            return frame;
        }
    }

    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 1e-5f;

    // FLK-R3: each R2 surface's total dip, its source's factor times the model's multiplier, is the hit exactly once, for as
    // many frames as its sound is heard.
    private static void EverySurfaceTakesTheHitOnce(Action<bool, string> check)
    {
        foreach (Entry entry in Table)
            Console.WriteLine($"FLK-R3 table: {entry.Name,-18} surface {entry.Surface,-12} place: {entry.Place,-52} source carries HUD opacity: {entry.CarriesOpacity}");

        int heardFrames = (HitLengths[2] + SamplesPerFrame - 1) / SamplesPerFrame;
        foreach (Entry entry in Table)
        {
            foreach (float setting in new[] { 1f, 0.5f })
            {
                foreach (float strength in new[] { 0.02f, 0.4f, 1f })
                {
                    Begin(setting);
                    var rig = new Rig();
                    rig.Hit(0f, strength, true, true, Draws[2]);
                    bool once = true;
                    bool counterBites = false;
                    float widest = 0f;
                    int shown = 0;
                    float baseline = entry.CarriesOpacity ? setting : 1f;
                    for (int frame = 0; frame < RunFrames; frame++)
                    {
                        rig.HeardFrame(true, frame);
                        float wanted = VisorHudLightPlan.SurfaceAlpha(rig.Brightness, Light);
                        float source = entry.CarriesOpacity ? HudOpacity.Multiplier : 1f;
                        float model = rig.Model.Multiplier(entry.Surface);
                        float total = source * model;
                        once &= Near(total, baseline * wanted);
                        // A second route would take the dip twice: the row's own check must fail on it wherever the dip
                        // shows, however deep (the alpha of a deep dip is under 0.01, so its square differs by less).
                        float twice = total * model;
                        counterBites |= wanted < 0.9f && !Near(twice, baseline * wanted);
                        widest = Math.Max(widest, baseline - total);
                        shown += rig.Dip.On ? 1 : 0;
                    }

                    check(once && counterBites && widest > 0.3f * baseline && shown == heardFrames,
                        $"FLK-R3: the {entry.Name} (flicker surface {entry.Surface}, {entry.Place}, source {(entry.CarriesOpacity ? "carries" : "does not carry")} HUD opacity) with the frame driving a hit of strength {strength} at HUD opacity {setting} has source factor x model multiplier equal to the hit's alpha for its display brightness exactly once on all {RunFrames} frames at 144 fps (once {once}, deepest dip {widest}, dimmed {shown} frames, the sound heard {heardFrames}), and applying the model twice would differ (differs {counterBites}).");
                }
            }
        }

        Begin(HudOpacity.Max);
    }

    // FLK-R3: the None surface, which every attachment the frame never dims takes, stays at 1 through hits and insanity.
    private static void NoneNeverDips(Action<bool, string> check)
    {
        Begin(HudOpacity.Max);
        var model = new HudFlickerModel(11u);
        int dipFrames = (HitLengths[2] + SamplesPerFrame - 1) / SamplesPerFrame;
        bool alwaysOne = true;
        for (int frame = 0; frame < 144 * 120; frame++)
        {
            float t = frame * FrameSeconds;
            float brightness = frame % 720 < dipFrames ? HudHitFlicker.LowestFor(1f) : 1f;
            model.Step(t, 1f, Light, brightness, 0);
            alwaysOne &= model.Multiplier(HudFlickerSurface.None) == 1f && (model.Changed & HudFlickerModel.Bit(HudFlickerSurface.None)) == 0;
        }

        check(alwaysOne && model.Bursts > 20, $"FLK-R3: the None surface stays at exactly 1 through 120 s of insanity 1 and a heaviest-hit dip every 5 s ({model.Bursts} bursts ran).");
    }

    // FLK-HANDOVER: the frame starting and stopping to drive in the middle of a dip.
    private static void HandOverMidDip(Action<bool, string> check)
    {
        const int frames = 40;
        bool[][] patterns =
        {
            Pattern(frames, 6, 12, 20),
            Pattern(frames, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20),
            Pattern(frames, 10),
            Pattern(frames, 15, 16),
            Pattern(frames, 29, 31),
        };
        foreach (float setting in new[] { 1f, 0.4f })
        {
            foreach (bool start in new[] { true, false })
            {
                for (int p = 0; p < patterns.Length; p++)
                {
                    Begin(setting);
                    var rig = new Rig();
                    rig.Hit(0f, 1f, true, start, Draws[2]);
                    bool exactlyOne = true;
                    bool never = true;
                    bool visited = false;
                    for (int frame = 0; frame < RunFrames; frame++)
                    {
                        bool drives = frame < frames ? patterns[p][frame] ^ !start : !start;
                        rig.HeardFrame(drives, frame);
                        float opacityShare = HudOpacity.Multiplier / setting;
                        float model = rig.Model.Multiplier(HudFlickerSurface.Vitals);
                        float alpha = VisorHudLightPlan.SurfaceAlpha(rig.Dip.Brightness, Light);
                        float wanted = !rig.Dip.On ? 1f : drives ? alpha : rig.Dip.Factor;
                        never &= Near(opacityShare * model, wanted);
                        exactlyOne &= !rig.Dip.On
                            ? Near(opacityShare, 1f) && model == 1f
                            : drives ? Near(opacityShare, 1f) && Near(model, alpha) : Near(opacityShare, rig.Dip.Factor) && model == 1f;
                        visited |= wanted < 0.5f;
                    }

                    bool back = rig.Off(setting) && !rig.Dip.Running;
                    check(never && exactlyOne && back && visited,
                        $"FLK-HANDOVER: at HUD opacity {setting}, starting {(start ? "driving" : "stock")} and switching in pattern {p} mid-dip, every frame carries the hit exactly once (the stock dip or the model, never both), and once the sound has been heard to its end m is exactly the setting and every multiplier exactly 1.");
                }
            }
        }

        // A clear in the middle of a dip (death, the HUD hiding, the frame leaving): the model's multipliers are 1 at once, the
        // surfaces that were down are the ones reported, and HUD opacity's dip is the stock's to end.
        Begin(0.6f);
        var cleared = new Rig();
        cleared.Hit(0f, 1f, true, true, Draws[0]);
        cleared.Voice.Hear(100);
        cleared.Frame(true, 0.03f);
        int down = 0;
        for (int s = 1; s < HudFlickerModel.SurfaceCount; s++)
            down |= cleared.Model.Multiplier((HudFlickerSurface)s) < 1f ? 1 << s : 0;
        int reported = cleared.Model.Reset(99u);
        bool ones = true;
        for (int s = 0; s < HudFlickerModel.SurfaceCount; s++)
            ones &= cleared.Model.Multiplier((HudFlickerSurface)s) == 1f;
        check(down != 0 && reported == down && ones && cleared.Model.Changed == reported && HudOpacity.Multiplier == 0.6f,
            "FLK-HANDOVER: a model clear mid-dip puts every multiplier back to exactly 1 at once and reports the surfaces that were down, with HUD opacity's dip untouched at 1.");
        Begin(HudOpacity.Max);
    }

    // FLK-SYNC: on each route, for each of the three sounds and 1, 20 and 50 damage, the dip is off while the voice reports a
    // position below 0 (nothing heard yet), on at its depth from the first sample to the last (length - 1), and off at length.
    private static void DipFollowsTheSound(Action<bool, string> check)
    {
        foreach (bool drives in new[] { false, true })
        {
            for (int s = 0; s < HudSounds.HitCount; s++)
            {
                for (int d = 0; d < Damages.Length; d++)
                {
                    Begin(1f);
                    var rig = new Rig();
                    int length = HitLengths[s];
                    HudHitStart start = rig.Hit(0f, Damages[d] / 50f, true, drives, Draws[s]);
                    bool played = start == HudHitStart.Started && rig.Voice.Plays == 1 && rig.Voice.Sound == HudSounds.Hit(s);
                    rig.Frame(drives, 0f);
                    bool offBefore = rig.Off(1f) && rig.Dip.Running;
                    rig.Voice.Hear(-1);
                    rig.Frame(drives, FrameSeconds);
                    offBefore &= rig.Off(1f) && rig.Dip.Running;
                    rig.Voice.Hear(0);
                    rig.Frame(drives, 2f * FrameSeconds);
                    bool onFirst = rig.Shows(drives, StockFactors[d], FrameBrightness[d]);
                    rig.Voice.Hear(length - 1);
                    rig.Frame(drives, 3f * FrameSeconds);
                    bool onLast = rig.Shows(drives, StockFactors[d], FrameBrightness[d]);
                    rig.Voice.Hear(length);
                    rig.Frame(drives, 4f * FrameSeconds);
                    bool offEnd = rig.Off(1f) && !rig.Dip.Running;
                    string route = drives ? "Immersive frame" : "stock HUD";
                    string depth = drives ? $"display brightness {FrameBrightness[d]}" : $"HUD opacity factor {StockFactors[d]}";
                    Console.WriteLine($"FLK-SYNC: {route}, {HudSounds.File(HudSounds.Hit(s))} ({length} samples), {Damages[d]} damage: off before the first heard sample {offBefore}, on at 0 {onFirst}, on at {length - 1} {onLast}, off at {length} {offEnd}, {depth}.");
                    check(played && offBefore && onFirst && onLast && offEnd,
                        $"FLK-SYNC: on the {route} a hit of {Damages[d]} damage that picks {HudSounds.File(HudSounds.Hit(s))} plays it once (played {played}) and dims nothing until its first sample is heard (off before {offBefore}), shows the dip at {depth} on every surface at once from sample 0 (on {onFirst}) to sample {length - 1} (on {onLast}), and ends it at sample {length} with nothing dimmed (off {offEnd}).");
                }
            }
        }

        Begin(HudOpacity.Max);
    }

    // FLK-AFTER: once the sound has been heard to its end, its padding and the voice stopping dim nothing; a voice that stops
    // while the sound is heard ends the dip at once, and one that stops before anything of it is heard ends the run.
    private static void NothingAfterTheSound(Action<bool, string> check)
    {
        foreach (bool drives in new[] { false, true })
        {
            Begin(1f);
            var rig = new Rig();
            rig.Hit(0f, 1f, true, drives, Draws[2]);
            int length = HitLengths[2];
            rig.Voice.Hear(length / 2);
            rig.Frame(drives, 0f);
            bool on = rig.Dip.On;
            bool after = true;
            int frame = 1;
            foreach (int heard in new[] { length, length + 1, length + HudThemeAudio.PadSamples(44100) - 1 })
            {
                rig.Voice.Hear(heard);
                rig.Frame(drives, frame++ * FrameSeconds);
                after &= rig.Off(1f) && !rig.Dip.Running;
            }

            rig.Voice.Stop(HudVoice.Hit);
            for (int i = 0; i < 4; i++)
            {
                rig.Frame(drives, frame++ * FrameSeconds);
                after &= rig.Off(1f) && !rig.Dip.Running;
            }

            string route = drives ? "Immersive frame" : "stock HUD";
            check(on && after && rig.Voice.Plays == 1,
                $"FLK-AFTER: on the {route}, once the heaviest sound has been heard to its end ({length} samples), the positions past it in its padding and the voice stopping dim nothing and start nothing again (on before {on}, nothing after {after}, plays {rig.Voice.Plays}).");

            Begin(1f);
            var stopped = new Rig();
            stopped.Hit(0f, 1f, true, drives, Draws[0]);
            stopped.Voice.Hear(1000);
            stopped.Frame(drives, 0f);
            bool wasOn = stopped.Dip.On;
            stopped.Voice.Stop(HudVoice.Hit);
            stopped.Frame(drives, FrameSeconds);
            check(wasOn && stopped.Off(1f) && !stopped.Dip.Running,
                $"FLK-AFTER: on the {route} a voice that stops while its sound is heard ends the dip on that frame: no dip without its sound.");

            Begin(1f);
            var early = new Rig();
            early.Hit(0f, 1f, true, drives, Draws[1]);
            early.Frame(drives, 0f);
            bool pending = early.Dip.Running && early.Off(1f);
            early.Voice.Stop(HudVoice.Hit);
            early.Frame(drives, FrameSeconds);
            bool ended = !early.Dip.Running && early.Off(1f);
            early.Voice.Hear(0);
            early.Frame(drives, 2f * FrameSeconds);
            check(pending && ended && early.Off(1f) && early.Voice.Plays == 1,
                $"FLK-AFTER: on the {route} a voice that stops before its first sample is heard ends the run on that frame and dims nothing after (pending {pending}, ended {ended}).");
        }

        Begin(HudOpacity.Max);
    }

    // FLK-KNOTS: the stock depth and the frame's display brightness at the knots, between them and outside 0..1.
    private static void Knots(Action<bool, string> check)
    {
        bool lowest = Near(HudHitFlicker.LowestFor(0.02f), 0.2f) && Near(HudHitFlicker.LowestFor(0.4f), 0.1f)
            && Near(HudHitFlicker.LowestFor(1f), 0.05f) && Near(HudHitFlicker.LowestFor(0.21f), 0.15f)
            && Near(HudHitFlicker.LowestFor(0.7f), 0.075f) && HudHitFlicker.LowestFor(0f) == 0.2f
            && HudHitFlicker.LowestFor(-1f) == 0.2f && HudHitFlicker.LowestFor(float.NaN) == 0.2f
            && HudHitFlicker.LowestFor(2f) == 0.05f;
        bool falling = true;
        for (int i = 1; i <= 100; i++)
            falling &= HudHitFlicker.LowestFor(i / 100f) <= HudHitFlicker.LowestFor((i - 1) / 100f);
        bool depth = Near(HudHitFlicker.Depth(0f), 0.4f) && Near(HudHitFlicker.Depth(1f), 0.85f)
            && Near(HudHitFlicker.Depth(0.02f), 0.409f) && Near(HudHitFlicker.Depth(0.4f), 0.58f)
            && Near(HudHitFlicker.Depth(float.NaN), 0.4f) && Near(HudHitFlicker.Depth(2f), 0.85f)
            && Near(1f - HudHitFlicker.HeavyDepth, HudOpacity.DipMin);
        Console.WriteLine($"FLK-KNOTS: display brightness at 1/20/50 damage {HudHitFlicker.LowestFor(0.02f):F3}/{HudHitFlicker.LowestFor(0.4f):F3}/{HudHitFlicker.LowestFor(1f):F3}; stock depth {HudHitFlicker.Depth(0.02f):F3}/{HudHitFlicker.Depth(0.4f):F3}/{HudHitFlicker.Depth(1f):F3}.");
        check(lowest && falling && depth,
            $"FLK-KNOTS: the frame's display brightness is 0.20 / 0.10 / 0.05 at 1 / 20 / 50 damage, linear between (0.15 at 0.21, 0.075 at 0.7), the first knot's below it and not a number, 0.05 above, falling throughout (knots {lowest}, falling {falling}); the stock depth runs 0.4 to 0.85, HUD opacity's floor (depth {depth}).");
    }

    // FLK-PICK: a draw picks each of the three sounds; outside 0..1 and not a number clamp.
    private static void Pick(Action<bool, string> check)
    {
        bool picks = HudHitDip.Pick(0f) == 0 && HudHitDip.Pick(0.1f) == 0 && HudHitDip.Pick(0.34f) == 1
            && HudHitDip.Pick(0.5f) == 1 && HudHitDip.Pick(0.9f) == 2 && HudHitDip.Pick(1f) == 2
            && HudHitDip.Pick(-1f) == 0 && HudHitDip.Pick(float.NaN) == 0 && HudHitDip.Pick(5f) == 2;
        check(picks, "FLK-PICK: a draw in 0..1 picks hit sound 0, 1 or 2 by thirds, 1 picks 2, and a draw below 0, above 1 or not a number stays in 0..2.");
    }

    // FLK-RESTART and FLK-R6-GAP: on the stock HUD a hit the kick's gap refuses plays nothing and leaves the dip as it was, and
    // a stronger one inside the gap restarts sound and dip; on the frame every hit restarts them, at the heavier strength while
    // the running sound plays and its own once it ended.
    private static void GapAndRestarts(Action<bool, string> check)
    {
        Begin(1f);
        var stock = new Rig();
        var gap = new HelmetHitGap();
        HudHitStart s1 = stock.Hit(0f, 0.4f, gap.Accepts(0f, 0.4f), false, Draws[0]);
        stock.Voice.Hear(1000);
        stock.Frame(false, 0.1f);
        bool firstOn = s1 == HudHitStart.Started && stock.Shows(false, 0.42f, 1f);
        HudHitStart s2 = stock.Hit(0.2f, 0.4f, gap.Accepts(0.2f, 0.4f), false, Draws[2]);
        bool refused = s2 == HudHitStart.Refused && stock.Voice.Plays == 1 && stock.Voice.Stops == 0
            && stock.Voice.Sound == HudSound.HitFlicker1 && stock.Dip.Strength == 0.4f;
        stock.Voice.Hear(1300);
        stock.Frame(false, 0.2f);
        refused &= stock.Shows(false, 0.42f, 1f);
        HudHitStart s3 = stock.Hit(0.3f, 0.9f, gap.Accepts(0.3f, 0.9f), false, Draws[2]);
        bool restarted = s3 == HudHitStart.Started && stock.Voice.Plays == 2 && stock.Voice.Sound == HudSound.HitFlicker3
            && stock.Dip.Strength == 0.9f;
        stock.Frame(false, 0.3f);
        restarted &= stock.Off(1f);
        stock.Voice.Hear(0);
        stock.Frame(false, 0.31f);
        restarted &= stock.Shows(false, 1f - HudHitFlicker.Depth(0.9f), 1f);
        check(firstOn && refused && restarted,
            $"FLK-RESTART: on the stock HUD a hit the kick's gap refuses (0.4 at 0.2 s after 0.4 at 0 s) plays no sound and leaves the dip as it was (refused {refused}); a stronger one inside the gap (0.9 at 0.3 s) restarts a newly picked sound, the dip off until it is heard and then at its own depth (restarted {restarted}).");

        Begin(1f);
        var frame = new Rig();
        var frameGap = new HelmetHitGap();
        bool every = frame.Hit(0f, 0.4f, frameGap.Accepts(0f, 0.4f), true, Draws[0]) == HudHitStart.Started;
        frame.Voice.Hear(500);
        frame.Frame(true, 0.05f);
        bool lighter = frameGap.Accepts(0.05f, 0.1f);
        every &= frame.Hit(0.05f, 0.1f, lighter, true, Draws[1]) == HudHitStart.Started && frame.Voice.Plays == 2
            && frame.Voice.Sound == HudSound.HitFlicker2 && frame.Dip.Strength == 0.4f;
        frame.Voice.Hear(0);
        frame.Frame(true, 0.06f);
        every &= frame.Shows(true, 1f, HudHitFlicker.LowestFor(0.4f));
        every &= frame.Hit(0.1f, 0.3f, frameGap.Accepts(0.1f, 0.3f), true, Draws[2]) == HudHitStart.Started
            && frame.Voice.Plays == 3 && frame.Dip.Strength == 0.4f;
        frame.Voice.Hear(frame.Voice.Length);
        frame.Frame(true, 0.3f);
        bool ended = !frame.Dip.Running && frame.Off(1f);
        bool own = frame.Hit(0.5f, 0.1f, frameGap.Accepts(0.5f, 0.1f), true, Draws[0]) == HudHitStart.Started
            && frame.Voice.Plays == 4 && frame.Dip.Strength == 0.1f;
        frame.Voice.Hear(0);
        frame.Frame(true, 0.51f);
        own &= frame.Shows(true, 1f, HudHitFlicker.LowestFor(0.1f));
        check(every && !lighter && ended && own,
            $"FLK-RESTART: on the Immersive frame every hit restarts the sound and the dip, the kick's gap refusing it or not (kick refused {!lighter}), at the heavier of its strength and the running one's while that one's sound plays (restarts {every}); once that sound ended (ended {ended}) a lighter hit restarts at its own strength (own {own}).");

        var hits = new HelmetHitGap();
        (float at, float strength)[] times = { (0f, 0.4f), (0.2f, 0.4f), (0.79f, 0.1f), (0.5f, 0.41f), (1.2f, 0.3f), (1.4f, 0.3f) };
        bool[] wanted = { true, false, false, true, false, true };
        bool gapRows = true;
        for (int i = 0; i < times.Length; i++)
        {
            bool accepted = hits.Accepts(times[i].at, times[i].strength);
            gapRows &= accepted == wanted[i];
            Console.WriteLine($"FLK-R6-GAP: hit {times[i].strength} at {times[i].at} s: kick {(accepted ? "accepted" : "skipped")}.");
        }

        var fresh = new HelmetHitGap();
        bool f1 = fresh.Accepts(5f, 0f);
        bool f2 = fresh.Accepts(5.4f, 0f);
        float left = fresh.Left(5.4f);
        bool f3 = fresh.Accepts(5.9f, 0f);
        Console.WriteLine($"FLK-R6-GAP: fresh gap: hit at 5.0 s kick {(f1 ? "accepted" : "skipped")}, hit at 5.4 s {(f2 ? "accepted" : "skipped")} (gap left {left:F2} s), hit at 5.9 s {(f3 ? "accepted" : "skipped")}.");
        gapRows &= f1 && !f2 && Math.Abs(left - 0.4f) < 1e-5f && f3;
        check(gapRows, "FLK-R6-GAP: the helmet kick's gap accepts a first hit, refuses one inside 0.8 s unless it is stronger, a refused hit does not move the timer, and accepts one 0.8 s after the last accepted.");
        Begin(HudOpacity.Max);
    }

    // FLK-WAKE: a hit on a resting HUD plays nothing and dims nothing while the HUD wakes; the sound starts once the HUD shows
    // or MaxWakeSeconds passed, and the dip with its first heard sample.
    private static void Wake(Action<bool, string> check)
    {
        foreach (bool drives in new[] { false, true })
        {
            Begin(1f);
            var rig = new Rig();
            HudHitStart start = rig.Hit(0f, 0.4f, true, drives, Draws[1], showing: false);
            bool waits = start == HudHitStart.Waking && rig.Dip.Waking && rig.Voice.Plays == 0;
            for (int frame = 0; frame < 30; frame++)
            {
                rig.Frame(drives, frame * FrameSeconds, showing: false);
                waits &= rig.Off(1f) && rig.Voice.Plays == 0;
            }

            waits &= rig.Hit(0.1f, 0.9f, true, drives, Draws[2], showing: false) == HudHitStart.Waking
                && rig.Voice.Plays == 0 && rig.Dip.Strength == 0.9f;
            rig.Frame(drives, 0.25f, showing: true);
            bool together = rig.Voice.Plays == 1 && rig.Voice.Sound == HudSound.HitFlicker2 && !rig.Dip.Waking && rig.Off(1f);
            rig.Voice.Hear(0);
            rig.Frame(drives, 0.26f);
            together &= rig.Shows(drives, 1f - HudHitFlicker.Depth(0.9f), HudHitFlicker.LowestFor(0.9f));
            string route = drives ? "Immersive frame" : "stock HUD";
            check(waits && together,
                $"FLK-WAKE: on the {route} a hit on a resting HUD plays no sound and dims nothing while the HUD wakes, a hit meanwhile raising its strength (waits {waits}); the sound starts the frame the HUD shows and the dip with its first heard sample, at the raised strength (together {together}).");

            Begin(1f);
            var late = new Rig();
            late.Hit(0f, 0.4f, true, drives, Draws[0], showing: false);
            late.Frame(drives, HudHitFlicker.MaxWakeSeconds - 0.01f, showing: false);
            bool held = late.Voice.Plays == 0 && late.Dip.Waking;
            late.Frame(drives, HudHitFlicker.MaxWakeSeconds, showing: false);
            check(held && late.Voice.Plays == 1 && !late.Dip.Waking,
                $"FLK-WAKE: on the {route} a hit on a HUD that never shows starts its sound {HudHitFlicker.MaxWakeSeconds} s after the hit, not before.");
        }

        Begin(HudOpacity.Max);
    }

    // FLK-GATES: Hit Jolt off, helmet immersion off or no damage reach nothing; a hidden HUD gets no sound and no dip; a clear
    // (death, the HUD hiding, immersion off, the session reset) stops the sound and ends the dip at once.
    private static void Gates(Action<bool, string> check)
    {
        bool jolts = !HudHitDip.Jolts(false, true, 10) && !HudHitDip.Jolts(true, false, 10) && !HudHitDip.Jolts(true, true, 0)
            && HudHitDip.Jolts(true, true, 1);
        bool takes = !HudHitDip.Takes(false, false) && HudHitDip.Takes(true, false) && HudHitDip.Takes(false, true);
        check(jolts && takes,
            "FLK-GATES: a hit jolts the helmet, its flicker and its sound only with Hit Jolt on, helmet immersion on and damage above 0, and reaches the flicker when the kick's gap accepts it or the frame draws.");

        foreach (bool drives in new[] { false, true })
        {
            Begin(1f);
            var hidden = new Rig();
            HudHitStart start = hidden.Dip.Hit(hidden.Voice, 0f, 1f, true, drives, false, false, Draws[0]);
            hidden.Voice.Hear(0);
            hidden.Frame(drives, 0f);
            string route = drives ? "Immersive frame" : "stock HUD";
            check(start == HudHitStart.Hidden && hidden.Voice.Plays == 0 && hidden.Voice.Stops == 0 && !hidden.Dip.Running && hidden.Off(1f),
                $"FLK-GATES: on the {route} a hit while the HUD is hidden plays no sound and dims nothing.");

            Begin(1f);
            var cleared = new Rig();
            cleared.Hit(0f, 1f, true, drives, Draws[2]);
            cleared.Voice.Hear(200);
            cleared.Frame(drives, 0f);
            bool wasOn = cleared.Dip.On;
            cleared.Dip.Clear(cleared.Voice);
            cleared.Frame(drives, FrameSeconds);
            check(wasOn && cleared.Voice.Stops == 1 && !cleared.Voice.Playing && !cleared.Dip.Running && cleared.Dip.Strength == 0f && cleared.Off(1f),
                $"FLK-GATES: on the {route} a clear mid-dip stops the hit sound and puts every surface back at once.");
        }

        Begin(HudOpacity.Max);
    }

    // FLK-MISSING: a hit whose sound's clip has not loaded dims nothing, and a restart onto a missing clip ends the running
    // dip: the dip stops running outside the tick, so the next tick still routes once (not Settled) and puts every surface
    // back, then rests.
    private static void MissingClip(Action<bool, string> check)
    {
        foreach (bool drives in new[] { false, true })
        {
            Begin(1f);
            var rig = new Rig();
            rig.Voice.Loaded = false;
            HudHitStart start = rig.Hit(0f, 1f, true, drives, Draws[0]);
            rig.Voice.Hear(10);
            rig.Frame(drives, 0f);
            string route = drives ? "Immersive frame" : "stock HUD";
            check(start == HudHitStart.Missing && rig.Voice.Plays == 1 && !rig.Dip.Running && rig.Off(1f),
                $"FLK-MISSING: on the {route} a hit whose sound has not loaded (Play false) dims nothing.");

            Begin(1f);
            var restart = new Rig();
            restart.Hit(0f, 0.4f, true, drives, Draws[0]);
            restart.Voice.Hear(100);
            restart.Frame(drives, 0f);
            bool wasOn = restart.Dip.On;
            restart.Voice.Loaded = false;
            HudHitStart again = restart.Hit(0.1f, 0.9f, true, drives, Draws[1]);
            bool stillDimmed = !restart.Dip.Running && (HudOpacity.Multiplier < 1f || restart.Brightness < 1f);
            restart.Frame(drives, 0.1f);
            bool back = restart.Off(1f);
            restart.Frame(drives, 0.11f);
            back &= restart.Off(1f);
            check(wasOn && again == HudHitStart.Missing && stillDimmed && back,
                $"FLK-MISSING: on the {route} a restart onto a sound that has not loaded ends the running dip with its silenced voice, and the next frame puts every surface back although no dip runs (dimmed until then {stillDimmed}, back {back}).");
        }

        check(HudHitFlicker.Settled(false, HudOpacity.Max, 1f) && !HudHitFlicker.Settled(true, HudOpacity.Max, 1f)
            && !HudHitFlicker.Settled(false, 0.42f, 1f) && !HudHitFlicker.Settled(false, HudOpacity.Max, 0.1f),
            "FLK-MISSING: the tick rests only with no dip running and HUD opacity's dip and the model's brightness both back at 1.");

        Begin(HudOpacity.Max);
    }

    // The frame drives on a frame in the given flips: flips[i] is the first frame of a switch.
    private static bool[] Pattern(int frames, params int[] flips)
    {
        var drives = new bool[frames];
        bool state = true;
        int next = 0;
        for (int i = 0; i < frames; i++)
        {
            if (next < flips.Length && flips[next] == i)
            {
                state = !state;
                next++;
            }

            drives[i] = state;
        }

        return drives;
    }
}
